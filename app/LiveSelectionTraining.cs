using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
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
        private LabKeyboardCapture selectionCapture;
        private readonly HashSet<string> selectionModifiers = new HashSet<string>();
        private readonly Dictionary<string, string> selectionKeypadDown = new Dictionary<string, string>();
        private Button selectionPauseButton;
        private bool selectionPauseFocused, selectionTabConsumed, selectionPickerEscapeDown;
        private ScrollViewer selectionEditorScroll;
        private string selectionScrollFile = "", selectionLastRenderedFile = "";
        private int selectionLastRenderedCaret = -1;
        private readonly Dictionary<string, Point> selectionScrollPositions = new Dictionary<string, Point>();

        private void OpenSelectionCatalog()
        {
            if (active || selectionRunning || !EnsureMenuEngine()) return;
            labApp = "code";
            page = SelectionPage;
            beginControl = null;
            var catalog = Request("lab-catalog", "desktopProfile", labDesktopProfile, "menuOnly", true);
            var root = Stack(); root.Margin = new Thickness(34, 24, 34, 30); root.MaxWidth = 1120;
            var back = ActionButton("‹  К списку Live", ReturnToLiveCatalog);
            back.HorizontalAlignment = HorizontalAlignment.Left;
            AutomationProperties.SetAutomationId(back, "SelectionCatalogBack"); root.Children.Add(back);
            var heading = TerminalHeading("VS Code"); heading.Margin = new Thickness(0, 20, 0, 6); root.Children.Add(heading);
            root.Children.Add(ReferenceLabel("Тренировки для работы с редактором", 15, ReferenceMuted, false));
            var lessons = catalog.D("selection").Items("lessons").ToArray();
            if (lessons.Length == 0) lessons = new[] { catalog.D("selection") };
            int completed = lessons.Count(x => x.D("best").Exists);
            var count = ReferenceLabel("ОСВОЕНО  " + completed + " / " + lessons.Length, 12, ReferenceAccent, true);
            count.Margin = new Thickness(0, 20, 0, 8); root.Children.Add(count);
            var cards = new WrapPanel { Orientation = Orientation.Horizontal };
            Button first = null; int lessonIndex = 0;
            foreach (var lesson in lessons)
            {
                string id = lesson.S("id", "selection-tabs"); int number = ++lessonIndex;
                var card = ArcadeCard(delegate { StartSelection(id); });
                card.Width = 292; card.MinHeight = 170; card.Margin = new Thickness(0, 0, 12, 12);
                var face = Stack();
                string[] skillIcons = { "window-stack", "browser-tabs", "direction", "words", "punctuation", "practice" };
                var cardHeader = ArcadeCardHeader("УРОК  " + number.ToString("00"), skillIcons[Math.Min(number - 1, skillIcons.Length - 1)], ReferenceAccent);
                face.Children.Add(cardHeader);
                var title = ReferenceLabel(lesson.S("title", "Сборка скриптов"), 19, ReferenceText, true);
                title.Margin = new Thickness(0, 8, 0, 5); title.TextWrapping = TextWrapping.Wrap; face.Children.Add(title);
                var description = ReferenceLabel(lesson.S("description", "Соберите скрипты, используя выделение и вкладки."), 13, ReferenceMuted, false);
                description.TextWrapping = TextWrapping.Wrap; face.Children.Add(description);
                var keys = ReferenceLabel(lesson.S("shortcuts"), 12, ReferenceAccent, true); keys.Margin = new Thickness(0, 9, 0, 0); face.Children.Add(keys);
                var best = lesson.D("best");
                var record = ReferenceLabel(best.Exists ? "Рекорд  " + best.N("accuracy").ToString("0.#") + "% · " + best.I("errors") + " ошибок" : "20 шагов · ещё не пройдено", 12, ReferenceMuted, false);
                record.Margin = new Thickness(0, 7, 0, 0); face.Children.Add(record);
                var startLabel = ReferenceLabel("Начать урок  →", 13, ReferenceAccent, true);
                startLabel.Margin = new Thickness(0, 9, 0, 0); face.Children.Add(startLabel);
                card.Content = face; AutomationProperties.SetAutomationId(card, number == 1 ? "SelectionStart" : "SelectionStart-" + id);
                cards.Children.Add(card); if (first == null) first = card;
            }
            cards.SizeChanged += delegate
            {
                double width = cards.ActualWidth;
                if (width <= 0) return;
                int columns = width >= 900 ? 3 : width >= 600 ? 2 : 1;
                double cardWidth = Math.Max(0, (width - 12 * columns) / columns);
                foreach (Button card in cards.Children) card.Width = cardWidth;
            };
            root.Children.Add(cards);
            var archive = new Expander { Header = "Другие тренировки · скоро", Foreground = ReferenceMuted, Margin = new Thickness(0, 12, 0, 0) };
            var archived = Stack();
            foreach (var mission in catalog.Items("missions").Where(x => x.S("app") == "code"))
            {
                var old = ArcadeCard(null); old.IsEnabled = false; old.Focusable = false;
                old.Margin = new Thickness(0, 0, 0, 8);
                old.Content = ReferenceLabel("🔒  " + mission.S("title", mission.S("name", "Тренировка VS Code")) + " · Скоро", 15, ReferenceMuted, false);
                archived.Children.Add(old);
            }
            archive.Content = archived; root.Children.Add(archive);
            var scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            AutomationProperties.SetAutomationId(scroll, "SelectionCatalogScroll");
            ApplyLiveScrollStyle(scroll); center.Content = scroll;
            UpdateHeader(); if (first != null) first.Focus();
        }

        private void StartSelection() { StartSelection("selection-tabs"); }
        private void StartSelection(string id)
        {
            if (Keyboard.Modifiers != ModifierKeys.None) { SetNotice("Отпустите модификаторы, затем начните тренировку."); return; }
            if (!EnsureMenuEngine()) return;
            selectionLessonId = id;
            var next = Request("selection-start", "id", id, "desktopProfile", labDesktopProfile);
            if (!next.Exists) return;
            selectionRunning = true; selectionState = next;
            selectionModifiers.Clear(); selectionPauseFocused = selectionTabConsumed = selectionPickerEscapeDown = false;
            selectionKeypadDown.Clear();
            selectionScrollPositions.Clear(); selectionEditorScroll = null; selectionScrollFile = ""; selectionLastRenderedFile = ""; selectionLastRenderedCaret = -1;
            try
            {
                if (selectionCapture != null) selectionCapture.Dispose();
                selectionCapture = new LabKeyboardCapture(new WindowInteropHelper(this).Handle, Dispatcher, SelectionPhysicalKey, editorNavigation: true);
            }
            catch (Exception error)
            {
                selectionRunning = false; Request("selection-leave");
                SetNotice("Не удалось перехватить клавиатуру: " + error.Message); OpenSelectionCatalog(); return;
            }
            RenderSelection();
        }

        private void SelectionPhysicalKey(int vk, int scan, bool extended, bool down, bool repeat, string text, IntPtr layout)
        {
            if (!selectionRunning || selectionState.B("paused") || selectionState.B("finished")) return;
            // Windows can synthesize extended Shift events around keypad navigation.
            if (scan == 0x22a || scan == 0x236 || extended && (scan == 0x2a || scan == 0x36)) return;
            string key = scan == 0 ? PhysicalKey(KeyInterop.KeyFromVirtualKey(vk)) : ScanKey(scan, extended, vk);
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
            if (key == "Esc")
            {
                // The picker closes on key-down, so remember to forward the matching
                // release even though the next state no longer contains a picker.
                if (down && selectionState.D("picker").Exists) selectionPickerEscapeDown = true;
                else if (!down && selectionPickerEscapeDown) selectionPickerEscapeDown = false;
                else { if (down && !repeat) PauseSelection(); return; }
            }
            if (key.Length == 0) return;
            bool modifier = key == "LCtrl" || key == "RCtrl" || key == "LShift" || key == "RShift" || key == "LAlt" || key == "RAlt" || key == "LSuper" || key == "RSuper";
            if (modifier)
            {
                if (down) selectionModifiers.Add(key); else selectionModifiers.Remove(key);
                // Modifier auto-repeat does not constitute another physical press.
                if (down && repeat) return;
            }
            if (key == "Tab" && (selectionTabConsumed || down && selectionModifiers.Count == 0))
            {
                if (down && !repeat)
                {
                    selectionTabConsumed = true;
                    selectionPauseFocused = true;
                    if (selectionPauseButton != null) selectionPauseButton.Focus();
                }
                if (!down) selectionTabConsumed = false;
                return;
            }
            if (selectionPauseFocused && down && !repeat && (key == "Enter" || key == "Space")) { PauseSelection(); return; }
            if (selectionPauseFocused) selectionPauseFocused = false;
            var next = Request("selection-key", "key", key, "pressed", down, "repeat", repeat);
            if (!next.Exists) { LeaveSelection(); return; }
            bool changed = !SelectionVisualEqual(selectionState, next);
            selectionState = next;
            if (next.B("finished") && selectionCapture != null) selectionCapture.Suspend(true);
            if (changed) RenderSelection();
        }

        private static readonly string[] SelectionStateFields = { "active", "task", "hint", "wrong", "solved", "total", "errors", "paused", "finished", "scriptTitle", "scriptNumber", "scriptCount", "part", "parts", "streak", "bestStreak", "clipboard", "clipboardReady", "feedback", "stageComplete", "output", "objective", "milestone", "lessonId", "lessonTitle", "progressLabel" };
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
            if (!SelectionFieldsEqual(left, right, SelectionStateFields) ||
                !SelectionItemsEqual(left.Items("files"), right.Items("files"), SelectionFileFields)) return false;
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
            if (!selectionRunning || selectionState.B("paused") || selectionState.B("finished")) return;
            if (selectionCapture != null) selectionCapture.Suspend(true);
            selectionModifiers.Clear(); selectionPauseFocused = selectionTabConsumed = selectionPickerEscapeDown = false;
            selectionKeypadDown.Clear();
            var next = Request("selection-pause");
            if (!next.Exists) { LeaveSelection(); return; }
            selectionState = next;
            RenderSelection();
        }
        private void ResumeSelection()
        {
            var next = Request("selection-resume");
            if (!next.Exists) { LeaveSelection(); return; }
            selectionState = next;
            if (selectionCapture != null) selectionCapture.Resume();
            RenderSelection();
        }
        private void LeaveSelection()
        {
            if (selectionCapture != null) selectionCapture.Dispose(); selectionCapture = null;
            if (selectionRunning) Request("selection-leave");
            selectionRunning = false; selectionState = Data.Empty; OpenSelectionCatalog();
        }
        private void RestartSelection()
        {
            if (selectionCapture != null) selectionCapture.Dispose(); selectionCapture = null;
            selectionRunning = false; StartSelection(selectionLessonId);
        }
        private void RenderSelection()
        {
            if (!selectionRunning) return;
            selectionEditorScroll = null;
            if (selectionState.B("finished")) { RenderSelectionResult(); return; }
            if (selectionState.B("paused")) { RenderSelectionPause(); return; }
            var main = new Grid { Background = Ui.Brush("#17191F"), Margin = new Thickness(22, 16, 22, 18), Focusable = true };
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.RowDefinitions.Add(new RowDefinition());
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var pauseButton = ActionButton("Пауза  Esc", PauseSelection); selectionPauseButton = pauseButton;
            AutomationProperties.SetAutomationId(pauseButton, "SelectionPause");
            DockPanel.SetDock(pauseButton, Dock.Right); top.Children.Add(pauseButton);
            var labels = Stack(); labels.Children.Add(ReferenceLabel("VS CODE  /  " + selectionState.S("lessonTitle", "Сборка скриптов").ToUpperInvariant() + "  /  ПРОЕКТ " + selectionState.I("scriptNumber") + " ИЗ " + selectionState.I("scriptCount", 5) + "  ·  " + selectionState.S("scriptTitle"), 12, Ui.Brush("#9AADD1"), true));
            var task = ReferenceLabel(selectionState.S("task"), 19, Brushes.White, true);
            AutomationProperties.SetAutomationId(task, "SelectionTask"); labels.Children.Add(task);
            var progressMarks = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 7, 0, 0) };
            for (int mark = 0; mark < selectionState.I("total", 20); mark++)
                progressMarks.Children.Add(new Border { Width = 12, Height = 3, Margin = new Thickness(0, 0, mark % 4 == 3 ? 5 : 2, 0), Background = Ui.Brush(mark < selectionState.I("solved") ? "#83CBA2" : "#424B55"), CornerRadius = new CornerRadius(1) });
            labels.Children.Add(progressMarks);
            var progressText = ReferenceLabel(selectionState.I("solved") + " / " + selectionState.I("total", 20) + " " + selectionState.S("progressLabel", "вставок") + "  ·  " + selectionState.S("objective"), 12, Ui.Brush("#B4C4CC"), false);
            progressText.Margin = new Thickness(0, 5, 0, 0); labels.Children.Add(progressText); top.Children.Add(labels); main.Children.Add(top);
            if (selectionState.B("wrong")) task.Foreground = Ui.Brush("#F4A7A7");
            var hint = ReferenceLabel(selectionState.S("hint"), 14, Ui.Brush("#EBCB8B"), false);
            hint.Text = string.IsNullOrEmpty(hint.Text) ? "F1 — подсказка" : hint.Text;
            hint.Visibility = Visibility.Visible;
            hint.Height = 23;
            hint.Margin = new Thickness(0, 0, 0, 10); AutomationProperties.SetAutomationId(hint, "SelectionHint"); Grid.SetRow(hint, 1); main.Children.Add(hint);
            var editor = new Grid { Background = Ui.Brush("#1E1E1E") };
            editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); editor.RowDefinitions.Add(new RowDefinition()); editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Background = Ui.Brush("#252526") };
            var files = selectionState.Items("files").ToArray(); int activeFile = selectionState.I("active");
            for (int i = 0; i < files.Length; i++)
            {
                var tab = new Border { Background = Ui.Brush(i == activeFile ? "#1E1E1E" : "#2D2D2D"), Padding = new Thickness(17, 10, 17, 10), BorderBrush = Ui.Brush(i == activeFile ? "#70B9EF" : "#383838"), BorderThickness = new Thickness(0, i == activeFile ? 2 : 0, 1, 0) };
                var tabLabel = ReferenceLabel((selectionLessonId == "run-cells" ? (i + 1) + "  ·  " : "◈  ") + files[i].S("name"), 13, Ui.Brush(i == activeFile ? "#EAEAEA" : "#A4A4A4"), false);
                AutomationProperties.SetAutomationId(tabLabel, "SelectionTab-" + files[i].S("name"));
                tab.Child = tabLabel; tabs.Children.Add(tab);
            }
            editor.Children.Add(tabs);
            var codeViews = new SelectionWorkspaceGrid();
            AutomationProperties.SetAutomationId(codeViews, "SelectionWorkspace");
            codeViews.ColumnDefinitions.Add(new ColumnDefinition());
            var previewColumn = new ColumnDefinition { Width = new GridLength(0) }; codeViews.ColumnDefinitions.Add(previewColumn);
            Grid.SetRow(codeViews, 1); editor.Children.Add(codeViews);
            if (selectionLessonId == "selection-tabs" && activeFile >= 0 && activeFile < files.Length && files.Length == 2)
            {
                var other = files[1 - activeFile];
                var previewSurface = new SelectionCodeSurface(other.S("text"), other.I("anchor"), other.I("caret"), other.I("focusStart", -1), other.I("focusEnd", -1), true);
                var previewScroll = new ScrollViewer { Content = previewSurface, Focusable = false, IsHitTestVisible = false, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Top };
                var preview = new DockPanel { Background = Ui.Brush("#202329"), Margin = new Thickness(1, 0, 0, 0), IsHitTestVisible = false, Focusable = false, Visibility = Visibility.Collapsed };
                AutomationProperties.SetAutomationId(previewScroll, "SelectionPreviewViewport");
                var caption = ReferenceLabel("Обзор · " + other.S("name"), 12, Ui.Brush("#AFB9C8"), true);
                caption.Margin = new Thickness(12, 8, 8, 4); AutomationProperties.SetAutomationId(caption, "SelectionPreview");
                DockPanel.SetDock(caption, Dock.Top); preview.Children.Add(caption); preview.Children.Add(previewScroll);
                Action fitPreview = delegate
                {
                    double available = previewScroll.ActualWidth;
                    if (available <= 1) return;
                    double scale = Math.Min(.72, Math.Max(.01, (available - 4) / previewSurface.Width));
                    var existing = previewSurface.LayoutTransform as ScaleTransform;
                    if (existing == null || Math.Abs(existing.ScaleX - scale) > .001)
                        previewSurface.LayoutTransform = new ScaleTransform(scale, scale);
                    AutomationProperties.SetHelpText(caption, "contentWidth=" + (previewSurface.Width * scale).ToString("0.##", CultureInfo.InvariantCulture) + ";viewportWidth=" + available.ToString("0.##", CultureInfo.InvariantCulture));
                    previewScroll.ScrollToVerticalOffset(Math.Max(0, previewSurface.FocusY * scale - 40));
                };
                previewScroll.Loaded += delegate { fitPreview(); };
                previewScroll.SizeChanged += delegate { fitPreview(); };
                Action updatePreview = delegate
                {
                    bool show = editor.ActualWidth >= 1060;
                    previewColumn.Width = new GridLength(show ? 320 : 0);
                    preview.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                    if (!show) AutomationProperties.SetHelpText(caption, "");
                    else Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(fitPreview));
                };
                editor.Loaded += delegate { updatePreview(); };
                editor.SizeChanged += delegate { updatePreview(); };
                Grid.SetColumn(preview, 1); codeViews.Children.Add(preview);
            }
            if (activeFile >= 0 && activeFile < files.Length)
            {
                var file = files[activeFile]; var surface = new SelectionCodeSurface(file.S("text"), file.I("anchor"), file.I("caret"), file.I("focusStart", -1), file.I("focusEnd", -1));
                var scroll = new ScrollViewer { Content = surface, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Top, Focusable = false };
                surface.HorizontalAlignment = HorizontalAlignment.Left; surface.VerticalAlignment = VerticalAlignment.Top;
                AutomationProperties.SetAutomationId(scroll, "SelectionEditor");
                AutomationProperties.SetName(scroll, file.S("name") + "; выделение " + file.I("anchor") + "–" + file.I("caret"));
                int focusOffset = file.I("focusStart", -1); string fileText = file.S("text");
                int validFocus = Math.Max(0, Math.Min(fileText.Length, focusOffset));
                int focusLine = fileText.Substring(0, validFocus).Count(c => c == '\n');
                int previousBreak = validFocus == 0 ? -1 : fileText.LastIndexOf('\n', validFocus - 1);
                AutomationProperties.SetHelpText(scroll, "caret=" + file.I("caret") + ";anchor=" + file.I("anchor") + ";focusStart=" + focusOffset + ";focusEnd=" + file.I("focusEnd", -1) + ";focusLine=" + focusLine + ";focusColumn=" + (validFocus - previousBreak - 1));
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
                    if (revealCaret)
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
            var status = new DockPanel { Background = Ui.Brush("#29485C"), LastChildFill = true };
            var position = ReferenceLabel("  " + selectionState.I("solved") + " / " + selectionState.I("total", 20) + "   ·   Ошибки: " + selectionState.I("errors"), 12, Brushes.White, false);
            position.Margin = new Thickness(8, 3, 0, 3); status.Children.Add(position);
            string rawClip = selectionState.S("clipboard");
            bool clipboardReady = selectionState.B("clipboardReady");
            string clipboardStatus = clipboardReady ? "Буфер готов" : rawClip.Length == 0 ? (selectionState.I("solved") > 0 ? "Буфер очищен" : "Буфер пуст") : "Буфер не подходит";
            var detail = ReferenceLabel("Часть " + selectionState.I("part") + "/" + selectionState.I("parts", 4) + "   ·   Серия: " + selectionState.I("streak") + (selectionLessonId == "selection-tabs" ? "   ·   " + clipboardStatus : ""), 12, Ui.Brush(clipboardReady ? "#B8ECC8" : rawClip.Length == 0 ? "#E4E8EB" : "#F2D18C"), false);
            detail.Margin = new Thickness(12, 3, 8, 3); AutomationProperties.SetAutomationId(detail, "SelectionDetails"); status.Children.Add(detail);
            AutomationProperties.SetAutomationId(position, "SelectionProgress"); Grid.SetRow(status, 2); editor.Children.Add(status);
            Grid.SetRow(editor, 2); main.Children.Add(editor);
            var bottom = Stack(); bottom.Margin = new Thickness(0, 8, 0, 0);
            string clip = rawClip.Replace("\r", "").Replace("\n", " ↵ ");
            if (clip.Length > 90) clip = clip.Substring(0, 87) + "…";
            var clipboard = ReferenceLabel("Буфер: " + (rawClip.Length == 0 ? (selectionState.I("solved") > 0 ? "очищен" : "пуст") : clip), 12, Ui.Brush(clipboardReady ? "#B8ECC8" : rawClip.Length == 0 ? "#B6BDC8" : "#F2D18C"), false);
            clipboard.TextWrapping = TextWrapping.NoWrap; clipboard.TextTrimming = TextTrimming.CharacterEllipsis;
            AutomationProperties.SetAutomationId(clipboard, "SelectionClipboard"); if (selectionLessonId == "selection-tabs") bottom.Children.Add(clipboard);
            var milestone = ReferenceLabel(selectionState.S("milestone"), 13, Ui.Brush("#9DDEB8"), true);
            milestone.Margin = new Thickness(0, 2, 0, 2); AutomationProperties.SetAutomationId(milestone, "SelectionMilestone"); bottom.Children.Add(milestone);
            if (selectionState.B("stageComplete"))
            {
                var console = Stack();
                var command = ReferenceLabel("РЕЗУЛЬТАТ ПРОЕКТА  ·  ENTER — ДАЛЬШЕ", 12, Ui.Brush("#AAB7C7"), false);
                command.FontFamily = new FontFamily("Consolas"); console.Children.Add(command);
                var output = ReferenceLabel(selectionState.S("output"), 13, Ui.Brush("#DCE7DF"), true);
                output.FontFamily = new FontFamily("Consolas"); AutomationProperties.SetAutomationId(output, "SelectionFeedback"); console.Children.Add(output);
                bottom.Children.Add(new Border { Background = Ui.Brush("#151A1E"), BorderBrush = Ui.Brush("#3A4B49"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 5, 0, 0), Child = console });
            }
            else
            {
                var feedback = ReferenceLabel(selectionState.S("feedback"), 13, Ui.Brush(selectionState.B("wrong") ? "#F2D18C" : "#CFD7E1"), true);
                feedback.TextWrapping = TextWrapping.NoWrap; feedback.TextTrimming = TextTrimming.CharacterEllipsis;
                AutomationProperties.SetAutomationId(feedback, "SelectionFeedback"); bottom.Children.Add(feedback);
            }
            Grid.SetRow(bottom, 3); main.Children.Add(bottom);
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
            var chartData = selectionState.Items("chart").Select(x => x.Integer()).ToArray();
            if (chartData.Length > 0)
            {
                var chart = new SelectionChart(chartData) { Width = 230, Height = 74, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8) };
                AutomationProperties.SetAutomationId(chart, "SelectionChart");
                AutomationProperties.SetName(chart, "График · " + chartData.Length + " точек"); Grid.SetRow(chart, 2); main.Children.Add(chart);
            }
            center.Content = main; main.Focus();
        }
        private void RenderSelectionPause()
        {
            var root = Stack(); root.MaxWidth = 510; root.VerticalAlignment = VerticalAlignment.Center;
            root.Children.Add(TerminalHeading("Пауза"));
            var intro = ReferenceLabel("Тренировка сохранена до возвращения.", 16, ReferenceMuted, false); intro.Margin = new Thickness(0, 10, 0, 20); root.Children.Add(intro);
            var resume = ActionButton("Продолжить", ResumeSelection); AutomationProperties.SetAutomationId(resume, "SelectionResume"); root.Children.Add(resume);
            var restart = ActionButton("Начать заново", RestartSelection); restart.Margin = new Thickness(0, 8, 0, 0); AutomationProperties.SetAutomationId(restart, "SelectionRestart"); root.Children.Add(restart);
            var back = ActionButton("К списку тренировок", LeaveSelection); back.Margin = new Thickness(0, 8, 0, 0); AutomationProperties.SetAutomationId(back, "SelectionLeave"); root.Children.Add(back);
            center.Content = root;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { if (selectionRunning && selectionState.B("paused")) resume.Focus(); }));
        }
        private void RenderSelectionResult()
        {
            var report = selectionState.D("report"); var root = Stack(); root.MaxWidth = 900; root.Margin = new Thickness(28, 20, 28, 24);
            root.Children.Add(TerminalHeading("Тренировка завершена"));
            var achievement = ReferenceLabel(selectionState.S("lessonTitle", "Сборка скриптов") + "  ·  5 проектов готовы", 20, ReferenceAccent, true);
            achievement.Margin = new Thickness(0, 7, 0, 0); root.Children.Add(achievement);
            var completedProjects = report.Items("projects").ToArray();
            var summary = ReferenceLabel("Точность  " + report.N("accuracy").ToString("0.#") + "%     Проектов  " + report.I("scripts", 5) + "     Лучшая серия  " + report.I("bestStreak") + "     Ошибки  " + report.I("errors") + "     Время  " + report.N("seconds").ToString("0.#") + " с     Среднее на " + (selectionLessonId == "selection-tabs" ? "вставку" : "шаг") + "  " + report.N("averageSeconds").ToString("0.#") + " с", 14, ReferenceText, true);
            summary.Margin = new Thickness(0, 8, 0, 10); AutomationProperties.SetAutomationId(summary, "SelectionResult"); root.Children.Add(summary);
            if (completedProjects.Length > 0)
            {
                var galleryLabel = ReferenceLabel("ВАШИ ПРОЕКТЫ", 11, ReferenceAccent, true);
                galleryLabel.Margin = new Thickness(0, 2, 0, 5); root.Children.Add(galleryLabel);
                var projectButtons = new WrapPanel { Margin = new Thickness(0, 0, 0, 5) };
                var artifact = Stack();
                var gallery = new Border { Background = Ui.Brush("#142620"), BorderBrush = Ui.Brush("#3C6658"),
                    BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(14), Child = artifact };
                var buttons = new List<Button>();
                Action<int> selectProject = delegate(int selected)
                {
                    var project = completedProjects[selected];
                    for (int i = 0; i < buttons.Count; i++)
                    {
                        bool activeProject = i == selected;
                        buttons[i].Background = activeProject ? PrimaryFill : Card;
                        buttons[i].Foreground = activeProject ? PrimaryInk : Ink;
                        buttons[i].BorderBrush = activeProject ? PrimaryFill : Edge;
                        AutomationProperties.SetItemStatus(buttons[i], activeProject ? "Выбран" : "");
                    }
                    artifact.Children.Clear();
                    var caption = ReferenceLabel("ПРОЕКТ  " + (selected + 1) + " / " + completedProjects.Length, 11, ReferenceAccent, true);
                    artifact.Children.Add(caption);
                    var projectTitle = ReferenceLabel(project.S("title"), 18, ReferenceText, true);
                    projectTitle.Margin = new Thickness(0, 4, 0, 3); AutomationProperties.SetAutomationId(projectTitle, "SelectionArtifactTitle"); artifact.Children.Add(projectTitle);
                    var output = ReferenceLabel(project.S("output"), 14, Ui.Brush("#C4E4D0"), false);
                    output.Margin = new Thickness(0, 0, 0, 5); AutomationProperties.SetAutomationId(output, "SelectionArtifactOutput"); artifact.Children.Add(output);
                    var chart = project.Items("chart").Select(x => x.Integer()).ToArray();
                    if (chart.Length > 0) artifact.Children.Add(new SelectionChart(chart) { Width = 260, Height = 68, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 3, 0, 7) });
                    var file = ReferenceLabel(project.S("fileName"), 12, ReferenceAccent, true);
                    file.Margin = new Thickness(0, 0, 0, 4); artifact.Children.Add(file);
                    var code = ReferenceLabel(project.S("code"), 13, ReferenceText, false);
                    code.FontFamily = new FontFamily("Consolas"); code.TextWrapping = TextWrapping.Wrap;
                    AutomationProperties.SetAutomationId(code, "SelectionArtifactCode");
                    artifact.Children.Add(new Border { Background = Ui.Brush("#0F1D19"), Padding = new Thickness(10), Child = code });
                };
                for (int i = 0; i < completedProjects.Length; i++)
                {
                    int selected = i; var project = completedProjects[i];
                    var button = ActionButton((i + 1).ToString("00"), delegate { selectProject(selected); });
                    button.Margin = new Thickness(0, 0, 6, 5);
                    button.ToolTip = project.S("title") + " · " + project.N("seconds").ToString("0.0") + " с · ошибок " + project.I("errors");
                    AutomationProperties.SetAutomationId(button, "SelectionProject-" + i);
                    AutomationProperties.SetName(button, "✓  " + (i + 1).ToString("00") + " · " + project.S("title"));
                    buttons.Add(button); projectButtons.Children.Add(button);
                }
                root.Children.Add(projectButtons); root.Children.Add(gallery);
                selectProject(completedProjects.Length - 1);
            }
            string advice = report.S("advice");
            if (!string.IsNullOrEmpty(advice)) { var tip = ReferenceLabel(advice, 14, ReferenceAccent, true); tip.Margin = new Thickness(0, 12, 0, 8); AutomationProperties.SetAutomationId(tip, "SelectionAdvice"); root.Children.Add(tip); }
            var table = Stack(); table.MinWidth = 680;
            table.Children.Add(SelectionResultRow(new[] { "Сочетание", "Действие", "Нажатия", "Ошибки", "Точность", "Среднее" }, -1, ""));
            int rowIndex = 0;
            foreach (var item in report.Items("byShortcut"))
            {
                string rowName = item.S("label") + "  ·  " + item.S("title") + "     Нажатий: " + item.I("tasks") + "  ·  Ошибок: " + item.I("errors") + "  ·  Точность: " + item.N("accuracy").ToString("0.#") + "%  ·  " + item.N("averageSeconds").ToString("0.#") + " с";
                table.Children.Add(SelectionResultRow(new[] { item.S("label"), item.S("title"), item.I("tasks").ToString(), item.I("errors").ToString(), item.N("accuracy").ToString("0.#") + "%", item.N("averageSeconds").ToString("0.#") + " с" }, rowIndex++, rowName));
            }
            var tableFrame = new Border { Child = table, Padding = new Thickness(10, 7, 10, 7), Background = Ui.Brush("#191A24"), CornerRadius = new CornerRadius(5) };
            var tableScroll = new ScrollViewer { Content = tableFrame, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
            root.Children.Add(tableScroll);
            var best = report.D("best");
            if (best.Exists) { var record = ReferenceLabel((report.B("newRecord") ? "Новый рекорд!  " : "Рекорд  ") + best.N("accuracy").ToString("0.#") + "% · Ошибок: " + best.I("errors") + " · " + best.N("seconds").ToString("0.#") + " с", 14, ReferenceAccent, true); AutomationProperties.SetAutomationId(record, "SelectionRecord"); record.Margin = new Thickness(0, 9, 0, 0); root.Children.Add(record); }
            if (!report.B("saved"))
            {
                root.Children.Add(ReferenceLabel(report.S("saveError", "Не удалось сохранить результат."), 14, Error, false));
                root.Children.Add(ActionButton("Повторить сохранение", delegate { var next = Request("selection-result"); if (next.Exists) { selectionState = next; RenderSelectionResult(); } }));
            }
            var actions = new WrapPanel { Margin = new Thickness(0, 18, 0, 0) };
            var nextLesson = selectionState.D("nextLesson");
            if (nextLesson.Exists)
            {
                string nextId = nextLesson.S("id");
                var nextButton = ActionButton("Следующий урок  →  " + nextLesson.S("title"), delegate { if (selectionCapture != null) selectionCapture.Dispose(); selectionCapture = null; selectionRunning = false; StartSelection(nextId); }, true);
                nextButton.Margin = new Thickness(0, 0, 10, 6); AutomationProperties.SetAutomationId(nextButton, "SelectionNextLesson"); actions.Children.Add(nextButton);
            }
            var again = ActionButton("Повторить", RestartSelection); AutomationProperties.SetAutomationId(again, "SelectionRepeat"); actions.Children.Add(again);
            var back = ActionButton("К тренировкам", LeaveSelection); back.Margin = new Thickness(10, 0, 0, 0); actions.Children.Add(back);
            var scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            AutomationProperties.SetAutomationId(scroll, "SelectionResultScroll");
            var layout = new Grid(); layout.RowDefinitions.Add(new RowDefinition()); layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.Children.Add(scroll); actions.Margin = new Thickness(28, 8, 28, 18); Grid.SetRow(actions, 1); layout.Children.Add(actions); center.Content = layout;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { if (selectionRunning && selectionState.B("finished")) again.Focus(); }));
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
        internal SelectionChart(int[] samples) { values = samples; IsHitTestVisible = false; }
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
            dc.DrawRoundedRectangle(Ui.Brush("#1D2931"), new Pen(Ui.Brush("#476A73"), 1), new Rect(0, 0, w, h), 4, 4);
            for (int i = 0; i < values.Length; i++)
                dc.DrawEllipse(Ui.Brush("#91DDB3"), null, new Point(10 + (w - 20) * i / Math.Max(1, values.Length - 1), h - 10 - (h - 20) * Math.Max(0, Math.Min(100, values[i])) / 100.0), 2.5, 2.5);
            if (values.Length < 2) return;
            var pen = new Pen(Ui.Brush("#91DDB3"), 2);
            for (int i = 1; i < values.Length; i++)
                dc.DrawLine(pen, new Point(10 + (w - 20) * (i - 1) / Math.Max(1, values.Length - 1), h - 10 - (h - 20) * Math.Max(0, Math.Min(100, values[i - 1])) / 100.0), new Point(10 + (w - 20) * i / Math.Max(1, values.Length - 1), h - 10 - (h - 20) * Math.Max(0, Math.Min(100, values[i])) / 100.0));
        }
    }

    internal sealed class SelectionCodeSurface : FrameworkElement
    {
        private readonly string text; private readonly int anchor, caret, focusStart, focusEnd; private readonly bool preview; private readonly string[] lines;
        private const double LineHeight = 23, FontSizeValue = 15, Gutter = 58;
        private static readonly Typeface Face = new Typeface(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private static readonly Regex Token = new Regex(@"#.*|(?:'[^']*'|\""[^\""]*\"")|\b(?:def|class|return|from|import|if|else|for|in|with|as|None|True|False|self|and|or|not|raise|try|except)\b|\b\d+\b", RegexOptions.Compiled);
        internal double CaretY { get; private set; }
        internal double CaretX { get; private set; }
        internal double FocusY { get; private set; }
        internal SelectionCodeSurface(string content, int start, int end, int targetStart, int targetEnd, bool isPreview = false)
        {
            text = content ?? ""; preview = isPreview; focusStart = targetStart; focusEnd = targetEnd; anchor = Math.Max(0, Math.Min(text.Length, start)); caret = Math.Max(0, Math.Min(text.Length, end)); lines = text.Split('\n');
            Width = Math.Max(500, Gutter + lines.Max(x => x.Length) * 11 + 40); Height = Math.Max(200, 20 + lines.Length * LineHeight);
            CaretY = 10 + text.Substring(0, caret).Count(c => c == '\n') * LineHeight;
            FocusY = 10 + text.Substring(0, Math.Max(0, Math.Min(text.Length, focusStart))).Count(c => c == '\n') * LineHeight;
            int lineStart = caret == 0 ? -1 : text.LastIndexOf('\n', caret - 1);
            CaretX = Gutter + (caret - lineStart - 1) * DrawText("M", Brushes.White, 1).WidthIncludingTrailingWhitespace;
            if (!preview) {
                AutomationProperties.SetAutomationId(this, "SelectionCodeSurface");
                AutomationProperties.SetName(this, "Редактор Python, каретка " + caret + ", выделение от " + anchor + " до " + caret);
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
            dc.DrawRectangle(Ui.Brush(preview ? "#202329" : "#1E1E1E"), null, new Rect(0, 0, ActualWidth, ActualHeight));
            int offset = 0, low = Math.Min(anchor, caret), high = Math.Max(anchor, caret);
            for (int row = 0; row < lines.Length; row++)
            {
                string line = lines[row]; double y = 10 + row * LineHeight;
                dc.DrawText(DrawText((row + 1).ToString().PadLeft(3), Ui.Brush("#858585"), dpi), new Point(10, y));
                int fa = Math.Max(focusStart, offset), fb = Math.Min(focusEnd, offset + line.Length);
                if (focusStart >= 0 && fb > fa) dc.DrawRectangle(Ui.Brush("#554D31"), new Pen(Ui.Brush("#C9A95D"), 1), new Rect(Gutter + (fa - offset) * charWidth, y, (fb - fa) * charWidth, LineHeight));
                int a = Math.Max(low, offset), b = Math.Min(high, offset + line.Length);
                if (!preview && b > a) dc.DrawRectangle(Ui.Brush("#264F78"), null, new Rect(Gutter + (a - offset) * charWidth, y, (b - a) * charWidth, LineHeight));
                if (!preview && high > offset + line.Length && low <= offset + line.Length && row + 1 < lines.Length) dc.DrawRectangle(Ui.Brush("#264F78"), null, new Rect(Gutter + line.Length * charWidth, y, charWidth * .6, LineHeight));
                dc.DrawText(DrawText(line, Ui.Brush(preview ? "#9299A1" : "#D4D4D4"), dpi), new Point(Gutter, y));
                foreach (Match m in preview ? new Match[0] : Token.Matches(line).Cast<Match>())
                {
                    string v = m.Value; Brush color = Ui.Brush(v.StartsWith("#") ? "#6A9955" : v.StartsWith("\"") || v.StartsWith("'") ? "#CE9178" : char.IsDigit(v[0]) ? "#B5CEA8" : "#C586C0");
                    dc.DrawText(DrawText(v, color, dpi), new Point(Gutter + m.Index * charWidth, y));
                }
                if (!preview && caret >= offset && (caret <= offset + line.Length)) dc.DrawRectangle(Ui.Brush("#AEAFAD"), null, new Rect(Gutter + (caret - offset) * charWidth, y, 1.5, LineHeight));
                offset += line.Length + 1;
            }
        }
    }
}
