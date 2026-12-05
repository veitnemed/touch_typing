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
            if (!enabled || SystemParameters.HighContrast) return;
            var exclusions = new List<Rect>();
            foreach (var target in new FrameworkElement[] { tape, titleLabel, timerLabel, typingCounter, typingLayoutCue,
                feedback, keyHints, lessonProgress, sessionKeyboardAid, keyboardControl, handsControl, mistakeControl, pauseControl, stopControl, typingPaintControl })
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
            typingPaint.Exclude(exclusions);
        }
    }

    internal sealed class TypingPaintCanvas : FrameworkElement
    {
        private const int CanvasWidth = 720, CanvasHeight = 480, MaxLive = 7;
        private sealed class Mark
        {
            internal double X, Y, Radius, Born;
            internal int Pigment;
            internal readonly Point[] Lobes = new Point[5];
        }
        private readonly Random random = new Random();
        private readonly Stopwatch clock = new Stopwatch();
        private readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
        private readonly List<Mark> marks = new List<Mark>(MaxLive);
        private BitmapSource settledDay, settledNight;
        private Geometry exclusions;
        private Rect[] lastExclusions = new Rect[0];
        private bool enabled, light, paused;
        private int strokes;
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

        internal void Exclude(IEnumerable<Rect> rectangles)
        {
            if (lastExclusions.SequenceEqual(rectangles)) return;
            lastExclusions = rectangles.ToArray();
            var holes = new GeometryGroup { FillRule = FillRule.Nonzero };
            foreach (var rectangle in rectangles) holes.Children.Add(new RectangleGeometry(rectangle));
            exclusions = holes;
            InvalidateVisual();
        }

        internal void Stamp()
        {
            if (!enabled || paused || SystemParameters.HighContrast) return;
            var mark = new Mark {
                X = CanvasWidth * (.07 + random.NextDouble() * .86),
                Y = CanvasHeight * (.08 + random.NextDouble() * .82),
                Radius = 28 + random.NextDouble() * 38,
                Born = clock.Elapsed.TotalMilliseconds,
                Pigment = random.Next(DayPaint.Length)
            };
            for (int i = 0; i < mark.Lobes.Length; i++)
                mark.Lobes[i] = new Point((random.NextDouble() - .5) * .75, (random.NextDouble() - .5) * .65);
            if (!LiveArcadeStyle.AnimationEnabled) Bake(mark);
            else
            {
                if (marks.Count == MaxLive) { Bake(marks[0]); marks.RemoveAt(0); }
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
            while (marks.Count > 0 && clock.Elapsed.TotalMilliseconds - marks[0].Born >= 920)
            { Bake(marks[0]); marks.RemoveAt(0); }
            AutomationProperties.SetItemStatus(this, "Следов: " + strokes + " · В движении: " + marks.Count);
        }

        private void Bake(Mark mark)
        {
            settledDay = BakePalette(mark, settledDay, true);
            settledNight = BakePalette(mark, settledNight, false);
        }

        private BitmapSource BakePalette(Mark mark, BitmapSource previous, bool daylight)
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
                Paint(dc, mark, 1, daylight);
            }
            var bitmap = new RenderTargetBitmap(CanvasWidth, CanvasHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(picture);
            bitmap.Freeze();
            return bitmap;
        }

        private void Paint(DrawingContext dc, Mark mark, double time, bool daylight)
        {
            double eased = time * (2 - time);
            double radius = mark.Radius * (.42 + .58 * eased);
            var tint = (daylight ? DayPaint : NightPaint)[mark.Pigment];
            var ink = new SolidColorBrush(Color.FromArgb((byte)(255 * (daylight ? .065 : .085)), tint.R, tint.G, tint.B));
            foreach (var lobe in mark.Lobes)
                dc.DrawEllipse(ink, null, new Point(mark.X + lobe.X * radius, mark.Y + 9 * eased + lobe.Y * radius), radius, radius * .78);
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
            foreach (var mark in marks) Paint(dc, mark, Math.Max(0, Math.Min(1, (now - mark.Born) / 920)), light);
            dc.Pop();
            dc.Pop();
        }
    }
}
