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
        private TextBlock editorPosition, editorProblems;

        private bool UsesEditorStatus
        {
            get { return !selectionLessonId.StartsWith("field-", StringComparison.Ordinal) ||
                         selectionLessonId.StartsWith("field-code-", StringComparison.Ordinal); }
        }

        private static string ActiveFilePosition(Data state)
        {
            var window = state.D("scene").Items("windows").FirstOrDefault(w => w.B("active") && w.S("app") == "code");
            var files = state.Items("files").ToArray();
            int index = state.I("active");
            var file = index >= 0 && index < files.Length ? files[index] : Data.Empty;
            var notebook = window != null ? window.D("notebook") : state.D("notebook");
            if (notebook.Exists && (window != null || !state.S("lessonId").Equals("night-express") || index == 0))
            {
                int count = notebook.Items("cells").Count();
                string mode = window != null && window.S("focus") != "body" ? "Фокус вне блокнота"
                    : notebook.B("editing") ? "Редактирование" : "Выбор ячеек";
                if (count > 0) return "Ячейка " + (notebook.I("selected") + 1) + "/" + count + "  ·  " + mode;
            }
            string body = window == null ? file.S("text") : window.S("body");
            int caret = Math.Max(0, Math.Min(body.Length, window == null ? file.I("caret") : window.I("bodyCursor")));
            int row = body.Substring(0, caret).Count(ch => ch == '\n') + 1;
            int previous = caret == 0 ? -1 : body.LastIndexOf('\n', caret - 1);
            string path = (window == null ? file.S("name") : window.S("url")).ToLowerInvariant();
            string language = path.EndsWith(".py") ? "Python" : path.EndsWith(".json") ? "JSON" :
                path.EndsWith(".csv") ? "CSV" : path.EndsWith(".md") ? "Markdown" : "Текст";
            return language + "  ·  UTF-8    Ln " + row + ", Col " + (caret - previous);
        }

        private void UpdateEditorPosition(Data state)
        {
            if (editorPosition != null) editorPosition.Text = ActiveFilePosition(state);
            if (editorProblems != null)
            {
                int issues = state.D("scene").I("diagnosticProblemCount");
                editorProblems.Text = issues.ToString();
                AutomationProperties.SetName(editorProblems, "Проблем в файлах · " + issues);
            }
        }

        private void AddEditorContext(DockPanel line)
        {
            var state = selectionDemoActive && selectionDemoIndex < selectionDemoSteps.Length
                ? selectionDemoSteps[selectionDemoIndex].D("state") : selectionState;
            editorPosition = ExpressText("", 11, "#acb7c4");
            editorPosition.Margin = new Thickness(10, 0, 6, 0);
            AutomationProperties.SetAutomationId(editorPosition, "SelectionEditorStatus");
            DockPanel.SetDock(editorPosition, Dock.Right); line.Children.Add(editorPosition);
            if (!selectionDemoActive && selectionLessonId.StartsWith("field-code-", StringComparison.Ordinal))
            {
                var marks = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 12, 0) };
                var branch = ExpressText(state.D("scene").D("terminal").S("branch", "main"), 11, "#acb7c4");
                branch.MaxWidth = 78; branch.TextTrimming = TextTrimming.CharacterEllipsis;
                marks.Children.Add(branch);
                var icon = new System.Windows.Shapes.Path {
                    Data = Geometry.Parse("M7 1 A6,6 0 1 1 6.99,1 M4.5 4.5 L9.5 9.5 M4.5 9.5 L9.5 4.5"),
                    Stroke = Ui.Brush("#acb7c4"), StrokeThickness = 1.2, Width = 14, Height = 14,
                    VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 3, 0) };
                marks.Children.Add(icon);
                editorProblems = ExpressText("", 11, "#acb7c4");
                AutomationProperties.SetAutomationId(editorProblems, "SelectionEditorProblems");
                marks.Children.Add(editorProblems);
                DockPanel.SetDock(marks, Dock.Left); line.Children.Add(marks);
            }
            UpdateEditorPosition(state);
            string noticeText = selectionDemoActive ? "" : state.S("editorNotice");
            if (noticeText.Length > 0)
            {
                var notice = ExpressText(noticeText, 12, "#a7d5fa");
                notice.ToolTip = noticeText; notice.TextWrapping = TextWrapping.Wrap; notice.MaxWidth = 270;
                AutomationProperties.SetAutomationId(notice, "SelectionFeedback");
                DockPanel.SetDock(notice, Dock.Right); line.Children.Add(notice);
            }
        }

        private int livePracticeSeconds = 600;
        private DispatcherTimer selectionPollTimer;
        private DateTime selectionLastPoll = DateTime.MinValue;
        private TextBlock selectionPracticeStatus;

        private FrameworkElement SelectionDurationChoice(Button review, TextBox search)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 15, 0, 0) };
            var label = ReferenceLabel("ДЛИТЕЛЬНОСТЬ", 11, ReferenceMuted, true);
            label.VerticalAlignment = VerticalAlignment.Center; label.Margin = new Thickness(0, 0, 10, 0); row.Children.Add(label);
            Button ten = null, single = null;
            Action update = delegate
            {
                if (review != null) review.Visibility = livePracticeSeconds == 600 && String.IsNullOrWhiteSpace(search.Text) ? Visibility.Visible : Visibility.Collapsed;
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
                selectionLessonId == "night-express" ? !ExpressVisualEqual(previous, next) :
                selectionLessonId == "run-cells" ? !previous.D("notebook").Same(next.D("notebook")) || !SelectionVisualEqual(previous, next) : !SelectionVisualEqual(previous, next);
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
        private static string SelectionPracticeCaption(Data practice, bool compact = false)
        {
            int remaining = Math.Max(0, practice.I("remaining"));
            string value = (compact ? "" : "Осталось ") + (remaining / 60).ToString("00") + ":" + (remaining % 60).ToString("00");
            return value;
        }
        private void UpdateSelectionPracticeStatus()
        {
            if (selectionPracticeStatus == null || !selectionState.D("practice").Exists) return;
            string caption = SelectionHeaderCaption(selectionState.D("practice"));
            selectionPracticeStatus.Text = caption; selectionPracticeStatus.ToolTip = caption;
            AutomationProperties.SetName(selectionPracticeStatus, caption);
        }
        private void SetSelectionNotebookHostActive(bool active)
        {
            if (fieldScene != null) fieldScene.SetNotebookHostActive(active);
            if (expressNotebookView != null) expressNotebookView.SetNotebookHostActive(active);
        }
        private string SelectionHeaderCaption(Data practice)
        {
            if (UsesEditorStatus) return SelectionPracticeCaption(practice, compact: true);
            string caption = SelectionPracticeCaption(practice);
            var story = selectionState.D("story");
            if (story.Exists && story.I("required") > 0)
            {
                var shownScene = selectionDemoActive ? selectionDemoFieldScene : fieldScene;
                bool clockInScene = shownScene != null && (shownScene.FieldClockVisible || shownScene.FieldDocumentShowsStoryTime(story.S("time")));
                string progress = SerialReplay
                    ? "Повтор главы"
                    : (story.B("complete") ? "Глава пройдена · " : "") + story.I("collected") + "/" + story.I("required");
                caption = (!clockInScene && story.S("time").Length > 0 ? story.S("time") + "  ·  " : "") + progress + "  ·  " + caption;
            }
            return caption;
        }
        private void AddSelectionPracticeHeader(Grid frame)
        {
            selectionPracticeStatus = null;
            var practice = selectionState.D("practice");
            bool navigation = IsNavigationCourse(selectionLessonId);
            bool editor = UsesEditorStatus && !navigation;
            int row = editor ? frame.RowDefinitions.Count : 0;
            if (!editor)
                foreach (UIElement child in frame.Children) Grid.SetRow(child, Grid.GetRow(child) + 1);
            frame.RowDefinitions.Insert(row, new RowDefinition { Height = GridLength.Auto });
            var band = new StackPanel { Background = Ui.Brush(editor ? "#161b22" : "#202a37") };
            var line = new DockPanel { Margin = editor ? new Thickness(9, 3, 9, 3) : new Thickness(18, 10, 18, 8),
                LastChildFill = true };
            string pauseLabel = selectionState.S("app") == "terminal" ? "Пауза · F9" : ActiveFieldIssue(selectionState).Exists ? "Пауза" : "Пауза · Esc";
            var pause = ActionButton(pauseLabel, PauseSelection); selectionPauseButton = pause;
            if (editor)
            {
                pause.MinHeight = 24; pause.Padding = new Thickness(7, 2, 7, 2);
                pause.Margin = new Thickness(6, 0, 0, 0); pause.FontSize = 12;
                pause.Background = Ui.Brush("#212832"); pause.BorderBrush = Ui.Brush("#30363d");
            }
            pause.GotKeyboardFocus += delegate { SetSelectionNotebookHostActive(false); };
            pause.LostKeyboardFocus += delegate { SetSelectionNotebookHostActive(true); };
            AutomationProperties.SetAutomationId(pause, "SelectionPause");
            DockPanel.SetDock(pause, Dock.Right); line.Children.Add(pause);
            if (selectionDemoActive || selectionDemoReady)
            {
                var demonstration = ActionButton(selectionDemoActive ? "Пропустить · F7" : "Показать · F7", delegate {
                    if (selectionDemoActive) StopSelectionDemo(true, true); else StartSelectionDemo();
                });
                demonstration.MinHeight = 29; demonstration.Margin = new Thickness(4, 0, 8, 0);
                demonstration.VerticalAlignment = VerticalAlignment.Center;
                AutomationProperties.SetAutomationId(demonstration, selectionDemoActive ? "SelectionDemoSkip" : "SelectionDemoShow");
                DockPanel.SetDock(demonstration, Dock.Right); line.Children.Add(demonstration);
            }
            if (practice.Exists && !practice.B("done"))
            {
                selectionPracticeStatus = ExpressText(SelectionHeaderCaption(practice), editor ? 12 : 14, "#c6d9e7");
                selectionPracticeStatus.Margin = new Thickness(12, 0, 14, 0);
                AutomationProperties.SetAutomationId(selectionPracticeStatus, "LivePracticeStatus");
                DockPanel.SetDock(selectionPracticeStatus, Dock.Right); line.Children.Add(selectionPracticeStatus);
            }
            else if ((editor || navigation) && selectionState.I("total") > 0)
            {
                var count = ExpressText(selectionState.I("solved") + "/" + selectionState.I("total"), 12, "#c9d1d9");
                count.Margin = new Thickness(0, 0, 12, 0);
                DockPanel.SetDock(count, Dock.Right); line.Children.Add(count);
            }
            if (editor) AddEditorContext(line);
            string instruction = selectionState.S("task");
            if (navigation)
            {
                var target = selectionState.D("navigationTarget");
                if (target.S("kind") == "typing")
                {
                    var document = selectionState.Items("files").FirstOrDefault();
                    string remaining = target.S("typingRemaining");
                    bool atEnd = document != null && document.I("anchor") == document.I("caret") &&
                        document.I("caret") == document.S("text").Length;
                    if (!atEnd) instruction = "Перейдите в конец документа, чтобы продолжить набор.";
                    else if (remaining.StartsWith("\n", StringComparison.Ordinal))
                        instruction = "Начните новую строку и напечатайте «" + remaining.Substring(1) + "»";
                    else if (remaining.Length > 0)
                        instruction = "Допечатайте «" + remaining + "»";
                }
            }
            if (String.IsNullOrWhiteSpace(instruction)) instruction = selectionState.S("objective");
            if (String.IsNullOrWhiteSpace(instruction)) instruction = selectionState.S("hint");
            if (String.IsNullOrWhiteSpace(instruction)) instruction = selectionState.D("cue").S("focus");
            if (String.IsNullOrWhiteSpace(instruction)) instruction = selectionState.S("lessonTitle", "Продолжайте тренировку");
            if (selectionDemoActive && selectionDemoIndex < selectionDemoSteps.Length)
            {
                var step = selectionDemoSteps[selectionDemoIndex];
                var demoLine = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 8, 0) };
                string keys = step.S("keys");
                if (!String.IsNullOrWhiteSpace(keys))
                {
                    var keyText = ExpressText(keys, 12, "#d2edff", true);
                    keyText.TextWrapping = TextWrapping.Wrap;
                    AutomationProperties.SetAutomationId(keyText, "SelectionDemoKeys"); AutomationProperties.SetName(keyText, keys);
                    var badge = new Border { Child = keyText, Background = Ui.Brush("#36546b"), BorderBrush = Ui.Brush("#7299b2"),
                        BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 3, 7, 3),
                        Margin = new Thickness(0, 0, 9, 0), MaxWidth = 210, VerticalAlignment = VerticalAlignment.Center };
                    DockPanel.SetDock(badge, Dock.Left); demoLine.Children.Add(badge);
                }
                var action = ExpressText(step.S("action"), 15, "#f0f5f8", true);
                action.TextWrapping = TextWrapping.Wrap; action.VerticalAlignment = VerticalAlignment.Center;
                AutomationProperties.SetAutomationId(action, "SelectionDemoAction"); AutomationProperties.SetName(action, step.S("action"));
                demoLine.Children.Add(action); line.Children.Add(demoLine);
            }
            else
            {
                var task = ExpressText(instruction, editor ? 14 : 17, "#f0f5f8", true);
                task.TextWrapping = TextWrapping.Wrap; task.Margin = new Thickness(0, 0, 16, 0);
                AutomationProperties.SetAutomationId(task, "SelectionTask"); line.Children.Add(task);
            }
            band.Children.Add(line);
            string hintText = selectionDemoActive ? "" : selectionState.S("hint");
            if (hintText.StartsWith("F1 — подсказка", StringComparison.Ordinal) || hintText == instruction) hintText = "";
            string feedback = selectionState.S("feedback");
            bool terminal = selectionState.S("app") == "terminal";
            bool error = selectionState.B("failed") || selectionState.B("wrong");
            bool feedbackInTerminal = terminal && !String.IsNullOrWhiteSpace(feedback) &&
                selectionState.D("scene").D("terminal").Items("output").Any(item => item.Value().Contains(feedback));
            // The one-line slot serves two roles. Closing F1 restores the
            // original correction and must not expose it as an open hint.
            bool showCorrection = !selectionDemoActive && !terminal && String.IsNullOrWhiteSpace(hintText) && error;
            if (showCorrection) hintText = feedback;
            // The course supplies this only for guided steps. Keep explicit
            // help, errors and demonstration ahead of the optional entry cue.
            var coach = selectionState.D("coach");
            string entryCue = coach.S("entryCue");
            bool showEntryCue = terminal && coach.Exists && coach.B("guided") && !coach.B("recall") &&
                !selectionDemoActive && !selectionDemoReady && !error && String.IsNullOrWhiteSpace(hintText) &&
                !String.IsNullOrWhiteSpace(entryCue) && entryCue != instruction;
            if (showEntryCue) hintText = entryCue;
            if (!selectionDemoActive && terminal && error && !feedbackInTerminal && !String.IsNullOrWhiteSpace(feedback) && feedback != hintText)
            {
                var message = ExpressText(feedback, 14, "#f3d09a"); message.TextWrapping = TextWrapping.Wrap; message.LineHeight = 20;
                message.Margin = new Thickness(18, 0, 18, 5); AutomationProperties.SetAutomationId(message, "SelectionFeedback"); band.Children.Add(message);
            }
            if (!String.IsNullOrWhiteSpace(hintText))
            {
                var hint = ExpressText(hintText, editor ? 13 : 14, "#f3d09a"); hint.TextWrapping = TextWrapping.Wrap; hint.LineHeight = 20;
                hint.Margin = editor ? new Thickness(9, 0, 9, 3) : new Thickness(18, 0, 18, 8); AutomationProperties.SetAutomationId(hint, showCorrection ? "SelectionFeedback" : showEntryCue ? "SelectionEntryCue" : "SelectionHint"); band.Children.Add(hint);
            }
            var bar = new ProgressBar { Height = editor ? 2 : 4, Minimum = 0, Maximum = Math.Max(1, selectionState.I("total", 1)),
                Value = Math.Min(Math.Max(0, selectionState.I("solved")), Math.Max(1, selectionState.I("total", 1))),
                Foreground = Ui.Brush("#b9d8e9"), Background = Ui.Brush("#344555"), Template = ReferenceProgressTemplate() };
            AutomationProperties.SetAutomationId(bar, "SelectionProgress");
            string progress = selectionState.I("solved") + " / " + selectionState.I("total", 1) + " · Ошибки: " + selectionState.I("errors");
            AutomationProperties.SetName(bar, progress);
            AutomationProperties.SetHelpText(bar, "Выполнено " + progress);
            band.Children.Add(bar);
            Grid.SetRow(band, row); frame.Children.Add(band);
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
        private static string PracticeTime(double milliseconds, bool started)
        {
            if (milliseconds <= 0) return started ? "меньше 1 с" : "";
            if (milliseconds < 1000) return "меньше 1 с";
            long seconds = (long)(milliseconds / 1000);
            return (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
        }

        private static string OutcomeAccuracy(double value)
        {
            string rounded = value.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));
            return value < 100 && rounded == "100" ? "< 100%" : rounded + "%";
        }

        // The text peer exposes one complete summary; the visual treatment keeps
        // accuracy distinct from volume and elapsed time.
        private FrameworkElement OutcomeMetrics(int solved, int errors, double accuracy, double milliseconds,
            string automationId, out TextBlock summaryPeer, bool assisted = false)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 18, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            string time = PracticeTime(milliseconds, solved > 0);
            string accessible = solved > 0 ? "Точность " + OutcomeAccuracy(accuracy) + " · Шаги  " + solved : "Пока нет выполненных шагов";
            if (assisted && solved > 0) accessible += " · с помощью";
            if (errors > 0) accessible += " · Ошибок " + errors;
            if (time.Length > 0) accessible += " · Время " + time;
            if (solved > 0)
            {
                var focus = new StackPanel { Margin = new Thickness(0, 0, 32, 8) };
                summaryPeer = ReferenceLabel(OutcomeAccuracy(accuracy), 40, ReferenceText, true);
                AutomationProperties.SetAutomationId(summaryPeer, automationId);
                AutomationProperties.SetName(summaryPeer, accessible);
                focus.Children.Add(summaryPeer);
                focus.Children.Add(ReferenceLabel(assisted ? "Точность · с помощью" : "Точность", 13, ReferenceMuted, false)); row.Children.Add(focus);
                var volume = new StackPanel { Margin = new Thickness(0, 5, 28, 8), VerticalAlignment = VerticalAlignment.Center };
                volume.Children.Add(ReferenceLabel(solved.ToString(), 20, ReferenceText, true));
                volume.Children.Add(ReferenceLabel("Выполнено шагов", 13, ReferenceMuted, false)); row.Children.Add(volume);
            }
            else
            {
                summaryPeer = ReferenceLabel("Пока нет выполненных шагов", 18, ReferenceText, true);
                summaryPeer.TextWrapping = TextWrapping.Wrap;
                AutomationProperties.SetAutomationId(summaryPeer, automationId); AutomationProperties.SetName(summaryPeer, accessible);
                row.Children.Add(summaryPeer);
            }
            if (errors > 0 || time.Length > 0)
            {
                var context = new StackPanel { Margin = new Thickness(0, 5, 0, 8), VerticalAlignment = VerticalAlignment.Center };
                if (errors > 0) context.Children.Add(ReferenceLabel(SelectionResultErrors(errors), 14, ReferenceText, false));
                if (time.Length > 0) context.Children.Add(ReferenceLabel("Время · " + time, 14, ReferenceMuted, false));
                row.Children.Add(context);
            }
            return row;
        }

        private void AppendSingleOutcomeMetrics(Panel target, Data state)
        {
            var report = state.D("report");
            var row = new WrapPanel { Margin = new Thickness(0, 5, 0, 2) };
            var score = report.D("accuracy").Exists ? report : state;
            if (score.D("accuracy").Exists && state.I("solved") > 0)
            {
                var accuracy = ReferenceLabel(OutcomeAccuracy(score.N("accuracy")), 24, ReferenceText, true);
                accuracy.Margin = new Thickness(0, 0, 14, 0); row.Children.Add(accuracy);
                row.Children.Add(ReferenceLabel("Точность", 13, ReferenceMuted, false));
            }
            int solved = state.I("solved"), total = state.I("total"), errors = state.I("errors");
            string summary = solved > 0 ? (total > 0 ? solved + " из " + total + " выполнено" : "Выполнено " + solved) : "";
            if (errors > 0) summary += (summary.Length > 0 ? "  ·  " : "") + SelectionResultErrors(errors);
            if (summary.Length > 0)
            {
                var label = ReferenceLabel(summary, 13, ReferenceMuted, false);
                label.Margin = new Thickness(16, 3, 0, 0); label.TextWrapping = TextWrapping.Wrap; row.Children.Add(label);
            }
            if (row.Children.Count > 0) target.Children.Add(row);
        }

        private void AppendSingleOutcomeActions(Panel target, bool coach)
        {
            var actions = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            bool next = coach && selectionState.D("coach").S("nextId").Length > 0;
            string caption = selectionSerialRoute ? "К истории" : coach ? (next ? "Следующий урок" : "К тренировкам") : "Заново";
            var primary = ActionButton(caption, selectionSerialRoute ? (Action)LeaveSelection : coach ? (Action)AdvanceTerminalCoach : RestartSelection, true);
            if (selectionSerialRoute) SerialPrimary(primary);
            AutomationProperties.SetAutomationId(primary, "SelectionSinglePrimary");
            primary.Margin = new Thickness(0, 0, 8, 6); selectionSinglePrimary = primary; actions.Children.Add(primary);
            if (coach)
            {
                var repeat = ActionButton("Заново", RestartTerminalCoach); repeat.Margin = new Thickness(0, 0, 8, 6);
                AutomationProperties.SetAutomationId(repeat, "SelectionSingleRepeat"); actions.Children.Add(repeat);
            }
            if ((!coach || next) && !selectionSerialRoute)
            {
                var back = ActionButton("К тренировкам", LeaveSelection); back.Margin = new Thickness(0, 0, 8, 6);
                AutomationProperties.SetAutomationId(back, "SelectionSingleBack"); actions.Children.Add(back);
            }
            target.Children.Add(actions);
        }

        private void FocusSingleOutcome()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate {
                if (selectionRunning && selectionState.B("finished") && !SelectionHasUnsavedResult() &&
                    selectionSinglePrimary != null && selectionSinglePrimary.IsVisible) selectionSinglePrimary.Focus();
            }));
        }

        private FrameworkElement SelectionPracticeSkills(Data[] skills)
        {
            var list = new StackPanel(); int index = 0;
            foreach (var skill in skills)
            {
                var group = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
                var title = ReferenceLabel(skill.S("title"), 15, ReferenceText, true);
                title.TextWrapping = TextWrapping.Wrap; AutomationProperties.SetAutomationId(title, "LivePracticeSkill-" + index++); group.Children.Add(title);
                string facts = skill.S("detail");
                if (!String.IsNullOrWhiteSpace(facts))
                {
                    var detail = ReferenceLabel(facts, 13, ReferenceMuted, false);
                    detail.Margin = new Thickness(0, 4, 0, 0); detail.TextWrapping = TextWrapping.Wrap;
                    group.Children.Add(detail);
                }
                list.Children.Add(group);
            }
            var expander = new Expander { Header = "По навыкам", Content = list, Foreground = ReferenceText,
                Margin = new Thickness(0, 16, 0, 0), IsExpanded = false };
            AutomationProperties.SetAutomationId(expander, "LivePracticeSkills");
            StyleSelectionResultExpander(expander); EnableSelectionExpanderEnter(expander);
            return expander;
        }
        private void RenderSelectionPracticeResult()
        {
            var practice = selectionState.D("practice");
            bool unsaved = SelectionHasUnsavedResult();
            selectionSaveRetry = null;
            var root = Stack(); root.MaxWidth = 680; root.Margin = new Thickness(30, 24, 30, 30);
            string lesson = selectionState.S("lessonTitle", "Тренировка");
            if (String.IsNullOrWhiteSpace(lesson)) lesson = "Тренировка";
            var title = ReferenceLabel(lesson, 26, ReferenceText, true);
            title.TextWrapping = TextWrapping.Wrap; AutomationProperties.SetAutomationId(title, "LivePracticeResult"); root.Children.Add(title);
            string status = SerialChapterNewlyCompleted ? "Глава пройдена · " + selectionState.D("story").I("collected") + "/" + selectionState.D("story").I("required") :
                SerialReplay ? (practice.S("endReason") == "time" ? "Повтор завершён" : practice.S("endReason") == "user" ? "Повтор главы остановлен" : "Итоги повтора главы") :
                practice.S("endReason") == "time" ? "Время тренировки вышло" :
                practice.S("endReason") == "user" ? "Тренировка остановлена" : "Итоги тренировки";
            var statusText = ReferenceLabel(status, 14, ReferenceMuted, false);
            AutomationProperties.SetAutomationId(statusText, "LivePracticeOutcomeStatus");
            statusText.Margin = new Thickness(0, 5, 0, 0); root.Children.Add(statusText);
            int solved = Math.Max(0, practice.I("solved")), errors = Math.Max(0, practice.I("errors"));
            double milliseconds = practice.D("activeMilliseconds").Exists ? Math.Max(0, practice.N("activeMilliseconds")) : Math.Max(0, practice.N("seconds")*1000);
            TextBlock metrics;
            bool assisted = practice.Items("skills").Any(item => item.I("assisted") > 0);
            root.Children.Add(OutcomeMetrics(solved, errors, practice.N("accuracy"), milliseconds, "LivePracticeMetrics", out metrics, assisted));
            if (solved == 0 && errors == 0 && practice.Items("skills").Any(item => item.I("demos") > 0))
            {
                var viewed = ReferenceLabel("Вы открыли показ. Просмотр не засчитывается как шаг.", 14, ReferenceMuted, false);
                viewed.TextWrapping = TextWrapping.Wrap;
                root.Children.Add(viewed);
            }
            if (!unsaved && practice.B("skillsSaved"))
            {
                var saved = ReferenceLabel("Статистика навыков сохранена", 13, ReferenceMuted, false);
                AutomationProperties.SetAutomationId(saved, "LivePracticeSkillsSaved");
                root.Children.Add(saved);
            }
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
            var takeaway = practice.D("takeaway");
            if (takeaway.Exists && !String.IsNullOrWhiteSpace(takeaway.S("title")) && !String.IsNullOrWhiteSpace(takeaway.S("text")))
            {
                var sameTitle = takeaway.S("reason") == "clean" ||
                    String.Equals(takeaway.S("title"), lesson, StringComparison.OrdinalIgnoreCase);
                if (!sameTitle)
                {
                    var skillTitle = ReferenceLabel(takeaway.S("title"), 17, ReferenceText, true);
                    skillTitle.TextWrapping = TextWrapping.Wrap; skillTitle.Margin = new Thickness(0, 14, 0, 0);
                    AutomationProperties.SetAutomationId(skillTitle, "LivePracticeFocusSkill"); root.Children.Add(skillTitle);
                }
                var line = ReferenceLabel(takeaway.S("text"), 14, ReferenceMuted, false);
                line.TextWrapping = TextWrapping.Wrap; line.Margin = new Thickness(0, 5, 0, 0);
                if (sameTitle) line.Margin = new Thickness(0, 14, 0, 0);
                AutomationProperties.SetAutomationId(line, "LivePracticeTakeawayText"); root.Children.Add(line);
            }
            if (suggest)
            {
                string caption = "Попробовать «" + suggestion.S("title") + "»";
                var action = ActionButton("", StartSelectionSuggestion);
                var actionText = ReferenceLabel(caption, 14, Ink, false); actionText.TextWrapping = TextWrapping.Wrap;
                action.Content = actionText; action.HorizontalContentAlignment = HorizontalAlignment.Left;
                action.HorizontalAlignment = HorizontalAlignment.Left; action.MaxWidth = 540; action.Margin = new Thickness(0, 12, 0, 0);
                AutomationProperties.SetAutomationId(action, "LivePracticeSuggestion"); AutomationProperties.SetName(action, caption);
                AutomationProperties.SetHelpText(action, "Начать другую десятиминутную тренировку"); root.Children.Add(action);
            }
            var actions = new WrapPanel { Margin = new Thickness(0, 20, 0, 0) };
            bool serialComplete = SerialChapterNewlyCompleted;
            Button storyBack = null;
            if (serialComplete)
            {
                storyBack = ActionButton("К истории", LeaveSelection, true); SerialPrimary(storyBack); storyBack.IsEnabled = !unsaved;
                storyBack.Margin = new Thickness(0, 0, 8, 6); AutomationProperties.SetAutomationId(storyBack, "LivePracticeBack"); actions.Children.Add(storyBack);
            }
            Button continuation = null;
            if (practice.B("canExtend"))
            {
                var more = ActionButton(practice.I("remaining") > 0 ? "Продолжить с этого места" : "Ещё 10 минут", ExtendSelectionPractice, !serialComplete);
                if (selectionSerialRoute && !serialComplete) SerialPrimary(more);
                continuation = more; more.IsEnabled = !unsaved;
                AutomationProperties.SetHelpText(more, practice.I("remaining") > 0 ? "Вернуться к текущему документу и оставшемуся времени" : "Продолжить текущий документ ещё десять минут");
                more.Margin = new Thickness(0, 0, 8, 6); AutomationProperties.SetAutomationId(more, "LivePracticeContinue"); actions.Children.Add(more);
            }
            var repeat = ActionButton("Заново", RestartSelection, continuation == null && !serialComplete);
            repeat.IsEnabled = !unsaved;
            AutomationProperties.SetHelpText(repeat, "Начать занятие заново");
            repeat.Margin = new Thickness(0, 0, 8, 6); AutomationProperties.SetAutomationId(repeat, "LivePracticeRepeat"); actions.Children.Add(repeat);
            if (!serialComplete)
            {
                var back = ActionButton(selectionSerialRoute ? "К истории" : "К тренировкам", LeaveSelection); back.Margin = new Thickness(0, 0, 8, 6);
                back.IsEnabled = !unsaved;
                AutomationProperties.SetAutomationId(back, "LivePracticeBack"); actions.Children.Add(back);
            }
            root.Children.Add(actions);
            if (skills.Length > 0) root.Children.Add(SelectionPracticeSkills(skills));
            var scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            AutomationProperties.SetAutomationId(scroll, "LivePracticeResultScroll");
            AutomationProperties.SetHelpText(scroll, "Масштаб: " + uiScale.Factor.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
            scroll.SizeChanged += delegate { AutomationProperties.SetHelpText(scroll, "Масштаб: " + uiScale.Factor.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)); };
            KeyboardNavigation.SetTabNavigation(scroll, KeyboardNavigationMode.Cycle);
            ApplyLiveScrollStyle(scroll); center.Content = scroll;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { if (selectionRunning && PracticeFinished(selectionState) && ReferenceEquals(center.Content, scroll)) { if (unsaved && selectionSaveRetry != null) selectionSaveRetry.Focus(); else if (storyBack != null && storyBack.IsEnabled) storyBack.Focus(); else if (continuation != null && continuation.IsEnabled) continuation.Focus(); else repeat.Focus(); } }));
        }
    }
}
