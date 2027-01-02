using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        // Keep the disabled lesson in place so the exact same tape, position and
        // hint controls are restored after a pause.
        private static readonly Brush PauseWash = LivePalette.Paint("#E830353A", "#E8A7B0B2");
        private Grid practiceSurface, practicePause;
        private Grid focusPauseSession;
        private TextBlock labPauseNotice;
        private IntPtr layoutBeforeDeactivation;
        private bool sawLayoutPicker;
        private readonly System.Diagnostics.Stopwatch focusLossTime = new System.Diagnostics.Stopwatch();

        private static bool WindowsKeyHeld()
        {
            return ((Native.GetAsyncKeyState(0x5b) | Native.GetAsyncKeyState(0x5c)) & 0x8000) != 0;
        }

        private static bool NativeLayoutPickerVisible()
        {
            return Native.ClassName(Native.GetForegroundWindow()) == "Shell_InputSwitchTopLevelWindow";
        }

        private bool WindowsOwnsGesture(string key)
        {
            if (labActive || systemTypingCapture != null) return false;
            if (page == HotkeysPage && !LayoutStep && state.B("ownsSuper")) return false;
            if (page == TypingPage && (TypingWantsPhysical("LSuper") || TypingWantsPhysical("RSuper"))) return false;
            // Ordinary practice does not own Win. Its release can go to the input
            // picker, so forwarding its prefix could leave the lesson holding Win.
            return key == "LSuper" || key == "RSuper" || WindowsKeyHeld() ||
                (Keyboard.Modifiers & ModifierKeys.Windows) != 0;
        }

        private void PauseOnDeactivation()
        {
            if (labActive) { labDecisionArmedButton = null; PauseLab(); return; }
            if (durationPicker != null)
            {
                // The picker already froze the attempt. Transfer it directly to the
                // pause view so returning to the window cannot restart the clock.
                DismissDurationPicker();
                ShowPracticePause();
                return;
            }
            if (!active || paused || (page == HotkeysPage && LayoutStep)) return;
            if (systemTypingCapture != null) { PauseSession(); return; }
            // The Windows input picker may temporarily take the foreground. Stop the
            // clock and reset physical keys immediately, then classify the focus change.
            layoutBeforeDeactivation = KeyboardLayout(0);
            sawLayoutPicker = NativeLayoutPickerVisible() ||
                (WindowsKeyHeld() && (Native.GetAsyncKeyState(0x20) & 0x8000) != 0);
            focusLossTime.Restart();
            if (page == TypingPage)
            {
                focusPauseSession = practiceSurface;
                paused = true;
                pressed.Clear();
                typingSuppressText = false;
                typingSession.Send("practice-hold", new object[] { "scope", "typing" }, reply =>
                {
                    if (reply == null && focusPauseSession != null) PauseSession();
                });
                return;
            }
            if (!Request("practice-hold", "scope", "shortcuts").Exists)
            {
                PauseSession();
                return;
            }
            focusPauseSession = practiceSurface;
            paused = true;
            pressed.Clear();
            typingSuppressText = false;
        }

        private void ResolveFocusPause(bool returning)
        {
            if (focusPauseSession == null) return;
            if (active && paused && focusPauseSession == practiceSurface)
            {
                bool pickerVisible = NativeLayoutPickerVisible();
                sawLayoutPicker |= pickerVisible;
                if (!returning && (pickerVisible || WindowsKeyHeld() ||
                    focusLossTime.ElapsedMilliseconds < 450)) return;
                bool switched = returning && (sawLayoutPicker || KeyboardLayout(0) != layoutBeforeDeactivation);
                if (switched)
                {
                    TogglePause();
                    if (page == TypingPage) { focusPauseSession = null; return; }
                }
                if (paused) PauseSession();
            }
            focusPauseSession = null;
        }
        private FrameworkElement practiceBody;
        private Button practiceResume, practiceRestart, practiceFinish, armedPauseAction;
        private Key armedPauseKey;

        private static Button PauseAction(string title, Action action, string id, bool primary = false, bool quiet = false)
        {
            var button = ReferenceButton(action, 8);
            button.Content = ReferenceLabel(title, 14, primary ? PrimaryInk : ReferenceText, primary);
            button.Padding = new Thickness(10, 3, 10, 3);
            button.MinHeight = primary || quiet ? 39 : 29;
            button.Background = primary ? PrimaryFill : quiet ? ReferenceField : Brushes.Transparent;
            button.BorderBrush = primary ? PrimaryFill : quiet ? ReferenceEdge : Brushes.Transparent;
            if (quiet) button.Margin = new Thickness(0, 7, 0, 0);
            if (primary && id == "LabPauseContinue") button.ToolTip = "Продолжить · Пробел";
            AutomationProperties.SetAutomationId(button, id);
            AutomationProperties.SetName(button, title);
            return button;
        }

        private static Border BuildPausePanel(string titleText, string titleId, string hintText, Button resume, TextBlock notice, FrameworkElement extra,
                                              params Button[] secondary)
        {
            var content = Stack();
            KeyboardNavigation.SetTabNavigation(content, KeyboardNavigationMode.Cycle);
            var title = ReferenceLabel(titleText, 25, ReferenceText, true);
            title.TextAlignment = TextAlignment.Center;
            AutomationProperties.SetAutomationId(title, titleId);
            content.Children.Add(title);
            var hint = ReferenceLabel(hintText, 13, ReferenceMuted, false);
            hint.TextAlignment = TextAlignment.Center;
            hint.Margin = new Thickness(0, 3, 0, 13);
            content.Children.Add(hint);
            if (notice != null) content.Children.Add(notice);
            content.Children.Add(resume);
            if (extra != null) content.Children.Add(extra);
            if (secondary.Length != 0)
            {
                var actions = Stack(true);
                actions.Margin = new Thickness(0, 10, 0, 0);
                actions.HorizontalAlignment = HorizontalAlignment.Center;
                foreach (var button in secondary) actions.Children.Add(button);
                content.Children.Add(actions);
            }
            var panel = ReferenceLessonPanel(content, new Thickness(20), 15);
            panel.Width = 360;
            panel.HorizontalAlignment = HorizontalAlignment.Center;
            panel.VerticalAlignment = VerticalAlignment.Center;
            return panel;
        }

        private FrameworkElement BuildLabPause(FrameworkElement backdrop)
        {
            var overlay = new Grid { Background = Night };
            if (backdrop != null)
            {
                backdrop.IsHitTestVisible = false;
                backdrop.IsEnabled = false;
                overlay.Children.Add(backdrop);
            }
            overlay.Children.Add(new Border { Background = PauseWash });
            labPauseNotice = ReferenceLabel("", 13, ReferenceMuted, false);
            labPauseNotice.Visibility = Visibility.Collapsed;
            labPauseNotice.Margin = new Thickness(0, 0, 0, 10);
            var resume = PauseAction("Продолжить", ResumeLab, "LabPauseContinue", true);
            var back = PauseAction(LabBackTitle, BackFromLab, "LabPauseBack");
            var restart = PauseAction("Начать сначала", RestartLab, "LabPauseRestart");
            var finish = PauseAction("Завершить", FinishLab, "LabPauseFinish");
            var retryStep = PauseAction("Повторить шаг", delegate { RetryLabStep(resume); }, "LabPauseRetryStep", quiet: true);
            retryStep.ToolTip = "Вернуться к началу текущего шага. Пройденные шаги сохранятся.";
            retryStep.Visibility = state.B("canRetryStep") ? Visibility.Visible : Visibility.Collapsed;
            var extra = Stack();
            extra.Children.Add(retryStep);
            Button archive = null;
            archive = PauseAction("Архив · 1987", delegate {
                OpenLiveAircheckFromPause(archive, delegate { return labActive && paused && ReferenceEquals(center.Content, overlay); });
            }, "LabPauseArchive", quiet: true);
            extra.Children.Add(archive);
            var panel = BuildPausePanel("Пауза", "LabPauseResult", "Пробел — продолжить  ·  Esc — " + LabBackTitle.ToLowerInvariant(),
                resume, labPauseNotice, extra, back, restart, finish);
            overlay.Children.Add(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(delegate
            { if (ReferenceEquals(center.Content, overlay)) resume.Focus(); }));
            return overlay;
        }

        private void ShowPracticePause()
        {
            if (practicePause != null || practiceSurface == null) return;
            practiceBody.IsEnabled = false;
            wallpaper.Opacity = .32;
            practicePause = new Grid { Background = PauseWash };
            AutomationProperties.SetAutomationId(practicePause, "PracticePauseSurface");
            practiceResume = PauseAction("Продолжить", TogglePause, "PracticePauseResume", true);
            string back = practiceCatalog == PlanPage ? "В план" : practiceOriginButton == PythonStartId ? "В редактор" : "В каталог";
            practiceRestart = PauseAction("Начать сначала", RestartPausedPractice, "PracticePauseRestart");
            practiceFinish = PauseAction("Завершить", FinishAndReturn, "PracticePauseFinish");
            foreach (var button in new[] { practiceResume, practiceRestart, practiceFinish })
            {
                button.BorderThickness = new Thickness(1);
                button.MinHeight = 39;
                Action<bool> highlight = selected =>
                {
                    button.Background = selected ? PrimaryFill : ReferenceField;
                    button.BorderBrush = selected ? PrimaryFill : ReferenceEdge;
                    ((TextBlock)button.Content).Foreground = selected ? PrimaryInk : ReferenceText;
                };
                highlight(false);
                button.GotKeyboardFocus += delegate { highlight(true); };
                button.LostKeyboardFocus += delegate { highlight(false); };
            }
            practiceRestart.Margin = new Thickness(0, 0, 8, 0);
            practicePause.Children.Add(BuildPausePanel("Пауза", "PracticePauseTitle", "Стрелки — выбор  ·  Enter или пробел — нажать\nEsc — " + back.ToLowerInvariant(),
                practiceResume, null, null, practiceRestart, practiceFinish));
            practiceSurface.Children.Add(practicePause);
            practiceResume.Focus();
        }

        private void RestartPausedPractice()
        {
            if (practicePause == null || !paused || !EnsureMenuEngine()) return;
            if (page == TypingPage && state.B("isReview"))
                StartMistakeReview(typingReviewSource, state.B("requiresSystemCapture"));
            else RepeatStudioPractice();
        }

        private void DismissPracticePause()
        {
            if (practicePause == null) return;
            practiceSurface.Children.Remove(practicePause);
            practicePause = null;
            wallpaper.Opacity = 1;
            armedPauseAction = practiceRestart = practiceFinish = practiceResume = null;
            practiceBody.IsEnabled = true;
            practiceBody.Focus();
        }

        private void HandlePracticePauseKey(KeyEventArgs e, Key input, string key)
        {
            var mods = Keyboard.Modifiers;
            if (input == Key.Tab && (mods == ModifierKeys.None || mods == ModifierKeys.Shift)) return;
            e.Handled = true;
            if (mods != ModifierKeys.None || e.IsRepeat) return;
            if (!typingSaveFailed)
            {
                if (input == Key.Left || input == Key.Right || input == Key.Up || input == Key.Down)
                {
                    var actions = new[] { practiceResume, practiceRestart, practiceFinish };
                    int index = Array.IndexOf(actions, Keyboard.FocusedElement as Button);
                    int delta = input == Key.Left || input == Key.Up ? -1 : 1;
                    actions[index < 0 ? 0 : (index + delta + actions.Length) % actions.Length].Focus();
                    return;
                }
                if (input == Key.Escape) { EndPracticeSession(false); return; }
                if (key == EndKey()) { FinishSession(); return; }
                if (key == PracticePauseAlternate()) { TogglePause(); return; }
            }
            if (input != Key.Enter && input != Key.Space) return;
            var focused = Keyboard.FocusedElement as Button;
            armedPauseAction = focused != null && practicePause.IsAncestorOf(focused) ? focused : practiceResume;
            armedPauseKey = input;
        }
    }
}
