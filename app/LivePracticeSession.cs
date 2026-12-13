using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Interop;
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
            fieldScene = null; selectionDemoFieldScene = null; expressNotebookView = null; expressDemoNotebookView = null;
            selectionScrollPositions.Clear(); selectionEditorScroll = null;
            selectionScrollFile = selectionLastRenderedFile = ""; selectionLastRenderedCaret = -1;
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
        private void SetSelectionNotebookHostActive(bool active)
        {
            if (fieldScene != null) fieldScene.SetNotebookHostActive(active);
            if (expressNotebookView != null) expressNotebookView.SetNotebookHostActive(active);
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
            pause.GotKeyboardFocus += delegate { SetSelectionNotebookHostActive(false); };
            pause.LostKeyboardFocus += delegate { SetSelectionNotebookHostActive(true); };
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
        private TextBlock selectionPracticeError;

        private void ShowSelectionPracticeError(string message)
        {
            if (selectionPracticeError == null) { SetNotice(message); return; }
            selectionPracticeError.Text = message; selectionPracticeError.Visibility = Visibility.Visible;
            AutomationProperties.SetName(selectionPracticeError, message);
        }
        private void ExtendSelectionPractice()
        {
            if (!selectionRunning || !PracticeFinished(selectionState) || !selectionState.D("practice").B("canExtend")) return;
            if (selectionCapture == null)
            {
                try
                {
                    selectionCapture = new LabKeyboardCapture(new WindowInteropHelper(this).Handle, Dispatcher, SelectionPhysicalKey, editorNavigation: true);
                    selectionCapture.Suspend(true);
                }
                catch (Exception error) { ShowSelectionPracticeError("Не удалось включить клавиатуру: " + error.Message); return; }
            }
            string session = selectionState.S("session");
            if (String.IsNullOrWhiteSpace(session)) { ShowSelectionPracticeError("Не удалось определить текущее занятие."); return; }
            var next = Request("selection-extend", "session", session);
            if (!next.Exists || next.B("finished") || next.B("paused") || !next.D("practice").Exists || next.D("practice").B("done") || next.S("session") != session)
            {
                ShowSelectionPracticeError("Не удалось продолжить занятие. Попробуйте ещё раз."); return;
            }
            selectionState = next;
            selectionModifiers.Clear(); selectionTabConsumed = selectionPickerEscapeDown = false; selectionKeypadDown.Clear();
            try { selectionCapture.Resume(); }
            catch (Exception error)
            {
                var held = Request("selection-pause"); if (held.Exists) selectionState = held;
                RenderSelection(); SetNotice("Не удалось включить клавиатуру: " + error.Message); return;
            }
            RenderSelection(); StartSelectionPolling();
        }
        private void StartSelectionSuggestion()
        {
            if (!selectionRunning || !PracticeFinished(selectionState)) return;
            var suggestion = selectionState.D("practice").D("suggestion");
            string id = suggestion.S("id");
            if (!ValidSelectionSuggestion(suggestion, selectionState.D("practice").Items("skills").ToArray())) return;
            if (Keyboard.Modifiers != ModifierKeys.None) { ShowSelectionPracticeError("Отпустите клавиши-модификаторы и попробуйте ещё раз."); return; }
            StopSelectionPolling(); livePracticeSeconds = 600;
            StartSelection(id, recall: true);
        }
        private void RetrySelectionPracticeSave()
        {
            if (!selectionRunning || !PracticeFinished(selectionState) || String.IsNullOrWhiteSpace(selectionState.D("practice").S("saveError"))) return;
            var next = Request("selection-result");
            if (!next.Exists || !PracticeFinished(next) || next.S("session") != selectionState.S("session"))
            { ShowSelectionPracticeError("Не удалось повторить сохранение. Попробуйте ещё раз."); return; }
            selectionState = next; RenderSelection();
        }
        private bool ValidSelectionSuggestion(Data suggestion, Data[] skills)
        {
            string id = suggestion.S("id"), skill = suggestion.S("skill");
            return suggestion.Exists && !String.IsNullOrWhiteSpace(id) && id != selectionLessonId && selectionAvailableIds.Contains(id) &&
                !String.IsNullOrWhiteSpace(suggestion.S("title")) && !String.IsNullOrWhiteSpace(skill) &&
                skills.Any(item => String.Equals(item.S("title"), skill, StringComparison.Ordinal));
        }
        private FrameworkElement SelectionPracticeSkills(Data[] skills, Data focusedSkill)
        {
            var list = new StackPanel(); int index = 0;
            foreach (var skill in skills)
            {
                var group = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
                var title = ReferenceLabel(skill.S("title"), 15, ReferenceText, true);
                title.TextWrapping = TextWrapping.Wrap; AutomationProperties.SetAutomationId(title, "LivePracticeSkill-" + index++); group.Children.Add(title);
                var details = new List<string>();
                if (skills.Length > 1 && skill.I("solved") > 0) details.Add("Шагов " + skill.I("solved"));
                if (!ReferenceEquals(skill, focusedSkill) && skill.I("independent") > 0) details.Add("Без подсказки " + skill.I("independent"));
                if (skill.I("assisted") > 0) details.Add("С подсказкой " + skill.I("assisted"));
                if (skill.I("errors") > 0) details.Add("Ошибок " + skill.I("errors"));
                if (skill.I("transfer") > 0) details.Add("На новом материале " + skill.I("transfer"));
                if (skill.I("returning") > 0) details.Add("В новой сессии " + skill.I("returning"));
                double median = skill.N("medianSeconds");
                if (median > 0) details.Add("Медиана чистых попыток " + (median < .1 ? "< 0,1" : median.ToString("0.#")) + " с");
                if (String.Equals(skill.S("stage"), "Стабильно", StringComparison.OrdinalIgnoreCase)) details.Add("Стабильно");
                if (details.Count > 0)
                {
                    var detail = ReferenceLabel(String.Join("  ·  ", details), 13, ReferenceMuted, false);
                    detail.Margin = new Thickness(0, 4, 0, 0); detail.TextWrapping = TextWrapping.Wrap;
                    detail.ToolTip = "На новом материале и в новой сессии — без подсказки с первой попытки.";
                    AutomationProperties.SetHelpText(detail, (string)detail.ToolTip); group.Children.Add(detail);
                }
                list.Children.Add(group);
            }
            var expander = new Expander { Header = "По навыкам", Content = list, Foreground = ReferenceText,
                Margin = new Thickness(0, 18, 0, 0), IsExpanded = false };
            AutomationProperties.SetAutomationId(expander, "LivePracticeSkills");
            return expander;
        }
        private void RenderSelectionPracticeResult()
        {
            var practice = selectionState.D("practice");
            bool unsaved = SelectionHasUnsavedResult();
            selectionSaveRetry = null;
            var root = Stack(); root.MaxWidth = 680; root.Margin = new Thickness(30, 24, 30, 30);
            var label = ReferenceLabel("РЕЗУЛЬТАТ", 12, ReferenceAccent, true); root.Children.Add(label);
            var title = ReferenceLabel("Тренировка завершена", 28, ReferenceText, true);
            title.Margin = new Thickness(0, 8, 0, 0); AutomationProperties.SetAutomationId(title, "LivePracticeResult"); root.Children.Add(title);
            int seconds = Math.Max(0, practice.I("seconds"));
            string summary = practice.I("solved") > 0 ? "Шаги  " + practice.I("solved") : "Пока нет выполненных шагов";
            if (practice.I("solved") > 0) summary += "     ·     Точность  " + practice.N("accuracy").ToString("0.#") + "%";
            summary += "     ·     Время  " + (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
            var metrics = ReferenceLabel(summary, 16, ReferenceText, true);
            metrics.TextWrapping = TextWrapping.Wrap; metrics.Margin = new Thickness(0, 16, 0, 0);
            AutomationProperties.SetAutomationId(metrics, "LivePracticeMetrics"); root.Children.Add(metrics);
            selectionPracticeError = ReferenceLabel("", 14, Error, true);
            selectionPracticeError.TextWrapping = TextWrapping.Wrap; selectionPracticeError.Margin = new Thickness(0, 12, 0, 0);
            selectionPracticeError.Visibility = Visibility.Collapsed;
            AutomationProperties.SetAutomationId(selectionPracticeError, "LivePracticeSaveError");
            AutomationProperties.SetLiveSetting(selectionPracticeError, AutomationLiveSetting.Polite); root.Children.Add(selectionPracticeError);
            string saveError = practice.S("saveError");
            if (unsaved)
            {
                if (String.IsNullOrWhiteSpace(saveError)) saveError = selectionState.S("saveError", selectionState.D("report").S("saveError"));
                if (String.IsNullOrWhiteSpace(saveError)) saveError = "проверьте доступ к папке профиля и повторите сохранение.";
                ShowSelectionPracticeError("Результат не сохранён: " + saveError);
                var retry = ActionButton("Повторить сохранение", RetrySelectionSave);
                retry.HorizontalAlignment = HorizontalAlignment.Left; retry.Margin = new Thickness(0, 6, 0, 0);
                AutomationProperties.SetAutomationId(retry, "LivePracticeSaveRetry"); root.Children.Add(retry);
                selectionSaveRetry = retry;
                var discard = SelectionDiscardButton(); discard.Margin = new Thickness(0, 6, 0, 0); root.Children.Add(discard);
            }
            var skills = practice.Items("skills").Where(item => !String.IsNullOrWhiteSpace(item.S("title")) &&
                (item.I("solved") > 0 || item.I("errors") > 0)).ToArray();
            var suggestion = practice.D("suggestion"); bool suggest = ValidSelectionSuggestion(suggestion, skills);
            Data focusedSkill = suggest ? skills.First(item => String.Equals(item.S("title"), suggestion.S("skill"), StringComparison.Ordinal)) :
                practice.I("solved") > 0 ? skills.FirstOrDefault(item => item.I("solved") > 0) : null;
            if (focusedSkill != null)
            {
                bool clean = practice.I("solved") > 0 && practice.I("errors") == 0 &&
                    skills.All(item => item.I("assisted") == 0 && item.I("demos") == 0);
                string outcome = suggest ? "Стоит повторить · " : clean ? "Уверенно · " : "Практиковали · ";
                var skillTitle = ReferenceLabel(outcome + focusedSkill.S("title"), 18, ReferenceText, true);
                skillTitle.TextWrapping = TextWrapping.Wrap; skillTitle.Margin = new Thickness(0, 20, 0, 0);
                AutomationProperties.SetAutomationId(skillTitle, "LivePracticeFocusSkill"); root.Children.Add(skillTitle);
                if (focusedSkill.I("solved") > 0)
                {
                    var line = ReferenceLabel("Без подсказки с первой попытки — " + focusedSkill.I("independent") + " из " + focusedSkill.I("solved"), 14, ReferenceMuted, false);
                    line.TextWrapping = TextWrapping.Wrap; line.Margin = new Thickness(0, 6, 0, 0);
                    AutomationProperties.SetAutomationId(line, "LivePracticeFocusIndependent"); root.Children.Add(line);
                }
            }
            if (suggest)
            {
                string caption = "Попробовать „" + suggestion.S("title") + "“";
                var action = ActionButton("", StartSelectionSuggestion);
                var actionText = ReferenceLabel(caption, 14, Ink, false); actionText.TextWrapping = TextWrapping.Wrap;
                action.Content = actionText; action.HorizontalContentAlignment = HorizontalAlignment.Left;
                action.HorizontalAlignment = HorizontalAlignment.Stretch; action.Margin = new Thickness(0, 12, 0, 0);
                AutomationProperties.SetAutomationId(action, "LivePracticeSuggestion"); AutomationProperties.SetName(action, caption);
                AutomationProperties.SetHelpText(action, "Начать десятиминутную тренировку без подсказки и автоматического показа"); root.Children.Add(action);
            }
            var actions = new WrapPanel { Margin = new Thickness(0, 20, 0, 0) };
            if (practice.B("canExtend"))
            {
                var more = ActionButton(practice.I("remaining") > 0 ? "Продолжить" : "Ещё 10 минут", ExtendSelectionPractice);
                more.IsEnabled = !unsaved;
                more.Margin = new Thickness(0, 0, 8, 6); AutomationProperties.SetAutomationId(more, "LivePracticeContinue"); actions.Children.Add(more);
            }
            var repeat = ActionButton("Повторить · Enter", RestartSelection, true);
            repeat.IsEnabled = !unsaved;
            repeat.Margin = new Thickness(0, 0, 8, 6); AutomationProperties.SetAutomationId(repeat, "LivePracticeRepeat"); actions.Children.Add(repeat);
            var back = ActionButton("К тренировкам · Esc", LeaveSelection); back.Margin = new Thickness(0, 0, 8, 6);
            back.IsEnabled = !unsaved;
            AutomationProperties.SetAutomationId(back, "LivePracticeBack"); actions.Children.Add(back); root.Children.Add(actions);
            if (skills.Length > 0) root.Children.Add(SelectionPracticeSkills(skills, focusedSkill));
            var scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            AutomationProperties.SetAutomationId(scroll, "LivePracticeResultScroll");
            ApplyLiveScrollStyle(scroll); center.Content = scroll;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { if (selectionRunning && PracticeFinished(selectionState) && ReferenceEquals(center.Content, scroll)) { if (unsaved && selectionSaveRetry != null) selectionSaveRetry.Focus(); else repeat.Focus(); } }));
        }
    }
}
