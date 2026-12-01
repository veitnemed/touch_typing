using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal static class LiveArcadeStyle
    {
        internal static readonly FontFamily Mono = new FontFamily("Consolas");
        internal static readonly Brush Ink = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : LivePalette.Paint("#F1F4FC", "#17253C");
        internal static readonly Brush Muted = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : LivePalette.Paint("#ACBAD0", "#4A5D7A");
        internal static readonly Brush Surface = SystemParameters.HighContrast ? SystemColors.WindowBrush : LivePalette.Paint("#11192A", "#FFFFFF");
        internal static readonly Brush Field = SystemParameters.HighContrast ? SystemColors.ControlBrush : LivePalette.Paint("#18243B", "#E9EEF8");
        internal static readonly Brush Outline = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : LivePalette.Paint("#31405A", "#C7D2E5");
        internal static readonly Brush Select = SystemParameters.HighContrast ? SystemColors.WindowBrush : LivePalette.Paint("#232747", "#EEEBFE");
        internal static readonly Brush Violet = LivePalette.Paint("#ADA1FF", "#5843A7");
        internal static readonly Brush Aqua = LivePalette.Paint("#66E7C8", "#006A59");
        internal static readonly Brush Amber = LivePalette.Paint("#FFCB79", "#8A5100");
        internal static readonly Brush Rose = LivePalette.Paint("#FF7E9B", "#A42346");
        internal static readonly Brush Void = LivePalette.Paint("#0B1120", "#F5F7FC");

        internal static bool AnimationEnabled
        { get { return SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast; } }

        internal static int Phase(double fraction)
        { return fraction >= .70 ? 2 : fraction >= .30 ? 1 : 0; }

        internal static Brush Accent(double fraction)
        {
            if (SystemParameters.HighContrast) return SystemColors.HighlightBrush;
            int phase = Phase(fraction);
            return phase == 2 ? Amber : phase == 1 ? Aqua : Violet;
        }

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
            double corner = Math.Min(6, Math.Min(width, height) / 3);
            var outline = new StreamGeometry();
            using (var path = outline.Open())
            {
                path.BeginFigure(new Point(inset + corner, inset), true, true);
                path.PolyLineTo(new[] { new Point(right - corner, inset), new Point(right, inset + corner),
                    new Point(right, bottom - corner), new Point(right - corner, bottom), new Point(inset + corner, bottom),
                    new Point(inset, bottom - corner), new Point(inset, inset + corner) }, true, false);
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
            Segments = 12;
            IsHitTestVisible = false;
        }

        protected override void OnRender(DrawingContext dc)
        {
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
        private enum Pattern { Tap, Chord, Miss, Milestone }

        private struct Burst
        {
            internal Pattern Kind;
            internal long Start;
            internal double Lifetime, Fraction;
            internal int Phase;
        }

        private readonly DispatcherTimer timer;
        private readonly List<Burst> bursts = new List<Burst>(7);
        private int accepted, errors, phase;
        private bool hasSnapshot;

        internal LiveArcadePulse()
        {
            IsHitTestVisible = false;
            Focusable = false;
            ClipToBounds = true;
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(28) };
            timer.Tick += delegate
            {
                if (!LiveArcadeStyle.AnimationEnabled) { Stop(); return; }
                long now = Stopwatch.GetTimestamp();
                bursts.RemoveAll(burst => Age(burst, now) >= 1);
                if (bursts.Count == 0) timer.Stop();
                InvalidateVisual();
            };
            Unloaded += delegate { Stop(); };
        }

        internal void Refresh(int successCount, int errorCount, double progress, bool isCommand, bool suppress)
        {
            int nextPhase = LiveArcadeStyle.Phase(progress);
            bool hit = hasSnapshot && successCount > accepted;
            bool miss = hasSnapshot && errorCount > errors;
            bool checkpoint = hit && (nextPhase != phase || successCount / 12 != accepted / 12);
            bool restarted = hasSnapshot && (successCount < accepted || errorCount < errors);
            accepted = successCount;
            errors = errorCount;
            phase = nextPhase;
            hasSnapshot = true;
            if (suppress || restarted || !LiveArcadeStyle.AnimationEnabled) { Stop(); return; }
            if (!hit && !miss) return;
            if (bursts.Count == 7) bursts.RemoveAt(0);
            bursts.Add(new Burst
            {
                Kind = miss ? Pattern.Miss : checkpoint ? Pattern.Milestone : isCommand ? Pattern.Chord : Pattern.Tap,
                Start = Stopwatch.GetTimestamp(),
                Lifetime = checkpoint ? .37 : .23,
                Fraction = progress,
                Phase = accepted + errors
            });
            timer.Start();
            InvalidateVisual();
        }

        private void Stop()
        {
            if (bursts.Count == 0) return;
            timer.Stop();
            bursts.Clear();
            InvalidateVisual();
        }

        private static double Age(Burst burst, long now)
        { return (now - burst.Start) / (Stopwatch.Frequency * burst.Lifetime); }

        protected override void OnRender(DrawingContext dc)
        {
            if (bursts.Count == 0 || !LiveArcadeStyle.AnimationEnabled || ActualWidth < 80 || ActualHeight < 25) return;
            long now = Stopwatch.GetTimestamp();
            foreach (var burst in bursts)
            {
                double time = Age(burst, now);
                if (time >= 1) continue;
                DrawBurst(dc, burst, time);
            }
        }

        private void DrawBurst(DrawingContext dc, Burst burst, double time)
        {
            Brush tint = burst.Kind == Pattern.Miss ? LiveArcadeStyle.Rose :
                burst.Kind == Pattern.Chord ? LiveArcadeStyle.Aqua : LiveArcadeStyle.Accent(burst.Fraction);
            dc.PushOpacity((1 - time) * .75);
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
                        Pixel(dc, tint, x + j * 3, y - j * 3, 3, 3);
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
                    Pixel(dc, i % 3 == 0 ? LiveArcadeStyle.Aqua : tint, x, y + 4, 5, 5);
                }
                else Pixel(dc, tint, x, y, 5, 4);
            }
            dc.Pop();
        }

        private static void Pixel(DrawingContext dc, Brush tint, double x, double y, double width, double height)
        { dc.DrawRectangle(tint, null, new Rect(Math.Round(x), Math.Round(y), width, height)); }
    }
}
