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
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private readonly HashSet<string> typingRecoveryKeys = new HashSet<string>();
        private ContentControl typingRecoveryAnchor;
        private FrameworkElement typingRecoveryLayer;
        private LiveArcadeRail recoveryRail;
        private TextBlock recoveryStatus;
        private TypingRecoveryGauge recoveryGauge;
        private DispatcherTimer recoveryFrames;
        private double recoveryDeadline;
        private int recoveryDuration;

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
                string duration = review ? Math.Max(2, TypingErrorPauseSeconds) + " с" :
                    TypingErrorPauseSeconds == 0 ? "выкл." : TypingErrorPauseSeconds + " с";
                SetTypingControlCaption(button, duration, "dumbbell");
                button.ToolTip = review ? "Обязательная пауза в работе над ошибками · минимум 2 с · сейчас " + duration :
                    "Пауза после ошибки · " + duration;
                AutomationProperties.SetName(button, button.ToolTip.ToString());
                button.IsEnabled = !review;
                ToolTipService.SetShowOnDisabled(button, true);
            };
            button.Click += delegate
            {
                if (!active || paused || durationPicker != null) return;
                if (!Request("practice-hold", "scope", "typing").Exists) return;
                if (systemTypingCapture != null) systemTypingCapture.Suspend(suppressRepeats: true);
                paused = true;
                pressed.Clear();
                DismissTypingRecovery();
                var options = new WrapPanel { MaxWidth = 350 };
                Button selected = null;
                for (int i = 0; i <= TypingErrorPauseMax; i++)
                {
                    int seconds = i;
                    var choice = ActionButton(i == 0 ? "Выключить" : i + " с", delegate
                    {
                        SaveTypingErrorPause(seconds);
                        refresh();
                        CloseDurationPicker();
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
                durationPicker = new Border { Background = PauseWash, Child = new Border
                {
                    Child = content, Padding = new Thickness(18), CornerRadius = new CornerRadius(8),
                    Background = ReferencePanel, BorderBrush = ReferenceAccent, BorderThickness = new Thickness(1),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }};
                System.Windows.Input.KeyboardNavigation.SetTabNavigation(durationPicker, System.Windows.Input.KeyboardNavigationMode.Cycle);
                practiceBody.IsEnabled = false;
                practiceSurface.Children.Add(durationPicker);
                (selected ?? cancel).Focus();
            };
            refresh();
            return button;
        }

        private void CloseDurationPicker()
        {
            if (durationPicker == null) return;
            DismissDurationPicker();
            practiceBody.IsEnabled = true;
            TogglePause();
            if (paused) ShowPracticePause();
            else practiceBody.Focus();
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

        private bool InTypingRecovery { get { return page == TypingPage && !paused && state.D("errorPause").Exists; } }
        private bool TypingRecoveryCounting { get { return InTypingRecovery && MonotonicMilliseconds < recoveryDeadline; } }
        private static double MonotonicMilliseconds { get { return 1000d * Stopwatch.GetTimestamp() / Stopwatch.Frequency; } }

        private void UpdateTypingRecovery()
        {
            if (!InTypingRecovery || typingRecoveryAnchor == null)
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
            var row = new Grid { Focusable = true, Height = 28, Background = LiveArcadeStyle.Backdrop() };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            typingRecoveryLayer = row;
            AutomationProperties.SetAutomationId(row, "TypingErrorPause");
            AutomationProperties.SetName(row, "Усложнение после ошибки. Esc — меню паузы.");
            recoveryGauge = new TypingRecoveryGauge();
            row.Children.Add(new Viewbox { Child = recoveryGauge, Stretch = Stretch.Uniform });

            var copy = Stack();
            copy.VerticalAlignment = VerticalAlignment.Center;
            copy.Margin = new Thickness(10, 0, 10, 0);
            copy.Children.Add(ReferenceLabel("Усложнение · повторите через", 13, ReferenceMuted, false));
            Grid.SetColumn(copy, 1);
            row.Children.Add(copy);

            var countdown = Stack();
            countdown.VerticalAlignment = VerticalAlignment.Center;
            recoveryStatus = ReferenceLabel("", 15, LiveArcadeStyle.Amber, true);
            recoveryStatus.FontFamily = LiveArcadeStyle.Mono;
            recoveryStatus.TextAlignment = TextAlignment.Center;
            AutomationProperties.SetAutomationId(recoveryStatus, "TypingRecoveryCountdown");
            AutomationProperties.SetLiveSetting(recoveryStatus, AutomationLiveSetting.Polite);
            countdown.Children.Add(recoveryStatus);
            recoveryRail = new LiveArcadeRail { Tint = LiveArcadeStyle.Amber, Height = 4,
                Segments = Math.Max(1, recoveryDuration / 1000), Margin = new Thickness(9, 3, 9, 0) };
            countdown.Children.Add(recoveryRail);
            Grid.SetColumn(countdown, 2);
            row.Children.Add(countdown);
            typingRecoveryAnchor.Content = row;
            typingRecoveryAnchor.Visibility = Visibility.Visible;
            row.Focus();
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
                    typingRecoveryAnchor.Visibility = Visibility.Collapsed;
                    typingRecoveryReady.Visibility = Visibility.Visible;
                    practiceBody.Focus();
                    var readyPeer = UIElementAutomationPeer.FromElement(typingRecoveryReady);
                    if (readyPeer != null) readyPeer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
                }
                return;
            }
            string number = seconds.ToString();
            if (recoveryStatus.Text != number)
            {
                recoveryStatus.Text = number;
                AutomationProperties.SetName(recoveryStatus, "Осталось " + seconds + " с");
                var peer = UIElementAutomationPeer.FromElement(recoveryStatus);
                if (peer != null) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
            bool animate = LiveArcadeStyle.AnimationEnabled;
            double remainingFraction = Math.Min(1, (animate ? remaining : seconds * 1000d) / Math.Max(1, recoveryDuration));
            if (recoveryRail.Progress != remainingFraction)
            {
                recoveryRail.Progress = remainingFraction;
                recoveryRail.InvalidateVisual();
            }
            double elapsed = (recoveryDuration - remaining) / 1000;
            recoveryGauge.Set(animate ? elapsed : 0, animate);
        }

        private void DismissTypingRecovery()
        {
            if (typingRecoveryLayer == null) return;
            recoveryFrames.Stop();
            typingRecoveryAnchor.Content = null;
            typingRecoveryAnchor.Visibility = Visibility.Collapsed;
            typingRecoveryLayer = null;
            recoveryStatus = null;
            typingRecoveryReady.Visibility = Visibility.Collapsed;
            recoveryGauge = null;
            recoveryRail = null;
            if (!paused && active) practiceBody.Focus();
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
        private static readonly Brush LightFacet = LivePalette.Paint("#FFF2BE", "#815015");
        private static readonly Brush DarkFacet = LivePalette.Paint("#B97636", "#AE6A24");
        private static readonly string[] Crystal =
        {
            ".......hh.", ".....hhhhd", "....haaadd", "...haaaadd",
            "..haaaad..", ".haaaad...", ".haaad....", "..aad.....",
            "..ad......"
        };
        private int frame;
        private bool moving;

        internal TypingRecoveryGauge()
        {
            Width = 62;
            Height = 58;
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Center;
            IsHitTestVisible = false;
        }

        internal void Set(double elapsed, bool animated)
        {
            int next = animated ? Math.Max(0, (int)Math.Floor(elapsed * 12)) : 0;
            if (frame == next && moving == animated) return;
            frame = next;
            moving = animated;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            const int pixel = 4;
            int lift = moving ? (int)Math.Round(Math.Sin(frame * .37) * 3) : 0;
            int left = (int)Math.Round((ActualWidth - Crystal[0].Length * pixel) / 2);
            int top = (int)Math.Round((ActualHeight - Crystal.Length * pixel) / 2) + lift;
            var gold = SystemParameters.HighContrast ? SystemColors.HighlightBrush : LiveArcadeStyle.Amber;
            for (int y = 0; y < Crystal.Length; y++)
                for (int x = 0; x < Crystal[y].Length; x++)
                {
                    char facet = Crystal[y][x];
                    if (facet == '.') continue;
                    Brush tint = SystemParameters.HighContrast || facet == 'a' ? gold : facet == 'h' ? LightFacet : DarkFacet;
                    dc.DrawRectangle(tint, null, new Rect(left + x * pixel, top + y * pixel, pixel, pixel));
                }
            if (!moving) return;
            for (int i = 0; i < 4; i++)
            {
                int pulse = (frame + i * 3) % 10;
                dc.PushOpacity(.65 * (1 - pulse / 10.0));
                dc.DrawRectangle(gold, null, new Rect(3 + 15 * i, 49 - pulse * 2, 4, 4));
                dc.Pop();
            }
        }
    }
}
