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
        private Grid paintSurface;
        private FrameworkElement paintFocus;
        private FrameworkElement[] paintTargets;
        private LiveKeyboard paintKeyboard;
        private bool paintSpaceWasBare;
        private Geometry paintKeyboardOriginal, paintKeyboardPlaced;
        private Rect paintKeyboardBounds;

        internal enum WorkoutPaintInput { Typing, Shortcuts, Live }

        private void CreateWorkoutPaint(Grid surface, FrameworkElement focus, LiveKeyboard guide, params FrameworkElement[] targets)
        {
            paintSurface = surface;
            paintFocus = focus;
            paintKeyboard = guide;
            paintTargets = targets;
            typingPaint = new TypingPaintCanvas();
            if (surface.RowDefinitions.Count > 1) Grid.SetRowSpan(typingPaint, surface.RowDefinitions.Count);
            surface.Children.Insert(0, typingPaint);
            surface.LayoutUpdated += WorkoutPaintLayoutUpdated;
            RefreshTypingPaint();
        }

        private void ResetWorkoutPaint()
        {
            if (paintSurface != null) paintSurface.LayoutUpdated -= WorkoutPaintLayoutUpdated;
            if (typingPaint != null) typingPaint.Configure(false, LivePalette.IsLight, true);
            typingPaint = null;
            typingPaintControl = null;
            typingPaintArmedKey = Key.None;
            paintSpaceWasBare = false;
            paintSurface = null;
            paintFocus = null;
            paintTargets = null;
            paintKeyboard = null;
            paintKeyboardOriginal = paintKeyboardPlaced = null;
        }

        private void WorkoutPaintLayoutUpdated(object sender, EventArgs args) { RefreshTypingPaint(); }

        private Button BuildTypingPaintControl(bool shortcut = false)
        {
            var button = shortcut ? PlumButton("Краска", ToggleTypingPaint) : TypingControl("Краска", "◒", ToggleTypingPaint, PracticeWhite);
            AutomationProperties.SetAutomationId(button, "TypingPaintToggle");
            button.ToolTip = "Фоновая краска по нажатию";
            return button;
        }

        private void ToggleTypingPaint()
        {
            var saved = Request("settings", "typingPaint", !library.B("typingPaint"));
            if (saved.Exists && string.IsNullOrWhiteSpace(engine.Notice)) library = saved;
            RefreshTypingPaint();
            if (paintFocus != null) paintFocus.Focus();
        }

        private static Key PaintActivationKey(string key)
        {
            return key == "Space" ? Key.Space : key == "Enter" || key == "NumEnter" ? Key.Enter : Key.None;
        }

        private bool WantsPaintActivation(Key key, bool bare)
        {
            return key != Key.None && (key == typingPaintArmedKey || bare &&
                (key == Key.Enter || key == Key.Space) && typingPaintControl != null &&
                Keyboard.FocusedElement == typingPaintControl);
        }

        private bool HandlePaintActivation(Key key, bool down, bool repeat, bool bare)
        {
            if (!WantsPaintActivation(key, bare)) return false;
            if (down)
            {
                if (!repeat) typingPaintArmedKey = key;
            }
            else if (typingPaintArmedKey == key)
            {
                typingPaintArmedKey = Key.None;
                if (!paused && bare && typingPaintControl != null && Keyboard.FocusedElement == typingPaintControl)
                    ToggleTypingPaint();
            }
            return true;
        }

        private bool WorkoutBareSpace(string key, bool down)
        {
            if (key != "Space") return false;
            if (down) paintSpaceWasBare = !pressed.Any(IsModifier);
            return paintSpaceWasBare;
        }

        internal static TypingPaintCanvas.Gesture? ScoredPaintGesture(Data before, Data after, WorkoutPaintInput input, bool bareSpace)
        {
            if (!before.Exists || !after.Exists) return null;
            if (input == WorkoutPaintInput.Shortcuts)
            {
                var previous = before.D("score");
                var score = after.D("score");
                if (ShortcutPaintErrors(score) > ShortcutPaintErrors(previous))
                    return TypingPaintCanvas.Gesture.Error;
                if (after.I("solved") <= before.I("solved") && after.I("step") <= before.I("step")) return null;
            }
            else
            {
                if (after.I("errors") > before.I("errors"))
                    return input == WorkoutPaintInput.Typing && before.B("trueType") && before.S("trueTypeInput").Length > 0
                        ? (TypingPaintCanvas.Gesture?)null : TypingPaintCanvas.Gesture.Error;
                string progress = input == WorkoutPaintInput.Typing ? "progressDone" : "solved";
                if (after.N(progress) <= before.N(progress)) return null;
            }
            return bareSpace ? TypingPaintCanvas.Gesture.Space : TypingPaintCanvas.Gesture.Correct;
        }

        private static int ShortcutPaintErrors(Data score)
        {
            return score.I("count") - score.I("correct") + score.I("substituteCount") - score.I("substituteCorrect");
        }

        private void RecordWorkoutPaint(Data next, WorkoutPaintInput input, bool bareSpace = false)
        {
            if (!active || paused || !IsActive) return;
            var gesture = ScoredPaintGesture(state, next, input, bareSpace);
            if (!gesture.HasValue) return;
            wallpaper.WakeMotion();
            if (typingPaint != null) typingPaint.Stamp(gesture.Value);
        }

        private void RefreshTypingPaint()
        {
            if (typingPaint == null) return;
            bool enabled = library.B("typingPaint");
            typingPaint.Configure(enabled, LivePalette.IsLight, paused || !IsActive || WindowState == WindowState.Minimized ||
                labActive && (state.B("limitDecisionPending") || state.B("transitionPending") || referenceHelpOpen));
            if (typingPaintControl != null)
            {
                typingPaintControl.Opacity = enabled ? 1 : .55;
                AutomationProperties.SetItemStatus(typingPaintControl, enabled ? "Включено" : "Выключено");
            }
            if (paintKeyboard != null) paintKeyboard.PaintHalo = enabled && LivePalette.IsLight;
            if (!enabled || SystemParameters.HighContrast) return;
            var exclusions = new List<Rect>();
            foreach (var target in paintTargets.Concat(new[] { typingPaintControl }))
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
            var keyboard = paintKeyboard;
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
        private const int CanvasWidth = 720, CanvasHeight = 480, MaskWidth = 360, MaskHeight = 240, MaxLive = 7;
        internal enum Gesture { Correct, Error, Space }
        internal sealed class Mark
        {
            internal double X, Y, Radius, Born, Angle, Travel, Lifetime;
            internal int Shape;
            internal int Pigment;
            internal bool Error;
            internal readonly Point[] Lobes = new Point[5];
        }
        internal sealed class Clearing
        {
            internal double X, Y, Radius, Width, Height, Born, Lifetime;
        }
        private readonly Random random = new Random();
        private readonly Stopwatch clock = new Stopwatch();
        private readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
        private readonly List<Mark> marks = new List<Mark>(MaxLive);
        private readonly List<Clearing> clearings = new List<Clearing>(MaxLive);
        private readonly List<Point> paintOrigins = new List<Point>(18);
        private BitmapSource settledDay, settledNight, afterDay, afterNight;
        private Geometry exclusions;
        private Geometry lastSilhouette;
        private Rect[] lastExclusions = new Rect[0];
        private bool enabled, light, paused;
        private int strokes, previousShape = -1;
        private static readonly Color[] NightPaint = {
            Color.FromRgb(69,168,163), Color.FromRgb(89,128,199), Color.FromRgb(156,117,181), Color.FromRgb(101,167,137) };
        private static readonly Color[] DayPaint = {
            Color.FromRgb(41,130,122), Color.FromRgb(64,107,166), Color.FromRgb(133,89,161), Color.FromRgb(65,136,104) };
        private static readonly Color NightError = Color.FromRgb(255, 75, 96);
        private static readonly Color DayError = Color.FromRgb(219, 47, 76);

        internal TypingPaintCanvas()
        {
            IsHitTestVisible = false;
            ClipToBounds = true;
            AutomationProperties.SetAutomationId(this, "TypingPaintCanvas");
            AutomationProperties.SetName(this, "Фоновая краска");
            UpdateStatus();
            timer.Interval = TimeSpan.FromMilliseconds(33);
            timer.Tick += delegate { SettleFinished(); InvalidateVisual(); UpdateTimer(); };
            IsVisibleChanged += delegate { UpdateTimer(); };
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

        internal void Stamp(bool animate = true) { Stamp(Gesture.Correct, animate); }

        internal void Stamp(Gesture gesture, bool animate = true)
        { StampAt(double.NaN, double.NaN, gesture, animate); }

        internal void StampAt(double x, double y, Gesture gesture, bool animate = true)
        {
            if (!enabled || paused || SystemParameters.HighContrast) return;
            if (gesture == Gesture.Space)
            {
                if (double.IsNaN(x) || double.IsNaN(y)) EraseRandomPatch(animate);
                else EraseAt(x, y, animate);
                return;
            }
            double radius = 28 + random.NextDouble() * 38;
            Point location = double.IsNaN(x) || double.IsNaN(y) ? PlaceMark(radius) : new Point(
                Math.Max(0, Math.Min(CanvasWidth, x)), Math.Max(0, Math.Min(CanvasHeight, y)));
            var mark = new Mark {
                X = location.X, Y = location.Y, Radius = radius,
                Born = clock.Elapsed.TotalMilliseconds,
                Pigment = random.Next(DayPaint.Length),
                Error = gesture == Gesture.Error,
                Shape = (previousShape + 1 + random.Next(2)) % 3,
                Angle = random.NextDouble() * 180,
                Travel = 10 + random.NextDouble() * 28,
                Lifetime = 1550 + random.NextDouble() * 550
            };
            previousShape = mark.Shape;
            for (int i = 0; i < mark.Lobes.Length; i++)
                mark.Lobes[i] = new Point((random.NextDouble() - .5) * .75, (random.NextDouble() - .5) * .65);
            if (paintOrigins.Count == 18) paintOrigins.RemoveAt(0);
            paintOrigins.Add(new Point(mark.X, mark.Y));
            if (!animate) Bake(mark);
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
            UpdateStatus();
            UpdateTimer();
            InvalidateVisual();
        }

        private Point PlaceMark(double radius)
        {
            Point best = new Point(CanvasWidth * .5, CanvasHeight * .5);
            int bestScore = -1;
            for (int attempt = 0; attempt < 64; attempt++)
            {
                var location = new Point(CanvasWidth * (.07 + random.NextDouble() * .86),
                    CanvasHeight * (.08 + random.NextDouble() * .82));
                int score = VisibleSamples(location, radius);
                if (score >= 4) return location;
                if (score > bestScore) { best = location; bestScore = score; }
            }
            // A narrow viewport can leave only one small margin. Cover it with
            // a deterministic fallback instead of yielding an invisible mark.
            for (int row = 1; row < 12; row++)
                for (int column = 1; column < 20; column++)
                {
                    var location = new Point(CanvasWidth * column / 20.0, CanvasHeight * row / 12.0);
                    int score = VisibleSamples(location, radius);
                    if (score >= 4) return location;
                    if (score > bestScore) { best = location; bestScore = score; }
                }
            return best;
        }

        private int VisibleSamples(Point location, double radius)
        {
            if (exclusions == null || ActualWidth <= 0 || ActualHeight <= 0) return 5;
            int visible = 0;
            var offsets = new[] { new Point(0, 0), new Point(radius * .55, 0), new Point(-radius * .55, 0),
                new Point(0, radius * .55), new Point(0, -radius * .55) };
            foreach (var offset in offsets)
            {
                double x = (location.X + offset.X) * ActualWidth / CanvasWidth;
                double y = (location.Y + offset.Y) * ActualHeight / CanvasHeight;
                if (x >= 0 && x < ActualWidth && y >= 0 && y < ActualHeight &&
                    !exclusions.FillContains(new Point(x, y))) visible++;
            }
            return visible;
        }

        private void EraseRandomPatch(bool animate)
        {
            Point center = paintOrigins.Count == 0 ?
                new Point(CanvasWidth * (.15 + random.NextDouble() * .7), CanvasHeight * (.17 + random.NextDouble() * .66)) :
                paintOrigins[random.Next(paintOrigins.Count)];
            EraseAt(Math.Max(35, Math.Min(CanvasWidth - 35, center.X + random.Next(-24, 25))),
                Math.Max(35, Math.Min(CanvasHeight - 35, center.Y + random.Next(-24, 25))), animate);
        }

        internal void EraseAt(double x, double y, bool animate = true)
        {
            if (!enabled || paused || SystemParameters.HighContrast) return;
            double now = clock.Elapsed.TotalMilliseconds;
            foreach (var active in clearings) FinishClearing(active, Progress(active, now));
            clearings.Clear();
            BakeActiveMarks();
            var clearing = new Clearing { X = x, Y = y, Radius = 57 + random.NextDouble() * 35,
                Width = .85 + random.NextDouble() * .3, Height = .72 + random.NextDouble() * .32,
                Born = now, Lifetime = 1000 + random.NextDouble() * 350 };
            // Future spaces should seek remaining pigment instead of repeatedly
            // targeting the same already cleared patch.
            paintOrigins.RemoveAll(point =>
            {
                double dx = (point.X - x) / (clearing.Radius * clearing.Width);
                double dy = (point.Y - y) / (clearing.Radius * clearing.Height);
                return dx * dx + dy * dy < .58;
            });
            if (!animate) FinishClearing(clearing, 1);
            else
            {
                clearings.Add(clearing);
            }
            strokes++;
            UpdateStatus();
            UpdateTimer();
            InvalidateVisual();
        }

        private void UpdateStatus()
        { AutomationProperties.SetItemStatus(this, "Следов: " + strokes + " · В движении: " + (marks.Count + clearings.Count)); }

        private void Clear()
        {
            marks.Clear();
            clearings.Clear();
            paintOrigins.Clear();
            settledDay = settledNight = afterDay = afterNight = null;
            strokes = 0;
            clock.Reset();
            AutomationProperties.SetItemStatus(this, "Следов: 0 · В движении: 0");
            InvalidateVisual();
        }

        private void UpdateTimer()
        {
            bool running = enabled && !paused && IsLoaded && IsVisible;
            if (running) clock.Start(); else clock.Stop();
            // Paint has its own explicit switch. A global desktop animation
            // preference must not silently turn its entrance into an instant stamp.
            if (running && (marks.Count > 0 || clearings.Count > 0)) timer.Start(); else timer.Stop();
        }

        private void SettleFinished() { SettleFinished(clock.Elapsed.TotalMilliseconds); }

        internal void SettleFinished(double now)
        {
            while (marks.Count > 0 && now - marks[0].Born >= marks[0].Lifetime)
            { Bake(marks[0]); marks.RemoveAt(0); }
            while (clearings.Count > 0 && now - clearings[0].Born >= clearings[0].Lifetime)
            { FinishClearing(clearings[0], 1); clearings.RemoveAt(0); }
            UpdateStatus();
        }

        private static double Progress(Clearing clearing, double now)
        { return Math.Max(0, Math.Min(1, (now - clearing.Born) / clearing.Lifetime)); }

        private static double Ease(double value)
        { return value * value * (3 - 2 * value); }

        private static double Keep(Clearing clearing, double time, double x, double y)
        {
            double radius = clearing.Radius * Ease(time);
            if (radius < .01) return 1;
            double dx = (x - clearing.X) / (radius * clearing.Width);
            double dy = (y - clearing.Y) / (radius * clearing.Height);
            double distance = Math.Sqrt(dx * dx + dy * dy);
            return Math.Max(0, Math.Min(1, (distance - .76) / .24));
        }

        private static void VisitPatch(Clearing clearing, double time, int width, int height, Action<int, int, double> pixel)
        {
            double radius = clearing.Radius * Ease(time);
            if (radius < .01) return;
            double sx = (double)CanvasWidth / width, sy = (double)CanvasHeight / height;
            int left = Math.Max(0, (int)Math.Floor((clearing.X - radius * clearing.Width) / sx));
            int right = Math.Min(width - 1, (int)Math.Ceiling((clearing.X + radius * clearing.Width) / sx));
            int top = Math.Max(0, (int)Math.Floor((clearing.Y - radius * clearing.Height) / sy));
            int bottom = Math.Min(height - 1, (int)Math.Ceiling((clearing.Y + radius * clearing.Height) / sy));
            for (int y = top; y <= bottom; y++)
                for (int x = left; x <= right; x++)
                {
                    double keep = Keep(clearing, time, (x + .5) * sx, (y + .5) * sy);
                    if (keep < 1) pixel(x, y, keep);
                }
        }

        private void BakeActiveMarks()
        {
            double now = clock.Elapsed.TotalMilliseconds;
            foreach (var mark in marks) Bake(mark, Math.Max(0, Math.Min(1, (now - mark.Born) / mark.Lifetime)));
            marks.Clear();
        }

        private void FinishClearing(Clearing clearing, double time)
        {
            settledDay = ErasePalette(settledDay, clearing, time);
            settledNight = ErasePalette(settledNight, clearing, time);
            settledDay = CompositePalette(settledDay, afterDay);
            settledNight = CompositePalette(settledNight, afterNight);
            afterDay = afterNight = null;
        }

        private static BitmapSource CompositePalette(BitmapSource older, BitmapSource newer)
        {
            if (newer == null) return older;
            if (older == null) return newer;
            var picture = new DrawingVisual();
            using (var dc = picture.RenderOpen())
            {
                dc.DrawImage(older, new Rect(0, 0, CanvasWidth, CanvasHeight));
                dc.DrawImage(newer, new Rect(0, 0, CanvasWidth, CanvasHeight));
            }
            var merged = new RenderTargetBitmap(CanvasWidth, CanvasHeight, 96, 96, PixelFormats.Pbgra32);
            merged.Render(picture);
            merged.Freeze();
            return merged;
        }

        private static BitmapSource ErasePalette(BitmapSource previous, Clearing clearing, double time)
        {
            if (previous == null || time <= 0) return previous;
            var pixels = new byte[CanvasWidth * CanvasHeight * 4];
            previous.CopyPixels(pixels, CanvasWidth * 4, 0);
            VisitPatch(clearing, time, CanvasWidth, CanvasHeight, (x, y, keep) =>
            {
                int offset = (y * CanvasWidth + x) * 4;
                for (int channel = 0; channel < 4; channel++)
                    pixels[offset + channel] = (byte)Math.Round(pixels[offset + channel] * keep);
            });
            var image = BitmapSource.Create(CanvasWidth, CanvasHeight, 96, 96, PixelFormats.Pbgra32,
                null, pixels, CanvasWidth * 4);
            image.Freeze();
            return image;
        }

        internal Brush EraseMask(double now)
        {
            var pixels = new byte[MaskWidth * MaskHeight * 4];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = 255;
            foreach (var clearing in clearings)
                VisitPatch(clearing, Progress(clearing, now), MaskWidth, MaskHeight, (x, y, keep) =>
                {
                    int offset = (y * MaskWidth + x) * 4;
                    byte opacity = (byte)Math.Round(pixels[offset + 3] * keep);
                    for (int channel = 0; channel < 4; channel++) pixels[offset + channel] = opacity;
                });
            var image = BitmapSource.Create(MaskWidth, MaskHeight, 96, 96, PixelFormats.Pbgra32,
                null, pixels, MaskWidth * 4);
            image.Freeze();
            var brush = new ImageBrush(image) { Stretch = Stretch.Fill };
            brush.Freeze();
            return brush;
        }

        internal static void DrawClearing(DrawingContext dc, Clearing clearing, double time, bool light)
        {
            double envelope = Math.Sin(Math.PI * time);
            if (envelope <= 0) return;
            double radius = clearing.Radius * Ease(time);
            byte ringAlpha = (byte)(100 * envelope);
            byte fillAlpha = (byte)(35 * envelope);
            Color tone = light ? Color.FromRgb(36, 159, 151) : Color.FromRgb(137, 236, 220);
            var center = new Point(clearing.X, clearing.Y);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(fillAlpha, tone.R, tone.G, tone.B)),
                new Pen(new SolidColorBrush(Color.FromArgb(ringAlpha, tone.R, tone.G, tone.B)), 2.5),
                center, Math.Max(2, radius * clearing.Width), Math.Max(2, radius * clearing.Height));
        }

        private void Bake(Mark mark, double time = 1)
        {
            if (clearings.Count > 0)
            {
                afterDay = BakePalette(mark, afterDay, true, time);
                afterNight = BakePalette(mark, afterNight, false, time);
            }
            else
            {
                settledDay = BakePalette(mark, settledDay, true, time);
                settledNight = BakePalette(mark, settledNight, false, time);
            }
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
            double reveal = Math.Min(1, time / .68);
            reveal = reveal * reveal * (3 - 2 * reveal);
            double bloom = mark.Shape == 0 ? 1 - Math.Pow(1 - time, 3) : eased;
            double radius = mark.Radius * (.08 + .92 * bloom);
            double width = mark.Shape == 1 ? 1.5 : mark.Shape == 2 ? .86 : 1;
            double height = mark.Shape == 1 ? .43 : mark.Shape == 2 ? 1.04 : .78;
            double drift = mark.Shape == 1 ? mark.Travel * (1 - eased) : 0;
            double fall = mark.Shape == 2 ? 16 * eased : 9 * eased;
            var center = new Point(mark.X - drift, mark.Y + fall);
            var tint = mark.Error ? daylight ? DayError : NightError : (daylight ? DayPaint : NightPaint)[mark.Pigment];
            var ink = new SolidColorBrush(Color.FromArgb((byte)(255 * (mark.Error ? daylight ? .105 : .12 : daylight ? .065 : .085) * reveal), tint.R, tint.G, tint.B));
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
            double now = clock.Elapsed.TotalMilliseconds;
            var settled = light ? settledDay : settledNight;
            if (settled != null)
            {
                if (clearings.Count > 0) dc.PushOpacityMask(EraseMask(now));
                dc.DrawImage(settled, new Rect(0, 0, CanvasWidth, CanvasHeight));
                if (clearings.Count > 0) dc.Pop();
            }
            var after = light ? afterDay : afterNight;
            if (after != null) dc.DrawImage(after, new Rect(0, 0, CanvasWidth, CanvasHeight));
            foreach (var mark in marks) Paint(dc, mark, Math.Max(0, Math.Min(1, (now - mark.Born) / mark.Lifetime)), light);
            foreach (var clearing in clearings) DrawClearing(dc, clearing, Progress(clearing, now), light);
            dc.Pop();
            dc.Pop();
        }
    }
}
