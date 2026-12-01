using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        private static readonly Brush RecoveryWash = LivePalette.Paint("#CC100C19", "#CFD6CCE7");
        private readonly HashSet<string> typingRecoveryKeys = new HashSet<string>();
        private Grid typingRecoveryLayer;
        private TextBlock recoveryStatus;
        private TypingRecoveryGauge recoveryGauge;
        private DispatcherTimer recoveryFrames;
        private double recoveryDeadline;
        private int recoveryDuration;

        private int TypingErrorPauseSeconds { get { return library.I("typingErrorPauseSeconds", StudioProfile.DefaultTypingErrorPauseSeconds); } }
        private int TypingErrorPauseMax { get { return library.I("maxTypingErrorPauseSeconds", StudioProfile.MaxTypingErrorPauseSeconds); } }

        private Button BuildTypingErrorPauseControl()
        {
            var button = ActionButton("", null);
            AutomationProperties.SetAutomationId(button, "TypingErrorPauseControl");
            var menu = StudioMenu(button);
            button.ContextMenu = menu;
            Action refresh = delegate
            {
                int seconds = TypingErrorPauseSeconds;
                string duration = seconds == 0 ? "выкл." : seconds + " с";
                button.Content = "Гантель · " + duration + " ▾";
                button.ToolTip = "Пауза после ошибки · " + duration;
                AutomationProperties.SetName(button, "Гантель. " + button.ToolTip);
            };
            menu.Closed += delegate { if (active && !paused && practiceBody != null) practiceBody.Focus(); };
            button.Click += delegate
            {
                menu.Items.Clear();
                for (int seconds = 0; seconds <= TypingErrorPauseMax; seconds++)
                {
                    int duration = seconds;
                    string label = duration == 0 ? "Выключить паузу" : duration + " с";
                    var item = new MenuItem { Header = label,
                        InputGestureText = duration == TypingErrorPauseSeconds ? "✓" : "" };
                    item.Click += delegate { SaveTypingErrorPause(duration); refresh(); };
                    menu.Items.Add(item);
                }
                menu.IsOpen = true;
            };
            refresh();
            return button;
        }

        private void SaveTypingErrorPause(int seconds)
        {
            var updated = Request("settings", "typingErrorPauseSeconds", seconds);
            if (updated.Exists && string.IsNullOrWhiteSpace(engine.Notice)) library = updated;
        }

        private bool InTypingRecovery { get { return page == TypingPage && !paused && state.D("errorPause").Exists; } }
        private bool TypingRecoveryCounting { get { return InTypingRecovery && MonotonicMilliseconds < recoveryDeadline; } }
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
                pressed.Clear();
                typingSuppressText = false;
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
            AutomationProperties.SetName(typingRecoveryLayer, "Пауза после ошибки. Esc — меню паузы.");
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
            var repeat = ReferenceLabel("Затем введите нужный знак", 13, ReferenceMuted, false);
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
            if (ready)
            {
                recoveryFrames.Stop();
                if (typingRecoveryLayer.Visibility != Visibility.Collapsed)
                {
                    typingRecoveryLayer.Visibility = Visibility.Collapsed;
                    typingRecoveryReady.Visibility = Visibility.Visible;
                    practiceBody.IsEnabled = true;
                    practiceBody.Focus();
                    var readyPeer = UIElementAutomationPeer.FromElement(typingRecoveryReady);
                    if (readyPeer != null) readyPeer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
                }
                return;
            }
            string label = "Осталось " + seconds + " с";
            if (recoveryStatus.Text != label)
            {
                recoveryStatus.Text = label;
                var peer = UIElementAutomationPeer.FromElement(recoveryStatus);
                if (peer != null) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
            bool animate = SystemParameters.ClientAreaAnimation;
            double shown = animate ? remaining : seconds * 1000d;
            double progress = Math.Max(0, 1 - shown / recoveryDuration);
            double lift = animate ? 10 * Math.Pow(Math.Sin(Math.PI * (recoveryDuration - remaining) / 1000), 2) : 0;
            recoveryGauge.Set(progress, lift);
        }

        private void DismissTypingRecovery()
        {
            if (typingRecoveryLayer == null) return;
            recoveryFrames.Stop();
            practiceSurface.Children.Remove(typingRecoveryLayer);
            typingRecoveryLayer = null;
            recoveryStatus = null;
            typingRecoveryReady.Visibility = Visibility.Collapsed;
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
            if (down && SuppressTypingRecoveryRepeat(key, repeat)) return true;
            if (!InTypingRecovery) return false;
            if (!repeat && down && unmodified && key == "Esc") { PauseSession(); return true; }
            if (!repeat && down && unmodified && key == EndKey() && !IsPracticeExam) { FinishSession(); return true; }
            if (!TypingRecoveryCounting) return false;
            if (down) typingRecoveryKeys.Add(key);
            return true;
        }
    }

    internal sealed class TypingRecoveryGauge : FrameworkElement
    {
        private static readonly Brush Track = LivePalette.Paint("#413451", "#E2D9EF");
        private static readonly Brush Plate = LivePalette.Paint("#584273", "#D8C6F0");
        private static readonly Brush End = LivePalette.Paint("#A87FE1", "#7448A6");
        private static readonly Brush Accent = LivePalette.Paint("#D1A5FF", "#6233A0");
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
