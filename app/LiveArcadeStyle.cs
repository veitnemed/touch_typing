using System;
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
        internal static readonly Brush Ink = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : LivePalette.Paint("#F5F0FF", "#20172F");
        internal static readonly Brush Muted = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : LivePalette.Paint("#BFB6D6", "#524465");
        internal static readonly Brush Surface = SystemParameters.HighContrast ? SystemColors.WindowBrush : LivePalette.Paint("#1C1829", "#FFFAFF");
        internal static readonly Brush Field = SystemParameters.HighContrast ? SystemColors.ControlBrush : LivePalette.Paint("#241D34", "#EEE7F8");
        internal static readonly Brush Outline = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : LivePalette.Paint("#4C3D69", "#B6A2D0");
        internal static readonly Brush Select = SystemParameters.HighContrast ? SystemColors.WindowBrush : LivePalette.Paint("#34245B", "#E6DAFB");
        internal static readonly Brush Violet = LivePalette.Paint("#A884FF", "#58309C");
        internal static readonly Brush Aqua = LivePalette.Paint("#50E7CA", "#006B62");
        internal static readonly Brush Amber = LivePalette.Paint("#FFCE7D", "#805000");
        internal static readonly Brush Rose = LivePalette.Paint("#FF789D", "#A11747");
        internal static readonly Brush Void = LivePalette.Paint("#111018", "#F4EFFB");
        private static readonly Brush GridLine = LivePalette.Paint("#211A30", "#EDE3F6");
        private static readonly Brush GridDot = LivePalette.Paint("#352543", "#DACDEB");

        internal static Brush Accent(double fraction)
        {
            if (SystemParameters.HighContrast) return SystemColors.HighlightBrush;
            return fraction >= 0.70 ? Amber : fraction >= 0.30 ? Aqua : Violet;
        }

        internal static void ApplyProgress(ProgressBar bar)
        {
            double fraction = (bar.Value - bar.Minimum) / Math.Max(1, bar.Maximum - bar.Minimum);
            bar.Foreground = Accent(fraction);
        }

        internal static Brush Backdrop()
        {
            if (SystemParameters.HighContrast) return SystemColors.WindowBrush;
            var tile = new DrawingGroup();
            tile.Children.Add(new GeometryDrawing(Void, null, new RectangleGeometry(new Rect(0, 0, 48, 48))));
            tile.Children.Add(new GeometryDrawing(GridLine, null, new RectangleGeometry(new Rect(0, 0, 48, 1))));
            tile.Children.Add(new GeometryDrawing(GridLine, null, new RectangleGeometry(new Rect(0, 0, 1, 48))));
            tile.Children.Add(new GeometryDrawing(GridDot, null, new RectangleGeometry(new Rect(0, 0, 2, 2))));
            return new DrawingBrush(tile) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 48, 48),
                ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.None };
        }
    }

    // Effects respond only to confirmed outcome counters. Rendering, reduced motion,
    // and pausing this layer never affect input, elapsed time, or scoring.
    internal sealed class LiveArcadePulse : FrameworkElement
    {
        private const double Lifetime = 0.31;
        private readonly DispatcherTimer timer;
        private readonly Stopwatch age = new Stopwatch();
        private int accepted, errors;
        private bool hasSnapshot, mistake, command;
        private double fraction;

        internal LiveArcadePulse()
        {
            IsHitTestVisible = false;
            Focusable = false;
            ClipToBounds = true;
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
            timer.Tick += delegate
            {
                if (age.Elapsed.TotalSeconds >= Lifetime || !CanAnimate) Stop();
                else InvalidateVisual();
            };
            Unloaded += delegate { Stop(); };
        }

        private static bool CanAnimate { get { return SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast; } }

        internal void Refresh(int successCount, int errorCount, double progress, bool isCommand, bool suppress)
        {
            bool hit = hasSnapshot && successCount > accepted;
            bool miss = hasSnapshot && errorCount > errors;
            accepted = successCount;
            errors = errorCount;
            hasSnapshot = true;
            if (suppress || !CanAnimate) { Stop(); return; }
            if (!hit && !miss) return;
            mistake = miss;
            command = isCommand;
            fraction = Math.Max(0, Math.Min(1, progress));
            age.Restart();
            timer.Start();
            InvalidateVisual();
        }

        private void Stop()
        {
            if (!age.IsRunning) return;
            timer.Stop();
            age.Reset();
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (!age.IsRunning || !CanAnimate || ActualWidth < 80 || ActualHeight < 25) return;
            double time = Math.Min(1, age.Elapsed.TotalSeconds / Lifetime);
            var color = mistake ? LiveArcadeStyle.Rose : command ? LiveArcadeStyle.Aqua : LiveArcadeStyle.Accent(fraction);
            dc.PushOpacity((1 - time) * 0.76);
            double rail = Math.Round(ActualWidth * 0.5);
            double distance = Math.Round((20 + time * 90) / 4) * 4;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < 3; i++)
                {
                    double x = rail + side * (distance + i * 19);
                    double y = side < 0 ? 6 + i * 4 : ActualHeight - 14 - i * 4;
                    if (mistake)
                    {
                        for (int pixel = -1; pixel <= 1; pixel++)
                        {
                            dc.DrawRectangle(color, null, new Rect(x + pixel * 3, y + pixel * 3, 3, 3));
                            dc.DrawRectangle(color, null, new Rect(x + pixel * 3, y - pixel * 3, 3, 3));
                        }
                    }
                    else if (command)
                    {
                        dc.DrawRectangle(color, null, new Rect(x - 4, y, 12, 4));
                        dc.DrawRectangle(color, null, new Rect(x, y - 4, 4, 12));
                    }
                    else dc.DrawRectangle(color, null, new Rect(x, y, i == 0 ? 6 : 4, i == 0 ? 6 : 4));
                }
            }
            dc.Pop();
        }
    }

    internal sealed class LiveArcadeMedal : FrameworkElement
    {
        internal double Progress { get; set; }

        protected override void OnRender(DrawingContext dc)
        {
            const int segments = 28;
            var pen = LiveArcadeStyle.Accent(Progress);
            for (int i = 0; i < segments; i++)
            {
                double angle = -Math.PI / 2 + i * Math.PI * 2 / segments;
                double x = Math.Round((ActualWidth / 2 + Math.Cos(angle) * (ActualWidth / 2 - 7) - 3) / 2) * 2;
                double y = Math.Round((ActualHeight / 2 + Math.Sin(angle) * (ActualHeight / 2 - 7) - 3) / 2) * 2;
                dc.DrawRectangle(i < Math.Ceiling(Progress * segments) ? pen : LiveArcadeStyle.Outline, null, new Rect(x, y, 6, 6));
            }
        }
    }
}
