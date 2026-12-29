using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal static class LiveArcadeStyle
    {
        internal static readonly FontFamily Mono = new FontFamily("Consolas");
        internal static readonly Brush Ink = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : LivePalette.Paint("#FCF8FF", "#17253C");
        internal static readonly Brush Muted = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : LivePalette.Paint("#C5BBD4", "#4A5D7A");
        internal static readonly Brush Surface = SystemParameters.HighContrast ? SystemColors.WindowBrush : LivePalette.Paint("#100D17", "#FFFFFF");
        internal static readonly Brush Field = SystemParameters.HighContrast ? SystemColors.ControlBrush : LivePalette.Paint("#21192C", "#E9EEF8");
        internal static readonly Brush Outline = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : LivePalette.Paint("#76568D", "#C7D2E5");
        internal static readonly Brush Select = SystemParameters.HighContrast ? SystemColors.WindowBrush : LivePalette.Paint("#2B183F", "#EEEBFE");
        internal static readonly Brush Violet = SystemParameters.HighContrast ? SystemColors.HighlightBrush : LivePalette.Paint("#D39AFF", "#5843A7");
        internal static readonly Brush Aqua = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : LivePalette.Paint("#79DDFE", "#006A59");
        internal static readonly Brush Amber = LivePalette.Paint("#FFCB79", "#8A5100");
        internal static readonly Brush Rose = LivePalette.Paint("#FF91CE", "#A42346");
        internal static readonly Brush Void = SystemParameters.HighContrast ? SystemColors.WindowBrush : LivePalette.Paint("#100D16", "#F5F7FC");

        internal static bool AnimationEnabled
        { get { return SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast; } }

        // WPF can request several passes for one display frame. Compare presentation
        // times, not handler arrival times, so a late callback won't skip the next frame.
        internal static bool FrameDue(EventArgs args, ref long lastFrame, bool ambient = false)
        {
            long next = ((RenderingEventArgs)args).RenderingTime.Ticks;
            // Slow pigment and ambient glints share alternate refreshes on 60 Hz
            // panels. Input, navigation and particle trails use every refresh.
            long minimum = TimeSpan.TicksPerSecond / (ambient ? 34 : 75);
            if (lastFrame > 0 && next >= lastFrame && next - lastFrame < minimum) return false;
            lastFrame = next;
            return true;
        }

        private static readonly Brush[] ProgressColors = {
            LivePalette.Paint("#FF7287", "#AB3148"), LivePalette.Paint("#FFAE67", "#985219"),
            LivePalette.Paint("#EFCF6A", "#836619"), LivePalette.Paint("#70D6DD", "#167078"),
            LivePalette.Paint("#BA8CFF", "#7950AC")
        };

        private static readonly Brush[] TrueTypeColors = {
            LivePalette.Paint("#8DD9E0", "#176985"), LivePalette.Paint("#82BDF0", "#3268A6"),
            LivePalette.Paint("#9DBBFF", "#466DB2"), LivePalette.Paint("#9DDCD3", "#247B83"),
            LivePalette.Paint("#B3DCEB", "#3A718B")
        };

        internal static Brush TrueTypeAccent(double fraction)
        { return SystemParameters.HighContrast ? SystemColors.HighlightBrush : TrueTypeColors[Phase(fraction)]; }

        internal static Brush TypingAccent(double fraction)
        { return TrueTypeAccent(fraction); }

        internal static readonly Brush ErrorRed = LivePalette.Paint("#FF5F78", "#C91F45");

        internal static int Phase(double fraction)
        { return Math.Min(4, (int)(Math.Max(0, Math.Min(1, fraction)) * 5)); }

        internal static Brush Accent(double fraction)
        { return PhaseBrush(Phase(fraction)); }

        internal static Brush PhaseBrush(int phase)
        { return SystemParameters.HighContrast ? SystemColors.HighlightBrush : ProgressColors[phase]; }

        internal static void ApplyProgress(ProgressBar bar)
        {
            double fraction = (bar.Value - bar.Minimum) / Math.Max(1, bar.Maximum - bar.Minimum);
            bar.Foreground = Accent(fraction);
        }

        internal static Brush Backdrop()
        { return SystemParameters.HighContrast ? SystemColors.WindowBrush : Void; }

        internal static void Rail(DrawingContext dc, Rect area, double progress, Brush accent, Brush track, int segments)
        {
            if (area.Width <= 0 || area.Height <= 0) return;
            int count = Math.Min(segments, Math.Max(1, (int)area.Width / 4));
            for (int i = 0; i < count; i++)
            {
                double left = Math.Round(area.X + area.Width * i / count);
                double right = Math.Round(area.X + area.Width * (i + 1) / count) - 2;
                if (right <= left) continue;
                dc.DrawRectangle(track, null, new Rect(left, area.Y, right - left, area.Height));
                double fill = Math.Min(1, Math.Max(0, progress * count - i)) * (right - left);
                if (fill > 0) dc.DrawRectangle(accent, null, new Rect(left, area.Y, fill, area.Height));
            }
        }
    }

    internal sealed class LiveArcadeCardBorder : Border
    {
        public LiveArcadeCardBorder() { }

        protected override void OnRender(DrawingContext dc)
        {
            double width = RenderSize.Width, height = RenderSize.Height;
            if (width <= 0 || height <= 0) return;
            double inset = BorderThickness.Left / 2;
            double right = width - inset, bottom = height - inset;
            double step = Math.Min(3, Math.Min(width, height) / 8);
            double corner = 2 * step;
            var outline = new StreamGeometry();
            using (var path = outline.Open())
            {
                path.BeginFigure(new Point(inset + corner, inset), true, true);
                path.PolyLineTo(new[] {
                    new Point(right - corner, inset), new Point(right - corner, inset + step), new Point(right - step, inset + step),
                    new Point(right - step, inset + corner), new Point(right, inset + corner),
                    new Point(right, bottom - corner), new Point(right - step, bottom - corner), new Point(right - step, bottom - step),
                    new Point(right - corner, bottom - step), new Point(right - corner, bottom),
                    new Point(inset + corner, bottom), new Point(inset + corner, bottom - step), new Point(inset + step, bottom - step),
                    new Point(inset + step, bottom - corner), new Point(inset, bottom - corner),
                    new Point(inset, inset + corner), new Point(inset + step, inset + corner), new Point(inset + step, inset + step),
                    new Point(inset + corner, inset + step) }, true, false);
            }
            dc.DrawGeometry(Background, BorderBrush != null && inset > 0 ? new Pen(BorderBrush, inset * 2) : null, outline);
        }
    }

    internal sealed class LiveArcadeRail : FrameworkElement
    {
        internal double Progress { get; set; }
        internal int Segments { get; set; }
        internal Brush Tint { get; set; }

        public LiveArcadeRail()
        {
            Height = 6;
            IsHitTestVisible = false;
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (Segments == 0)
            {
                var area = new Rect(RenderSize);
                dc.DrawRoundedRectangle(LiveArcadeStyle.Field, null, area, 2, 2);
                area.Width *= Math.Max(0, Math.Min(1, Progress));
                if (area.Width > 0) dc.DrawRoundedRectangle(Tint ?? LiveArcadeStyle.Violet, null, area, 2, 2);
                return;
            }
            LiveArcadeStyle.Rail(dc, new Rect(RenderSize), Progress,
                Tint ?? LiveArcadeStyle.Accent(Progress), LiveArcadeStyle.Field, Segments);
        }
    }

    // The WPF progress control retains its native accessible range; only the gaps are drawn separately.
    internal sealed class LiveArcadeNotches : FrameworkElement
    {
        public LiveArcadeNotches() { IsHitTestVisible = false; }

        protected override void OnRender(DrawingContext dc)
        {
            for (double x = 14; x < ActualWidth - 1; x += 14)
                dc.DrawRectangle(LiveArcadeStyle.Void, null, new Rect(x, 0, 2, ActualHeight));
        }
    }

    // Bursts are visual output from scored actions. Multiple quick presses keep their own short trails.
    internal sealed class LiveArcadePulse : FrameworkElement
    {
        private enum Pattern { Tap, Chord, Miss, Milestone, Alarm }

        private struct Burst
        {
            internal Pattern Kind;
            internal long Start;
            internal double Lifetime;
            internal int Phase;
        }

        // Keep the large phase wash on the parent. Only the moving particles change
        // on a composition frame, without arranging the practice UI for each tick.
        private readonly DrawingVisual centre = new DrawingVisual();
        private readonly DrawingVisual left = new DrawingVisual(), right = new DrawingVisual();
        private bool rendering;
        private long lastFrame;
        private readonly List<Burst> bursts = new List<Burst>(7);
        private int accepted, errors, phase, streak;
        private bool hasSnapshot, suppressed, pendingCorrection;
        internal bool TrueType { get; set; }
        internal bool TypingPalette { get; set; }
        internal bool AlarmOnly { get; set; }
        private int alarmCount;
        private Brush PhaseInk { get { return TrueType || TypingPalette ? LiveArcadeStyle.TypingAccent(phase / 5.0) : LiveArcadeStyle.PhaseBrush(phase); } }
        internal bool BackdropField { get; set; }
        internal LiveArcadePulse()
        {
            IsHitTestVisible = false;
            Focusable = false;
            ClipToBounds = true;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
            AddVisualChild(left);
            AddVisualChild(right);
            AddVisualChild(centre);
            IsVisibleChanged += delegate { if (!IsVisible) Stop(); };
            Loaded += delegate { if (bursts.Count != 0) WatchFrames(); };
            Unloaded += delegate { Stop(); };
        }

        protected override int VisualChildrenCount { get { return 3; } }
        protected override Visual GetVisualChild(int index)
        {
            if (index == 0) return left;
            if (index == 1) return right;
            if (index == 2) return centre;
            throw new ArgumentOutOfRangeException("index");
        }

        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer()
        { return new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this); }

        private Rect protectedRibbon = Rect.Empty;

        internal void ProtectRibbon(Rect rectangle)
        {
            if (protectedRibbon == rectangle) return;
            protectedRibbon = rectangle;
            washClip = null;
            lastFrame = 0;
        }

        internal bool Refresh(int successCount, int errorCount, double progress, bool isCommand, bool suppress, bool pending = false)
        {
            if (suppressed != suppress)
            {
                suppressed = suppress;
                if (BackdropField) InvalidateVisual();
            }
            bool alarm = AlarmOnly && TrueType && pending && !pendingCorrection;
            pendingCorrection = pending;
            if (alarm)
            {
                alarmCount++;
                System.Windows.Automation.AutomationProperties.SetItemStatus(this, "Вспышек ошибок: " + alarmCount);
            }
            int nextPhase = LiveArcadeStyle.Phase(progress);
            bool hit = hasSnapshot && successCount > accepted;
            bool miss = hasSnapshot && errorCount > errors;
            bool restarted = hasSnapshot && (successCount < accepted || errorCount < errors);
            int nextStreak = restarted || miss ? 0 : streak + (hit ? successCount - accepted : 0);
            bool checkpoint = hit && (nextPhase != phase || (BackdropField ? nextStreak / 5 > streak / 5 : successCount / 12 != accepted / 12));
            streak = nextStreak;
            accepted = successCount;
            errors = errorCount;
            if (nextPhase != phase && BackdropField && !suppress) InvalidateVisual();
            phase = nextPhase;
            hasSnapshot = true;
            if (suppress || restarted || !LiveArcadeStyle.AnimationEnabled) { Stop(); return false; }
            if (alarm)
            {
                if (bursts.Count == 7) bursts.RemoveAt(0);
                bursts.Add(new Burst { Kind = Pattern.Alarm, Start = Stopwatch.GetTimestamp(), Lifetime = 1.8 });
                WatchFrames();
            }
            if (AlarmOnly || !hit && (!miss || TrueType)) return false;
            if (bursts.Count == 7) bursts.RemoveAt(0);
            bursts.Add(new Burst
            {
                Kind = miss ? Pattern.Miss : checkpoint ? Pattern.Milestone : isCommand ? Pattern.Chord : Pattern.Tap,
                Start = Stopwatch.GetTimestamp(),
                Lifetime = BackdropField ? (checkpoint ? .54 : .34) : (checkpoint ? .37 : .23),
                Phase = accepted + errors
            });
            WatchFrames();
            return hit && !miss;
        }

        private void WatchFrames()
        {
            if (rendering || !IsLoaded || !IsVisible) return;
            rendering = true;
            lastFrame = 0;
            CompositionTarget.Rendering += Animate;
        }

        private void Stop()
        {
            bursts.Clear();
            if (!rendering) return;
            rendering = false;
            CompositionTarget.Rendering -= Animate;
            using (centre.RenderOpen()) { }
            if (AlarmOnly) return;
            using (left.RenderOpen()) { }
            using (right.RenderOpen()) { }
        }

        private static double Age(Burst burst, long now)
        { return (now - burst.Start) / (Stopwatch.Frequency * burst.Lifetime); }

        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth < 80 || ActualHeight < 25 || suppressed || !LiveArcadeStyle.AnimationEnabled) return;
            if (BackdropField && !AlarmOnly)
                dc.DrawRectangle(PhaseGlow(), null, new Rect(0, ActualHeight*.18, ActualWidth, ActualHeight*.78));
        }

        private void Animate(object sender, EventArgs args)
        {
            if (!rendering) return;
            if (!IsVisible || ActualWidth < 80 || ActualHeight < 25 || suppressed || !LiveArcadeStyle.AnimationEnabled)
            { Stop(); return; }
            if (LiveArcadeStyle.FrameDue(args, ref lastFrame)) DrawFrame(Stopwatch.GetTimestamp());
        }

        private void DrawFrame(long now)
        {
            for (int i = bursts.Count - 1; i >= 0; i--)
                if (Age(bursts[i], now) >= 1) bursts.RemoveAt(i);
            if (bursts.Count == 0) { Stop(); return; }
            using (var dc = centre.RenderOpen())
            using (var leftContext = AlarmOnly ? null : left.RenderOpen())
            using (var rightContext = AlarmOnly ? null : right.RenderOpen())
            {
                foreach (var burst in bursts)
                    DrawBurst(dc, leftContext, rightContext, burst, Age(burst, now));
            }
        }

        private RadialGradientBrush glow;
        private Color glowColor;
        private bool glowLight;

        private RadialGradientBrush PhaseGlow()
        {
            var color = ((SolidColorBrush)PhaseInk).Color;
            bool light = LivePalette.IsLight;
            if (glow == null || color != glowColor || light != glowLight)
            {
                glowColor = color;
                glowLight = light;
                glow = new RadialGradientBrush(Color.FromArgb((byte)(light ? 49 : 29),color.R,color.G,color.B),
                    Color.FromArgb(0,color.R,color.G,color.B));
                glow.Freeze();
            }
            return glow;
        }

        private Geometry washClip;
        private Size washSize;

        private static Geometry ErrorClip(Rect viewport, Rect ribbon)
        {
            if (ribbon.IsEmpty) return null;
            var clip = Geometry.Combine(new RectangleGeometry(viewport), new RectangleGeometry(ribbon),
                GeometryCombineMode.Exclude, null);
            clip.Freeze();
            return clip;
        }

        internal static void DrawErrorWash(DrawingContext dc, Rect viewport, Rect ribbon, double time)
        {
            if (viewport.IsEmpty || viewport.Width <= 0 || viewport.Height <= 0) return;
            DrawErrorWash(dc, viewport, ErrorClip(viewport, ribbon), time);
        }

        private static void DrawErrorWash(DrawingContext dc, Rect viewport, Geometry clip, double time)
        {
            if (clip != null) dc.PushClip(clip);
            double envelope = Math.Pow(Math.Sin(Math.PI * time), 2);
            byte alpha = (byte)((LivePalette.IsLight ? 202 : 220) * envelope);
            Color peak = LivePalette.IsLight ? Color.FromArgb(alpha, 239, 36, 67) : Color.FromArgb(alpha, 255, 42, 68);
            var signal = new RadialGradientBrush();
            signal.GradientStops.Add(new GradientStop(peak, 0));
            signal.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(alpha * .70), peak.R, peak.G, peak.B), .45));
            signal.GradientStops.Add(new GradientStop(Color.FromArgb(0, peak.R, peak.G, peak.B), 1));
            signal.RadiusX = .5;
            signal.RadiusY = .5;
            dc.DrawEllipse(signal, null, new Point(viewport.Width * .5, viewport.Height * .50), viewport.Width * .54, viewport.Height * .47);
            if (clip != null) dc.Pop();
        }

        // WPF group opacity around the two distant fans or the expanding ring
        // otherwise composites a window-sized intermediate surface for every burst.
        private sealed class Shade
        {
            internal readonly Brush Fill;
            private Pen thin, thick;
            internal Shade(Color color)
            {
                Fill = new SolidColorBrush(color);
                Fill.Freeze();
            }
            internal Pen Stroke(bool wide)
            {
                var pen = wide ? thick : thin;
                if (pen == null)
                {
                    pen = new Pen(Fill, wide ? 2 : 1);
                    pen.Freeze();
                    if (wide) thick = pen; else thin = pen;
                }
                return pen;
            }
        }

        private sealed class Fade
        {
            private Color color;
            private readonly Shade[] shades = new Shade[256];
            internal Shade At(Brush brush, double opacity)
            {
                Color source = ((SolidColorBrush)brush).Color;
                if (color != source)
                {
                    color = source;
                    Array.Clear(shades, 0, shades.Length);
                }
                byte alpha = (byte)Math.Round(opacity * color.A);
                return shades[alpha] ?? (shades[alpha] = new Shade(Color.FromArgb(alpha, color.R, color.G, color.B)));
            }
        }

        private readonly Fade phaseFade = new Fade(), errorFade = new Fade(), highlightFade = new Fade();

        private void DrawBurst(DrawingContext dc, DrawingContext leftContext, DrawingContext rightContext,
            Burst burst, double time)
        {
            if (burst.Kind == Pattern.Alarm)
            {
                if (washSize != RenderSize || washClip == null)
                {
                    washSize = RenderSize;
                    washClip = ErrorClip(new Rect(washSize), protectedRibbon);
                }
                DrawErrorWash(dc, new Rect(washSize), washClip, time);
                return;
            }
            Fade fade = burst.Kind == Pattern.Miss ? errorFade : phaseFade;
            Brush source = burst.Kind == Pattern.Miss ? LiveArcadeStyle.ErrorRed : PhaseInk;
            DrawEdgeTrails(leftContext, rightContext, burst, time, source, fade);
            if (BackdropField)
            {
                // A window-wide ring is a checkpoint, not a second trail
                // for every typed letter. Keep regular hits in the margins.
                if (burst.Kind != Pattern.Tap) DrawBackdropBurst(dc, burst, source, time, fade);
                return;
            }
            Brush tint = fade.At(source, (1 - time) * .75).Fill;
            double center = Math.Round(ActualWidth * (.48 + burst.Phase % 4 * .025));
            double distance = Math.Round((18 + time * 90) / 4) * 4;
            int particles = burst.Kind == Pattern.Milestone ? 8 : burst.Kind == Pattern.Chord ? 5 : 3;
            for (int i = 0; i < particles; i++)
            {
                int side = i % 2 == 0 ? -1 : 1;
                double x = center + side * (distance + i * 10);
                double y = side < 0 ? 9 + (i % 3) * 5 : ActualHeight - 14 - (i % 3) * 5;
                if (burst.Kind == Pattern.Miss)
                {
                    for (int j = -1; j <= 1; j++)
                    {
                        Pixel(dc, tint, x + j * 3, y + j * 3, 3, 3);
                        if (j != 0) Pixel(dc, tint, x + j * 3, y - j * 3, 3, 3);
                    }
                }
                else if (burst.Kind == Pattern.Chord)
                {
                    Pixel(dc, tint, x - 4, y, 14, 3);
                    Pixel(dc, tint, x, y - 4, 3, 12);
                }
                else if (burst.Kind == Pattern.Milestone)
                {
                    Pixel(dc, tint, x - 6, y, 14, 3);
                    Pixel(dc, tint, x, y + 4, 5, 5);
                }
                else Pixel(dc, tint, x, y, 5, 4);
            }
        }

        // A pair of staggered fans lives in the margins. Coordinates and angles
        // come from the scored action, so redraws cannot make particles jitter.
        private void DrawEdgeTrails(DrawingContext leftContext, DrawingContext rightContext, Burst burst,
            double time, Brush source, Fade fade)
        {
            bool accent = burst.Kind == Pattern.Milestone;
            double field = Math.Min(ActualWidth * (BackdropField ? .25 : .095), BackdropField ? 240 : 96);
            double speed = time * (2 - time);
            int count = accent ? 12 : 7;
            double opacity = (1 - time) * (LivePalette.IsLight ? .88 : BackdropField ? .77 : .65);
            var ink = fade.At(source, opacity);
            var highlight = highlightFade.At(LiveArcadeStyle.Ink, opacity);
            for (int side = 0; side < 2; side++)
            {
                var dc = side == 0 ? leftContext : rightContext;
                double offsetY = ActualHeight * (BackdropField ? .38 + ((burst.Phase * 7 + side * 3) % 13) / 42.0 : .54);
                for (int i = 0; i < count; i++)
                {
                    int seed = (burst.Phase * 19 + i * 31 + side * 47) % 97;
                    double angle = ((i + .5) / count - .5) * 2.5;
                    double reach = (.18 + .78 * speed) * (.5 + seed / 190.0);
                    double distance = field * reach;
                    double dx = Math.Cos(angle), dy = Math.Sin(angle);
                    double x = 4 + distance * dx;
                    double y = offsetY + dy * reach * Math.Min(field, ActualHeight * .42);
                    double sign = side == 0 ? 1 : -1;
                    if (side == 1) x = ActualWidth - x;
                    double tail = 3 + (accent ? 12 : 7) * (1 - time);
                    var pen = (i % 4 == 0 ? highlight : ink).Stroke(i % 3 == 0);
                    dc.DrawLine(pen, new Point(x - sign * dx * tail, y - dy * tail), new Point(x, y));
                    if (seed % 4 == 0)
                    {
                        Pixel(dc, ink.Fill, x - 3, y, 7, 1);
                        Pixel(dc, ink.Fill, x, y - 3, 1, 7);
                    }
                }
            }
        }

        private void DrawBackdropBurst(DrawingContext dc, Burst burst, Brush source, double time, Fade fade)
        {
            bool checkpoint = burst.Kind == Pattern.Milestone;
            double travel = 1 - (1-time)*(1-time);
            double radiusX = ActualWidth * (.19 + travel * (checkpoint ? .25 : .19));
            double radiusY = ActualHeight * (.09 + travel * (checkpoint ? .23 : .18));
            var center = new Point(ActualWidth * .5, ActualHeight * .56);
            var ring = fade.At(source, (1-time)*(checkpoint ? .29 : .17)).Stroke(checkpoint);
            dc.DrawEllipse(null, ring, center, radiusX, radiusY);
            int count = checkpoint ? 16 : 9;
            var tint = fade.At(source, (1-time) * .68).Fill;
            for (int i=0; i<count; i++)
            {
                double angle = (i + (burst.Phase % 5) * .16) * Math.PI * 2 / count;
                double x = center.X + Math.Cos(angle) * radiusX;
                double y = center.Y + Math.Sin(angle) * radiusY;
                Pixel(dc,tint,x,y,i%3 == 0 ? 5 : 3,2);
                if (checkpoint && i%4 == 0) Pixel(dc,tint,x+1,y-2,2,6);
            }
        }

        private static void Pixel(DrawingContext dc, Brush tint, double x, double y, double width, double height)
        { dc.DrawRectangle(tint, null, new Rect(Math.Round(x), Math.Round(y), width, height)); }
    }
}
