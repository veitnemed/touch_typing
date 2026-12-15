using System;
using System.Linq;
using System.Text.RegularExpressions;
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

        private static Data ActiveFieldIssue(Data state)
        {
            if (state.S("lessonId") != "field-code-07") return Data.Empty;
            var active = state.D("scene").Items("windows").FirstOrDefault(w => w.B("active") && w.S("app") == "code");
            return active == null ? Data.Empty : active.D("fieldPage").D("activeIssue");
        }


        private static bool FieldVisualEqual(Data a, Data b)
        {
            if (!SelectionFieldsEqual(a, b, new[] { "lessonId", "lessonTitle", "app", "windows", "paused", "finished", "saved", "saveError", "newRecord", "errors", "solved", "total", "task", "hint", "feedback", "failed", "active", "heading", "cursor", "anchor", "field", "input", "caret", "inputAnchor", "historyOffset", "detail", "bookmarked", "consumesEscape", "prompt", "preview" })) return false;
            if (!a.D("coach").Same(b.D("coach")) || !a.D("cue").Same(b.D("cue")) || !a.D("story").Same(b.D("story"))) return false;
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

        private static string EarlierDrillCaption(Data item)
        {
            var record = item.D("earlierDrill");
            if (!record.Exists) return "";
            double seconds = record.N("seconds");
            string duration = seconds < 1 ? "< 1" : seconds.ToString("0");
            return "Прежний урок F8  ·  " + OutcomeAccuracy(record.N("accuracy")) +
                " · ошибок " + record.I("errors") + " · " + duration + " с";
        }

        private static void SetLiveCardAccessibility(Button card, Data item, string label)
        {
            string skills = LiveCardShortcuts(item), steps = LiveCardSteps(item);
            string details = label + ". " + item.S("title") + ". " + item.S("description");
            if (item.S("skill").Length > 0) details += " Навык: " + item.S("skill") + ".";
            if (steps.Length > 0) details += " " + steps + ".";
            if (item.D("best").Exists) details += " Пройдено.";
            string earlier = EarlierDrillCaption(item);
            if (earlier.Length > 0) details += " " + earlier + ".";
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

        private static string LiveSearchTerms(string text)
        {
            text = text.ToLowerInvariant().Replace('ё', 'е').Replace('−', '-');
            text = Regex.Replace(text, @"\b(?:control|контрол)\b", "ctrl");
            text = Regex.Replace(text, @"\b(?:left|right|up|down)\b", match =>
                match.Value == "left" ? "←" : match.Value == "right" ? "→" : match.Value == "up" ? "↑" : "↓");
            return Regex.Replace(text, @"\s*\+\s*", "+");
        }

        private static Regex[] LiveSearchQuery(string value)
        {
            return Regex.Split(LiveSearchTerms(value).Trim(), @"\s+").Where(x => x.Length > 0)
                .Select(x => new Regex(Regex.Escape(x) + (x.Contains("+") || Regex.IsMatch(x, "^f[0-9]+$") ? "(?![a-z0-9])" : "")))
                .ToArray();
        }

        private static string OtherSearchLayout(string value)
        {
            value = value.Trim().ToLowerInvariant();
            bool russian = Regex.IsMatch(value, "[а-яё]");
            if (russian == Regex.IsMatch(value, "[a-z]") ||
                (!Regex.IsMatch(value, "^а[0-9]{1,2}$") && value.Count(Char.IsLetter) < 3)) return null;
            var table = new Dictionary<char, char>();
            foreach (var row in TypingKeyboard.Rows)
                foreach (var cap in row)
                    if (cap.English.Length == 1 && cap.Russian.Length == 1)
                        table[russian ? cap.Russian[0] : cap.English[0]] = russian ? cap.English[0] : cap.Russian[0];
            return new string(value.Select(c => { char key; return table.TryGetValue(c, out key) ? key : c; }).ToArray());
        }

        private sealed class LiveSearchCard
        {
            public readonly Button Card;
            private readonly TextBlock detail;
            private readonly string shortcuts, index;
            private readonly KeyValuePair<string, string>[] skills;

            public LiveSearchCard(Button card, TextBlock keys, Data assignment, Data skillIndex)
            {
                Card = card;
                detail = keys;
                shortcuts = keys.Text;
                index = LiveSearchTerms(String.Join(" ", assignment.S("title"),
                    assignment.S("skill"), assignment.S("description"), shortcuts));
                skills = skillIndex.Items(assignment.S("id")).Select(x => x.Value()).Where(x => !String.IsNullOrEmpty(x))
                    .Select(x => new KeyValuePair<string, string>(x, LiveSearchTerms(x))).ToArray();
            }

            public string Match(Regex[] terms)
            {
                var missing = terms.Where(term => !term.IsMatch(index)).ToArray();
                return missing.Length == 0 ? "" : skills
                    .FirstOrDefault(candidate => missing.All(term => term.IsMatch(candidate.Value))).Key;
            }

            public bool Filter(Regex[] terms)
            {
                string skill = Match(terms);
                bool match = terms.Length == 0 || (Card.IsEnabled && skill != null);
                Card.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                detail.Text = String.Join(" · ", new[] { skill, shortcuts }.Where(s => !String.IsNullOrEmpty(s)));
                detail.Visibility = match && terms.Length > 0 && detail.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                return match && Card.IsEnabled;
            }
        }

        private Button BuildFieldAssignmentCards(Panel root, Data[] assignments, TextBox search, Button review, Data skillIndex)
        {
            var entries = new List<LiveSearchCard>();
            var summary = ReferenceLabel("", 13, ReferenceText, false);
            summary.TextWrapping = TextWrapping.Wrap; summary.Margin = new Thickness(0, 12, 0, 0);
            summary.Visibility = Visibility.Collapsed; root.Children.Add(summary);
            var title = ReferenceLabel("Тренировки  ·  " + assignments.Count(x => x.D("best").Exists) + " / " + assignments.Length, 12, ReferenceAccent, true);
            title.Margin = new Thickness(0, 12, 0, 10); root.Children.Add(title);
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
                string cardLabel = index.ToString("00");
                var numberLabel = ReferenceLabel(cardLabel, 11, ReferenceAccent, true);
                numberLabel.VerticalAlignment = VerticalAlignment.Center; heading.Children.Add(numberLabel);
                face.Children.Add(heading);
                var name = ReferenceLabel(assignment.S("title"), 17, ReferenceText, true);
                name.Margin = new Thickness(0, 7, 0, 4); name.TextWrapping = TextWrapping.Wrap; face.Children.Add(name);
                var description = ReferenceLabel(assignment.S("description"), 13, ReferenceMuted, false);
                description.TextWrapping = TextWrapping.Wrap; face.Children.Add(description);
                AddLiveCardSkill(face, assignment);
                var keys = ReferenceLabel(LiveCardShortcuts(assignment), 13, ReferenceText, false);
                keys.TextWrapping = TextWrapping.Wrap; keys.Margin = new Thickness(0, 6, 0, 0);
                keys.Visibility = Visibility.Collapsed; face.Children.Add(keys);
                entries.Add(new LiveSearchCard(card, keys, assignment, skillIndex));
                string steps = LiveCardSteps(assignment);
                if (assignment.D("best").Exists) steps += (steps.Length > 0 ? "  ·  " : "") + "Пройдено";
                if (steps.Length > 0) { var detail = ReferenceLabel(steps, 12, ReferenceMuted, false); detail.Margin = new Thickness(0, 9, 0, 0); face.Children.Add(detail); }
                string earlier = EarlierDrillCaption(assignment);
                if (earlier.Length > 0)
                {
                    var previous = ReferenceLabel(earlier, 12, ReferenceMuted, false);
                    previous.TextWrapping = TextWrapping.Wrap;
                    face.Children.Add(previous);
                }
                SetLiveCardAccessibility(card, assignment, cardLabel);
                card.Content = face; AutomationProperties.SetAutomationId(card, id == "selection-tabs" ? "SelectionStart" : "SelectionStart-" + id); cards.Children.Add(card); if (first == null && card.IsEnabled) first = card;
            }
            cards.SizeChanged += delegate {
                double width = cards.ActualWidth; if (width <= 0) return;
                int columns = width >= 900 ? 3 : width >= 600 ? 2 : 1;
                foreach (Button card in cards.Children) card.Width = Math.Max(0, (width - 12 * columns) / columns);
            };
            search.TextChanged += delegate {
                string value = search.Text.Substring(0, Math.Min(120, search.Text.Length));
                var terms = LiveSearchQuery(value);
                string label = "Найдено в разделе";
                if (terms.Length > 0 && !entries.Any(e => e.Card.IsEnabled && e.Match(terms) != null))
                {
                    var other = OtherSearchLayout(value);
                    if (other != null)
                    {
                        terms = LiveSearchQuery(other);
                        label = "В другой раскладке «" + other + "»";
                    }
                }
                int count = 0;
                first = null;
                foreach (var entry in entries)
                {
                    if (entry.Filter(terms)) { count++; if (first == null) first = entry.Card; }
                }
                if (review != null) review.Visibility = terms.Length == 0 && livePracticeSeconds == 600 ? Visibility.Visible : Visibility.Collapsed;
                title.Visibility = count > 0 || terms.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                summary.Visibility = terms.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                summary.Text = count == 0 ? "В этом разделе ничего не найдено. Esc — сбросить поиск."
                    : label + "  ·  " + count + "     Enter — к первой карточке     Esc — сбросить";
            };
            search.PreviewKeyDown += delegate(object sender, System.Windows.Input.KeyEventArgs e) {
                if (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.None ||
                    (e.Key != System.Windows.Input.Key.Enter && e.Key != System.Windows.Input.Key.Down)) return;
                e.Handled = true;
                if (!e.IsRepeat && first != null) { first.Focus(); first.BringIntoView(); }
            };
            root.Children.Add(cards); return first;
        }
        private LabSceneView fieldScene;
        private LabSceneView selectionDemoFieldScene;
        private void FieldPointer(string source, string action, params object[] fields)
        {
            if (!selectionRunning || selectionState.B("paused") || selectionState.B("finished")) return;
            if (selectionDemoActive) { StopSelectionDemo(true, true); return; }
            bool wasReady = selectionDemoReady; DismissSelectionDemoReady();
            var args = new List<object> { "session", selectionState.S("session"), "source", source, "action", action };
            var active = selectionState.D("scene").Items("windows").FirstOrDefault(w => w.B("active"));
            if (active != null && active.S("id").Length > 0) { args.Add("windowId"); args.Add(active.S("id")); }
            args.AddRange(fields);
            var next = Request("selection-pointer", args.ToArray());
            if (!next.Exists) return;
            Data previous = selectionState;
            bool episode = SelectionEpisodeChanged(previous, next);
            bool changed = episode || !FieldVisualEqual(previous, next); selectionState = next;
            if (episode) ResetSelectionEpisode();
            if (next.B("finished") && selectionCapture != null) selectionCapture.Suspend(true);
            if ((changed || wasReady) && (wasReady || !RefreshFieldNotebook(previous))) RenderSelection(); else UpdateSelectionPracticeStatus();
        }
        private LabSceneView CreateFieldScene()
        {
            var view = new LabSceneView { Focusable = true, MinHeight = 118 };
            AutomationProperties.SetAutomationId(view, "FieldScene");
            view.DossierViewportChanged += delegate {
                Dispatcher.BeginInvoke(new Action(delegate {
                    if (selectionRunning && ReferenceEquals(selectionDemoActive ? selectionDemoFieldScene : fieldScene, view)) UpdateSelectionPracticeStatus();
                }));
            };
            view.NotebookPointer += delegate(string action, int cell, int offset, int anchor, string cellId)
            { FieldPointer("notebook", action, "cell", cell, "offset", offset, "anchor", anchor, "cellId", cellId ?? ""); };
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
            "session", "lessonId", "windows", "paused", "finished", "task", "solved", "total", "errors",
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
                !previous.D("coach").Same(state.D("coach")) || !previous.D("cue").Same(state.D("cue"))) return false;

            var scene = state.D("scene");
            if (!scene.Exists || !scene.D("terminalWindow").Exists) return false;
            fieldScene.Update(scene, scene.S("presentationApp", labApp), state.D("story"));
            return true;
        }

        private bool RefreshFieldNotebook(Data previous)
        {
            var state = selectionState;
            if (fieldScene == null || !fieldScene.IsVisible || selectionDemoActive || selectionDemoReady ||
                state.B("finished") || state.B("paused") || !state.S("lessonId").StartsWith("field-code-") ||
                !SelectionFieldsEqual(previous, state, new[] { "lessonId", "paused", "finished", "solved", "errors", "task", "hint", "feedback", "failed", "preview" }) ||
                !previous.D("coach").Same(state.D("coach")) || !previous.D("cue").Same(state.D("cue")) ||
                ActiveFieldIssue(previous).Exists != ActiveFieldIssue(state).Exists) return false;
            var scene = state.D("scene");
            if (!scene.Exists) return false;
            UpdateEditorPosition(state);
            fieldScene.Update(scene, scene.S("presentationApp", labApp), state.D("story"));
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
            sceneView.NativeEditorStatus = UsesEditorStatus && !state.B("finished");
            sceneView.SetFieldEditorSwitcher(!scene.B("switcher") && state.I("preview", -1) >= 0 ? state.D("switcher") : Data.Empty, state.I("preview", -1));
            // The same FrameworkElement is reparented on every redraw. The previous
            // header shifted its attached row, so restore the scene row before reuse.
            Grid.SetRow(sceneView, 0);
            sceneView.Update(scene, presentation, selectionSceneStory); frame.Children.Add(sceneView);
            if (state.D("coach").Exists) { RenderTerminalCoach(frame, state); return; }
            if (state.B("finished"))
            {
                var result = new StackPanel { Margin = new Thickness(18, 12, 18, 12) };
                CoachLine(result, state.S("feedback", state.S("task")), 17, "#d9f1e4", true, "FieldResult");
                AppendSingleOutcomeMetrics(result, state);
                bool unsaved = SelectionHasUnsavedResult();
                selectionSaveRetry = null;
                if (unsaved)
                {
                    string error = SelectionSaveMessage();
                    CoachLine(result, error, 12, "#ef9696", false, "FieldSaveError");
                    AppendSelectionSaveActions(result);
                }
                else AppendSingleOutcomeActions(result, false);
                Grid.SetRow(result, 1); frame.Children.Add(result);
            }
            center.Content = frame; frame.Focus();
            if (SelectionHasUnsavedResult()) FocusSelectionSaveRetry();
            else if (state.B("finished")) FocusSingleOutcome();
        }
        private void RetryFieldSave()
        {
            if (!selectionRunning || !selectionState.B("finished") || !SelectionHasUnsavedResult()) return;
            var previous = selectionState;
            var next = Request("selection-result");
            if (!next.Exists) return;
            bool episode = SelectionEpisodeChanged(previous, next);
            selectionState = next;
            if (episode) ResetSelectionEpisode();
            if (!next.B("finished"))
            {
                if (selectionCapture != null) selectionCapture.Resume();
                StartSelectionPolling();
            }
            RenderSelection();
        }
    }
}
