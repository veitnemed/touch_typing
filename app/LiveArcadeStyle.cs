using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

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
        internal static readonly Brush Void = SystemParameters.HighContrast ? SystemColors.WindowBrush : LivePalette.Paint("#050508", "#F5F7FC");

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
        private enum Pattern { Tap, Chord, ComicChord, Miss, Milestone }

        private struct Burst
        {
            internal Pattern Kind;
            internal Brush Tint;
            internal long Start;
            internal double Lifetime, Fraction;
            internal int Phase;
        }

        private readonly DispatcherTimer timer;
        private readonly List<Burst> bursts = new List<Burst>(7);
        private int accepted, errors, phase, streak;
        private bool hasSnapshot, suppressed;
        internal bool EdgeField { get; set; }
        internal bool ComicChords { get; set; }
        private const int ComicFrameCount = 7, ComicFps = 24;
        private static readonly Lazy<BitmapSource[]> ComicFrames = new Lazy<BitmapSource[]>(LoadComicFrames);

        private static BitmapSource[] LoadComicFrames()
        {
            // Ridiculous Coding's boom.tscn uses six 128px tiles across and one below.
            using (var stream = typeof(LiveArcadePulse).Assembly.GetManifestResourceStream("TouchTyping.Arcade.comic-burst.png"))
            {
                if (stream == null) return new BitmapSource[0];
                var sheet = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var frames = new BitmapSource[ComicFrameCount];
                for (int i = 0; i < frames.Length; i++)
                {
                    var frame = new CroppedBitmap(sheet, new Int32Rect(i % 6 * 128, i / 6 * 128, 128, 128));
                    frame.Freeze();
                    frames[i] = frame;
                }
                return frames;
            }
        }

        internal LiveArcadePulse()
        {
            IsHitTestVisible = false;
            Focusable = false;
            ClipToBounds = true;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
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

        internal bool Refresh(int successCount, int errorCount, double progress, bool isCommand, bool suppress, Brush keyTint = null)
        {
            if (suppressed != suppress)
            {
                suppressed = suppress;
                InvalidateVisual();
            }
            int nextPhase = LiveArcadeStyle.Phase(progress);
            bool hit = hasSnapshot && successCount > accepted;
            bool miss = hasSnapshot && errorCount > errors;
            bool restarted = hasSnapshot && (successCount < accepted || errorCount < errors);
            int nextStreak = restarted || miss ? 0 : streak + (hit ? successCount - accepted : 0);
            bool checkpoint = hit && (EdgeField ? nextStreak / 5 > streak / 5 : nextPhase != phase || successCount / 12 != accepted / 12);
            streak = nextStreak;
            accepted = successCount;
            errors = errorCount;
            phase = nextPhase;
            hasSnapshot = true;
            if (suppress || restarted || !LiveArcadeStyle.AnimationEnabled) { Stop(); return false; }
            if (!hit && !miss) return false;
            if (ComicChords && hit && !miss)
            {
                BeginComicBurst(successCount);
                return true;
            }
            if (bursts.Count == 7) bursts.RemoveAt(0);
            bursts.Add(new Burst
            {
                Kind = miss ? Pattern.Miss : checkpoint ? Pattern.Milestone : isCommand ? Pattern.Chord : Pattern.Tap,
                Tint = keyTint,
                Start = Stopwatch.GetTimestamp(),
                Lifetime = EdgeField ? (checkpoint ? .54 : .34) : (checkpoint ? .37 : .23),
                Fraction = progress,
                Phase = accepted + errors
            });
            timer.Start();
            InvalidateVisual();
            return hit && !miss;
        }

        internal void BeginComicBurst(int serial)
        {
            if (!LiveArcadeStyle.AnimationEnabled) return;
            // Like the upstream decoration, a new accepted chord restarts this short animation.
            bursts.RemoveAll(burst => burst.Kind == Pattern.ComicChord);
            if (bursts.Count == 7) bursts.RemoveAt(0);
            bursts.Add(new Burst { Kind = Pattern.ComicChord, Phase = serial, Start = Stopwatch.GetTimestamp(),
                Lifetime = (double)ComicFrameCount / ComicFps });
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
            if (ActualWidth < 80 || ActualHeight < 25 || suppressed || !LiveArcadeStyle.AnimationEnabled) return;
            if (EdgeField) DrawEdgeField(dc);
            if (bursts.Count == 0) return;
            long now = Stopwatch.GetTimestamp();
            foreach (var burst in bursts)
            {
                double time = Age(burst, now);
                if (time >= 1) continue;
                DrawBurst(dc, burst, time);
            }
        }

        private void DrawEdgeField(DrawingContext dc)
        {
            double top = ActualHeight * .42, bottom = ActualHeight * .82;
            dc.PushClip(new RectangleGeometry(new Rect(0, top, ActualWidth, bottom-top)));
            // Each scored input advances this border by one notch. Timer ticks only fade the burst.
            for (int layer = 0; layer < 2; layer++)
            {
                dc.PushOpacity(layer == 0 ? .50 : .23);
                var tint = layer == 0 ? LiveArcadeStyle.Violet : LiveArcadeStyle.Aqua;
                int step = 18 + layer * 8;
                double start = top - step + accepted % step * (layer+1) % step;
                for (double y = start; y < bottom; y += step)
                {
                    int x = 5 + layer * 9;
                    Pixel(dc,tint,x,y,3,7);
                    Pixel(dc,tint,ActualWidth-x-3,y,3,7);
                    Pixel(dc,tint,x+3,y+7,2,2);
                    Pixel(dc,tint,ActualWidth-x-5,y+7,2,2);
                }
                dc.Pop();
            }
            dc.Pop();
        }

        private void DrawBurst(DrawingContext dc, Burst burst, double time)
        {
            if (burst.Kind == Pattern.ComicChord)
            {
                var frames = ComicFrames.Value;
                if (frames.Length == 0) return;
                int index = Math.Min(frames.Length - 1, (int)(time * ComicFrameCount));
                double size = Math.Floor(Math.Min(120, ActualWidth * .115));
                double x = burst.Phase % 2 == 0 ? 5 : ActualWidth - size - 5;
                dc.DrawImage(frames[index], new Rect(x, Math.Round(ActualHeight * .42 - size / 2), size, size));
                return;
            }
            Brush tint = burst.Kind == Pattern.Miss ? LiveArcadeStyle.Rose :
                burst.Tint ?? (burst.Kind == Pattern.Chord ? LiveArcadeStyle.Aqua : LiveArcadeStyle.Accent(burst.Fraction));
            if (EdgeField)
            {
                DrawEdgeBurst(dc, burst, tint, time);
                return;
            }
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

        private void DrawEdgeBurst(DrawingContext dc, Burst burst, Brush tint, double time)
        {
            bool combo = burst.Kind == Pattern.Milestone;
            bool miss = burst.Kind == Pattern.Miss;
            int count = miss ? 5 : combo ? 21 : 12;
            double top = ActualHeight * .42, band = ActualHeight * .42;
            double span = Math.Min(ActualWidth * .17, combo ? 172 : 116);
            dc.PushClip(new RectangleGeometry(new Rect(0, top, ActualWidth, band)));
            double origin = top + band * (.25 + .08 * (burst.Phase % 6));
            double travel = 1 - (1-time)*(1-time);
            dc.PushOpacity(.92 * (1-time*time));
            for (int side = 0; side < 2; side++)
            {
                for (int i = 0; i < count; i++)
                {
                    int seed = (burst.Phase * 31 + i * 47 + side * 13) % 97;
                    double drift = (seed / 96.0 - .5) * (combo ? 160 : 96);
                    double depth = 4 + travel * span * (.25 + ((i*11+seed)%29)/38.0);
                    double x = side == 0 ? depth : ActualWidth-depth;
                    double y = origin + drift * travel + time*time*23;
                    double size = i%4 == 0 ? 5 : 3;
                    Brush color = miss || i%3==0 ? tint : i%3==1 ? LiveArcadeStyle.Aqua : LiveArcadeStyle.Violet;
                    Pixel(dc,color,x,y,size,size);
                    if (i%4==0)
                    {
                        Pixel(dc,color,x-size,y+1,size*3,2);
                        Pixel(dc,color,x+1,y-size,2,size*3);
                    }
                    else if (i%3==0)
                        Pixel(dc,color,x+(side==0?-5:5),y-2,3,2);
                }
                if (combo)
                {
                    for (int n=0; n<9; n++)
                    {
                        double x = (7 + n * 5 + Math.Floor(time*9)*3);
                        double y = top + band*time + n*3;
                        Pixel(dc, n%3==0 ? LiveArcadeStyle.Rose : tint, side==0 ? x : ActualWidth-x-9,y,9,3);
                    }
                }
            }
            dc.Pop();
            dc.Pop();
        }

        private static void Pixel(DrawingContext dc, Brush tint, double x, double y, double width, double height)
        { dc.DrawRectangle(tint, null, new Rect(Math.Round(x), Math.Round(y), width, height)); }
    }
}
