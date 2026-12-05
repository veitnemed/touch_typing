using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private TypingPaintCanvas typingPaint;
        private Button typingPaintControl;
        private Key typingPaintArmedKey;
        private Geometry paintKeyboardOriginal, paintKeyboardPlaced;
        private Rect paintKeyboardBounds;

        private Button BuildTypingPaintControl()
        {
            var button = TypingControl("Краска", "◒", ToggleTypingPaint, PracticeWhite);
            AutomationProperties.SetAutomationId(button, "TypingPaintToggle");
            button.ToolTip = "Фоновая краска по нажатию";
            return button;
        }

        private void ToggleTypingPaint()
        {
            var saved = Request("settings", "typingPaint", !library.B("typingPaint"));
            if (saved.Exists && string.IsNullOrWhiteSpace(engine.Notice)) library = saved;
            RefreshTypingPaint();
            if (practiceBody != null) practiceBody.Focus();
        }

        private void RefreshTypingPaint()
        {
            if (typingPaint == null) return;
            bool enabled = library.B("typingPaint");
            typingPaint.Configure(enabled, LivePalette.IsLight, paused);
            if (typingPaintControl != null)
            {
                typingPaintControl.Opacity = enabled ? 1 : .55;
                AutomationProperties.SetItemStatus(typingPaintControl, enabled ? "Включено" : "Выключено");
            }
            if (keyboard != null) keyboard.PaintHalo = enabled && LivePalette.IsLight;
            if (!enabled || SystemParameters.HighContrast) return;
            var exclusions = new List<Rect>();
            foreach (var target in new FrameworkElement[] { tape, titleLabel, timerLabel, typingCounter, typingLayoutCue,
                feedback, keyHints, lessonProgress, keyboardControl, handsControl, mistakeControl, pauseControl, stopControl, typingPaintControl })
            {
                if (target == null || !target.IsVisible || target.ActualWidth <= 0 || target.ActualHeight <= 0) continue;
                try
                {
                    var at = target.TransformToVisual(typingPaint).Transform(new Point());
                    var rectangle = new Rect(at, target.RenderSize);
                    rectangle.Inflate(9, 9);
                    exclusions.Add(rectangle);
                }
                catch (InvalidOperationException) { }
            }
            Geometry silhouette = null;
            if (keyboard != null && keyboard.IsVisible && keyboard.ActualWidth > 0 && keyboard.ActualHeight > 0)
            {
                try
                {
                    var original = keyboard.PaintSilhouette;
                    if (original != null)
                    {
                        var placement = keyboard.TransformToVisual(typingPaint);
                        var points = placement.TransformBounds(new Rect(keyboard.RenderSize));
                        var caption = keyboard.PaintCaptionBounds;
                        if (!caption.IsEmpty) exclusions.Add(placement.TransformBounds(caption));
                        if (!ReferenceEquals(original, paintKeyboardOriginal) || paintKeyboardBounds != points)
                        {
                            paintKeyboardOriginal = original;
                            paintKeyboardBounds = points;
                            var clone = original.Clone();
                            var halo = new GeometryGroup { FillRule = FillRule.Nonzero };
                            halo.Children.Add(clone);
                            halo.Children.Add(clone.GetWidenedPathGeometry(new Pen(Brushes.White, 4)));
                            halo.Transform = new MatrixTransform(points.Width / keyboard.ActualWidth, 0, 0,
                                points.Height / keyboard.ActualHeight, points.Left, points.Top);
                            halo.Freeze();
                            paintKeyboardPlaced = halo;
                        }
                        silhouette = paintKeyboardPlaced;
                    }
                }
                catch (InvalidOperationException) { }
            }
            typingPaint.Exclude(exclusions, silhouette);
        }
    }

    internal sealed class TypingPaintCanvas : FrameworkElement
    {
        private const int CanvasWidth = 720, CanvasHeight = 480, MaxLive = 7;
        internal sealed class Mark
        {
            internal double X, Y, Radius, Born, Angle, Travel, Lifetime;
            internal int Shape;
            internal int Pigment;
            internal readonly Point[] Lobes = new Point[5];
        }
        private readonly Random random = new Random();
        private readonly Stopwatch clock = new Stopwatch();
        private readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
        private readonly List<Mark> marks = new List<Mark>(MaxLive);
        private BitmapSource settledDay, settledNight;
        private Geometry exclusions;
        private Geometry lastSilhouette;
        private Rect[] lastExclusions = new Rect[0];
        private bool enabled, light, paused;
        private int strokes, previousShape = -1;
        private static readonly Color[] NightPaint = {
            Color.FromRgb(69,168,163), Color.FromRgb(89,128,199), Color.FromRgb(156,117,181), Color.FromRgb(179,148,87) };
        private static readonly Color[] DayPaint = {
            Color.FromRgb(41,130,122), Color.FromRgb(64,107,166), Color.FromRgb(133,89,161), Color.FromRgb(158,117,61) };

        internal TypingPaintCanvas()
        {
            IsHitTestVisible = false;
            ClipToBounds = true;
            AutomationProperties.SetAutomationId(this, "TypingPaintCanvas");
            AutomationProperties.SetName(this, "Фоновая краска");
            timer.Interval = TimeSpan.FromMilliseconds(33);
            timer.Tick += delegate { SettleFinished(); InvalidateVisual(); UpdateTimer(); };
            Loaded += delegate { UpdateTimer(); };
            Unloaded += delegate { timer.Stop(); clock.Stop(); };
        }

        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer()
        { return new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this); }

        internal void Configure(bool active, bool daylight, bool isPaused)
        {
            bool paletteChanged = daylight != light;
            if (!active && enabled) Clear();
            enabled = active;
            light = daylight;
            paused = isPaused;
            Visibility = enabled && !SystemParameters.HighContrast ? Visibility.Visible : Visibility.Collapsed;
            if (paletteChanged) InvalidateVisual();
            UpdateTimer();
        }

        internal void Exclude(IEnumerable<Rect> rectangles, Geometry silhouette = null)
        {
            if (ReferenceEquals(silhouette, lastSilhouette) && lastExclusions.SequenceEqual(rectangles)) return;
            lastSilhouette = silhouette;
            lastExclusions = rectangles.ToArray();
            var holes = new GeometryGroup { FillRule = FillRule.Nonzero };
            foreach (var rectangle in rectangles) holes.Children.Add(new RectangleGeometry(rectangle));
            if (silhouette != null) holes.Children.Add(silhouette);
            exclusions = holes;
            InvalidateVisual();
        }

        internal void Stamp(bool animate = true)
        {
            if (!enabled || paused || SystemParameters.HighContrast) return;
            var mark = new Mark {
                X = CanvasWidth * (.07 + random.NextDouble() * .86),
                Y = CanvasHeight * (.08 + random.NextDouble() * .82),
                Radius = 28 + random.NextDouble() * 38,
                Born = clock.Elapsed.TotalMilliseconds,
                Pigment = random.Next(DayPaint.Length),
                Shape = (previousShape + 1 + random.Next(2)) % 3,
                Angle = random.NextDouble() * 180,
                Travel = 10 + random.NextDouble() * 28,
                Lifetime = 1080 + random.NextDouble() * 360
            };
            previousShape = mark.Shape;
            for (int i = 0; i < mark.Lobes.Length; i++)
                mark.Lobes[i] = new Point((random.NextDouble() - .5) * .75, (random.NextDouble() - .5) * .65);
            if (!animate || !LiveArcadeStyle.AnimationEnabled) Bake(mark);
            else
            {
                if (marks.Count == MaxLive)
                {
                    var oldest = marks[0];
                    Bake(oldest, Math.Min(1, (clock.Elapsed.TotalMilliseconds - oldest.Born) / oldest.Lifetime));
                    marks.RemoveAt(0);
                }
                marks.Add(mark);
            }
            strokes++;
            AutomationProperties.SetItemStatus(this, "Следов: " + strokes + " · В движении: " + marks.Count);
            UpdateTimer();
            InvalidateVisual();
        }

        private void Clear()
        {
            marks.Clear();
            settledDay = settledNight = null;
            strokes = 0;
            clock.Reset();
            AutomationProperties.SetItemStatus(this, "Следов: 0 · В движении: 0");
            InvalidateVisual();
        }

        private void UpdateTimer()
        {
            bool running = enabled && !paused && IsLoaded && IsVisible;
            if (running) clock.Start(); else clock.Stop();
            if (running && marks.Count > 0 && LiveArcadeStyle.AnimationEnabled) timer.Start(); else timer.Stop();
            if (!LiveArcadeStyle.AnimationEnabled && marks.Count > 0)
            {
                foreach (var mark in marks) Bake(mark);
                marks.Clear();
                InvalidateVisual();
            }
        }

        private void SettleFinished()
        {
            while (marks.Count > 0 && clock.Elapsed.TotalMilliseconds - marks[0].Born >= marks[0].Lifetime)
            { Bake(marks[0]); marks.RemoveAt(0); }
            AutomationProperties.SetItemStatus(this, "Следов: " + strokes + " · В движении: " + marks.Count);
        }

        private void Bake(Mark mark, double time = 1)
        {
            settledDay = BakePalette(mark, settledDay, true, time);
            settledNight = BakePalette(mark, settledNight, false, time);
        }

        private BitmapSource BakePalette(Mark mark, BitmapSource previous, bool daylight, double time)
        {
            var picture = new DrawingVisual();
            using (var dc = picture.RenderOpen())
            {
                if (previous != null)
                {
                    dc.PushOpacity(.965);
                    dc.DrawImage(previous, new Rect(0, 0, CanvasWidth, CanvasHeight));
                    dc.Pop();
                }
                Paint(dc, mark, time, daylight);
            }
            var bitmap = new RenderTargetBitmap(CanvasWidth, CanvasHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(picture);
            bitmap.Freeze();
            return bitmap;
        }

        internal static void Paint(DrawingContext dc, Mark mark, double time, bool daylight)
        {
            double eased = time * time * (3 - 2 * time);
            double reveal = Math.Min(1, time / .48);
            reveal = reveal * reveal * (3 - 2 * reveal);
            double bloom = mark.Shape == 0 ? 1 - Math.Pow(1 - time, 3) : eased;
            double radius = mark.Radius * (.08 + .92 * bloom);
            double width = mark.Shape == 1 ? 1.5 : mark.Shape == 2 ? .86 : 1;
            double height = mark.Shape == 1 ? .43 : mark.Shape == 2 ? 1.04 : .78;
            double drift = mark.Shape == 1 ? mark.Travel * (1 - eased) : 0;
            double fall = mark.Shape == 2 ? 16 * eased : 9 * eased;
            var center = new Point(mark.X - drift, mark.Y + fall);
            var tint = (daylight ? DayPaint : NightPaint)[mark.Pigment];
            var ink = new SolidColorBrush(Color.FromArgb((byte)(255 * (daylight ? .065 : .085) * reveal), tint.R, tint.G, tint.B));
            dc.PushTransform(new RotateTransform(mark.Angle, center.X, center.Y));
            foreach (var lobe in mark.Lobes)
            {
                double spread = mark.Shape == 2 ? 1 + .2 * Math.Sin(Math.PI * time) : 1;
                dc.DrawEllipse(ink, null, new Point(center.X + lobe.X * radius * spread, center.Y + lobe.Y * radius),
                    radius * width, radius * height);
            }
            dc.Pop();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (!enabled || ActualWidth <= 0 || ActualHeight <= 0) return;
            var visible = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
            dc.PushClip(exclusions == null ? (Geometry)visible : new CombinedGeometry(GeometryCombineMode.Exclude, visible, exclusions));
            dc.PushTransform(new ScaleTransform(ActualWidth / CanvasWidth, ActualHeight / CanvasHeight));
            var settled = light ? settledDay : settledNight;
            if (settled != null) dc.DrawImage(settled, new Rect(0, 0, CanvasWidth, CanvasHeight));
            double now = clock.Elapsed.TotalMilliseconds;
            foreach (var mark in marks) Paint(dc, mark, Math.Max(0, Math.Min(1, (now - mark.Born) / mark.Lifetime)), light);
            dc.Pop();
            dc.Pop();
        }
    }
}
