using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private bool typingSaveFailed;

        private void PresentTyping(TypingPresentation frame)
        {
            if (!active || page != TypingPage || typingSession.Ending) return;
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
