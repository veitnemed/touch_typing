using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private static readonly Brush RecoveryWash = LivePalette.Paint("#CC0D171E", "#CFB5C5C1");
        private readonly HashSet<string> typingRecoveryKeys = new HashSet<string>();
        private Grid typingRecoveryLayer;
        private TextBlock recoveryStatus;
        private Border recoverySpaceCap;
        private TypingRecoveryGauge recoveryGauge;
        private DispatcherTimer recoveryFrames;
        private double recoveryDeadline;
        private int recoveryDuration;

        private bool InTypingRecovery { get { return page == TypingPage && !paused && state.D("errorPause").Exists; } }
        private static double MonotonicMilliseconds { get { return 1000d * Stopwatch.GetTimestamp() / Stopwatch.Frequency; } }

        private void UpdateTypingRecovery()
        {
            if (!InTypingRecovery || practiceSurface == null)
            {
                DismissTypingRecovery();
                return;
            }
            var recovery = state.D("errorPause");
            double deadline = MonotonicMilliseconds + recovery.I("remainingMs");
            recoveryDuration = recovery.I("durationMs");
            if (typingRecoveryLayer == null)
            {
                recoveryDeadline = deadline;
                typingRecoveryKeys.UnionWith(pressed);
                if (lastTypedKey.Length != 0) typingRecoveryKeys.Add(lastTypedKey);
                BuildTypingRecovery();
            }
            else recoveryDeadline = Math.Min(recoveryDeadline, deadline);
            PaintTypingRecovery();
            if (recoveryDeadline > MonotonicMilliseconds) recoveryFrames.Start();
        }

        private void BuildTypingRecovery()
        {
            typingRecoveryLayer = new Grid { Background = RecoveryWash, Focusable = true };
            AutomationProperties.SetAutomationId(typingRecoveryLayer, "TypingErrorPause");
            AutomationProperties.SetName(typingRecoveryLayer, "Пауза после ошибки. Пробел — повторить знак. Esc — меню паузы.");
            var content = Stack();
            var title = ReferenceLabel("Пауза после ошибки", 22, ReferenceText, true);
            title.HorizontalAlignment = HorizontalAlignment.Center;
            content.Children.Add(title);
            recoveryGauge = new TypingRecoveryGauge { Margin = new Thickness(0, 11, 0, 11) };
            content.Children.Add(recoveryGauge);
            recoveryStatus = ReferenceLabel("", 16, ReferenceMuted, true);
            recoveryStatus.HorizontalAlignment = HorizontalAlignment.Center;
            AutomationProperties.SetAutomationId(recoveryStatus, "TypingRecoveryCountdown");
            AutomationProperties.SetLiveSetting(recoveryStatus, AutomationLiveSetting.Polite);
            content.Children.Add(recoveryStatus);

            var resume = Stack(true);
            resume.HorizontalAlignment = HorizontalAlignment.Center;
            resume.Margin = new Thickness(0, 12, 0, 10);
            recoverySpaceCap = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(0, 0, 8, 0),
                Child = ReferenceLabel("Пробел", 13, ReferenceText, true) };
            resume.Children.Add(recoverySpaceCap);
            var repeat = ReferenceLabel("повторить знак", 13, ReferenceMuted, false);
            repeat.VerticalAlignment = VerticalAlignment.Center;
            resume.Children.Add(repeat);
            content.Children.Add(resume);
            var escape = ReferenceLabel("Esc — меню паузы", 12, ReferenceMuted, false);
            escape.HorizontalAlignment = HorizontalAlignment.Center;
            content.Children.Add(escape);

            var panel = ReferenceLessonPanel(content, new Thickness(26, 20, 26, 20), 15);
            panel.Width = 306;
            panel.HorizontalAlignment = HorizontalAlignment.Center;
            panel.VerticalAlignment = VerticalAlignment.Center;
            typingRecoveryLayer.Children.Add(panel);
            practiceBody.IsEnabled = false;
            practiceSurface.Children.Add(typingRecoveryLayer);
            typingRecoveryLayer.Focus();
            if (recoveryFrames == null)
            {
                recoveryFrames = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(32) };
                recoveryFrames.Tick += delegate { PaintTypingRecovery(); };
            }
        }

        private void PaintTypingRecovery()
        {
            if (typingRecoveryLayer == null) return;
            double remaining = Math.Max(0, recoveryDeadline - MonotonicMilliseconds);
            int seconds = (int)Math.Ceiling(remaining / 1000);
            bool ready = seconds == 0;
            if (ready) recoveryFrames.Stop();
            string label = ready ? "Можно продолжать" : "Осталось " + seconds + " с";
            if (recoveryStatus.Text != label)
            {
                recoveryStatus.Text = label;
                recoveryStatus.Foreground = ready ? ReferenceAccent : ReferenceMuted;
                recoverySpaceCap.Background = ready ? LivePalette.Paint("#335A51", "#C0EADB") :
                    LivePalette.Paint("#2A3945", "#E9EEEB");
                recoverySpaceCap.BorderBrush = ready ? LivePalette.Paint("#609784", "#7DB7A6") : Edge;
                var peer = UIElementAutomationPeer.FromElement(recoveryStatus);
                if (peer != null) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
            bool animate = SystemParameters.ClientAreaAnimation;
            double shown = animate ? remaining : seconds * 1000d;
            double progress = Math.Max(0, 1 - shown / recoveryDuration);
            double lift = animate && !ready ? 10 * Math.Pow(Math.Sin(Math.PI * (recoveryDuration - remaining) / 1000), 2) : 0;
            recoveryGauge.Set(progress, lift);
        }

        private void DismissTypingRecovery()
        {
            if (typingRecoveryLayer == null) return;
            recoveryFrames.Stop();
            practiceSurface.Children.Remove(typingRecoveryLayer);
            typingRecoveryLayer = null;
            recoveryStatus = null;
            recoverySpaceCap = null;
            recoveryGauge = null;
            if (!paused)
            {
                practiceBody.IsEnabled = true;
                if (active) practiceBody.Focus();
            }
        }

        private bool SuppressTypingRecoveryRepeat(string key, bool repeat)
        {
            if (repeat) return typingRecoveryKeys.Contains(key);
            typingRecoveryKeys.Remove(key);
            return false;
        }

        private bool HandleTypingRecoveryKey(string key, bool down, bool repeat, bool unmodified)
        {
            if (!down) typingRecoveryKeys.Remove(key);
            if (!InTypingRecovery) return down && SuppressTypingRecoveryRepeat(key, repeat);
            if (down) typingRecoveryKeys.Add(key);
            if (!repeat && down && unmodified && key == "Esc") PauseSession();
            else if (!repeat && down && unmodified && key == EndKey() && !IsPracticeExam) FinishSession();
            else if (!repeat && key == "Space")
            {
                var next = Request("typing-recovery-space", "pressed", down, "unmodified", unmodified, "layout", CurrentLayout());
                if (next.Exists)
                {
                    if (!next.D("errorPause").Exists) { pressed.Clear(); typingSuppressText = false; }
                    RenderState(next);
                }
            }
            return true;
        }
    }

    internal sealed class TypingRecoveryGauge : FrameworkElement
    {
        private static readonly Brush Track = LivePalette.Paint("#35434B", "#DBE5E0");
        private static readonly Brush Plate = LivePalette.Paint("#293E40", "#D5E5DE");
        private static readonly Brush End = LivePalette.Paint("#73BDA9", "#376557");
        private static readonly Brush Accent = LivePalette.Paint("#89E3CA", "#2B6E5B");
        private double progress, lift;

        internal TypingRecoveryGauge()
        {
            Width = Height = 104;
            HorizontalAlignment = HorizontalAlignment.Center;
        }

        internal void Set(double value, double raised)
        {
            if (progress == value && lift == raised) return;
            progress = value;
            lift = raised;
            InvalidateVisual();
        }

        private static Pen RoundPen(Brush brush, double width)
        { return new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; }

        protected override void OnRender(DrawingContext dc)
        {
            var center = new Point(RenderSize.Width / 2, RenderSize.Height / 2);
            const double radius = 47;
            dc.DrawEllipse(null, new Pen(Track, 3), center, radius, radius);
            var accent = RoundPen(Accent, 3);
            if (progress == 1) dc.DrawEllipse(null, accent, center, radius, radius);
            else if (progress > 0)
            {
                double angle = Math.PI * 2 * progress;
                var arc = new StreamGeometry();
                using (var path = arc.Open())
                {
                    path.BeginFigure(new Point(center.X, center.Y - radius), false, false);
                    path.ArcTo(new Point(center.X + Math.Sin(angle) * radius, center.Y - Math.Cos(angle) * radius),
                        new Size(radius, radius), 0, progress > .5, SweepDirection.Clockwise, true, false);
                }
                arc.Freeze();
                dc.DrawGeometry(null, accent, arc);
            }
            double x = center.X, y = center.Y - lift;
            dc.DrawLine(RoundPen(Accent, 6), new Point(x - 20, y), new Point(x + 20, y));
            dc.DrawLine(RoundPen(Plate, 6), new Point(x - 26, y - 6), new Point(x - 26, y + 6));
            dc.DrawLine(RoundPen(Plate, 6), new Point(x + 26, y - 6), new Point(x + 26, y + 6));
            var end = RoundPen(progress == 1 ? Accent : End, 9);
            dc.DrawLine(end, new Point(x - 18, y - 10), new Point(x - 18, y + 10));
            dc.DrawLine(end, new Point(x + 18, y - 10), new Point(x + 18, y + 10));
        }
    }
}
