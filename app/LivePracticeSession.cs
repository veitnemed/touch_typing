using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private int livePracticeSeconds = 600;
        private DispatcherTimer selectionPollTimer;
        private DateTime selectionLastPoll = DateTime.MinValue;
        private TextBlock selectionPracticeStatus;

        private FrameworkElement SelectionDurationChoice()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 15, 0, 0) };
            var label = ReferenceLabel("ДЛИТЕЛЬНОСТЬ", 11, ReferenceMuted, true);
            label.VerticalAlignment = VerticalAlignment.Center; label.Margin = new Thickness(0, 0, 10, 0); row.Children.Add(label);
            Button ten = null, single = null;
            Action update = delegate
            {
                foreach (var pair in new[] { Tuple.Create(ten, 600), Tuple.Create(single, 0) })
                {
                    bool selected = livePracticeSeconds == pair.Item2;
                    pair.Item1.Background = selected ? PrimaryFill : Card;
                    pair.Item1.Foreground = selected ? PrimaryInk : Ink;
                    pair.Item1.BorderBrush = selected ? PrimaryFill : Edge;
                    AutomationProperties.SetItemStatus(pair.Item1, selected ? "Выбрано" : "Не выбрано");
                }
            };
            ten = ActionButton("10 минут", delegate { livePracticeSeconds = 600; update(); }, livePracticeSeconds == 600);
            single = ActionButton("Одно задание", delegate { livePracticeSeconds = 0; update(); }, livePracticeSeconds == 0);
            AutomationProperties.SetAutomationId(ten, "LiveTen"); AutomationProperties.SetAutomationId(single, "LiveSingle");
            AutomationProperties.SetHelpText(ten, "Разные задания в одной тренировке длительностью десять минут");
            AutomationProperties.SetHelpText(single, "Одно выбранное задание с отдельным результатом");
            row.Children.Add(ten); row.Children.Add(single); update(); return row;
        }
        private static bool PracticeFinished(Data state)
        { return state.B("finished") && state.D("practice").B("done"); }
        private void StartSelectionPolling()
        {
            selectionLastPoll = DateTime.MinValue;
            if (selectionPollTimer == null)
            {
                selectionPollTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(350) };
                selectionPollTimer.Tick += delegate { PollSelection(); };
            }
            selectionPollTimer.Start();
        }
        private void StopSelectionPolling()
        {
            if (selectionPollTimer != null) selectionPollTimer.Stop();
            selectionPracticeStatus = null;
        }
        private void PollSelection()
        {
            if (!selectionRunning || selectionState.B("finished")) { StopSelectionPolling(); return; }
            if (selectionState.B("paused") || selectionDemoActive) return;
            bool following = selectionState.B("following");
            bool clock = selectionState.D("practice").B("running");
            if (!following && !clock) return;
            if (!following && (DateTime.UtcNow - selectionLastPoll).TotalMilliseconds < 900) return;
            selectionLastPoll = DateTime.UtcNow;
            Data next = Request("selection-state");
            if (!next.Exists) return;
            Data previous = selectionState;
            bool episode = SelectionEpisodeChanged(previous, next);
            bool changed = episode || SelectionVisualChanged(previous, next);
            selectionState = next;
            if (episode) ResetSelectionEpisode();
            if (next.B("finished") && selectionCapture != null) selectionCapture.Suspend(true);
            if (changed) RenderSelection(); else UpdateSelectionPracticeStatus();
        }
        private bool SelectionVisualChanged(Data previous, Data next)
        {
            return selectionLessonId.StartsWith("field-") ? !FieldVisualEqual(previous, next) :
                selectionLessonId == "night-express" ? !ExpressVisualEqual(previous, next) : !SelectionVisualEqual(previous, next);
        }
        private static bool SelectionEpisodeChanged(Data previous, Data next)
        {
            string oldSession = previous.S("session"), newSession = next.S("session");
            if (oldSession.Length > 0 && newSession.Length > 0 && oldSession != newSession) return true;
            int oldProject = previous.I("scriptNumber"), newProject = next.I("scriptNumber");
            return oldProject > 0 && newProject > 0 && oldProject != newProject;
        }
        private void ResetSelectionEpisode()
        {
            // Recreate the scene so its pointer hover and all local viewports belong to the new deal.
            fieldScene = null; selectionDemoFieldScene = null;
            selectionScrollPositions.Clear(); selectionEditorScroll = null;
            selectionScrollFile = selectionLastRenderedFile = ""; selectionLastRenderedCaret = -1;
            expressNotebookScroll = 0; expressNotebookCell = -1; expressNotebookSignature = "";
        }
        private static string SelectionPracticeCaption(Data practice)
        {
            int remaining = Math.Max(0, practice.I("remaining"));
            string value = "Осталось " + (remaining / 60).ToString("00") + ":" + (remaining % 60).ToString("00");
            return value;
        }
        private void UpdateSelectionPracticeStatus()
        {
            if (selectionPracticeStatus == null || !selectionState.D("practice").Exists) return;
            string caption = SelectionPracticeCaption(selectionState.D("practice"));
            selectionPracticeStatus.Text = caption; selectionPracticeStatus.ToolTip = caption;
            AutomationProperties.SetName(selectionPracticeStatus, caption);
        }
        private void AddSelectionPracticeHeader(Grid frame)
        {
            selectionPracticeStatus = null;
            var practice = selectionState.D("practice");
            foreach (UIElement child in frame.Children) Grid.SetRow(child, Grid.GetRow(child) + 1);
            frame.RowDefinitions.Insert(0, new RowDefinition { Height = GridLength.Auto });
            var band = new StackPanel { Background = Ui.Brush("#202a37") };
            var line = new DockPanel { Margin = new Thickness(18, 10, 18, 8), LastChildFill = true };
            var pause = ActionButton("Пауза · Esc", PauseSelection); selectionPauseButton = pause;
            AutomationProperties.SetAutomationId(pause, "SelectionPause");
            DockPanel.SetDock(pause, Dock.Right); line.Children.Add(pause);
            if (practice.Exists && !practice.B("done"))
            {
                selectionPracticeStatus = ExpressText(SelectionPracticeCaption(practice), 14, "#c6d9e7");
                selectionPracticeStatus.Margin = new Thickness(12, 0, 14, 0);
                AutomationProperties.SetAutomationId(selectionPracticeStatus, "LivePracticeStatus");
                DockPanel.SetDock(selectionPracticeStatus, Dock.Right); line.Children.Add(selectionPracticeStatus);
            }
            string instruction = selectionState.S("task");
            if (String.IsNullOrWhiteSpace(instruction)) instruction = selectionState.S("objective");
            if (String.IsNullOrWhiteSpace(instruction)) instruction = selectionState.S("hint");
            if (String.IsNullOrWhiteSpace(instruction)) instruction = selectionState.D("cue").S("focus");
            if (String.IsNullOrWhiteSpace(instruction)) instruction = selectionState.S("lessonTitle", "Продолжайте тренировку");
            var task = ExpressText(instruction, 17, "#f0f5f8", true);
            task.TextWrapping = TextWrapping.Wrap; task.Margin = new Thickness(0, 0, 16, 0);
            AutomationProperties.SetAutomationId(task, "SelectionTask"); line.Children.Add(task);
            band.Children.Add(line);
            string hintText = selectionState.S("hint");
            if (hintText.StartsWith("F1 — подсказка", StringComparison.Ordinal) || hintText == instruction) hintText = "";
            string feedback = selectionState.S("feedback");
            if (String.IsNullOrWhiteSpace(hintText) && (selectionState.B("failed") || selectionState.B("wrong"))) hintText = feedback;
            if (!String.IsNullOrWhiteSpace(hintText))
            {
                var hint = ExpressText(hintText, 14, "#f3d09a"); hint.TextWrapping = TextWrapping.Wrap;
                hint.Margin = new Thickness(18, 0, 18, 8); AutomationProperties.SetAutomationId(hint, "SelectionHint"); band.Children.Add(hint);
            }
            var bar = new ProgressBar { Height = 4, Minimum = 0, Maximum = Math.Max(1, selectionState.I("total", 1)),
                Value = Math.Min(Math.Max(0, selectionState.I("solved")), Math.Max(1, selectionState.I("total", 1))),
                Foreground = Ui.Brush("#b9d8e9"), Background = Ui.Brush("#344555"), Template = ReferenceProgressTemplate() };
            AutomationProperties.SetAutomationId(bar, "SelectionProgress");
            string progress = selectionState.I("solved") + " / " + selectionState.I("total", 1) + " · Ошибки: " + selectionState.I("errors");
            AutomationProperties.SetName(bar, progress);
            AutomationProperties.SetHelpText(bar, "Выполнено " + progress);
            band.Children.Add(bar);
            Grid.SetRow(band, 0); frame.Children.Add(band);
        }
        private void FinishSelectionPractice()
        {
            if (!selectionRunning || !selectionState.D("practice").Exists) return;
            Data next = Request("selection-finish");
            if (!next.Exists) { SetNotice("Не удалось завершить тренировку. Попробуйте ещё раз."); return; }
            selectionState = next;
            if (next.B("finished") && selectionCapture != null) selectionCapture.Suspend(true);
            RenderSelection();
        }
        private void RenderSelectionPracticeResult()
        {
            var practice = selectionState.D("practice");
            var root = Stack(); root.MaxWidth = 680; root.Margin = new Thickness(30, 24, 30, 30);
            var label = ReferenceLabel("РЕЗУЛЬТАТ", 12, ReferenceAccent, true); root.Children.Add(label);
            var title = ReferenceLabel("Тренировка завершена", 28, ReferenceText, true);
            title.Margin = new Thickness(0, 8, 0, 0); AutomationProperties.SetAutomationId(title, "LivePracticeResult"); root.Children.Add(title);
            var subtitle = ReferenceLabel(selectionState.S("lessonTitle", "Практика") + "  ·  Выполнено дел: " + practice.I("completed"), 15, ReferenceMuted, false);
            subtitle.TextWrapping = TextWrapping.Wrap; subtitle.Margin = new Thickness(0, 6, 0, 0); root.Children.Add(subtitle);
            int seconds = Math.Max(0, practice.I("seconds"));
            var metrics = ReferenceLabel("Шаги  " + practice.I("solved") + "     ·     Точность  " +
                practice.N("accuracy").ToString("0.#") + "%     ·     Время  " + (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00"), 16, ReferenceText, true);
            metrics.TextWrapping = TextWrapping.Wrap; metrics.Margin = new Thickness(0, 20, 0, 0);
            AutomationProperties.SetAutomationId(metrics, "LivePracticeMetrics"); root.Children.Add(metrics);
            if (practice.I("checked") > 0)
            {
                var independent = ReferenceLabel("Самостоятельно на новом материале  " + practice.I("independent") + " / " + practice.I("checked"), 14, ReferenceMuted, false);
                independent.TextWrapping = TextWrapping.Wrap; independent.Margin = new Thickness(0, 8, 0, 0);
                AutomationProperties.SetAutomationId(independent, "LivePracticeIndependent"); root.Children.Add(independent);
            }
            var actions = new WrapPanel { Margin = new Thickness(0, 22, 0, 0) };
            var repeat = ActionButton("Повторить · Enter", RestartSelection, true);
            repeat.Margin = new Thickness(0, 0, 8, 6); AutomationProperties.SetAutomationId(repeat, "LivePracticeRepeat"); actions.Children.Add(repeat);
            var back = ActionButton("К тренировкам · Esc", LeaveSelection); back.Margin = new Thickness(0, 0, 8, 6);
            AutomationProperties.SetAutomationId(back, "LivePracticeBack"); actions.Children.Add(back); root.Children.Add(actions);
            var scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            ApplyLiveScrollStyle(scroll); center.Content = scroll;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { if (selectionRunning && PracticeFinished(selectionState)) repeat.Focus(); }));
        }
    }
}
