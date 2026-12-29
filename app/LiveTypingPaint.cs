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
                var outcome = input == WorkoutPaintInput.Typing ? after.D("inputOutcome") : Data.Empty;
                bool miss = outcome.Exists ? outcome.S("kind") == "miss" : after.I("errors") > before.I("errors");
                if (miss)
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

        private void ConfigureTypingPaint()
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
        }

        private void RefreshTypingPaint()
        {
            ConfigureTypingPaint();
            if (typingPaint == null || !library.B("typingPaint") || SystemParameters.HighContrast) return;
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
        private const int CanvasWidth = 720, CanvasHeight = 480, MaxLive = 7;
        // Settled pigment is a soft background. Keep its raster at half scale
        // while leaving moving marks, protection geometry and the mask in DIPs.
        private const int RasterWidth = CanvasWidth / 2, RasterHeight = CanvasHeight / 2, RasterDpi = 48;
        private const double PigmentRetention = .965;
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
        private readonly Random random;
        private readonly Stopwatch clock = new Stopwatch();
        private readonly ContainerVisual clipped = new ContainerVisual(), canvas = new ContainerVisual();
        private readonly DrawingVisual dry = new DrawingVisual(), patch = new DrawingVisual(), fresh = new DrawingVisual();
        private readonly DrawingVisual[] moving = new DrawingVisual[MaxLive];
        private BitmapSource dryImage, freshImage;
        private Clearing activePatch;
        private int drawn;
        private bool animating;
        private long lastFrame;
        private readonly List<Mark> marks = new List<Mark>(MaxLive);
        private readonly List<Clearing> clearings = new List<Clearing>(MaxLive);
        private readonly List<Point> paintOrigins = new List<Point>(18);
        private PigmentLayer settled, after, spare;
        private Geometry exclusions;
        private Geometry lastSilhouette;
        private Rect silhouetteBounds = Rect.Empty;
        private Geometry paintClip;
        private Size lastPaintSize;
        private Rect[] lastExclusions = new Rect[0];
        private bool enabled, light, paused;
        private int strokes, previousShape = -1;
        private static readonly Color[] NightPaint = {
            Color.FromRgb(69,168,163), Color.FromRgb(89,128,199), Color.FromRgb(156,117,181), Color.FromRgb(101,167,137) };
        private static readonly Color[] DayPaint = {
            Color.FromRgb(41,130,122), Color.FromRgb(64,107,166), Color.FromRgb(133,89,161), Color.FromRgb(65,136,104) };
        private static readonly Color NightError = Color.FromRgb(255, 75, 96);
        private static readonly Color DayError = Color.FromRgb(219, 47, 76);

        internal TypingPaintCanvas() : this(new Random()) { }

        internal TypingPaintCanvas(Random random)
        {
            this.random = random;
            IsHitTestVisible = false;
            ClipToBounds = true;
            AddVisualChild(clipped);
            clipped.Children.Add(canvas);
            canvas.Children.Add(dry);
            canvas.Children.Add(patch);
            canvas.Children.Add(fresh);
            for (int i = 0; i < moving.Length; i++) canvas.Children.Add(moving[i] = new DrawingVisual());
            AutomationProperties.SetAutomationId(this, "TypingPaintCanvas");
            AutomationProperties.SetName(this, "Фоновая краска");
            UpdateStatus();
            IsVisibleChanged += delegate { UpdateTimer(); };
            Loaded += delegate { UpdateTimer(); };
            Unloaded += delegate { WatchFrames(false); clock.Stop(); };
        }

        protected override int VisualChildrenCount { get { return 1; } }
        protected override Visual GetVisualChild(int index)
        {
            if (index != 0) throw new ArgumentOutOfRangeException("index");
            return clipped;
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
            if (!ReferenceEquals(silhouette, lastSilhouette))
            {
                lastSilhouette = silhouette;
                silhouetteBounds = silhouette == null ? Rect.Empty : silhouette.Bounds;
            }
            lastExclusions = rectangles.ToArray();
            var holes = new GeometryGroup { FillRule = FillRule.Nonzero };
            foreach (var rectangle in rectangles) holes.Children.Add(new RectangleGeometry(rectangle));
            if (silhouette != null) holes.Children.Add(silhouette);
            exclusions = holes;
            paintClip = null;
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
                if (marks.Count + clearings.Count >= MaxLive)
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
            return FindMargin(radius, best, bestScore, false);
        }

        private Point FindMargin(double radius, Point best, int bestScore, bool checkSilhouetteGaps)
        {
            for (int row = 1; row < 12; row++)
                for (int column = 1; column < 20; column++)
                {
                    var location = new Point(CanvasWidth * column / 20.0, CanvasHeight * row / 12.0);
                    int score = VisibleSamples(location, radius, checkSilhouetteGaps);
                    if (score >= 4) return location;
                    if (score > bestScore) { best = location; bestScore = score; }
                }
            // Only inspect the detailed hand/keyboard outline if the rectangles
            // and its outer bounds left no usable background at all.
            if (bestScore <= 0 && !checkSilhouetteGaps && !silhouetteBounds.IsEmpty)
                return FindMargin(radius, best, bestScore, true);
            return best;
        }

        private int VisibleSamples(Point location, double radius, bool checkSilhouetteGaps = false)
        {
            if (exclusions == null || ActualWidth <= 0 || ActualHeight <= 0) return 5;
            double sx = ActualWidth / CanvasWidth, sy = ActualHeight / CanvasHeight;
            double x = location.X * sx, y = location.Y * sy, dx = radius * .55 * sx, dy = radius * .55 * sy;
            return VisibleSample(x, y, checkSilhouetteGaps) + VisibleSample(x - dx, y, checkSilhouetteGaps) +
                VisibleSample(x + dx, y, checkSilhouetteGaps) + VisibleSample(x, y - dy, checkSilhouetteGaps) +
                VisibleSample(x, y + dy, checkSilhouetteGaps);
        }

        private int VisibleSample(double x, double y, bool checkSilhouetteGaps)
        {
            if (x < 0 || x >= ActualWidth || y < 0 || y >= ActualHeight) return 0;
            var sample = new Point(x, y);
            foreach (var rectangle in lastExclusions)
                if (rectangle.Contains(sample)) return 0;
            if (silhouetteBounds.Contains(sample) && (!checkSilhouetteGaps || lastSilhouette.FillContains(sample))) return 0;
            return 1;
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
            settled = after = spare = null;
            DrawFrame(0);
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
            WatchFrames(running && (marks.Count > 0 || clearings.Count > 0));
        }

        private void WatchFrames(bool enabledNow)
        {
            if (animating == enabledNow) return;
            animating = enabledNow;
            lastFrame = 0;
            if (animating) CompositionTarget.Rendering += Animate;
            else CompositionTarget.Rendering -= Animate;
        }

        private void Animate(object sender, EventArgs args)
        {
            if (!animating || !LiveArcadeStyle.FrameDue(args, ref lastFrame, ambient: true)) return;
            double now = clock.Elapsed.TotalMilliseconds;
            SettleFinished(now);
            DrawFrame(now);
            if (marks.Count == 0 && clearings.Count == 0) WatchFrames(false);
        }

        internal void SettleFinished(double now)
        {
            int previous = marks.Count + clearings.Count;
            int finished = 0;
            while (finished < marks.Count && now - marks[finished].Born >= marks[finished].Lifetime) finished++;
            BakeMarks(finished, double.PositiveInfinity);
            while (clearings.Count > 0 && now - clearings[0].Born >= clearings[0].Lifetime)
            { FinishClearing(clearings[0], 1); clearings.RemoveAt(0); }
            if (marks.Count + clearings.Count != previous) UpdateStatus();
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
            BakeMarks(marks.Count, clock.Elapsed.TotalMilliseconds);
        }

        private void FinishClearing(Clearing clearing, double time)
        {
            if (settled == null) settled = after;
            else
            {
                settled.Erase(clearing, time);
                if (after != null)
                {
                    settled.Overlay(after);
                    after.Reset();
                    spare = after;
                }
            }
            after = null;
        }

        // WPF's RenderTargetBitmap.Render waits for the composition thread. Doing
        // that twice on Space (and again for every overflow mark) stalled input.
        // Keep two small premultiplied BGRA buffers, using the same ellipse geometry
        // as the live vector marks. Only materialize the currently visible palette.
        private sealed class PigmentLayer
        {
            private readonly byte[] day = new byte[RasterWidth * RasterHeight * 4];
            private readonly byte[] night = new byte[RasterWidth * RasterHeight * 4];
            private BitmapSource image;
            private bool imageDay;

            internal void Reset()
            {
                image = null;
                Array.Clear(day, 0, day.Length);
                Array.Clear(night, 0, night.Length);
            }

            internal BitmapSource Image(bool daylight)
            {
                if (image == null || imageDay != daylight)
                {
                    imageDay = daylight;
                    image = BitmapSource.Create(RasterWidth, RasterHeight, RasterDpi, RasterDpi,
                        PixelFormats.Pbgra32, null, daylight ? day : night, RasterWidth * 4);
                    image.Freeze();
                }
                return image;
            }

            internal void Erase(Clearing clearing, double time)
            {
                image = null;
                VisitPatch(clearing, time, RasterWidth, RasterHeight, (x, y, keep) =>
                {
                    int offset = (y * RasterWidth + x) * 4;
                    for (int i = offset; i < offset + 4; i++)
                    {
                        day[i] = (byte)Math.Round(day[i] * keep);
                        night[i] = (byte)Math.Round(night[i] * keep);
                    }
                });
            }

            internal void Overlay(PigmentLayer newer)
            {
                image = null;
                Composite(day, newer.day);
                Composite(night, newer.night);
            }

            private static void Composite(byte[] pixels, byte[] front)
            {
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    int keep = 255 - front[i + 3];
                    if (keep == 255) continue;
                    for (int j = i; j < i + 4; j++)
                        pixels[j] = (byte)(front[j] + (pixels[j] * keep + 127) / 255);
                }
            }

            internal void Fade(int count)
            {
                image = null;
                int retention = (int)Math.Round(65536 * Math.Pow(PigmentRetention, count));
                for (int i = 0; i < day.Length; i++)
                {
                    day[i] = (byte)((day[i] * retention + 32768) >> 16);
                    night[i] = (byte)((night[i] * retention + 32768) >> 16);
                }
            }

            private static void Blend(byte[] pixels, int i, Color tint, int a)
            {
                int keep = 255 - a;
                pixels[i] = (byte)((tint.B * a + pixels[i] * keep + 127) / 255);
                pixels[i+1] = (byte)((tint.G * a + pixels[i+1] * keep + 127) / 255);
                pixels[i+2] = (byte)((tint.R * a + pixels[i+2] * keep + 127) / 255);
                pixels[i+3] = (byte)(a + (pixels[i+3] * keep + 127) / 255);
            }

            internal void Stamp(Mark mark, double time, double retention)
            {
                image = null;
                var shape = new Stroke(mark, time);
                Color lightInk = shape.Tint(mark, true), darkInk = shape.Tint(mark, false);
                if (lightInk.A == 0 && darkInk.A == 0) return;
                double angle = mark.Angle * Math.PI / 180, c = Math.Cos(angle), s = Math.Sin(angle);
                const double scale = (double)RasterWidth / CanvasWidth;
                double rx = shape.RadiusX * scale, ry = shape.RadiusY * scale;
                double extentX = Math.Sqrt(rx * rx * c * c + ry * ry * s * s);
                double extentY = Math.Sqrt(rx * rx * s * s + ry * ry * c * c);
                foreach (var lobe in mark.Lobes)
                {
                    var offset = shape.Offset(lobe);
                    double cx = (shape.Center.X + c * offset.X - s * offset.Y) * scale - .5;
                    double cy = (shape.Center.Y + s * offset.X + c * offset.Y) * scale - .5;
                    int x0 = Math.Max(0, (int)Math.Ceiling(cx - extentX)), x1 = Math.Min(RasterWidth - 1, (int)(cx + extentX));
                    int y0 = Math.Max(0, (int)Math.Ceiling(cy - extentY)), y1 = Math.Min(RasterHeight - 1, (int)(cy + extentY));
                    int dayAlpha = (int)Math.Round(lightInk.A * retention), nightAlpha = (int)Math.Round(darkInk.A * retention);
                    double du = c / rx, dv = -s / ry;
                    for (int y = y0; y <= y1; y++)
                    {
                        // Test pixel centres in the unrotated unit circle.
                        double u = (x0 - cx) * du + (y - cy) * s / rx;
                        double v = (x0 - cx) * dv + (y - cy) * c / ry;
                        for (int x = x0; x <= x1; x++, u += du, v += dv)
                        {
                            if (u * u + v * v > 1) continue;
                            int i = (y * RasterWidth + x) * 4;
                            Blend(day, i, lightInk, dayAlpha);
                            Blend(night, i, darkInk, nightAlpha);
                        }
                    }
                }
            }
        }

        internal Brush EraseMask(double now)
        {
            if (clearings.Count == 0) return Brushes.White;
            var clearing = clearings[0]; // EraseAt finishes the previous clearing before starting another.
            double radius = clearing.Radius * Ease(Progress(clearing, now));
            if (radius < .01) return Brushes.White;
            var center = new Point(clearing.X, clearing.Y);
            var brush = new RadialGradientBrush {
                MappingMode = BrushMappingMode.Absolute, Center = center, GradientOrigin = center,
                RadiusX = radius * clearing.Width, RadiusY = radius * clearing.Height
            };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), .76));
            brush.GradientStops.Add(new GradientStop(Colors.White, 1));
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

        private PigmentLayer Destination(int count)
        {
            // Marks made after Space must not be erased by that earlier Space.
            var layer = clearings.Count == 0 ? settled : after;
            if (layer != null) layer.Fade(count);
            else
            {
                layer = spare ?? new PigmentLayer();
                spare = null;
                if (clearings.Count == 0) settled = layer; else after = layer;
            }
            return layer;
        }

        private void Bake(Mark mark, double time = 1)
        {
            Destination(1).Stamp(mark, time, 1);
        }

        private void BakeMarks(int count, double now)
        {
            if (count == 0) return;
            var layer = Destination(count);
            for (int i = 0; i < count; i++)
            {
                var mark = marks[i];
                layer.Stamp(mark, Math.Max(0, Math.Min(1, (now - mark.Born) / mark.Lifetime)),
                    Math.Pow(PigmentRetention, count - i - 1));
            }
            marks.RemoveRange(0, count);
        }

        private struct Stroke
        {
            internal readonly Point Center;
            internal readonly double RadiusX, RadiusY;
            private readonly double radius, spread, reveal;

            internal Stroke(Mark mark, double time)
            {
                double eased = Ease(time);
                reveal = Ease(Math.Min(1, time / .68));
                double bloom = mark.Shape == 0 ? 1 - Math.Pow(1 - time, 3) : eased;
                radius = mark.Radius * (.08 + .92 * bloom);
                RadiusX = radius * (mark.Shape == 1 ? 1.5 : mark.Shape == 2 ? .86 : 1);
                RadiusY = radius * (mark.Shape == 1 ? .43 : mark.Shape == 2 ? 1.04 : .78);
                double drift = mark.Shape == 1 ? mark.Travel * (1 - eased) : 0;
                Center = new Point(mark.X - drift, mark.Y + (mark.Shape == 2 ? 16 : 9) * eased);
                spread = mark.Shape == 2 ? 1 + .2 * Math.Sin(Math.PI * time) : 1;
            }

            internal Vector Offset(Point lobe) { return new Vector(lobe.X * radius * spread, lobe.Y * radius); }

            internal Color Tint(Mark mark, bool daylight)
            {
                var tint = mark.Error ? daylight ? DayError : NightError : (daylight ? DayPaint : NightPaint)[mark.Pigment];
                tint.A = (byte)(255 * (mark.Error ? daylight ? .105 : .12 : daylight ? .065 : .085) * reveal);
                return tint;
            }
        }

        internal static void Paint(DrawingContext dc, Mark mark, double time, bool daylight)
        {
            var stroke = new Stroke(mark, time);
            var ink = new SolidColorBrush(stroke.Tint(mark, daylight));
            ink.Freeze();
            var rotation = new RotateTransform(mark.Angle, stroke.Center.X, stroke.Center.Y);
            rotation.Freeze();
            dc.PushTransform(rotation);
            foreach (var lobe in mark.Lobes)
                dc.DrawEllipse(ink, null, stroke.Center + stroke.Offset(lobe), stroke.RadiusX, stroke.RadiusY);
            dc.Pop();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (!enabled || ActualWidth <= 0 || ActualHeight <= 0) return;
            if (paintClip == null || lastPaintSize != RenderSize)
            {
                lastPaintSize = RenderSize;
                var visible = new RectangleGeometry(new Rect(lastPaintSize));
                paintClip = exclusions == null ? (Geometry)visible : new CombinedGeometry(GeometryCombineMode.Exclude, visible, exclusions);
                paintClip.Freeze();
                clipped.Clip = paintClip;
                canvas.Transform = new ScaleTransform(ActualWidth / CanvasWidth, ActualHeight / CanvasHeight);
            }
            DrawFrame(clock.Elapsed.TotalMilliseconds);
        }

        private static readonly Rect Paper = new Rect(0, 0, CanvasWidth, CanvasHeight);

        // The soft mask belongs only to the patch touched by Space. A full-size
        // opacity mask would allocate a translucent surface the size of the window
        // on every frame, even when just a few pixels of the patch have changed.
        private void DrawBackground(BitmapSource image, Clearing clearing)
        {
            dryImage = image;
            activePatch = clearing;
            patch.OpacityMask = null;
            using (var field = dry.RenderOpen())
            using (var hole = patch.RenderOpen())
            {
                if (image == null) return;
                if (clearing != null)
                {
                    const int scale = CanvasWidth / RasterWidth;
                    double rx = clearing.Radius * clearing.Width, ry = clearing.Radius * clearing.Height;
                    int x = Math.Max(0, (int)Math.Floor((clearing.X - rx) / scale));
                    int y = Math.Max(0, (int)Math.Floor((clearing.Y - ry) / scale));
                    int w = Math.Min(RasterWidth, (int)Math.Ceiling((clearing.X + rx) / scale)) - x;
                    int h = Math.Min(RasterHeight, (int)Math.Ceiling((clearing.Y + ry) / scale)) - y;
                    if (w > 0 && h > 0)
                    {
                        var region = new Rect(x * scale, y * scale, w * scale, h * scale);
                        var outside = new GeometryGroup { FillRule = FillRule.EvenOdd };
                        outside.Children.Add(new RectangleGeometry(Paper));
                        outside.Children.Add(new RectangleGeometry(region));
                        outside.Freeze();
                        field.PushClip(outside);
                        var crop = new CroppedBitmap(image, new Int32Rect(x, y, w, h));
                        crop.Freeze();
                        hole.DrawImage(crop, region);
                    }
                }
                field.DrawImage(image, Paper);
            }
        }

        private void DrawFrame(double now)
        {
            var clearing = clearings.Count == 0 ? null : clearings[0];
            var image = settled == null ? null : settled.Image(light);
            if (image != dryImage || clearing != activePatch) DrawBackground(image, clearing);
            if (clearing != null && image != null) patch.OpacityMask = EraseMask(now);
            var next = after == null ? null : after.Image(light);
            if (next != freshImage)
            {
                freshImage = next;
                using (var dc = fresh.RenderOpen()) if (next != null) dc.DrawImage(next, Paper);
            }
            int index = 0;
            foreach (var mark in marks)
                using (var dc = moving[index++].RenderOpen())
                    Paint(dc, mark, Math.Max(0, Math.Min(1, (now - mark.Born) / mark.Lifetime)), light);
            if (clearing != null)
                using (var dc = moving[index++].RenderOpen()) DrawClearing(dc, clearing, Progress(clearing, now), light);
            while (drawn > index) using (moving[--drawn].RenderOpen()) { }
            drawn = index;
        }
    }
}
