using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private static bool IsExpressMission(string id) { return id == "night-express" || id.StartsWith("field-"); }

        private static bool FieldVisualEqual(Data a, Data b)
        {
            if (!SelectionFieldsEqual(a, b, new[] { "lessonId", "lessonTitle", "app", "windows", "paused", "finished", "saved", "saveError", "newRecord", "errors", "solved", "total", "task", "hint", "feedback", "failed", "active", "heading", "cursor", "anchor", "field", "input", "caret", "inputAnchor", "historyOffset", "detail", "bookmarked", "consumesEscape", "prompt", "preview" })) return false;
            if (!a.D("coach").Same(b.D("coach"))) return false;
            if (a.B("finished") && a.S("seconds") != b.S("seconds")) return false;
            if (!a.D("scene").Same(b.D("scene"))) return false;
            if (!SelectionItemsEqual(a.Items("tabs"), b.Items("tabs"), new[] { "title", "path", "kind" }) ||
                !SelectionItemsEqual(a.Items("columns"), b.Items("columns"), null) ||
                !SelectionItemsEqual(a.Items("history"), b.Items("history"), null)) return false;
            var na = a.D("notebook"); var nb = b.D("notebook");
            if (na.Exists != nb.Exists || !SelectionFieldsEqual(na, nb, new[] { "selected", "count" }) ||
                !SelectionItemsEqual(na.Items("cells"), nb.Items("cells"), new[] { "code", "execution", "output", "status", "pasted" })) return false;
            var x = a.D("switcher"); var y = b.D("switcher");
            if (x.Exists != y.Exists || !SelectionItemsEqual(x.Items(), y.Items(), null)) return false;
            using (var left = a.Items("rows").GetEnumerator()) using (var right = b.Items("rows").GetEnumerator())
            {
                while (true) {
                    bool moreLeft = left.MoveNext(), moreRight = right.MoveNext();
                    if (moreLeft != moreRight) return false;
                    if (!moreLeft) return true;
                    if (!SelectionItemsEqual(left.Current.Items(), right.Current.Items(), null)) return false;
                }
            }
        }
        private static string LiveCardShortcuts(Data item)
        {
            var parts = item.Items("shortcuts").Select(x => x.Value()).Where(x => !String.IsNullOrWhiteSpace(x)).ToArray();
            return parts.Length > 0 ? String.Join(" · ", parts) : item.S("shortcuts");
        }

        private static string LiveCardSteps(Data item)
        {
            int total = item.I("total");
            if (total <= 0) return "";
            int last = total % 10, lastTwo = total % 100;
            string noun = last == 1 && lastTwo != 11 ? "шаг" : last >= 2 && last <= 4 && (lastTwo < 12 || lastTwo > 14) ? "шага" : "шагов";
            return total + " " + noun;
        }

        private static void SetLiveCardAccessibility(Button card, Data item, string label)
        {
            string skills = LiveCardShortcuts(item), steps = LiveCardSteps(item);
            string details = label + ". " + item.S("title") + ". " + item.S("description");
            if (steps.Length > 0) details += " " + steps + ".";
            if (item.D("best").Exists) details += " Пройдено.";
            if (skills.Length > 0)
            {
                string id = item.S("id");
                string prefix = id.StartsWith("field-basics-", StringComparison.Ordinal) ? "Команды" :
                    id.StartsWith("field-terminal-", StringComparison.Ordinal) ? "Приёмы" : "Сочетания";
                string hint = prefix + ": " + skills;
                card.ToolTip = hint; AutomationProperties.SetHelpText(card, hint); details += " " + hint + ".";
            }
            AutomationProperties.SetName(card, details);
        }

        private Button BuildFieldAssignmentCards(Panel root, Data[] assignments, bool terminalLessons = false)
        {
            var title = ReferenceLabel((terminalLessons ? "УРОКИ" : "МИССИИ") + "  ·  ПРОЙДЕНО  " + assignments.Count(x => x.D("best").Exists) + " / " + assignments.Length, 12, ReferenceAccent, true);
            title.Margin = new Thickness(0, 22, 0, 10); root.Children.Add(title);
            var cards = new WrapPanel(); Button first = null; int number = 0;
            foreach (var assignment in assignments)
            {
                string id = assignment.S("id"); int index = ++number;
                var card = ArcadeCard(delegate { StartSelection(id); });
                card.Width = 325; card.MinHeight = 150; card.Margin = new Thickness(0, 0, 12, 12);
                card.IsEnabled = assignment.B("available");
                ModeCard(card, Ui.Brush("#211f27"), Ui.Brush("#50485a"));
                var face = Stack();
                var heading = new DockPanel();
                var badge = LiveMissionBadge(assignment.S("icon"));
                if (badge != null) { DockPanel.SetDock(badge, Dock.Right); heading.Children.Add(badge); }
                string cardLabel = (terminalLessons ? "УРОК  " : "МИССИЯ  ") + index.ToString("00");
                var numberLabel = ReferenceLabel(cardLabel, 11, ReferenceAccent, true);
                numberLabel.VerticalAlignment = VerticalAlignment.Center; heading.Children.Add(numberLabel);
                face.Children.Add(heading);
                var name = ReferenceLabel(assignment.S("title"), 17, ReferenceText, true);
                name.Margin = new Thickness(0, 7, 0, 4); name.TextWrapping = TextWrapping.Wrap; face.Children.Add(name);
                var description = ReferenceLabel(assignment.S("description"), 13, ReferenceMuted, false);
                description.TextWrapping = TextWrapping.Wrap; face.Children.Add(description);
                string steps = LiveCardSteps(assignment);
                if (assignment.D("best").Exists) steps += (steps.Length > 0 ? "  ·  " : "") + "Пройдено";
                if (steps.Length > 0) { var detail = ReferenceLabel(steps, 12, ReferenceMuted, false); detail.Margin = new Thickness(0, 9, 0, 0); face.Children.Add(detail); }
                SetLiveCardAccessibility(card, assignment, cardLabel);
                card.Content = face; AutomationProperties.SetAutomationId(card, "SelectionStart-" + id); cards.Children.Add(card); if (first == null && card.IsEnabled) first = card;
            }
            cards.SizeChanged += delegate {
                double width = cards.ActualWidth; if (width <= 0) return;
                int columns = width >= 900 ? 3 : width >= 600 ? 2 : 1;
                foreach (Button card in cards.Children) card.Width = Math.Max(0, (width - 12 * columns) / columns);
            };
            root.Children.Add(cards); return first;
        }
        private LabSceneView fieldScene;
        private LabSceneView selectionDemoFieldScene;
        private void FieldPointer(string source, string action, params object[] fields)
        {
            if (!selectionRunning || selectionDemoActive || selectionState.B("paused") || selectionState.B("finished")) return;
            bool wasReady = selectionDemoReady; DismissSelectionDemoReady();
            var args = new List<object> { "session", selectionState.S("session"), "source", source, "action", action };
            var active = selectionState.D("scene").Items("windows").FirstOrDefault(w => w.B("active"));
            if (active != null && active.S("id").Length > 0) { args.Add("windowId"); args.Add(active.S("id")); }
            args.AddRange(fields);
            var next = Request("selection-pointer", args.ToArray());
            if (!next.Exists) return;
            bool changed = !FieldVisualEqual(selectionState, next); selectionState = next;
            if (next.B("finished") && selectionCapture != null) selectionCapture.Suspend(true);
            if (changed || wasReady) RenderSelection();
        }
        private LabSceneView CreateFieldScene()
        {
            var view = new LabSceneView { Focusable = true, MinHeight = 118 };
            AutomationProperties.SetAutomationId(view, "FieldScene");
            view.NotebookCommand += delegate(string action, int cell, int offset) { FieldPointer("notebook", action, "cell", cell, "offset", offset); };
            view.ChromeSurfaceCommand += delegate(string action, string owner, int slot) { FieldPointer("chrome", action, "owner", owner, "slot", slot); };
            view.ExplorerCommand += delegate(string action, string path) { FieldPointer("explorer", action, "path", path); };
            view.EditorSurfaceCommand += delegate(string action, string owner, int slot) { FieldPointer("editor", action, "owner", owner, "slot", slot); };
            view.PickerCommand += delegate(string action, int index) { FieldPointer("picker", action, "index", index); };
            view.TerminalCommand += delegate(string action, string id) { FieldPointer("terminal", action, "id", id); };
            view.BrowserHistoryCommand += delegate(string action, string path) { FieldPointer("browser-history", action, "path", path); };
            view.BrowserTabCommand += delegate(string action, string index) { int value; if (!Int32.TryParse(index, out value)) value = -1; FieldPointer("browser-tabs", action, "index", value); };
            view.FieldPageCommand += delegate(string action, int index) { FieldPointer("field-page", action, "index", index); };
            view.FieldConfirmationCommand += delegate(string action) { FieldPointer("confirmation", action); };
            return view;
        }
        private static readonly string[] TerminalFrameFields = {
            "session", "lessonId", "windows", "paused", "finished", "task", "solved", "total",
            "feedback", "hint", "failed", "consumesEscape"
        };

        // Keep the focused frame alive while typing. The command line belongs to
        // the scene. The footer only changes on a step, hint or escape-mode change.
        private bool RefreshTerminalLine(Data previous)
        {
            Data state = selectionState;
            if (state.S("app") != "terminal" || selectionDemoActive || selectionDemoReady ||
                state.B("finished") || state.B("paused") || fieldScene == null ||
                !ReferenceEquals(fieldScene.Parent, center.Content) || !fieldScene.IsVisible ||
                previous.S("input") == state.S("input") ||
                !SelectionFieldsEqual(previous, state, TerminalFrameFields) ||
                !previous.D("coach").Same(state.D("coach"))) return false;

            var scene = state.D("scene");
            if (!scene.Exists || !scene.D("terminalWindow").Exists) return false;
            fieldScene.Update(scene, scene.S("presentationApp", labApp));
            return true;
        }

        private void RenderFieldMission()
        {
            var state = selectionState; var scene = state.D("scene");
            var frame = new Grid { Background = Ui.Brush("#101720"), Focusable = true };
            frame.RowDefinitions.Add(new RowDefinition()); frame.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            if (selectionDemoActive && selectionDemoFieldScene == null) selectionDemoFieldScene = CreateFieldScene();
            if (!selectionDemoActive && fieldScene == null) fieldScene = CreateFieldScene();
            var sceneView = selectionDemoActive ? selectionDemoFieldScene : fieldScene;
            var previousParent = VisualTreeHelper.GetParent(sceneView) as Panel;
            if (previousParent != null) previousParent.Children.Remove(sceneView);
            string presentation = scene.S("presentationApp", labApp);
            sceneView.FieldFinished = state.B("finished");
            sceneView.SetFieldEditorSwitcher(!scene.B("switcher") && state.I("preview", -1) >= 0 ? state.D("switcher") : Data.Empty, state.I("preview", -1));
            sceneView.Update(scene, presentation); frame.Children.Add(sceneView);
            if (state.D("coach").Exists) { RenderTerminalCoach(frame, state); return; }
            var footer = new Grid { Background = Ui.Brush("#202a37"), MinHeight = 74 };
            if (!state.B("finished") || selectionDemoActive) footer.Height = 104;
            footer.ColumnDefinitions.Add(new ColumnDefinition()); footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var messages = new StackPanel { Margin = new Thickness(18, 8, 12, 8), VerticalAlignment = VerticalAlignment.Center };
            if (state.B("finished"))
            {
                string result = state.S("feedback"); if (String.IsNullOrWhiteSpace(result) || result == "Готово к работе") result = state.S("task", "Задание выполнено");
                var title = ExpressText(result, 17, "#d9f1e4", true); title.TextWrapping = TextWrapping.Wrap; AutomationProperties.SetAutomationId(title, "FieldResult"); messages.Children.Add(title);
                string summary = state.I("errors") + " ошибок  ·  " + state.N("seconds").ToString("0.#") + " с" + (state.B("newRecord") ? "  ·  Новый рекорд" : "");
                var stats = ExpressText(summary, 12, "#b5c5d4"); stats.Margin = new Thickness(0, 3, 0, 0); messages.Children.Add(stats);
                if (!state.B("saved", true)) { var error = ExpressText(state.S("saveError", "Не удалось сохранить результат."), 12, "#ee9999"); error.TextWrapping = TextWrapping.Wrap; messages.Children.Add(error); }
                var actions = ExpressText(state.B("saved", true) ? "Enter — ещё раз  ·  Esc — в каталог" : "Enter / Ctrl+S — повторить сохранение  ·  Esc — в каталог", 12, "#b5c5d4");
                actions.TextWrapping = TextWrapping.Wrap; actions.Margin = new Thickness(0, 4, 0, 0); AutomationProperties.SetAutomationId(actions, "SelectionHint"); messages.Children.Add(actions);
            }
            else
            {
                var task = ExpressText(state.S("task"), 14, "#edf2f7", true); task.TextWrapping = TextWrapping.Wrap; AutomationProperties.SetAutomationId(task, "SelectionTask"); messages.Children.Add(task);
                string feedback = state.S("feedback"), hintText = state.S("hint"); if (feedback == "Готово к работе") feedback = "";
                string detail = feedback.Length > 0 ? feedback : hintText.Length > 0 ? hintText : "F1 — подсказка";
                if (feedback.Length > 0 && hintText.Length > 0 && feedback.IndexOf(hintText, StringComparison.OrdinalIgnoreCase) < 0 && hintText.IndexOf(feedback, StringComparison.OrdinalIgnoreCase) < 0) detail += "  ·  " + hintText;
                var hint = ExpressText(detail, 12, state.B("failed") ? "#ef9696" : "#b5c5d4"); hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new Thickness(0, 4, 0, 0); AutomationProperties.SetAutomationId(hint, "SelectionHint"); messages.Children.Add(hint);
            }
            footer.Children.Add(new ScrollViewer { Content = messages, Focusable = false,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            int total = state.I("total"), step = state.B("finished") ? total : Math.Min(total, state.I("solved") + 1);
            var progressColumn = new StackPanel { Margin = new Thickness(12, 8, 20, 8), VerticalAlignment = VerticalAlignment.Center };
            var progress = ExpressText("ШАГ  " + step + " / " + total, 12, "#afbecd", true); AutomationProperties.SetAutomationId(progress, "SelectionProgress"); progressColumn.Children.Add(progress);
            if (!state.B("finished")) { var escape = ExpressText(state.B("consumesEscape") ? "Esc — отмена" : "Esc — пауза", 11, "#9fb0c2"); escape.Margin = new Thickness(0, 5, 0, 0); AutomationProperties.SetAutomationId(escape, "FieldEscapeHint"); progressColumn.Children.Add(escape); }
            if (!state.B("finished")) progressColumn.Children.Add(SelectionDemoButton());
            Grid.SetColumn(progressColumn, 1); footer.Children.Add(progressColumn);
            Grid.SetRow(footer, 1); frame.Children.Add(footer);
            center.Content = frame; frame.Focus();
        }
        private void RetryFieldSave()
        {
            if (!selectionRunning || !selectionState.B("finished") || selectionState.B("saved", true)) return;
            var next = Request("selection-result");
            if (next.Exists) { selectionState = next; RenderSelection(); }
        }
    }
}
