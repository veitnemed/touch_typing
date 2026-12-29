using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private bool typingSaveFailed;
        private string paintedTypingLayout;

        // A text action in NavigationFlow can include Shift, key down, text,
        // key up and Shift up. Keep every engine reply in order, but only
        // present the document again if something in the lesson changed.
        private bool ClockOrHeldKeysOnly(TypingPresentation frame)
        {
            Data next = frame.Snapshot;
            if (frame.IsInput && !(frame.Physical && navigationView != null)) return false;
            if (paused || next.B("finished") || next.B("isExam") || next.B("isReview") ||
                state.D("errorPause").Exists || next.D("errorPause").Exists ||
                next.B("running") != state.B("running") ||
                next.B("waitingForInput") != state.B("waitingForInput") ||
                next.I("progressDone") != state.I("progressDone") ||
                next.I("errors") != state.I("errors") || !next.B("correct", true) || !state.B("correct", true) ||
                next.S("wantedLayout") != state.S("wantedLayout") || next.S("expected") != state.S("expected") ||
                next.D("navigationStats").B("lastMixup") != state.D("navigationStats").B("lastMixup") ||
                next.S("trueTypeInput") != state.S("trueTypeInput") ||
                paintedTypingLayout != KnownNativeLessonLayout(KeyboardLayout(0))) return false;
            return true;
        }

        private void PresentTyping(TypingPresentation frame)
        {
            if (!active || page != TypingPage || typingSession.Ending) return;
            if (ClockOrHeldKeysOnly(frame))
            {
                var previous = state;
                state = frame.Snapshot;
                if (!keyboard.AidsHidden && !state.D("held").Same(previous.D("held"))) PaintTyping();
                if (state.I("seconds") != previous.I("seconds"))
                {
                    RenderClock();
                    if (!state.B("progressVisible") && state.I("timeLimit") > 0)
                        lessonProgress.Value = (double)state.I("seconds") / state.I("timeLimit");
                }
                return;
            }
            if (frame.IsInput) RecordWorkoutPaint(frame.Snapshot, WorkoutPaintInput.Typing, frame.BareSpace);
            RenderState(frame.Snapshot, frame.SubmittedLine, frame.PhysicalKey);
        }

        private void ReportTypingTransport(string message, bool lost)
        {
            SetNotice(message);
            if (!lost || !active || page != TypingPage) return;
            ClearPracticeView();
            CompletePracticeResult(Data.Empty, null, false, false);
        }

        private void CloseTypingFromWindow()
        {
            if (typingSession.Ending) return;
            if (typingSaveFailed)
            {
                practiceResume.Focus();
                return;
            }
            string checkpoint = null;
            if (!state.B("isExam"))
            {
                PauseSession();
                if (state.B("canSaveForLater"))
                {
                    var item = library.D("typing").D("savedClassic");
                    string other = library.D("typing").S("otherDraftRevision");
                    bool replace = item.Exists && item.S("id") != state.S("id");
                    string detail = "При следующем запуске откройте «Печать» и выберите «Продолжить».";
                    if (replace)
                        detail = "«Сохранить и закрыть» заменит занятие «" + item.S("title") +
                            "» (" + item.I("done") + "/" + item.I("total") + ").\n" +
                            "«Закрыть без сохранения» оставит прежнюю позицию.";
                    else if (item.Exists)
                        detail = "Без сохранения останется прежняя позиция (" + item.I("done") + "/" +
                            item.I("total") + ").\n" + detail;
                    else if (other.Length > 0)
                        detail = "«Сохранить и закрыть» заменит прежнее занятие, которое не удалось открыть.\n" +
                            "«Закрыть без сохранения» оставит его в профиле.";
                    bool keep = true;
                    if (!ShowStudioDialog("Закрыть тренажёр?", detail, "Сохранить и закрыть", true,
                            "TypingExit", delegate { keep = false; }) || !active) return;
                    if (keep) checkpoint = replace ? item.S("revision") : other;
                }
                else if (!ConfirmActiveClose() || !active) return;
            }
            EndTypingSession(false, true, closeWindow: true, checkpoint: checkpoint);
        }

        private void EndTypingSession(bool showResult, bool returnToOrigin, bool closeWindow = false, bool discard = false,
                                      string checkpoint = null)
        {
            if (typingSession.Starting || typingSession.Ending) return;
            focusPauseSession = null;
            paused = true;
            StopSystemTypingCapture();
            pressed.Clear();
            DismissTypingRecovery();
            DismissDurationPicker();
            if (practiceBody != null) practiceBody.IsEnabled = false;
            if (practicePause != null) practicePause.IsEnabled = false;
            var backdrop = center.Content as FrameworkElement;
            typingSession.Finish(CurrentLayout(), showResult, saved =>
            {
                if (saved == null)
                {
                    ShowTypingSaveFailure(
                        delegate { EndTypingSession(showResult, returnToOrigin, closeWindow, checkpoint: checkpoint); },
                        delegate { EndTypingSession(showResult, returnToOrigin, closeWindow, discard: true); });
                    return;
                }
                ClearPracticeView();
                if (closeWindow)
                {
                    closeAccepted = true;
                    Close();
                }
                else CompletePracticeResult(saved.Value, backdrop, showResult && !discard, returnToOrigin);
            }, discard, checkpoint);
        }

        private void ShowTypingSaveFailure(Action retry, Action discard)
        {
            string detail = notice.Text.Length > 0 ? notice.Text : "Попытка осталась на паузе.";
            SetNotice("");
            DismissPracticePause();
            typingSaveFailed = true;
            practiceBody.IsEnabled = false;
            wallpaper.Opacity = .32;
            practicePause = new Grid { Background = PauseWash };
            AutomationProperties.SetAutomationId(practicePause, "TypingSaveFailure");
            practiceResume = PauseAction("Повторить сохранение", retry, "TypingSaveRetry", true);
            practiceResume.ToolTip = null;
            var leave = PauseAction("Выйти без сохранения", discard, "TypingSaveDiscard");
            var explanation = ReferenceLabel(detail, 13, ReferenceMuted, false);
            explanation.TextWrapping = TextWrapping.Wrap;
            explanation.Margin = new Thickness(0, 0, 0, 12);
            practicePause.Children.Add(BuildPausePanel("Не удалось сохранить занятие", "TypingSaveFailureTitle", "",
                practiceResume, explanation, null, leave));
            practiceSurface.Children.Add(practicePause);
            practiceResume.Focus();
        }
    }
}
