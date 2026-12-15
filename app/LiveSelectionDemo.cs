using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private bool selectionDemoActive, selectionDemoReady, selectionPauseDemoArmed;
        private Data[] selectionDemoSteps = new Data[0];
        private Data selectionSceneStory = Data.Empty;
        private int selectionDemoIndex;
        private string selectionDemoSession = "";
        private DispatcherTimer selectionDemoTimer;
        private int selectionDemoSavedCaret;
        private string selectionDemoSavedFile = "";
        private Dictionary<string, Point> selectionDemoSavedScroll;

        private void StartSelectionDemo()
        {
            if (!selectionRunning || selectionState.B("paused") || selectionState.B("finished")) return;
            if (selectionDemoActive) StopSelectionDemo(true, false);
            var demo = Request("selection-demo");
            var steps = demo.Items("steps").Where(step => step.D("state").Exists).ToArray();
            if (steps.Length == 0) return;
            selectionDemoSteps = steps; selectionDemoIndex = 0;
            selectionDemoSession = selectionState.S("session");
            selectionDemoSavedFile = selectionLastRenderedFile;
            selectionDemoSavedCaret = selectionLastRenderedCaret;
            selectionDemoSavedScroll = new Dictionary<string, Point>(selectionScrollPositions);
            selectionDemoFieldScene = null; expressDemoNotebookView = null;
            selectionDemoReady = false; selectionDemoActive = true;
            if (selectionDemoTimer == null)
            {
                selectionDemoTimer = new DispatcherTimer(DispatcherPriority.Background);
                selectionDemoTimer.Tick += delegate
                {
                    if (!selectionDemoActive)
                    {
                        selectionDemoTimer.Stop();
                        if (selectionDemoReady) { selectionDemoReady = false; if (selectionRunning) RenderSelection(); }
                        return;
                    }
                    if (++selectionDemoIndex >= selectionDemoSteps.Length) { StopSelectionDemo(true, true); return; }
                    ShowSelectionDemoStep();
                };
            }
            ShowSelectionDemoStep();
        }

        private void ShowSelectionDemoStep()
        {
            if (!selectionDemoActive || selectionDemoIndex >= selectionDemoSteps.Length) return;
            selectionDemoTimer.Stop();
            int ms = Math.Max(300, Math.Min(2000, selectionDemoSteps[selectionDemoIndex].I("ms", 1700)));
            selectionDemoTimer.Interval = TimeSpan.FromMilliseconds(ms);
            RenderSelection();
            selectionDemoTimer.Start();
        }

        private void StopSelectionDemo(bool notifyEngine, bool redraw)
        {
            bool wasActive = selectionDemoActive;
            if (selectionDemoTimer != null) selectionDemoTimer.Stop();
            selectionDemoActive = false;
            if (wasActive)
            {
                selectionLastRenderedFile = selectionDemoSavedFile;
                selectionLastRenderedCaret = selectionDemoSavedCaret;
                selectionScrollPositions.Clear();
                if (selectionDemoSavedScroll != null) foreach (var item in selectionDemoSavedScroll) selectionScrollPositions[item.Key] = item.Value;
                selectionDemoSavedScroll = null; selectionDemoFieldScene = null; expressDemoNotebookView = null;
            }
            selectionDemoReady = wasActive && notifyEngine && selectionRunning;
            selectionDemoSteps = new Data[0]; selectionDemoIndex = 0;
            if (wasActive && notifyEngine && selectionRunning)
                Request("selection-demo-end", "session", selectionDemoSession);
            selectionDemoSession = "";
            if (redraw && selectionRunning) RenderSelection();
            if (selectionDemoReady && selectionDemoTimer != null)
            { selectionDemoTimer.Interval = TimeSpan.FromMilliseconds(2400); selectionDemoTimer.Start(); }
        }

        private void DismissSelectionDemoReady()
        {
            if (!selectionDemoReady) return;
            selectionDemoReady = false;
            if (selectionDemoTimer != null) selectionDemoTimer.Stop();
        }

        private void SetSelectionEditorHeader(bool compact)
        {
            if (referenceHeader == null) return;
            double caption = compact ? 38 : ReferenceCaptionHeight;
            if (Math.Abs(referenceHeader.Height - (caption + 1)) < .1) return;
            referenceHeader.Height = caption + 1;
            var chrome = System.Windows.Shell.WindowChrome.GetWindowChrome(this);
            if (chrome != null) chrome.CaptionHeight = caption;
        }

        private void RenderSelection()
        {
            if (!selectionRunning) return;
            selectionPracticeStatus = editorPosition = editorProblems = null;
            SetSelectionEditorHeader(!IsExpressMission(selectionLessonId) && !selectionState.B("paused") && !selectionState.B("finished") && !PracticeFinished(selectionState));
            Data original = selectionState;
            selectionSceneStory = original.D("story");
            try
            {
                if (selectionDemoActive && selectionDemoIndex < selectionDemoSteps.Length)
                    selectionState = selectionDemoSteps[selectionDemoIndex].D("state");
                RenderSelectionCore();
            }
            finally { selectionState = original; }
            var frame = center.Content as Grid;
            if (frame == null || selectionState.B("paused") || selectionState.B("finished")) return;
            AddSelectionPracticeHeader(frame);
        }

    }
}
