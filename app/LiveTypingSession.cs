namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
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
            if (!state.B("isExam"))
            {
                PauseSession();
                if (!ConfirmActiveClose() || !active) return;
            }
            else
            {
                paused = true;
                StopSystemTypingCapture();
            }
            typingSession.Finish(CurrentLayout(), false, saved =>
            {
                if (saved == null || !saved.Value.Exists || saved.Notice.Length != 0)
                {
                    if (notice.Text.Length == 0) SetNotice("Не удалось завершить занятие. Оно осталось на паузе.");
                    if (active) ShowPracticePause();
                    ShowStudioDialog("Ошибка завершения", notice.Text, "Хорошо", false);
                    return;
                }
                ClearPracticeView();
                closeAccepted = true;
                Close();
            });
        }
    }
}
