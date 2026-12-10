using System;
using System.Windows;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private readonly PracticeInputPresentation practiceInput;

        private void ReportPracticeInputFailure(string problem, bool disconnected)
        {
            if (disconnected)
            {
                practiceInput.Reset();
                if (labActive && !paused)
                {
                    StopLabCapture();
                    timer.Stop();
                    pressed.Clear();
                    paused = true;
                    wallpaper.SetMotion(false);
                    RefreshTypingPaint();
                    pausedLabView = center.Content as FrameworkElement;
                    center.Content = null;
                    center.Content = BuildLabPause(pausedLabView);
                }
                else if (active && page == HotkeysPage && !paused)
                {
                    StopSystemTypingCapture();
                    pressed.Clear();
                    paused = true;
                    ShowPracticePause();
                }
            }
            SetNotice(problem);
        }

        private void QueuePracticeInput(string command, Action<Data> receive, bool poll, params object[] fields)
        {
            practiceInput.Send(engine, command, EngineFields(command, fields), receive, poll);
        }
    }
}
