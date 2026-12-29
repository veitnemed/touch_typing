using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private const string SelectionPage = "Выделение и вкладки";
        private bool selectionRunning;
        private string selectionLessonId = "selection-tabs";
        private Data selectionState = Data.Empty;
        private readonly HashSet<string> selectionLocalNotebookKeys = new HashSet<string>();
        private LabKeyboardCapture selectionCapture;
        private readonly HashSet<string> selectionModifiers = new HashSet<string>();
        private readonly Dictionary<string, string> selectionKeypadDown = new Dictionary<string, string>();
        private Button selectionPauseButton, selectionSaveRetry, selectionSinglePrimary;
        private bool selectionTabConsumed, selectionPickerEscapeDown;
        private ScrollViewer selectionEditorScroll;
        private string selectionScrollFile = "", selectionLastRenderedFile = "";
        private int selectionLastRenderedCaret = -1;
        private bool terminalPracticeTab;
        private readonly Dictionary<string, Point> selectionScrollPositions = new Dictionary<string, Point>();
        private readonly HashSet<string> selectionAvailableIds = new HashSet<string>(StringComparer.Ordinal);

        private TextBox selectionSearch;

        private void OpenSelectionCatalog(string query = "")
        {
            if (active || selectionRunning || !EnsureMenuEngine()) return;
            page = SelectionPage;
            beginControl = null;
            var catalog = Request("lab-catalog", "desktopProfile", labDesktopProfile, "menuOnly", true, "skillsFor", labApp);
            var root = Stack(); root.Margin = new Thickness(34, 24, 34, 30); root.MaxWidth = 1120;
            var back = ActionButton("‹  К списку Live", ReturnToLiveCatalog);
            back.HorizontalAlignment = HorizontalAlignment.Left;
            AutomationProperties.SetAutomationId(back, "SelectionCatalogBack"); root.Children.Add(back);
            var selectedClass = catalog.Items("classes").FirstOrDefault(x => x.S("id") == labApp);
            string title = selectedClass != null ? selectedClass.S("title") : "VS Code";
            var header = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            var field = Stack();
            field.Width = 250; DockPanel.SetDock(field, Dock.Right);
            var search = selectionSearch = LibraryInput("Найти занятие в разделе «" + title + "»", 120);
            AutomationProperties.SetAutomationId(search, "LiveCourseSearch");
            AutomationProperties.SetAcceleratorKey(search, "Ctrl+F");
            search.ToolTip = "Поиск в этом разделе. Enter переходит к первой карточке. Esc очищает поиск.";
            search.Unloaded += delegate { if (ReferenceEquals(search, selectionSearch)) selectionSearch = null; };
            field.Children.Add(ReferenceLabel("Навык или клавиши  ·  Ctrl+F", 12, ReferenceMuted, true));
            field.Children.Add(search); header.Children.Add(field);
            var heading = TerminalHeading(title); heading.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(heading); root.Children.Add(header);
            int durationIndex = root.Children.Count;
            var assignments = selectedClass == null ? new Data[0] : selectedClass.Items("assignments").ToArray();
            Button terminalTab = null;
            if (labApp == "terminal")
            {
                var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 18, 0, 0) };
                var basics = ActionButton("С нуля", delegate { terminalPracticeTab = false; OpenSelectionCatalog(search.Text); }, !terminalPracticeTab);
                var practice = ActionButton("Практика", delegate { terminalPracticeTab = true; OpenSelectionCatalog(search.Text); }, terminalPracticeTab);
                AutomationProperties.SetAutomationId(basics, "TerminalCourseBasics");
                AutomationProperties.SetAutomationId(practice, "TerminalCoursePractice");
                AutomationProperties.SetHelpText(basics, "Пошаговые уроки для начинающих");
                AutomationProperties.SetHelpText(practice, "Практические тренировки терминала");
                tabs.Children.Add(basics); tabs.Children.Add(practice); root.Children.Add(tabs);
                terminalTab = terminalPracticeTab ? practice : basics;
                if (!terminalPracticeTab) assignments = selectedClass == null ? new Data[0] : selectedClass.Items("terminalLessons").ToArray();
            }
            var mission = catalog.D("selection").D("mission");
            if (labApp == "code" && assignments.Length > 0)
            {
                if (mission.Exists && mission.B("available") && !assignments.Any(x => x.S("id") == "night-express")) assignments = new[] { mission }.Concat(assignments).ToArray();
                assignments = assignments.OrderBy(x => x.S("id") == "night-express" ? 0 : 1).ToArray();
            }
            if (labApp == "code")
            {
                var lessons = catalog.D("selection").Items("lessons").ToArray();
                if (lessons.Length == 0 && catalog.D("selection").B("available")) lessons = new[] { catalog.D("selection") };
                assignments = assignments.Concat(lessons.Where(lesson => !assignments.Any(item => item.S("id") == lesson.S("id")))).ToArray();
            }
            selectionAvailableIds.Clear();
            foreach (var item in assignments.Where(item => item.B("available")))
                if (!String.IsNullOrWhiteSpace(item.S("id"))) selectionAvailableIds.Add(item.S("id"));
            // Both terminal tabs belong to the same module, so recommendations can
            // cross the beginner/practice boundary without offering another app.
            if (labApp == "terminal" && selectedClass != null)
                foreach (var item in selectedClass.Items("assignments").Concat(selectedClass.Items("terminalLessons")).Where(item => item.B("available")))
                    if (!String.IsNullOrWhiteSpace(item.S("id"))) selectionAvailableIds.Add(item.S("id"));
            Button review = null;
            if (selectedClass != null)
            {
                var next = selectedClass.D("review");
                string destination = next.S("id");
                if (next.S("app") == labApp && selectionAvailableIds.Contains(destination) &&
                    !String.IsNullOrWhiteSpace(next.S("title")) && !String.IsNullOrWhiteSpace(next.S("skill")))
                {
                    string caption = "Закрепить навык «" + next.S("skill") + "»  ·  " + next.S("title");
                    review = ActionButton("", delegate { StartSelection(destination, recall: true); });
                    var copy = ReferenceLabel(caption, 14, Ink, true); copy.TextWrapping = TextWrapping.Wrap;
                    review.Content = copy; review.Margin = new Thickness(0, 12, 0, 0);
                    review.HorizontalContentAlignment = HorizontalAlignment.Left;
                    AutomationProperties.SetAutomationId(review, "SelectionCatalogReview");
                    AutomationProperties.SetName(review, caption + ". 10 минут. Начать без образца");
                    AutomationProperties.SetHelpText(review, "Подсказки по F1 и F7 останутся доступны.");
                    root.Children.Insert(durationIndex, review);
                }
            }
            root.Children.Insert(durationIndex, SelectionDurationChoice(review, search));
            Button assignmentCard = BuildFieldAssignmentCards(root, assignments, search, review, catalog.D("practiceSkills"));
            search.Text = query;
            var scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            AutomationProperties.SetAutomationId(scroll, "SelectionCatalogScroll");
            ApplyLiveScrollStyle(scroll); center.Content = scroll;
            UpdateHeader();
            if (terminalTab != null) terminalTab.Focus();
            else if (assignmentCard != null) assignmentCard.Focus();
        }

        private void StartSelection() { StartSelection("selection-tabs"); }
        private void StartSelection(string id, bool allowHeldModifiers = false, bool recall = false, string navigationLayout = null)
        {
            selectionPauseDemoArmed = false;
            if (SelectionHasUnsavedResult()) { SelectionSaveBlocked(); return; }
            StopSelectionDemo(false, false);
            if (!allowHeldModifiers && Keyboard.Modifiers != ModifierKeys.None) { SetNotice("Отпустите модификаторы, затем начните тренировку."); return; }
            if (!EnsureMenuEngine())
            {
                if (PracticeFinished(selectionState)) { ShowSelectionPracticeError("Не удалось открыть тренировку. Попробуйте ещё раз."); return; }
                if (selectionRunning) { SetNotice("Не удалось открыть тренировку. Текущий результат сохранён на экране."); return; }
                if (IsExpressMission(id) && expressHeader != null) ExpressEngineFailure(); return;
            }
            var fields = new List<object> { "id", id, "desktopProfile", labDesktopProfile, "practiceSeconds", IsNavigationCourse(id) ? 0 : livePracticeSeconds,
                "nativeLayout", KnownNativeLessonLayout(KeyboardLayout(0)) ?? "" };
            if (id == "navigation-text" || id == "navigation-switch")
            {
                string selected = navigationLayout ?? (selectionRunning && selectionLessonId == id ?
                    selectionState.D("navigationTarget").S("sessionLayout") : TypingPracticeLayout());
                fields.Add("layout"); fields.Add(selected == "RU" ? "RU" : "EN");
            }
            if (id == "night-express" && verifyMode) { fields.Add("verifyClock"); fields.Add(true); fields.Add("seed"); fields.Add(417); }
            if (recall) { fields.Add("recall"); fields.Add(true); }
            var next = Request("selection-start", fields.ToArray());
            if (!next.Exists)
            {
                if (PracticeFinished(selectionState)) { ShowSelectionPracticeError("Не удалось открыть тренировку. Попробуйте ещё раз."); return; }
                if (selectionRunning) { SetNotice("Не удалось открыть тренировку. Текущий результат сохранён на экране."); return; }
                if (IsExpressMission(id) && expressHeader != null) ExpressEngineFailure(); return;
            }
            selectionLessonId = id; selectionRunning = true; selectionState = next;
            if (IsExpressMission(id)) { selectionPauseButton = null; if (expressHeader == null) SetExpressShell(true); }
            else if (expressHeader != null) SetExpressShell(false);
            selectionModifiers.Clear(); selectionLocalNotebookKeys.Clear(); selectionTabConsumed = selectionPickerEscapeDown = false;
            selectionKeypadDown.Clear();
            if (fieldScene != null) fieldScene.ResetViewport();
            if (expressNotebookView != null) expressNotebookView.ResetViewport();
            selectionScrollPositions.Clear(); selectionEditorScroll = null; selectionScrollFile = ""; selectionLastRenderedFile = ""; selectionLastRenderedCaret = -1;
            try
            {
                if (selectionCapture != null) selectionCapture.Dispose();
                selectionCapture = new LabKeyboardCapture(new WindowInteropHelper(this).Handle, Dispatcher, SelectionPhysicalKey, editorNavigation: true);
            }
            catch (Exception error)
            {
                selectionRunning = false; Request("selection-leave"); SetSelectionEditorHeader(false); SetExpressShell(false);
                SetNotice("Не удалось перехватить клавиатуру: " + error.Message); OpenSelectionCatalog(); return;
            }
            RenderSelection();
            StartSelectionPolling();
        }

        private void SelectionPhysicalKey(int vk, int scan, bool extended, bool down, bool repeat, string text, IntPtr layout)
        {
            if (!selectionRunning || selectionState.B("paused") || selectionState.B("finished")) return;
            string demoKey = scan == 0 ? PhysicalKey(KeyInterop.KeyFromVirtualKey(vk)) : ScanKey(scan, extended, vk);
            if (RouteCapturedMouseResetKey(demoKey, down, selectionModifiers)) return;
            if (demoKey == "F7" && !selectionState.B("finished"))
            {
                if (down && !repeat && selectionLessonId != "navigation-switch" && selectionLessonId != "navigation-text") { if (selectionDemoActive) StopSelectionDemo(true, true); else StartSelectionDemo(); }
                return;
            }
            // A release alone, including synthetic releases during a change
            // of input language, is not a request to dismiss a demonstration.
            if (selectionDemoActive && !down && !selectionModifiers.Contains(demoKey)) return;
            if (down && selectionDemoActive && demoKey == "Esc")
            { StopSelectionDemo(false, false); PauseSelection(); return; }
            if (selectionDemoActive)
            { StopSelectionDemo(true, false); DismissSelectionDemoReady(); RenderSelection(); }
            else if (down && selectionDemoReady) { DismissSelectionDemoReady(); RenderSelection(); }
            // Windows can synthesize extended Shift events around keypad navigation.
            if (scan == 0x22a || scan == 0x236 || extended && (scan == 0x2a || scan == 0x36)) return;
            string key = scan == 0 ? PhysicalKey(KeyInterop.KeyFromVirtualKey(vk)) : ScanKey(scan, extended, vk);
            if (String.IsNullOrEmpty(key)) key = PhysicalKey(KeyInterop.KeyFromVirtualKey(vk));
            string alias = TypingKeyboard.NavigationAlias(key);
            if (alias != null)
            {
                string resolved;
                // Use the lock mode from the initial press for repeats and release.
                if (!selectionKeypadDown.TryGetValue(key, out resolved))
                {
                    if (!down) return;
                    resolved = Keyboard.IsKeyToggled(Key.NumLock) ? key : alias;
                    selectionKeypadDown.Add(key, resolved);
                }
                if (!down) selectionKeypadDown.Remove(key);
                key = resolved;
            }
            var notebookView = (selectionLessonId == "night-express" && selectionState.I("active") == 0 ||
                selectionLessonId == "run-cells" && selectionState.D("notebook").Exists) ? expressNotebookView :
                selectionLessonId.StartsWith("field-code-") ? fieldScene : null;
            if (selectionLocalNotebookKeys.Contains(key))
            {
                if (!down) selectionLocalNotebookKeys.Remove(key);
                return;
            }
            if (key == "F9" && selectionState.S("app") == "terminal" && selectionModifiers.Count == 0 &&
                !selectionState.D("picker").Exists && !selectionState.D("switcher").Exists && !selectionState.D("find").Exists)
            {
                var scene = selectionState.D("scene");
                var active = scene.Items("windows").FirstOrDefault(w => w.B("active"));
                var page = active == null ? Data.Empty : active.D("fieldPage");
                bool modal = scene.D("terminalWindow").B("menu") || scene.B("overview") || scene.B("switcher") || scene.B("screenshot") || scene.B("showDesktop") ||
                    scene.S("desktopOverlay").Length > 0 || page.D("fileMenu").Exists || page.D("confirmation").Exists ||
                    page.D("properties").Exists || (active != null && active.D("chromeMenu").Exists);
                if (!modal) { if (down && !repeat) PauseSelection(); return; }
            }
            if (down && !repeat && selectionLessonId.StartsWith("field-") && selectionModifiers.Count == 0 &&
                fieldScene != null && (fieldScene.FieldDossierViewportKey(key) || fieldScene.FieldMailViewportKey(key)))
            { selectionLocalNotebookKeys.Add(key); return; }
            bool localMenuKey = key == "Esc" || key == "Up" || key == "Down" || key == "Enter" || key == "NumEnter";
            bool openNotebookMenu = key == "F10" && (selectionModifiers.Contains("LShift") || selectionModifiers.Contains("RShift"));
            if (down && notebookView != null && (notebookView.HasLocalWorkbenchMenu && localMenuKey || openNotebookMenu))
            {
                if (notebookView.NotebookViewportKey(key == "NumEnter" ? "Enter" : key, openNotebookMenu))
                { selectionLocalNotebookKeys.Add(key); return; }
            }
            if (key == "Esc")
            {
                // An overlay closes on key-down; forward repeats and the matching
                // release even after it disappears from the next state.
                bool consumesEscape = selectionState.B("consumesEscape") || selectionState.D("picker").Exists ||
                    selectionState.D("switcher").Exists || selectionState.D("find").Exists;
                if (down && consumesEscape) selectionPickerEscapeDown = true;
                if (!selectionPickerEscapeDown) { if (down && !repeat) PauseSelection(); return; }
                if (!down) selectionPickerEscapeDown = false;
            }
            if (key.Length == 0) return;
            bool modifier = key == "LCtrl" || key == "RCtrl" || key == "LShift" || key == "RShift" || key == "LAlt" || key == "RAlt" || key == "LSuper" || key == "RSuper";
            if (modifier)
            {
                if (down) selectionModifiers.Add(key); else selectionModifiers.Remove(key);
                // Modifier auto-repeat does not constitute another physical press.
                if (down && repeat) return;
            }
            bool shiftOnly = selectionModifiers.Count > 0 && selectionModifiers.All(value => value == "LShift" || value == "RShift");
            bool focusTab = !selectionLessonId.StartsWith("field-") && !((selectionLessonId == "run-cells" || selectionLessonId == "night-express" && selectionState.I("active") == 0) && selectionState.D("notebook").B("editing")) && !selectionState.D("picker").Exists && !selectionState.D("switcher").Exists &&
                (selectionModifiers.Count == 0 || shiftOnly);
            if (key == "Tab" && (selectionTabConsumed || down && focusTab))
            {
                if (down && !repeat)
                {
                    selectionTabConsumed = true;
                    // Tab may itself dismiss the demo. Attach the replacement
                    // controls before moving focus, even for an immediate Enter.
                    if (selectionPauseButton != null)
                    {
                        if (!selectionPauseButton.IsVisible) center.UpdateLayout();
                        UIElement target = selectionPauseButton.IsKeyboardFocusWithin
                            ? center.Content as UIElement : selectionPauseButton;
                        if (target != null) target.Focus();
                    }
                }
                if (!down) selectionTabConsumed = false;
                return;
            }
            bool pauseFocused = selectionPauseButton != null && selectionPauseButton.IsKeyboardFocusWithin;
            if (pauseFocused && down && !repeat && selectionModifiers.Count == 0 &&
                !selectionState.D("picker").Exists && !selectionState.D("switcher").Exists &&
                (key == "Enter" || key == "NumEnter" || key == "Space")) { PauseSelection(); return; }
            if (pauseFocused && down && !modifier)
            {
                var editorFocus = center.Content as UIElement;
                if (editorFocus != null) editorFocus.Focus();
            }
            // Match shortcuts by key position, but interpret text under the
            // active layout. Never send text from an unrelated lesson.
            bool typing = down && (selectionState.D("picker").Exists || (selectionLessonId == "diagnostics" || (selectionLessonId == "navigation-text" || selectionLessonId == "navigation-switch")) || selectionLessonId == "run-cells" && selectionState.D("notebook").B("editing") || selectionLessonId == "night-express" && (selectionState.D("find").Exists || selectionState.I("active") == 0 && selectionState.D("notebook").B("editing")));
            Data next;
            if (selectionLessonId.StartsWith("field-"))
            {
                var fieldWindow = selectionState.D("scene").Items("windows").FirstOrDefault(w => w.B("active"));
                if (fieldWindow != null && fieldWindow.S("app") == "files")
                    next = Request("selection-key", "key", key, "pressed", down, "repeat", repeat, "character", text ?? "", "gridColumns", fieldScene == null ? 1 : fieldScene.FieldGridColumns);
                else next = Request("selection-key", "key", key, "pressed", down, "repeat", repeat, "character", text ?? "",
                    "nativeLayout", KnownNativeLessonLayout(layout) ?? "");
            }
            else if (typing) next = Request("selection-key", "key", key, "pressed", down, "repeat", repeat, "character", text ?? "");
            else next = Request("selection-key", "key", key, "pressed", down, "repeat", repeat);
            if (!next.Exists) { if (IsExpressMission(selectionLessonId)) ExpressEngineFailure(); else LeaveSelection(); return; }
            Data previous = selectionState;
            bool episode = SelectionEpisodeChanged(previous, next);
            bool changed = episode || SelectionVisualChanged(previous, next);
            selectionState = next;
            if (episode) ResetSelectionEpisode();
            if (next.B("finished") && selectionCapture != null) selectionCapture.Suspend(true);
            if (changed && (episode || !RefreshTerminalLine(previous) && !RefreshExpressNotebook(previous) && !RefreshFieldNotebook(previous))) RenderSelection();
            else UpdateSelectionPracticeStatus();
        }

        private static readonly string[] SelectionStateFields = { "active", "task", "hint", "wrong", "solved", "total", "errors", "paused", "finished", "scriptTitle", "scriptNumber", "scriptCount", "part", "parts", "streak", "bestStreak", "clipboard", "clipboardReady", "feedback", "editorNotice", "stageComplete", "output", "objective", "milestone", "lessonId", "lessonTitle", "progressLabel" };
        private static readonly string[] SelectionFileFields = { "name", "text", "anchor", "caret", "focusStart", "focusEnd" };

        private static bool SelectionFieldsEqual(Data left, Data right, string[] fields)
        {
            foreach (string field in fields)
                if (!String.Equals(left.S(field), right.S(field), StringComparison.Ordinal)) return false;
            return true;
        }
        private static bool SelectionItemsEqual(IEnumerable<Data> left, IEnumerable<Data> right, string[] fields)
        {
            using (var a = left.GetEnumerator()) using (var b = right.GetEnumerator())
            {
                while (true)
                {
                    bool moreA = a.MoveNext(), moreB = b.MoveNext();
                    if (moreA != moreB) return false;
                    if (!moreA) return true;
                    if (fields == null ? !String.Equals(a.Current.Value(), b.Current.Value(), StringComparison.Ordinal) :
                        !SelectionFieldsEqual(a.Current, b.Current, fields)) return false;
                }
            }
        }
        private static bool SelectionVisualEqual(Data left, Data right)
        {
            if (!left.D("cue").Same(right.D("cue")) || !left.D("completedProject").Same(right.D("completedProject")) ||
                !left.D("problems").Same(right.D("problems")) ||
                !SelectionFieldsEqual(left, right, SelectionStateFields) ||
                !SelectionItemsEqual(left.Items("files"), right.Items("files"), SelectionFileFields)) return false;
            var leftArtwork = left.D("artifact"); var rightArtwork = right.D("artifact");
            if (leftArtwork.Exists != rightArtwork.Exists || !SelectionFieldsEqual(leftArtwork, rightArtwork, new[] { "kind", "caption", "title", "step", "detail" })) return false;
            var a = left.D("switcher"); var b = right.D("switcher");
            if (a.Exists != b.Exists || a.S("selected") != b.S("selected") ||
                !SelectionItemsEqual(a.Items("order"), b.Items("order"), null)) return false;
            a = left.D("picker"); b = right.D("picker");
            return a.Exists == b.Exists && a.S("query") == b.S("query") && a.S("selected") == b.S("selected") &&
                SelectionItemsEqual(a.Items("items"), b.Items("items"), null) &&
                SelectionItemsEqual(left.Items("chart"), right.Items("chart"), null);
        }

        private void PauseSelection()
        {
            selectionPauseDemoArmed = false;
            StopSelectionDemo(false, false);
            if (!selectionRunning || selectionState.B("paused") || selectionState.B("finished")) return;
            if (selectionCapture != null) selectionCapture.Suspend(true);
            selectionModifiers.Clear(); selectionLocalNotebookKeys.Clear(); selectionTabConsumed = selectionPickerEscapeDown = false;
            selectionKeypadDown.Clear();
            var next = Request("selection-pause");
            if (!next.Exists) { if (IsExpressMission(selectionLessonId)) ExpressEngineFailure(); else LeaveSelection(); return; }
            selectionState = next;
            RenderSelection();
        }
        private void ResumeSelection()
        {
            selectionPauseDemoArmed = false;
            var next = Request("selection-resume");
            if (!next.Exists) { if (IsExpressMission(selectionLessonId)) ExpressEngineFailure(); else LeaveSelection(); return; }
            selectionState = next;
            if (selectionCapture != null) selectionCapture.Resume();
            RenderSelection();
        }
        // F1 from the pause screen returns to the same input and asks the
        // engine for help once. An already visible hint stays visible.
        private void ResumeSelectionWithHint()
        {
            ResumeSelection();
            if (!selectionRunning || selectionState.B("paused") || selectionState.B("finished")) return;
            string hint = selectionState.S("hint"), instruction = selectionState.S("task");
            if (!String.IsNullOrWhiteSpace(hint) && !hint.StartsWith("F1 — подсказка", StringComparison.Ordinal) && hint != instruction) return;
            var down = Request("selection-key", "key", "F1", "pressed", true, "repeat", false);
            if (!down.Exists) return;
            var up = Request("selection-key", "key", "F1", "pressed", false, "repeat", false);
            selectionState = up.Exists ? up : down;
            RenderSelection();
        }
        private bool SelectionHasUnsavedResult()
        {
            if (!selectionState.Exists) return false;
            if (!String.IsNullOrWhiteSpace(selectionState.D("practice").S("saveError"))) return true;
            if (!selectionState.B("finished")) return false;
            var report = selectionState.D("report");
            if (!String.IsNullOrWhiteSpace(selectionState.S("saveError")) ||
                (report.Exists && !String.IsNullOrWhiteSpace(report.S("saveError")))) return true;
            // A timed session can stop inside a round. The round has no
            // personal record (saved=false), even after all skill evidence
            // was successfully written. Only a final round owes that record.
            if (PracticeFinished(selectionState)) return false;
            return !selectionState.B("saved", true) || (report.Exists && !report.B("saved", true));
        }

        private string SelectionSaveMessage()
        {
            string error = selectionState.D("practice").S("saveError");
            if (String.IsNullOrWhiteSpace(error)) error = selectionState.S("saveError");
            if (String.IsNullOrWhiteSpace(error)) error = selectionState.D("report").S("saveError");
            return "Результат не сохранён. " + (String.IsNullOrWhiteSpace(error) ? "Повторите сохранение." : error);
        }

        private void SelectionSaveBlocked()
        {
            SetNotice("Результат не сохранён. Повторите сохранение или выберите «Выйти без сохранения».");
            if (selectionSaveRetry != null && selectionSaveRetry.IsVisible)
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate {
                    if (SelectionHasUnsavedResult() && selectionSaveRetry != null && selectionSaveRetry.IsVisible)
                        selectionSaveRetry.Focus();
                }));
        }

        private void RetrySelectionSave()
        {
            if (!SelectionHasUnsavedResult()) return;
            if (PracticeFinished(selectionState) && !String.IsNullOrWhiteSpace(selectionState.D("practice").S("saveError")))
                RetrySelectionPracticeSave();
            else RetryFieldSave();
        }

        private void AppendSelectionSaveActions(Panel target)
        {
            var actions = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            var retry = ActionButton("Повторить сохранение", RetrySelectionSave);
            AutomationProperties.SetAutomationId(retry, "SelectionSaveRetry");
            selectionSaveRetry = retry; actions.Children.Add(retry);
            actions.Children.Add(SelectionDiscardButton()); target.Children.Add(actions);
        }

        private void FocusSelectionSaveRetry()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate {
                if (selectionRunning && SelectionHasUnsavedResult() && selectionSaveRetry != null && selectionSaveRetry.IsVisible)
                    selectionSaveRetry.Focus();
            }));
        }

        private Button SelectionDiscardButton()
        {
            var discard = ActionButton("Выйти без сохранения", DiscardUnsavedSelection);
            AutomationProperties.SetAutomationId(discard, "SelectionDiscardUnsaved");
            discard.Margin = new Thickness(8, 0, 0, 6);
            return discard;
        }

        private void DiscardUnsavedSelection()
        {
            if (!SelectionHasUnsavedResult()) return;
            if (!ShowStudioDialog("Выйти без сохранения?", "Результат этого занятия не будет записан.",
                "Выйти без сохранения", true, "SelectionDiscard")) { SelectionSaveBlocked(); return; }
            string session = selectionState.S("session");
            if (String.IsNullOrWhiteSpace(session)) { SelectionSaveBlocked(); return; }
            var reply = Request("selection-leave", "session", session, "discardUnsaved", true);
            bool accepted;
            if (!reply.Exists || !Boolean.TryParse(reply.Value(), out accepted) || !accepted)
            { SelectionSaveBlocked(); return; }
            CompleteSelectionLeave();
        }

        private void LeaveSelection()
        {
            if (SelectionHasUnsavedResult()) { SelectionSaveBlocked(); return; }
            if (selectionRunning)
            {
                var reply = Request("selection-leave");
                if (!reply.Exists) { SetNotice("Не удалось выйти из тренировки. Попробуйте ещё раз."); return; }
            }
            CompleteSelectionLeave();
        }

        private bool navigationFromPlan;

        private void CompleteSelectionLeave()
        {
            selectionPauseDemoArmed = false;
            StopSelectionPolling();
            StopSelectionDemo(false, false);
            if (selectionCapture != null) selectionCapture.Dispose(); selectionCapture = null;
            bool wasExpress = IsExpressMission(selectionLessonId);
            bool wasSerial = selectionSerialRoute; selectionSerialRoute = false;
            if (wasSerial) livePracticeSeconds = serialPreviousDuration;
            selectionRunning = false; selectionState = Data.Empty; selectionSaveRetry = null; SetSelectionEditorHeader(false); SetExpressShell(false);
            if (wasExpress) center.Content = null;
            if (wasSerial) OpenSerial();
            else if (selectionLessonId == "navigation-text" || selectionLessonId == "navigation-switch")
            {
                if (navigationFromPlan) ShowPage(PlanPage);
                else { typingCatalogSection = "free"; ReturnToPracticeCatalog(); }
                navigationFromPlan = false;
            }
            else OpenSelectionCatalog();
            if (wasExpress && center.Content == null) ExpressEngineFailure();
        }
        // The last keystroke suspends the capture and replaces the scene. The new
        // frame need not have keyboard focus yet, so route results at window level.
        private bool HandleMissionResultKey(Key input, ModifierKeys modifiers, bool repeat)
        {
            if (SelectionHasUnsavedResult() && ((input == Key.Enter && modifiers == ModifierKeys.None) ||
                (input == Key.S && modifiers == ModifierKeys.Control)))
            {
                var focused = Keyboard.FocusedElement as DependencyObject;
                if (input == Key.Enter && focused != null && AutomationProperties.GetAutomationId(focused) == "SelectionDiscardUnsaved") return false;
                if (!repeat) RetrySelectionSave();
                return true;
            }
            if (PracticeFinished(selectionState))
            {
                if ((input != Key.Enter && input != Key.Space) || modifiers != ModifierKeys.None) return false;
                var focused = Keyboard.FocusedElement as DependencyObject;
                DependencyObject ancestor = focused;
                while (ancestor != null)
                {
                    var details = ancestor as Expander;
                    if (details != null && AutomationProperties.GetAutomationId(details) == "LivePracticeSkills")
                    {
                        if (!repeat) details.IsExpanded = !details.IsExpanded;
                        return true;
                    }
                    if (!(ancestor is Visual)) break;
                    ancestor = VisualTreeHelper.GetParent(ancestor);
                }
                // UI Automation can focus the Expander itself instead of its header
                // ToggleButton. Space above is handled once at PreviewKeyDown for both.
                // Never turn a stray space into a new attempt.
                if (input == Key.Space) return false;
                string id = focused == null ? "" : AutomationProperties.GetAutomationId(focused);
                Action action = null;
                switch (id)
                {
                    case "LivePracticeContinue": action = ExtendSelectionPractice; break;
                    case "LivePracticeRepeat": action = RestartSelection; break;
                    case "LivePracticeBack": action = LeaveSelection; break;
                    case "LivePracticeSuggestion": action = StartSelectionSuggestion; break;
                    case "LivePracticeSaveRetry": action = RetrySelectionPracticeSave; break;
                    default:
                        if (focused is ButtonBase || focused is Expander) return false;
                        action = SerialChapterNewlyCompleted ? (Action)LeaveSelection : selectionState.D("practice").B("canExtend") ? (Action)ExtendSelectionPractice : RestartSelection; break;
                }
                if (!repeat) action();
                return true;
            }
            if (!selectionState.B("finished") || !IsExpressMission(selectionLessonId)) return false;
            bool unsaved = selectionLessonId.StartsWith("field-") && !selectionState.B("saved", true);
            bool coach = selectionState.D("coach").Exists;
            if (input == Key.Enter && modifiers == ModifierKeys.None)
            {
                var focused = Keyboard.FocusedElement as DependencyObject;
                string target = focused == null ? "" : AutomationProperties.GetAutomationId(focused);
                Action selected = target == "SelectionSingleBack" ? (Action)LeaveSelection :
                    target == "SelectionSingleRepeat" ? (coach ? (Action)RestartTerminalCoach : RestartSelection) :
                    target == "SelectionSinglePrimary" ? (selectionSerialRoute ? (Action)LeaveSelection : coach ? (Action)AdvanceTerminalCoach : RestartSelection) : null;
                if (selected != null) { if (!repeat) selected(); return true; }
                if (focused is ButtonBase) return false;
            }
            bool enter = input == Key.Enter && modifiers == ModifierKeys.None;
            bool save = unsaved && input == Key.S && modifiers == ModifierKeys.Control;
            bool replay = coach && !unsaved && input == Key.R && modifiers == ModifierKeys.Control;
            if (!enter && !save && !replay) return false;
            if (repeat) return true;
            if (unsaved) RetryFieldSave();
            else if (selectionSerialRoute && enter) LeaveSelection();
            else if (replay) RestartTerminalCoach();
            else if (coach) AdvanceTerminalCoach();
            else RestartSelection();
            return true;
        }

        private void RestartSelection()
        {
            if (SelectionHasUnsavedResult()) { SelectionSaveBlocked(); return; }
            StopSelectionPolling();
            StopSelectionDemo(false, false);
            if (selectionSerialRoute) selectionSerialStartedComplete = selectionState.D("story").B("complete");
            StartSelection(selectionLessonId);
        }
        private void RenderSelectionCore()
        {
            if (!selectionRunning) return;
            if (PracticeFinished(selectionState)) { RenderSelectionPracticeResult(); return; }
            if (selectionLessonId.StartsWith("field-") && !selectionState.B("paused")) { RenderFieldMission(); return; }
            if (selectionLessonId == "night-express" && !selectionState.B("paused")) { RenderExpress(); return; }
            selectionEditorScroll = null;
            if (selectionState.B("finished")) { RenderSelectionResult(); return; }
            if (selectionState.B("paused")) { RenderSelectionPause(); return; }
            var main = new Grid { Background = Ui.Brush("#0D1117"), Focusable = true };
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.RowDefinitions.Add(new RowDefinition());
            var problems = selectionState.D("problems");
            bool problemsOpen = problems.Exists && problems.B("open");
            bool editorFocused = !problemsOpen || problems.S("focus") != "problems";
            bool githubProblems = problems.Exists;
            bool navigationCourse = IsNavigationCourse(selectionLessonId);
            var editor = new Grid { Background = Ui.Brush("#0D1117") };
            var explorerColumn = new ColumnDefinition { Width = new GridLength(154) };
            editor.ColumnDefinitions.Add(explorerColumn); editor.ColumnDefinitions.Add(new ColumnDefinition());
            editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); editor.RowDefinitions.Add(new RowDefinition());
            if (problemsOpen)
            {
                var panelRow = new RowDefinition { Height = new GridLength(145) };
                editor.RowDefinitions.Insert(2, panelRow);
                var problemPanel = SelectionProblemsPanel(problems); Grid.SetRow(problemPanel, 2); Grid.SetColumnSpan(problemPanel, 2); editor.Children.Add(problemPanel);
                Action fitPanel = delegate {
                    double available = Math.Max(0, editor.ActualHeight - 38);
                    if (available > 0) panelRow.Height = new GridLength(Math.Min(230, available * .36));
                };
                editor.Loaded += delegate { fitPanel(); }; editor.SizeChanged += delegate { fitPanel(); };
            }
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Background = Ui.Brush("#161B22") };
            var files = selectionState.Items("files").ToArray(); int activeFile = selectionState.I("active");
            FrameworkElement activeTab = null;
            for (int i = 0; i < files.Length; i++)
            {
                var tab = new Border { Background = Ui.Brush(i == activeFile ? "#0D1117" : "#161B22"), Padding = new Thickness(15, 8, 15, 8), BorderBrush = Ui.Brush(i == activeFile ? "#58A6FF" : "#30363D"), BorderThickness = new Thickness(0, i == activeFile ? 2 : 0, 1, 0) };
                var tabLabel = ReferenceLabel((selectionLessonId == "run-cells" ? (i + 1) + "  ·  " : "◈  ") + files[i].S("name"), 13, Ui.Brush(i == activeFile ? "#EAEAEA" : "#A4A4A4"), false);
                AutomationProperties.SetAutomationId(tabLabel, "SelectionTab-" + files[i].S("name"));
                if (selectionLessonId == "run-cells")
                {
                    string notebookName = files[i].S("name"); int notebookIndex = i;
                    AutomationProperties.SetName(tabLabel, (i + 1) + "  ·  " + notebookName);
                    tab.Cursor = Cursors.Hand;
                    tab.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                        ExpressNotebookPointer("tab", notebookIndex, -1, -1, notebookName); e.Handled = true;
                    };
                }
                tab.Child = tabLabel; tabs.Children.Add(tab);
                if (i == activeFile) activeTab = tab;
            }
            var tabScroll = new ScrollViewer { Content = tabs, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            Grid.SetColumnSpan(tabScroll, 2); editor.Children.Add(tabScroll);
            tabScroll.Loaded += delegate {
                if (activeTab == null || tabScroll.ViewportWidth <= 0) return;
                var origin = activeTab.TranslatePoint(new Point(0, 0), tabs);
                double left = origin.X, right = left + activeTab.ActualWidth;
                if (right > tabScroll.ViewportWidth) tabScroll.ScrollToHorizontalOffset(
                    Math.Max(0, activeTab.ActualWidth > tabScroll.ViewportWidth ? left : right - tabScroll.ViewportWidth));
            };
            var explorer = new StackPanel { Background = Ui.Brush("#161B22") };
            AutomationProperties.SetAutomationId(explorer, "SelectionFileTree");
            var explorerTitle = ReferenceLabel("ПРОВОДНИК", 11, Ui.Brush("#8B949E"), false); explorerTitle.Margin = new Thickness(12, 12, 8, 10); explorer.Children.Add(explorerTitle);
            var explorerProject = ReferenceLabel("ПРОЕКТ", 11, Ui.Brush("#C9D1D9"), true); explorerProject.Margin = new Thickness(12, 0, 8, 5); explorer.Children.Add(explorerProject);
            for (int i = 0; i < files.Length; i++)
            {
                var label = ReferenceLabel("  " + files[i].S("name"), 12, Ui.Brush(i == activeFile ? "#F0F6FC" : "#8B949E"), false);
                label.TextTrimming = TextTrimming.CharacterEllipsis; label.ToolTip = files[i].S("name");
                var row = new Border { Child = label, Background = Ui.Brush(i == activeFile ? "#30363D" : "#161B22"), Padding = new Thickness(6, 4, 5, 4) };
                explorer.Children.Add(row);
            }
            Grid.SetRow(explorer, 1); editor.Children.Add(explorer);
            if (navigationCourse)
            {
                // This is a single practice document. Give its text the full
                // width even on a compact, scaled desktop.
                explorer.Visibility = tabScroll.Visibility = Visibility.Collapsed;
            }
            Action fitExplorer = delegate { explorerColumn.Width = new GridLength(!navigationCourse && editor.ActualWidth >= 620 ? 154 : 0); };
            editor.Loaded += delegate { fitExplorer(); }; editor.SizeChanged += delegate { fitExplorer(); };
            var codeViews = new SelectionWorkspaceGrid();
            AutomationProperties.SetAutomationId(codeViews, "SelectionWorkspace");
            codeViews.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(codeViews, 1); Grid.SetRow(codeViews, 1); editor.Children.Add(codeViews);
            if (activeFile >= 0 && activeFile < files.Length && selectionLessonId == "run-cells" && selectionState.D("notebook").Exists)
            {
                var notebook = SelectionNotebookView();
                codeViews.Children.Add(notebook);
            }
            else if (activeFile >= 0 && activeFile < files.Length)
            {
                var target = selectionState.D("navigationTarget");
                int goalCaret = navigationCourse && target.S("kind") == "cursor" ? target.I("start", -1) : -1;
                var file = files[activeFile]; var surface = new SelectionCodeSurface(file.S("text"), file.I("anchor"), file.I("caret"), file.I("focusStart", -1), file.I("focusEnd", -1), false, selectionLessonId == "selection-tabs", selectionLessonId == "selection-tabs" && file.S("name") == "source.py", editorFocused, file.S("name"), true, githubProblems, goalCaret);
                var scroll = new ScrollViewer { Content = surface, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Top, Focusable = false };
                surface.HorizontalAlignment = HorizontalAlignment.Left; surface.VerticalAlignment = VerticalAlignment.Top;
                AutomationProperties.SetAutomationId(scroll, "SelectionEditor");
                Action updateEditorScale = delegate { AutomationProperties.SetItemStatus(scroll, "scale=" + uiScale.Factor.ToString("0.###", CultureInfo.InvariantCulture)); };
                scroll.Loaded += delegate { updateEditorScale(); }; scroll.SizeChanged += delegate { updateEditorScale(); }; updateEditorScale();
                AutomationProperties.SetName(scroll, file.S("name") + "; выделение " + file.I("anchor") + "–" + file.I("caret"));
                int focusOffset = file.I("focusStart", -1); string fileText = file.S("text");
                int validFocus = Math.Max(0, Math.Min(fileText.Length, focusOffset));
                int focusLine = fileText.Substring(0, validFocus).Count(c => c == '\n');
                int previousBreak = validFocus == 0 ? -1 : fileText.LastIndexOf('\n', validFocus - 1);
                AutomationProperties.SetHelpText(scroll, "caret=" + file.I("caret") + ";anchor=" + file.I("anchor") + ";focusStart=" + focusOffset + ";focusEnd=" + file.I("focusEnd", -1) + ";focusLine=" + focusLine + ";focusColumn=" + (validFocus - previousBreak - 1) + ";focus=" + (editorFocused ? "editor" : "problems"));
                codeViews.Children.Add(scroll);
                string fileName = file.S("name");
                Point saved; if (!selectionScrollPositions.TryGetValue(fileName, out saved)) saved = new Point(0, 0);
                bool revealCaret = selectionLastRenderedFile != fileName || selectionLastRenderedCaret != file.I("caret");
                selectionEditorScroll = scroll; selectionScrollFile = fileName;
                bool restoreApplied = false;
                scroll.ScrollChanged += delegate
                {
                    if (restoreApplied && ReferenceEquals(selectionEditorScroll, scroll))
                        selectionScrollPositions[fileName] = new Point(scroll.HorizontalOffset, scroll.VerticalOffset);
                };
                scroll.Loaded += delegate
                {
                    if (!ReferenceEquals(selectionEditorScroll, scroll)) return;
                    selectionLastRenderedFile = fileName; selectionLastRenderedCaret = file.I("caret");
                    double vertical = saved.Y, horizontal = saved.X;
                    if (revealCaret || problemsOpen)
                    {
                        if (surface.CaretY < vertical) vertical = surface.CaretY;
                        else if (surface.CaretY + 23 > vertical + scroll.ViewportHeight) vertical = surface.CaretY + 23 - scroll.ViewportHeight;
                        if (surface.CaretX < horizontal) horizontal = surface.CaretX;
                        else if (surface.CaretX + 10 > horizontal + scroll.ViewportWidth) horizontal = surface.CaretX + 10 - scroll.ViewportWidth;
                    }
                    horizontal = Math.Max(0, horizontal); vertical = Math.Max(0, vertical);
                    selectionScrollPositions[fileName] = new Point(horizontal, vertical);
                    scroll.ScrollToVerticalOffset(vertical); scroll.ScrollToHorizontalOffset(horizontal);
                    restoreApplied = true;
                };
            }
            Grid.SetRow(editor, 2); main.Children.Add(editor);
            var switcher = selectionState.D("switcher");
            if (switcher.Exists)
            {
                var list = Stack();
                list.Children.Add(ReferenceLabel("ОТКРЫТЫЕ РЕДАКТОРЫ", 11, Ui.Brush("#A9A9A9"), true));
                foreach (var value in switcher.Items("order"))
                {
                    int index = value.Integer(-1); if (index < 0 || index >= files.Length) continue;
                    var row = new Border { Background = Ui.Brush(index == switcher.I("selected", -1) ? "#094771" : "#252526"), Padding = new Thickness(12, 7, 28, 7), Margin = new Thickness(0, 3, 0, 0) };
                    row.Child = ReferenceLabel("◈  " + files[index].S("name"), 14, Brushes.White, false); list.Children.Add(row);
                }
                var overlay = new Border { Child = list, Background = Ui.Brush("#252526"), BorderBrush = Ui.Brush("#505050"), BorderThickness = new Thickness(1), Padding = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MinWidth = 250, IsHitTestVisible = false };
                AutomationProperties.SetAutomationId(overlay, "SelectionSwitcher"); Grid.SetRow(overlay, 2); main.Children.Add(overlay);
            }
            var picker = selectionState.D("picker");
            if (picker.Exists)
            {
                var list = Stack();
                var query = ReferenceLabel("⌕  " + picker.S("query"), 16, Brushes.White, true);
                query.Margin = new Thickness(10, 7, 10, 9); AutomationProperties.SetAutomationId(query, "SelectionPickerQuery"); list.Children.Add(query);
                var items = picker.Items("items").ToArray();
                if (items.Length == 0) list.Children.Add(ReferenceLabel("Нет совпадений", 14, ReferenceMuted, false));
                for (int i = 0; i < items.Length; i++)
                {
                    var row = new Border { Background = Ui.Brush(i == picker.I("selected", -1) ? "#24577A" : "#252B33"), Padding = new Thickness(12, 7, 12, 7) };
                    row.Child = ReferenceLabel("◈  " + items[i].Value(), 14, Brushes.White, false); list.Children.Add(row);
                }
                var popup = new Border { Child = list, Background = Ui.Brush("#252B33"), BorderBrush = Ui.Brush("#67879D"), BorderThickness = new Thickness(1), Padding = new Thickness(5), Width = 430, MaxWidth = 430, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 18, 0, 0), IsHitTestVisible = false };
                AutomationProperties.SetAutomationId(popup, "SelectionPicker"); Grid.SetRow(popup, 2); main.Children.Add(popup);
            }
            if (selectionLessonId == "run-cells")
            {
                var chartData = selectionState.Items("chart").Select(x => x.Integer()).ToArray();
                if (chartData.Length > 0)
                {
                    var chartRow = new RowDefinition { Height = new GridLength(110) };
                    editor.RowDefinitions.Insert(2, chartRow);
                    var result = new Grid { Background = Ui.Brush("#161B22"), Margin = new Thickness(0), ClipToBounds = true };
                    result.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(165) }); result.ColumnDefinitions.Add(new ColumnDefinition());
                    var summary = new StackPanel { Margin = new Thickness(14, 8, 8, 6) };
                    var title = ReferenceLabel(selectionState.S("scriptTitle", "Результат"), 13, Ui.Brush("#C9D1D9"), true); title.TextWrapping = TextWrapping.Wrap; summary.Children.Add(title);
                    string objective = selectionState.S("objective"); int separator = objective.LastIndexOf(" · ", StringComparison.Ordinal);
                    string unit = separator >= 0 ? objective.Substring(separator + 3) : "";
                    var description = ReferenceLabel((unit.Length > 0 ? unit + " · " : "") + chartData.Length + " из 10 точек", 12, Ui.Brush("#8B949E"), false);
                    description.TextWrapping = TextWrapping.Wrap; summary.Children.Add(description);
                    if (chartData.Length > 5)
                    {
                        var legend = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
                        legend.Children.Add(ReferenceLabel("● 1", 11, Ui.Brush("#c9acf1"), false));
                        var second = ReferenceLabel("● 2", 11, Ui.Brush("#e7c484"), false); second.Margin = new Thickness(9, 0, 0, 0); legend.Children.Add(second); summary.Children.Add(legend);
                    }
                    result.Children.Add(summary);
                    var chart = new SelectionChart(chartData, unit) { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Margin = new Thickness(4, 6, 14, 6) };
                    AutomationProperties.SetAutomationId(chart, "SelectionChart"); AutomationProperties.SetName(chart, "График · " + chartData.Length + " точек");
                    Grid.SetColumn(chart, 1); result.Children.Add(chart); Grid.SetRow(result, 2); Grid.SetColumnSpan(result, 2); editor.Children.Add(result);
                    Action fitChart = delegate { double height = editor.ActualHeight; if (height > 0) chartRow.Height = new GridLength(Math.Max(70, Math.Min(110, height * .28))); };
                    editor.Loaded += delegate { fitChart(); }; editor.SizeChanged += delegate { fitChart(); };
                }
            }
            center.Content = main; main.Focus();
        }
        private void RenderSelectionPause()
        {
            var root = Stack(); root.MaxWidth = 510; root.VerticalAlignment = VerticalAlignment.Center;
            root.Children.Add(TerminalHeading("Пауза"));
            bool navigation = selectionLessonId == "navigation-switch" || selectionLessonId == "navigation-text";
            string help = navigation ? (selectionState.D("navigationTarget").B("exam") ? "Экзамен без подсказок" : "F1 — подсказка, если доступна") :
                "F1 — подсказка · F7 — показать действие";
            var intro = ReferenceLabel(help + "\nТренировка сохранена до возвращения.", 16, ReferenceMuted, false); intro.Margin = new Thickness(0, 10, 0, 20); root.Children.Add(intro);
            var resume = ActionButton("Продолжить", ResumeSelection); AutomationProperties.SetAutomationId(resume, "SelectionResume"); root.Children.Add(resume);
            var show = ActionButton("Показать действие · F7", delegate { ResumeSelection(); StartSelectionDemo(); });
            show.Margin = new Thickness(0, 8, 0, 0); AutomationProperties.SetAutomationId(show, "SelectionDemoShow"); if (!navigation) root.Children.Add(show);
            string pausedSession = selectionState.S("session");
            Button archive = null;
            archive = ActionButton("Архив · 1987", delegate {
                OpenLiveAircheckFromPause(archive, delegate { return selectionRunning && selectionState.B("paused") && selectionState.S("session") == pausedSession; });
            });
            archive.Margin = new Thickness(0, 8, 0, 0); AutomationProperties.SetAutomationId(archive, "SelectionPauseArchive"); if (!navigation) root.Children.Add(archive);
            var restart = ActionButton("Начать заново", RestartSelection); restart.Margin = new Thickness(0, 8, 0, 0); AutomationProperties.SetAutomationId(restart, "SelectionRestart"); root.Children.Add(restart);
            if (selectionState.D("practice").Exists && !selectionState.D("practice").B("done"))
            {
                var finish = ActionButton("Завершить тренировку", FinishSelectionPractice);
                finish.Margin = new Thickness(0, 8, 0, 0); AutomationProperties.SetAutomationId(finish, "LivePracticeFinish"); root.Children.Add(finish);
            }
            var back = ActionButton("К списку тренировок", LeaveSelection); back.Margin = new Thickness(0, 8, 0, 0); AutomationProperties.SetAutomationId(back, "SelectionLeave"); root.Children.Add(back);
            var scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            AutomationProperties.SetAutomationId(scroll, "SelectionPauseScroll");
            var practice = selectionState.D("practice");
            if (practice.Exists) AutomationProperties.SetHelpText(scroll, SelectionPracticeCaption(practice));
            center.Content = scroll;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { if (selectionRunning && selectionState.B("paused") && ReferenceEquals(center.Content, scroll)) resume.Focus(); }));
        }
        private void RenderSelectionResult()
        {
            var report = selectionState.D("report");
            bool unsaved = SelectionHasUnsavedResult();
            selectionSaveRetry = null;
            var projects = report.Items("projects").ToArray();
            var root = Stack(); root.MaxWidth = 860; root.Margin = new Thickness(30, 24, 30, 32);
            var resultCue = LiveMissionCue(selectionState, true); if (resultCue != null) root.Children.Add(resultCue);
            var label = ReferenceLabel(selectionState.S("lessonTitle", "Урок") + "  ·  ПРОЙДЕНО", 12, Ui.Brush("#B3A5C4"), true);
            label.TextWrapping = TextWrapping.Wrap; root.Children.Add(label);
            string headline = report.S("headline");
            if (String.IsNullOrWhiteSpace(headline)) headline = "Урок завершён";
            var title = ReferenceLabel(headline, 30, Ui.Brush("#F1EDF5"), false);
            title.FontWeight = FontWeights.SemiBold; title.TextWrapping = TextWrapping.Wrap;
            title.Margin = new Thickness(0, 7, 0, 0); AutomationProperties.SetAutomationId(title, "SelectionResultHeadline"); root.Children.Add(title);
            string outcome = report.S("outcome");
            if (!String.IsNullOrWhiteSpace(outcome))
            {
                var description = ReferenceLabel(outcome, 15, Ui.Brush("#C8C3D0"), false);
                description.TextWrapping = TextWrapping.Wrap; description.Margin = new Thickness(0, 5, 0, 0);
                AutomationProperties.SetAutomationId(description, "SelectionResultOutcome"); root.Children.Add(description);
            }
            int clean = projects.Count(project => project.I("errors") == 0);
            var achievementLine = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            if (projects.Length > 0)
            {
                var achievement = ReferenceLabel(clean + " из " + projects.Length + " проектов без ошибок", 13, Ui.Brush("#AFA8BB"), false);
                achievementLine.Children.Add(achievement); root.Children.Add(achievementLine);
            }
            var best = report.D("best");
            if (best.Exists || report.B("newRecord"))
            {
                string recordText = report.B("newRecord") ? "Новый рекорд" : "Лучший результат";
                if (best.Exists) recordText += "  ·  " + SelectionResultNumber(best.N("accuracy")) + "%  ·  " + SelectionResultErrors(best.I("errors")) + "  ·  " + SelectionResultNumber(best.N("seconds")) + " с";
                var record = ReferenceLabel(report.B("newRecord") ? "Новый рекорд" : recordText, 13, Ui.Brush("#C9B6DB"), false);
                record.TextWrapping = TextWrapping.Wrap;
                record.ToolTip = recordText; AutomationProperties.SetName(record, recordText);
                AutomationProperties.SetAutomationId(record, "SelectionRecord");
                if (report.B("newRecord") && projects.Length > 0)
                {
                    var separator = ReferenceLabel("  ·  ", 13, Ui.Brush("#77717F"), false);
                    achievementLine.Children.Add(separator); achievementLine.Children.Add(record);
                }
                else { record.Margin = new Thickness(0, 5, 0, 0); root.Children.Add(record); }
            }
            string accuracy = OutcomeAccuracy(report.N("accuracy"));
            string seconds = SelectionResultNumber(report.N("seconds")) + " с";
            string average = SelectionResultNumber(report.N("averageSeconds")) + " с";
            TextBlock metrics;
            var metricGroup = OutcomeMetrics(selectionState.I("solved"), report.I("errors"), report.N("accuracy"),
                report.N("seconds") * 1000, "SelectionResult", out metrics);
            AutomationProperties.SetName(metrics, "Точность  " + accuracy + "     Проектов  " + report.I("scripts", projects.Length) + "     Лучшая серия  " + report.I("bestStreak") + "     Ошибки  " + report.I("errors") + "     Время  " + seconds + "     Среднее на " + (selectionLessonId == "selection-tabs" ? "вставку" : "шаг") + "  " + average);
            root.Children.Add(metricGroup);
            var nav = report.D("navigation");
            if (nav.Exists)
            {
                string text = "Движений: " + nav.I("actions") + " · Ошибок перемещения: " + nav.I("movementErrors") +
                    " · выделения: " + nav.I("selectionErrors") + " · правок: " + nav.I("edits") + "/" + nav.I("submitted");
                if (nav.I("switches") > 0) text += " · Переключений: " + nav.I("switches") + " · Набрано: " + nav.I("typedCharacters") +
                    " · Ошибок набора: " + nav.I("typingErrors") + " · Реакция: " + SelectionResultNumber(nav.N("switchAverageMs") / 1000) + " с";
                var navLabel = ReferenceLabel(text, 13, ReferenceMuted, false);
                navLabel.TextWrapping = TextWrapping.Wrap;
                root.Children.Add(navLabel);
            }
            var actions = new WrapPanel { Margin = new Thickness(0, 17, 0, 5) };
            var nextLesson = selectionState.D("nextLesson");
            if (nextLesson.Exists)
            {
                string nextId = nextLesson.S("id");
                var next = ActionButton("Следующий урок", delegate { if (SelectionHasUnsavedResult()) { SelectionSaveBlocked(); return; } StartSelection(nextId); });
                next.IsEnabled = !unsaved;
                next.ToolTip = nextLesson.S("title"); next.Margin = new Thickness(0, 0, 8, 6);
                AutomationProperties.SetAutomationId(next, "SelectionNextLesson"); actions.Children.Add(next);
            }
            var again = ActionButton("Заново", RestartSelection, true); again.IsEnabled = !unsaved; again.Margin = new Thickness(0, 0, 8, 6);
            AutomationProperties.SetAutomationId(again, "SelectionRepeat"); actions.Children.Add(again);
            var back = ActionButton("К тренировкам", LeaveSelection); back.IsEnabled = !unsaved; back.Margin = new Thickness(0, 0, 0, 6); actions.Children.Add(back);
            root.Children.Add(actions);
            if (unsaved)
            {
                string error = SelectionSaveMessage();
                var errorText = ReferenceLabel(error, 13, Error, false); errorText.TextWrapping = TextWrapping.Wrap;
                errorText.Margin = new Thickness(0, 2, 0, 4); root.Children.Add(errorText);
                var retry = ActionButton("Повторить сохранение", RetrySelectionSave);
                AutomationProperties.SetAutomationId(retry, "SelectionSaveRetry"); selectionSaveRetry = retry;
                retry.HorizontalAlignment = HorizontalAlignment.Left; retry.Margin = new Thickness(0, 0, 0, 8); root.Children.Add(retry);
                var discard = SelectionDiscardButton(); discard.HorizontalAlignment = HorizontalAlignment.Left; discard.Margin = new Thickness(0, 0, 0, 8); root.Children.Add(discard);
            }
            if (projects.Length > 0)
            {
                var separator = new Border { Height = 1, Background = Ui.Brush("#35323E"), Margin = new Thickness(0, 12, 0, 14) }; root.Children.Add(separator);
                var projectHeading = ReferenceLabel("ПРОЕКТЫ", 11, Ui.Brush("#AFA2BC"), true); root.Children.Add(projectHeading);
                var projectButtons = new WrapPanel { Margin = new Thickness(0, 9, 0, 4) };
                var projectContent = Stack();
                var buttons = new List<Button>();
                Action<int> selectProject = delegate(int selected)
                {
                    var project = projects[selected];
                    for (int i = 0; i < buttons.Count; i++)
                    {
                        bool activeProject = i == selected, cleanProject = projects[i].I("errors") == 0;
                        buttons[i].Background = activeProject ? Ui.Brush("#C9B5E4") : Ui.Brush("#1D1D27");
                        buttons[i].Foreground = activeProject ? Ui.Brush("#201B29") : Ui.Brush(cleanProject ? "#DAD3E3" : "#DDB8AA");
                        buttons[i].BorderBrush = activeProject ? Ui.Brush("#C9B5E4") : Ui.Brush(cleanProject ? "#625A6E" : "#946B64");
                        AutomationProperties.SetItemStatus(buttons[i], activeProject ? "Выбран" : "");
                    }
                    bool detailsExpanded = projectContent.Children.OfType<Expander>().Any(item => item.IsExpanded);
                    projectContent.Children.Clear();
                    var artifact = project.D("artifact");
                    var projectMeta = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
                    string status = (project.I("errors") == 0 ? "Без ошибок" : "Ошибок " + project.I("errors")) + "  ·  " + SelectionResultNumber(project.N("seconds")) + " с";
                    var projectStatus = ReferenceLabel(status, 12, Ui.Brush("#AFA8BB"), false);
                    projectStatus.Margin = artifact.Exists ? new Thickness(12, 0, 0, 0) : new Thickness(0); DockPanel.SetDock(projectStatus, Dock.Right); projectMeta.Children.Add(projectStatus);
                    if (artifact.Exists)
                    {
                        var caption = ReferenceLabel(artifact.S("caption", "Проект"), 11, Ui.Brush("#AFA2BC"), true);
                        caption.TextWrapping = TextWrapping.Wrap;
                        AutomationProperties.SetAutomationId(caption, "SelectionArtifactCaption");
                        AutomationProperties.SetName(caption, artifact.S("caption") + " · " + artifact.S("title") + " · " + artifact.S("detail"));
                        AutomationProperties.SetHelpText(caption, "kind=" + artifact.S("kind") + ";step=" + artifact.I("step"));
                        projectMeta.Children.Add(caption);
                    }
                    projectContent.Children.Add(projectMeta);
                    var projectTitle = ReferenceLabel(project.S("title"), 17, Ui.Brush("#F1EDF5"), true);
                    projectTitle.TextWrapping = TextWrapping.Wrap; projectTitle.Margin = new Thickness(0, 5, 0, 3);
                    AutomationProperties.SetAutomationId(projectTitle, "SelectionArtifactTitle"); projectContent.Children.Add(projectTitle);
                    string result = artifact.S("detail", project.S("output"));
                    if (!String.IsNullOrWhiteSpace(result))
                    {
                        var output = ReferenceLabel(result, 13, Ui.Brush("#BFB9C8"), false);
                        output.TextWrapping = TextWrapping.Wrap; AutomationProperties.SetAutomationId(output, "SelectionArtifactOutput"); projectContent.Children.Add(output);
                    }
                    string source = project.S("code");
                    var chart = project.Items("chart").Select(x => x.Integer()).ToArray();
                    if (artifact.Exists || !String.IsNullOrWhiteSpace(source) || chart.Length > 0)
                    {
                        var content = Stack();
                        var detailLayout = new Grid { Margin = new Thickness(0, 5, 0, 0) };
                        detailLayout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        detailLayout.ColumnDefinitions.Add(new ColumnDefinition());
                        if (artifact.Exists)
                        {
                            var picture = SelectionArtworkVisual(artifact, "SelectionProjectArtwork", 58);
                            picture.Width = 90; picture.Margin = new Thickness(0, 0, 14, 0);
                            picture.VerticalAlignment = VerticalAlignment.Top; detailLayout.Children.Add(picture);
                        }
                        var codeContent = Stack(); Grid.SetColumn(codeContent, 1); detailLayout.Children.Add(codeContent);
                        if (!String.IsNullOrWhiteSpace(source))
                        {
                            string fileName = project.S("fileName");
                            if (fileName.Length > 0) { var file = ReferenceLabel(fileName, 12, Ui.Brush("#B9A6CF"), true); file.Margin = new Thickness(0, 0, 0, 5); codeContent.Children.Add(file); }
                            var code = ReferenceLabel(source, 12, Ui.Brush("#D4CFDB"), false);
                            code.FontFamily = new FontFamily("Consolas"); code.TextWrapping = TextWrapping.Wrap;
                            AutomationProperties.SetAutomationId(code, "SelectionArtifactCode"); codeContent.Children.Add(code);
                        }
                        content.Children.Add(detailLayout);
                        if (chart.Length > 0)
                        {
                            string output = project.S("output");
                            int unitStart = output.LastIndexOf(" · ", StringComparison.Ordinal);
                            int unitEnd = unitStart < 0 ? -1 : output.IndexOf(':', unitStart + 3);
                            string chartUnit = unitStart >= 0 && unitEnd > unitStart ? output.Substring(unitStart + 3, unitEnd - unitStart - 3) : "";
                            var chartLabel = ReferenceLabel((chartUnit.Length > 0 ? chartUnit + " · " : "") + chart.Length + " из 10 точек", 12, Ui.Brush("#BFB9C8"), false);
                            chartLabel.Margin = new Thickness(0, 10, 0, 0); content.Children.Add(chartLabel);
                            var resultChart = new SelectionChart(chart, chartUnit) { MaxWidth = 360, Height = 110, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 10, 0, 4) };
                            AutomationProperties.SetAutomationId(resultChart, "SelectionArtifactChart");
                            AutomationProperties.SetName(resultChart, "График проекта · " + chart.Length + " точек"); content.Children.Add(resultChart);
                        }
                        var codeDetails = new Expander { Header = "Код и результат", Foreground = Ui.Brush("#BDAFD0"), Margin = new Thickness(0, 8, 0, 0), Content = content, IsExpanded = detailsExpanded };
                        StyleSelectionResultExpander(codeDetails);
                        EnableSelectionExpanderEnter(codeDetails);
                        AutomationProperties.SetAutomationId(codeDetails, "SelectionArtifactDetails"); projectContent.Children.Add(codeDetails);
                    }
                };
                for (int i = 0; i < projects.Length; i++)
                {
                    int selected = i; var project = projects[i]; bool cleanProject = project.I("errors") == 0;
                    var button = ActionButton((i + 1).ToString("00") + (cleanProject ? "" : "  !"), delegate { selectProject(selected); });
                    button.MinWidth = 42; button.Margin = new Thickness(0, 0, 7, 5);
                    string status = cleanProject ? "без ошибок" : "ошибок: " + project.I("errors");
                    button.ToolTip = project.S("title") + " · " + status + " · " + SelectionResultNumber(project.N("seconds")) + " с";
                    AutomationProperties.SetAutomationId(button, "SelectionProject-" + i);
                    AutomationProperties.SetName(button, (cleanProject ? "✓  " : "•  ") + (i + 1).ToString("00") + " · " + project.S("title") + " · " + status);
                    buttons.Add(button); projectButtons.Children.Add(button);
                }
                root.Children.Add(projectButtons); root.Children.Add(projectContent); selectProject(projects.Length - 1);
            }
            string advice = report.S("advice");
            if (!String.IsNullOrWhiteSpace(advice)) { var tip = ReferenceLabel(advice, 13, Ui.Brush("#C7B4DA"), false); tip.TextWrapping = TextWrapping.Wrap; tip.Margin = new Thickness(0, 14, 0, 0); AutomationProperties.SetAutomationId(tip, "SelectionAdvice"); root.Children.Add(tip); }
            var table = Stack(); table.MinWidth = 680;
            table.Children.Add(SelectionResultRow(new[] { "Сочетание", "Действие", "Попытки", "Ошибки", "Точность", "Среднее" }, -1, ""));
            int rowIndex = 0;
            foreach (var item in report.Items("byShortcut"))
            {
                string rowName = item.S("label") + "  ·  " + item.S("title") + "     Попыток: " + item.I("tasks") + "  ·  Ошибок: " + item.I("errors") + "  ·  Точность: " + SelectionResultNumber(item.N("accuracy")) + "%  ·  " + SelectionResultNumber(item.N("averageSeconds")) + " с";
                table.Children.Add(SelectionResultRow(new[] { item.S("label"), item.S("title"), item.I("tasks").ToString(), item.I("errors").ToString(), OutcomeAccuracy(item.N("accuracy")), SelectionResultNumber(item.N("averageSeconds")) + " с" }, rowIndex++, rowName));
            }
            var tableFrame = new Border { Child = table, Padding = new Thickness(10, 7, 10, 7), Background = Ui.Brush("#191A24"), CornerRadius = new CornerRadius(5) };
            var tableScroll = new ScrollViewer { Content = tableFrame, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
            var details = new Expander { Header = "Статистика по действиям", Foreground = Ui.Brush("#C5BACF"), Margin = new Thickness(0, 15, 0, 0) };
            StyleSelectionResultExpander(details);
            EnableSelectionExpanderEnter(details);
            AutomationProperties.SetAutomationId(details, "SelectionResultDetails");
            var detailContent = Stack();
            var detailSummary = ReferenceLabel("Среднее на шаг  " + average + "  ·  Лучшая серия  " + report.I("bestStreak"), 13, Ui.Brush("#ABA5B3"), false);
            detailSummary.TextWrapping = TextWrapping.Wrap; detailContent.Children.Add(detailSummary); detailContent.Children.Add(tableScroll);
            details.Content = detailContent; root.Children.Add(details);
            var scroll = new ScrollViewer { Content = root, Background = Ui.Brush("#12131B"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            AutomationProperties.SetAutomationId(scroll, "SelectionResultScroll");
            center.Content = scroll;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { if (selectionRunning && selectionState.B("finished")) { if (unsaved && selectionSaveRetry != null) selectionSaveRetry.Focus(); else again.Focus(); } }));
        }

        private static string SelectionResultNumber(double value)
        {
            return value.ToString("0.#", CultureInfo.GetCultureInfo("ru-RU"));
        }

        private static void StyleSelectionResultExpander(Expander expander)
        {
            var headerTemplate = new ControlTemplate(typeof(ToggleButton));
            var headerFrame = new FrameworkElementFactory(typeof(Border), "ResultHeader");
            headerFrame.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            headerFrame.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            headerFrame.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            headerFrame.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            headerFrame.SetValue(Border.PaddingProperty, new Thickness(3, 2, 5, 2));
            var row = new FrameworkElementFactory(typeof(StackPanel));
            row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            var chevron = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path), "ResultChevron");
            chevron.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M 4 2 L 8 6 L 4 10"));
            chevron.SetValue(System.Windows.Shapes.Path.StrokeProperty, new TemplateBindingExtension(Control.ForegroundProperty));
            chevron.SetValue(System.Windows.Shapes.Path.StrokeThicknessProperty, 1.4);
            chevron.SetValue(System.Windows.Shapes.Path.StrokeStartLineCapProperty, PenLineCap.Round);
            chevron.SetValue(System.Windows.Shapes.Path.StrokeEndLineCapProperty, PenLineCap.Round);
            chevron.SetValue(System.Windows.Shapes.Path.StrokeLineJoinProperty, PenLineJoin.Round);
            chevron.SetValue(FrameworkElement.WidthProperty, 12.0);
            chevron.SetValue(FrameworkElement.HeightProperty, 12.0);
            chevron.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            chevron.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 6, 0));
            row.AppendChild(chevron);
            var text = new FrameworkElementFactory(typeof(ContentPresenter));
            text.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(ContentControl.ContentProperty));
            text.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center); row.AppendChild(text);
            headerFrame.AppendChild(row); headerTemplate.VisualTree = headerFrame;
            var opened = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            opened.Setters.Add(new Setter(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M 2 4 L 6 8 L 10 4"), "ResultChevron"));
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, Ui.Brush("#B3A2C6"), "ResultHeader"));
            focus.Setters.Add(new Setter(Border.BackgroundProperty, Ui.Brush("#292633"), "ResultHeader"));
            headerTemplate.Triggers.Add(opened); headerTemplate.Triggers.Add(focus);

            var template = new ControlTemplate(typeof(Expander));
            var stack = new FrameworkElementFactory(typeof(StackPanel));
            var toggle = new FrameworkElementFactory(typeof(ToggleButton), "HeaderSite");
            toggle.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            toggle.SetValue(Control.ForegroundProperty, new TemplateBindingExtension(Control.ForegroundProperty));
            toggle.SetValue(Control.FontFamilyProperty, new TemplateBindingExtension(Control.FontFamilyProperty));
            toggle.SetValue(Control.FontSizeProperty, new TemplateBindingExtension(Control.FontSizeProperty));
            toggle.SetValue(Control.TemplateProperty, headerTemplate);
            toggle.SetValue(FrameworkElement.FocusVisualStyleProperty, null);
            toggle.SetValue(ContentControl.ContentProperty, new TemplateBindingExtension(HeaderedContentControl.HeaderProperty));
            toggle.SetBinding(ToggleButton.IsCheckedProperty, new Binding("IsExpanded") {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent), Mode = BindingMode.TwoWay });
            stack.AppendChild(toggle);
            var body = new FrameworkElementFactory(typeof(ContentPresenter), "ExpandSite");
            body.SetValue(ContentPresenter.ContentSourceProperty, "Content");
            body.SetValue(FrameworkElement.MarginProperty, new Thickness(3, 6, 0, 0));
            body.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed); stack.AppendChild(body);
            template.VisualTree = stack;
            var expanded = new Trigger { Property = Expander.IsExpandedProperty, Value = true };
            expanded.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "ExpandSite"));
            template.Triggers.Add(expanded); expander.Template = template;
        }

        private static void EnableSelectionExpanderEnter(Expander expander)
        {
            expander.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (!e.IsRepeat && e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None &&
                    (ReferenceEquals(e.OriginalSource, expander) || e.OriginalSource is ToggleButton))
                { expander.IsExpanded = !expander.IsExpanded; e.Handled = true; }
            };
        }

        private static string SelectionResultErrors(int count)
        {
            int last = count % 10, lastTwo = count % 100;
            string word = last == 1 && lastTwo != 11 ? "ошибка" : last >= 2 && last <= 4 && (lastTwo < 12 || lastTwo > 14) ? "ошибки" : "ошибок";
            return count + " " + word;
        }
        private static SelectionProjectArtwork SelectionArtworkVisual(Data artifact, string automationId, double height)
        {
            var picture = new SelectionProjectArtwork(artifact.S("kind"), artifact.I("step")) { Height = height, HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetAutomationId(picture, automationId);
            AutomationProperties.SetName(picture, artifact.S("caption") + " · " + artifact.S("title") + " · " + artifact.S("detail"));
            AutomationProperties.SetHelpText(picture, "kind=" + artifact.S("kind") + ";step=" + artifact.I("step"));
            return picture;
        }
        private static Grid SelectionResultRow(string[] values, int index, string rowName)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            foreach (var width in new[] { 130.0, -1.0, 76.0, 74.0, 80.0, 70.0 })
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = width < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(width) });
            for (int col = 0; col < values.Length; col++)
            {
                var cell = ReferenceLabel(values[col], 13, index < 0 ? ReferenceMuted : ReferenceText, index < 0);
                cell.TextWrapping = TextWrapping.NoWrap;
                if (index >= 0)
                {
                    AutomationProperties.SetAutomationId(cell, col == 0 ? "SelectionResultRow-" + index : "SelectionResultCell-" + index + "-" + col);
                    if (col == 0) AutomationProperties.SetName(cell, rowName);
                }
                Grid.SetColumn(cell, col); row.Children.Add(cell);
            }
            return row;
        }
    }

    internal sealed class SelectionWorkspaceGrid : Grid
    {
        protected override AutomationPeer OnCreateAutomationPeer() { return new WorkspacePeer(this); }
        private sealed class WorkspacePeer : FrameworkElementAutomationPeer
        {
            internal WorkspacePeer(SelectionWorkspaceGrid owner) : base(owner) { }
            protected override string GetClassNameCore() { return "SelectionWorkspace"; }
            protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.Pane; }
            protected override bool IsControlElementCore() { return true; }
        }
    }

    internal sealed class SelectionChart : FrameworkElement
    {
        private readonly int[] values;
        private readonly double axisMin, axisMax, tick;
        internal SelectionChart(int[] samples, string unit)
        {
            values = samples ?? new int[0]; IsHitTestVisible = false;
            double sampleLow = values.Length == 0 ? 0 : values.Min();
            double sampleHigh = values.Length == 0 ? 0 : values.Max();
            double span = sampleHigh - sampleLow;
            bool narrowPositive = sampleLow >= 0 && sampleHigh > 0 && span > 0 && span <= sampleHigh / 4;
            double low = narrowPositive ? Math.Max(0, sampleLow - span * .1) : Math.Min(0, sampleLow);
            double high = narrowPositive ? sampleHigh + span * .1 : Math.Max(0, sampleHigh);
            double raw = Math.Max(1, (high - low) / 4.0);
            double power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            double scaled = raw / power;
            tick = (scaled <= 1 ? 1 : scaled <= 2 ? 2 : scaled <= 5 ? 5 : 10) * power;
            axisMin = Math.Floor(low / tick) * tick;
            axisMax = Math.Ceiling(high / tick) * tick;
            if (axisMax <= axisMin) axisMax = axisMin + tick;
            string numbers = String.Join(", ", values.Select(v => v.ToString(CultureInfo.InvariantCulture)));
            AutomationProperties.SetHelpText(this, (String.IsNullOrWhiteSpace(unit) ? "" : unit + ". ") +
                values.Length + " из 10 точек: " + numbers + ". Шкала от " + axisMin.ToString(CultureInfo.InvariantCulture) +
                " до " + axisMax.ToString(CultureInfo.InvariantCulture) + ".");
            AutomationProperties.SetItemStatus(this, "min=" + axisMin.ToString(CultureInfo.InvariantCulture) +
                ";max=" + axisMax.ToString(CultureInfo.InvariantCulture) + ";step=" + tick.ToString(CultureInfo.InvariantCulture) +
                ";values=" + String.Join(",", values.Select(v => v.ToString(CultureInfo.InvariantCulture))) + ";unit=" + (unit ?? ""));
        }
        protected override AutomationPeer OnCreateAutomationPeer() { return new SelectionChartPeer(this); }
        private sealed class SelectionChartPeer : FrameworkElementAutomationPeer
        {
            internal SelectionChartPeer(SelectionChart owner) : base(owner) { }
            protected override string GetClassNameCore() { return "SelectionChart"; }
            protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.Image; }
            protected override bool IsControlElementCore() { return true; }
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth, h = ActualHeight;
            if (w < 40 || h < 40) return;
            dc.DrawRoundedRectangle(Ui.Brush("#1b1b20"), new Pen(Ui.Brush("#50485a"), 1), new Rect(0, 0, w, h), 4, 4);
            var face = new Typeface("Segoe UI"); double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var levels = new List<double>();
            for (double value = axisMin; value <= axisMax + tick * .001 && levels.Count < 8; value += tick) levels.Add(value);
            var labels = levels.Select(level => new FormattedText(level.ToString("0.##", CultureInfo.InvariantCulture),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 10, Ui.Brush("#aaa2b1"), dpi)).ToArray();
            double left = Math.Max(28, labels.Max(label => label.WidthIncludingTrailingWhitespace) + 10);
            double right = w - 12, top = 12, bottom = h - 15;
            if (right <= left || bottom <= top) return;
            for (int i = 0; i < levels.Count; i++)
            {
                double y = bottom - (bottom - top) * (levels[i] - axisMin) / (axisMax - axisMin);
                dc.DrawLine(new Pen(Ui.Brush("#50485a"), 0.6), new Point(left, y), new Point(right, y));
                dc.DrawText(labels[i], new Point(left - labels[i].WidthIncludingTrailingWhitespace - 5, y - 6));
            }
            Func<int, Point> point = i => new Point(left + (right - left) * i / 9.0,
                bottom - (bottom - top) * (values[i] - axisMin) / (axisMax - axisMin));
            for (int i = 0; i < values.Length && i < 10; i++)
            {
                var color = Ui.Brush(i < 5 ? "#c9acf1" : "#e7c484");
                if (i > 0 && i != 5) dc.DrawLine(new Pen(color, 2), point(i - 1), point(i));
                dc.DrawEllipse(color, null, point(i), 3, 3);
            }
        }
    }

    internal sealed class SelectionCodeSurface : FrameworkElement
    {
        private readonly string text; private readonly int anchor, caret, focusStart, focusEnd; private readonly bool preview, assembly, assemblySource, editorFocused, githubTheme, githubProblems; private readonly string[] lines;
        private const double LineHeight = 23, FontSizeValue = 15, Gutter = 58;
        private static readonly Typeface Face = new Typeface(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private static readonly Regex Token = new Regex(@"#.*|(?:'[^']*'|\""[^\""]*\"")|\b(?:def|class|return|from|import|if|else|for|in|with|as|None|True|False|self|and|or|not|raise|try|except)\b|\b\d+\b", RegexOptions.Compiled);
        internal double CaretY { get; private set; }
        internal double CaretX { get; private set; }
        internal double FocusY { get; private set; }
        private readonly int goalCaret;
        private readonly bool plainText;
        internal SelectionCodeSurface(string content, int start, int end, int targetStart, int targetEnd, bool isPreview = false, bool isAssembly = false, bool isAssemblySource = false, bool hasEditorFocus = true, string fileName = "", bool githubTheme = false, bool githubProblems = false, int goalCaret = -1)
        {
            this.goalCaret = goalCaret;
            plainText = fileName == "navigation.txt";
            editorFocused = hasEditorFocus; this.githubTheme = githubTheme; this.githubProblems = githubProblems;
            text = content ?? ""; preview = isPreview; assembly = isAssembly; assemblySource = isAssemblySource; focusStart = targetStart; focusEnd = targetEnd; anchor = Math.Max(0, Math.Min(text.Length, start)); caret = Math.Max(0, Math.Min(text.Length, end)); lines = text.Split('\n');
            Width = Math.Max(500, Gutter + lines.Max(x => x.Length) * 11 + 40); Height = Math.Max(200, 20 + lines.Length * LineHeight);
            CaretY = 10 + text.Substring(0, caret).Count(c => c == '\n') * LineHeight;
            FocusY = 10 + text.Substring(0, Math.Max(0, Math.Min(text.Length, focusStart))).Count(c => c == '\n') * LineHeight;
            int lineStart = caret == 0 ? -1 : text.LastIndexOf('\n', caret - 1);
            CaretX = Gutter + (caret - lineStart - 1) * DrawText("M", Brushes.White, 1).WidthIncludingTrailingWhitespace;
            if (!preview) {
                AutomationProperties.SetAutomationId(this, "SelectionCodeSurface");
                AutomationProperties.SetName(this, "Редактор " + (plainText ? "текста" : fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? "JSON" : "Python") + ", каретка " + caret + ", выделение от " + anchor + " до " + caret);
                AutomationProperties.SetItemStatus(this, editorFocused ? "Фокус в редакторе" : "Фокус в панели проблем");
            }
        }
        protected override AutomationPeer OnCreateAutomationPeer() { return preview ? null : new SelectionSurfacePeer(this); }
        private sealed class SelectionSurfacePeer : FrameworkElementAutomationPeer
        {
            internal SelectionSurfacePeer(SelectionCodeSurface owner) : base(owner) { }
            protected override string GetClassNameCore() { return "SelectionCodeSurface"; }
            protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.Text; }
        }
        private static FormattedText DrawText(string value, Brush brush, double dpi)
        { return new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, FontSizeValue, brush, dpi); }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc); double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            double charWidth = DrawText("M", Brushes.White, dpi).WidthIncludingTrailingWhitespace;
            dc.DrawRectangle(Ui.Brush(preview ? "#202329" : githubTheme ? "#0D1117" : "#1E1E1E"), null, new Rect(0, 0, ActualWidth, ActualHeight));
            int offset = 0, low = Math.Min(anchor, caret), high = Math.Max(anchor, caret);
            for (int row = 0; row < lines.Length; row++)
            {
                string line = lines[row]; double y = 10 + row * LineHeight;
                if (!preview && githubTheme && caret >= offset && caret <= offset + line.Length)
                    dc.DrawRectangle(Ui.Brush("#161B22"), null, new Rect(0, y, ActualWidth, LineHeight));
                dc.DrawText(DrawText((row + 1).ToString().PadLeft(3), Ui.Brush(githubTheme ? "#87919D" : "#858585"), dpi), new Point(10, y));
                int fa = Math.Max(focusStart, offset), fb = Math.Min(focusEnd, offset + line.Length);
                int a = Math.Max(low, offset), b = Math.Min(high, offset + line.Length);
                if (!preview && b > a) dc.DrawRectangle(Ui.Brush(editorFocused ? "#264F78" : "#343D46"), null, new Rect(Gutter + (a - offset) * charWidth, y, (b - a) * charWidth, LineHeight));
                if (!preview && high > offset + line.Length && low <= offset + line.Length && row + 1 < lines.Length) dc.DrawRectangle(Ui.Brush(editorFocused ? "#264F78" : "#343D46"), null, new Rect(Gutter + line.Length * charWidth, y, charWidth * .6, LineHeight));
                string displayLine = assembly ? line.Replace("░░░░░", "[···]") : line;
                dc.DrawText(DrawText(displayLine, Ui.Brush(preview ? "#9299A1" : githubTheme ? "#C9D1D9" : "#D4D4D4"), dpi), new Point(Gutter, y));
                foreach (Match m in preview || plainText ? new Match[0] : Token.Matches(displayLine).Cast<Match>())
                {
                    string v = m.Value; Brush color = Ui.Brush(v.StartsWith("#") ? (githubTheme ? "#8B949E" : "#6A9955") : v.StartsWith("\"") || v.StartsWith("'") ? (githubTheme ? "#A5D6FF" : "#CE9178") : char.IsDigit(v[0]) ? (githubTheme ? "#79C0FF" : "#B5CEA8") : (githubTheme ? "#FF7B72" : "#C586C0"));
                    dc.DrawText(DrawText(v, color, dpi), new Point(Gutter + m.Index * charWidth, y));
                }
                // A caret target is a gap, including after the very last
                // character. Underlining that character suggests a selection.
                if (!preview && goalCaret >= offset && goalCaret <= offset + line.Length)
                {
                    double x = Gutter + (goalCaret - offset) * charWidth;
                    var targetBrush = Ui.Brush("#FFD479");
                    dc.DrawRectangle(targetBrush, null, new Rect(x - 1, y + 2, 2, LineHeight - 4));
                    dc.DrawRectangle(targetBrush, null, new Rect(x - 4, y + LineHeight - 3, 8, 3));
                }
                if (!preview && goalCaret < 0 && !githubProblems && focusStart >= 0 && fb > fa)
                {
                    double begin = Gutter + (fa - offset) * charWidth, end = Gutter + (fb - offset) * charWidth;
                    dc.DrawLine(new Pen(Ui.Brush("#D7BA7D"), 1.5), new Point(begin, y + LineHeight - 2), new Point(end, y + LineHeight - 2));
                }
                if (!preview && githubProblems && focusStart >= 0 && fb > fa)
                {
                    double begin = Gutter + (fa - offset) * charWidth, end = Gutter + (fb - offset) * charWidth;
                    var marker = new Pen(Ui.Brush("#F85149"), 1.1);
                    for (double at = begin; at < end; at += 4)
                    {
                        double middle = Math.Min(end, at + 2), next = Math.Min(end, at + 4);
                        dc.DrawLine(marker, new Point(at, y + LineHeight - 3), new Point(middle, y + LineHeight - 5));
                        if (next > middle) dc.DrawLine(marker, new Point(middle, y + LineHeight - 5), new Point(next, y + LineHeight - 3));
                    }
                }
                if (!preview && editorFocused && caret >= offset && (caret <= offset + line.Length)) dc.DrawRectangle(Ui.Brush("#F0F6FC"), null, new Rect(Gutter + (caret - offset) * charWidth, y, 1.5, LineHeight));
                offset += line.Length + 1;
            }
        }
    }
}
