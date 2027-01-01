using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private readonly HashSet<string> typingRecoveryKeys = new HashSet<string>();
        private Grid typingRecoveryLayer;
        private TextBlock recoveryStatus;
        private Path recoveryArc;
        private DispatcherTimer recoveryFrames;
        private double recoveryDeadline, recoveryDuration;

        private int TypingErrorPauseSeconds { get { return library.I("typingErrorPauseSeconds", StudioProfile.DefaultTypingErrorPauseSeconds); } }
        private int TypingErrorPauseMax { get { return library.I("maxTypingErrorPauseSeconds", StudioProfile.MaxTypingErrorPauseSeconds); } }

        private Border durationPicker;
        private Key armedDurationKey;
        private Button armedDurationOption;

        private Button BuildTypingErrorPauseControl()
        {
            var button = TypingControl("", "dumbbell", null, PracticeWhite);
            AutomationProperties.SetAutomationId(button, "TypingErrorPauseControl");
            Action refresh = delegate
            {
                bool review = state.B("isReview");
                int seconds = review ? library.I("typingReviewErrorPauseSeconds") : TypingErrorPauseSeconds;
                string duration = seconds == 0 ? "выкл." : seconds + " с";
                SetTypingControlCaption(button, duration, "dumbbell");
                button.ToolTip = review ? "Обязательная пауза в работе над ошибками · минимум " +
                    library.I("minTypingReviewErrorPauseSeconds") + " с · сейчас " + duration :
                    "Пауза после ошибки · " + duration;
                AutomationProperties.SetName(button, button.ToolTip.ToString());
                button.IsEnabled = !review;
                ToolTipService.SetShowOnDisabled(button, true);
            };
            button.Click += delegate
            {
                if (!active || paused || durationPicker != null) return;
                if (systemTypingCapture != null) systemTypingCapture.Suspend(suppressRepeats: true);
                if (navigationLayer != null) navigationLayer.Suspend();
                paused = true;
                wallpaper.SetMotion(false);
                RefreshTypingPaint();
                pressed.Clear();
                DismissTypingRecovery();
                typingSession.Send("practice-hold", new object[] { "scope", "typing" }, reply =>
                {
                    if (!active || practiceSurface == null) return;
                    if (reply == null || !IsActive)
                    {
                        ShowPracticePause();
                        return;
                    }
                    ShowTypingDurationOptions(refresh);
                });
            };
            refresh();
            return button;
        }

        private void ShowTypingDurationOptions(Action refresh)
        {
            var options = new WrapPanel { MaxWidth = 350 };
            Button selected = null;
            for (int i = 0; i <= TypingErrorPauseMax; i++)
            {
                int seconds = i;
                var choice = ActionButton(i == 0 ? "Выключить" : i + " с", delegate
                {
                    if (typingSession.HasPending("settings")) return;
                    typingSession.Send("settings", new object[] { "typingErrorPauseSeconds", seconds }, reply =>
                    {
                        if (reply != null && reply.Value.Exists && reply.Notice.Length == 0) library = reply.Value;
                        refresh();
                        CloseDurationPicker();
                    });
                });
                choice.Margin = new Thickness(3);
                AutomationProperties.SetAutomationId(choice, "TypingDuration-" + i);
                if (i == TypingErrorPauseSeconds) { choice.BorderBrush = ReferenceAccent; selected = choice; }
                options.Children.Add(choice);
            }
            var content = Stack();
            content.Children.Add(ReferenceLabel("Пауза после ошибки", 20, ReferenceText, true));
            content.Children.Add(options);
            var cancel = ActionButton("Отмена", CloseDurationPicker);
            cancel.HorizontalAlignment = HorizontalAlignment.Right;
            content.Children.Add(cancel);
            var sheet = ArcadeCardPanel(content, new Thickness(18));
            sheet.HorizontalAlignment = HorizontalAlignment.Center;
            sheet.VerticalAlignment = VerticalAlignment.Center;
            durationPicker = new Border { Background = PauseWash, Child = sheet };
            System.Windows.Input.KeyboardNavigation.SetTabNavigation(durationPicker, System.Windows.Input.KeyboardNavigationMode.Cycle);
            practiceBody.IsEnabled = false;
            practiceSurface.Children.Add(durationPicker);
            (selected ?? cancel).Focus();
        }

        private void CloseDurationPicker()
        {
            if (durationPicker == null) return;
            DismissDurationPicker();
            practiceBody.IsEnabled = true;
            TogglePause();
        }

        private void DismissDurationPicker()
        {
            if (durationPicker == null) return;
            practiceSurface.Children.Remove(durationPicker);
            durationPicker = null;
            armedDurationKey = Key.None;
            armedDurationOption = null;
        }

        private void RouteDurationPickerKey(KeyEventArgs e, Key input, bool down)
        {
            if (input != Key.Enter && input != Key.Space && input != Key.Escape) return;
            e.Handled = true;
            if (down)
            {
                if (e.IsRepeat || Keyboard.Modifiers != ModifierKeys.None) return;
                armedDurationKey = input;
                armedDurationOption = Keyboard.FocusedElement as Button;
                return;
            }
            if (input != armedDurationKey) return;
            var option = armedDurationOption;
            armedDurationKey = Key.None;
            armedDurationOption = null;
            if (Keyboard.Modifiers != ModifierKeys.None) return;
            if (input == Key.Escape) CloseDurationPicker();
            else if (option != null && Keyboard.FocusedElement == option)
                option.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }

        private void SaveTypingErrorPause(int seconds)
        {
            var updated = Request("settings", "typingErrorPauseSeconds", seconds);
            if (updated.Exists && string.IsNullOrWhiteSpace(engine.Notice)) library = updated;
        }

        private bool InTypingRecovery { get { return page == TypingPage && !paused && state.D("errorPause").Exists &&
            !state.D("errorPause").B("awaitingCorrect"); } }
        private bool TypingRecoveryCounting { get { return MonotonicMilliseconds < recoveryDeadline; } }
        private static double MonotonicMilliseconds { get { return 1000d * Stopwatch.GetTimestamp() / Stopwatch.Frequency; } }

        private void UpdateTypingRecovery()
        {
            if (!InTypingRecovery || practiceSurface == null)
            {
                DismissTypingRecovery();
                return;
            }
            double deadline = MonotonicMilliseconds + state.D("errorPause").I("remainingMs");
            if (typingRecoveryLayer == null)
            {
                recoveryDeadline = deadline;
                recoveryDuration = Math.Max(1, state.D("errorPause").I("durationMs", state.D("errorPause").I("remainingMs")));
                typingRecoveryKeys.UnionWith(pressed);
                if (lastTypedKey.Length != 0) typingRecoveryKeys.Add(lastTypedKey);
                pressed.Clear();
                typingSuppressText = false;
                BuildTypingRecovery();
            }
            else recoveryDeadline = Math.Min(recoveryDeadline, deadline);
            UpdateRecoveryCountdown();
            if (TypingRecoveryCounting) recoveryFrames.Start();
        }

        private void BuildTypingRecovery()
        {
            typingRecoveryLayer = new Grid { Background = PauseWash, Focusable = true };
            AutomationProperties.SetAutomationId(typingRecoveryLayer, "TypingErrorPause");
            AutomationProperties.SetName(typingRecoveryLayer, "Пауза после ошибки");
            recoveryStatus = ReferenceLabel("", 30, ReferenceText, true);
            recoveryStatus.TextAlignment = TextAlignment.Center;
            recoveryStatus.HorizontalAlignment = HorizontalAlignment.Center;
            recoveryStatus.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetAutomationId(recoveryStatus, "TypingRecoveryCountdown");
            AutomationProperties.SetLiveSetting(recoveryStatus, AutomationLiveSetting.Polite);
            bool mixup = navigationView != null && state.D("navigationStats").B("lastMixup");
            var title = ReferenceLabel(mixup ? (state.S("expected").StartsWith("Shift+", StringComparison.Ordinal) ? "Пропущен Shift" : "Shift  ↔  Ctrl") : "Пауза после ошибки", 25,
                mixup ? LiveArcadeStyle.ErrorRed : ReferenceText, true);
            title.TextAlignment = TextAlignment.Center;
            AutomationProperties.SetAutomationId(title, "TypingRecoveryTitle");
            var ring = new Grid { Width = 92, Height = 92, Margin = new Thickness(0, 16, 0, 14),
                HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false };
            recoveryArc = new Path { Stroke = ReferenceAccent, StrokeThickness = 6,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            AutomationProperties.SetAutomationId(recoveryArc, "TypingRecoveryRing");
            ring.Children.Add(recoveryArc);
            ring.Children.Add(recoveryStatus);
            var hint = ReferenceLabel("Затем введите правильный символ", 13, ReferenceMuted, false);
            hint.TextAlignment = TextAlignment.Center;
            var content = Stack();
            content.Children.Add(title);
            content.Children.Add(ring);
            if (navigationView == null) content.Children.Add(hint);
            var panel = ReferenceLessonPanel(content, new Thickness(20), 15);
            panel.Width = 320;
            panel.HorizontalAlignment = HorizontalAlignment.Center;
            panel.VerticalAlignment = VerticalAlignment.Center;
            typingRecoveryLayer.Children.Add(panel);
            practiceBody.IsEnabled = false;
            practiceSurface.Children.Add(typingRecoveryLayer);
            typingRecoveryLayer.Focus();
            if (recoveryFrames == null)
            {
                recoveryFrames = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
                recoveryFrames.Tick += delegate { UpdateRecoveryCountdown(); };
            }
        }

        private void UpdateRecoveryCountdown()
        {
            if (typingRecoveryLayer == null) return;
            int seconds = (int)Math.Ceiling(Math.Max(0, recoveryDeadline - MonotonicMilliseconds) / 1000);
            string caption = seconds.ToString();
            double fraction = Math.Max(0, Math.Min(1, (recoveryDeadline - MonotonicMilliseconds) / recoveryDuration));
            AutomationProperties.SetItemStatus(recoveryArc, ((int)Math.Round(fraction * 100)).ToString() + "%");
            AutomationProperties.SetItemStatus(recoveryStatus, ((int)Math.Round(fraction * 100)).ToString() + "%");
            if (fraction <= 0) recoveryArc.Data = Geometry.Empty;
            else
            {
                double angle = Math.Min(.999999, fraction) * 2 * Math.PI - Math.PI / 2;
                var figure = new PathFigure { StartPoint = new Point(46, 7) };
                figure.Segments.Add(new ArcSegment(new Point(46 + 39 * Math.Cos(angle), 46 + 39 * Math.Sin(angle)),
                    new Size(39, 39), 0, fraction > .5, SweepDirection.Clockwise, true));
                recoveryArc.Data = new PathGeometry(new[] { figure });
            }
            if (recoveryStatus.Text != caption)
            {
                recoveryStatus.Text = caption;
                AutomationProperties.SetName(recoveryStatus, "Осталось " + caption + " с." +
                    (navigationView == null ? " Затем введите правильный символ." : ""));
                var peer = UIElementAutomationPeer.FromElement(recoveryStatus);
                if (peer != null) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
            if (seconds == 0) recoveryFrames.Stop();
        }

        private void DismissTypingRecovery()
        {
            if (typingRecoveryLayer == null) return;
            recoveryFrames.Stop();
            practiceSurface.Children.Remove(typingRecoveryLayer);
            typingRecoveryLayer = null;
            recoveryStatus = null;
            recoveryArc = null;
            if (!paused && active)
            {
                practiceBody.IsEnabled = true;
                practiceBody.Focus();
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
            if (!repeat && down && unmodified && key == "Esc") PauseSession();
            else if (!repeat && down && unmodified && key == EndKey() && !IsPracticeExam) FinishSession();
            if (down) typingRecoveryKeys.Add(key);
            return true;
        }
    }
}
