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
            if (!state.B("isExam"))
            {
                PauseSession();
                if (!ConfirmActiveClose() || !active) return;
            }
            EndTypingSession(false, true, closeWindow: true);
        }

        private void EndTypingSession(bool showResult, bool returnToOrigin, bool closeWindow = false, bool discard = false)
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
                        delegate { EndTypingSession(showResult, returnToOrigin, closeWindow); },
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
            }, discard);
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
            practiceResume.ToolTip = "Повторить сохранение · Пробел";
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
