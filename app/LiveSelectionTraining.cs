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
        private Data selectionState = Data.Empty;
        private LabKeyboardCapture selectionCapture;
        private readonly HashSet<string> selectionModifiers = new HashSet<string>();
        private readonly Dictionary<string, string> selectionKeypadDown = new Dictionary<string, string>();
        private Button selectionPauseButton;
        private bool selectionPauseFocused, selectionTabConsumed;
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
            var catalog = Request("lab-catalog", "desktopProfile", labDesktopProfile);
            var root = Stack(); root.Margin = new Thickness(34, 24, 34, 30); root.MaxWidth = 1000;
            var back = ActionButton("‹  К списку Live", ReturnToLiveCatalog);
            back.HorizontalAlignment = HorizontalAlignment.Left;
            AutomationProperties.SetAutomationId(back, "SelectionCatalogBack"); root.Children.Add(back);
            var heading = TerminalHeading("VS Code"); heading.Margin = new Thickness(0, 20, 0, 6); root.Children.Add(heading);
            root.Children.Add(ReferenceLabel("Тренировки для работы с редактором", 15, ReferenceMuted, false));
            var start = ArcadeCard(StartSelection);
            start.Margin = new Thickness(0, 20, 0, 10);
            var face = Stack();
            face.Children.Add(ReferenceLabel("Выделение и переключение вкладок", 20, ReferenceText, true));
            face.Children.Add(ReferenceLabel("20 заданий · три файла Python", 14, ReferenceMuted, false));
            var best = catalog.D("selection").D("best");
            if (best.Exists) face.Children.Add(ReferenceLabel("Рекорд · " + best.N("accuracy").ToString("0.#") + "%", 13, ReferenceAccent, true));
            start.Content = face; AutomationProperties.SetAutomationId(start, "SelectionStart"); root.Children.Add(start);
            foreach (var mission in catalog.Items("missions").Where(x => x.S("app") == "code"))
            {
                var old = ArcadeCard(null); old.IsEnabled = false; old.Focusable = false;
                old.Margin = new Thickness(0, 0, 0, 8);
                old.Content = ReferenceLabel("🔒  " + mission.S("title", mission.S("name", "Тренировка VS Code")) + " · Скоро", 15, ReferenceMuted, false);
                root.Children.Add(old);
            }
            var scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            ApplyLiveScrollStyle(scroll); center.Content = scroll;
            UpdateHeader(); start.Focus();
        }

        private void StartSelection()
        {
            if (Keyboard.Modifiers != ModifierKeys.None) { SetNotice("Отпустите модификаторы, затем начните тренировку."); return; }
            if (!EnsureMenuEngine()) return;
            var next = Request("selection-start");
            if (!next.Exists) return;
            selectionRunning = true; selectionState = next;
            selectionModifiers.Clear(); selectionPauseFocused = selectionTabConsumed = false;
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
            if (key == "Esc") { if (down && !repeat) PauseSelection(); return; }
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
            bool changed = SelectionVisualFingerprint(selectionState) != SelectionVisualFingerprint(next);
            selectionState = next;
            if (next.B("finished") && selectionCapture != null) selectionCapture.Suspend(true);
            if (changed) RenderSelection();
        }

        private static string SelectionVisualFingerprint(Data state)
        {
            var parts = new List<string>();
            foreach (string key in new[] { "active", "task", "hint", "wrong", "solved", "errors", "paused", "finished" }) parts.Add(state.S(key));
            foreach (var file in state.Items("files"))
                foreach (string key in new[] { "name", "text", "anchor", "caret" }) parts.Add(file.S(key));
            var switcher = state.D("switcher");
            parts.Add(switcher.Exists ? "switcher" : "none");
            parts.Add(switcher.S("selected"));
            parts.AddRange(switcher.Items("order").Select(x => x.Value()));
            return string.Join("\u001f", parts);
        }

        private void PauseSelection()
        {
            if (!selectionRunning || selectionState.B("paused") || selectionState.B("finished")) return;
            if (selectionCapture != null) selectionCapture.Suspend(true);
            selectionModifiers.Clear(); selectionPauseFocused = selectionTabConsumed = false;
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
            selectionRunning = false; StartSelection();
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
            var labels = Stack(); labels.Children.Add(ReferenceLabel("VS CODE  /  ВЫДЕЛЕНИЕ И ВКЛАДКИ", 12, Ui.Brush("#9AADD1"), true));
            var task = ReferenceLabel(selectionState.S("task"), 19, Brushes.White, true);
            AutomationProperties.SetAutomationId(task, "SelectionTask"); labels.Children.Add(task); top.Children.Add(labels); main.Children.Add(top);
            if (selectionState.B("wrong")) task.Foreground = Ui.Brush("#F4A7A7");
            var hint = ReferenceLabel(selectionState.S("hint"), 14, Ui.Brush("#EBCB8B"), false);
            hint.Visibility = string.IsNullOrEmpty(hint.Text) ? Visibility.Hidden : Visibility.Visible;
            hint.Height = 23;
            hint.Margin = new Thickness(0, 0, 0, 10); AutomationProperties.SetAutomationId(hint, "SelectionHint"); Grid.SetRow(hint, 1); main.Children.Add(hint);
            var editor = new Grid { Background = Ui.Brush("#1E1E1E") };
            editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); editor.RowDefinitions.Add(new RowDefinition()); editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Background = Ui.Brush("#252526") };
            var files = selectionState.Items("files").ToArray(); int activeFile = selectionState.I("active");
            for (int i = 0; i < files.Length; i++)
            {
                var tab = new Border { Background = Ui.Brush(i == activeFile ? "#1E1E1E" : "#2D2D2D"), Padding = new Thickness(17, 10, 17, 10), BorderBrush = Ui.Brush(i == activeFile ? "#70B9EF" : "#383838"), BorderThickness = new Thickness(0, i == activeFile ? 2 : 0, 1, 0) };
                var tabLabel = ReferenceLabel("◈  " + files[i].S("name"), 13, Ui.Brush(i == activeFile ? "#EAEAEA" : "#A4A4A4"), false);
                AutomationProperties.SetAutomationId(tabLabel, "SelectionTab-" + files[i].S("name"));
                tab.Child = tabLabel; tabs.Children.Add(tab);
            }
            editor.Children.Add(tabs);
            if (activeFile >= 0 && activeFile < files.Length)
            {
                var file = files[activeFile]; var surface = new SelectionCodeSurface(file.S("text"), file.I("anchor"), file.I("caret"));
                var scroll = new ScrollViewer { Content = surface, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Top, Focusable = false };
                surface.HorizontalAlignment = HorizontalAlignment.Left; surface.VerticalAlignment = VerticalAlignment.Top;
                AutomationProperties.SetAutomationId(scroll, "SelectionEditor");
                AutomationProperties.SetName(scroll, file.S("name") + "; выделение " + file.I("anchor") + "–" + file.I("caret"));
                Grid.SetRow(scroll, 1); editor.Children.Add(scroll);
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
            var status = new DockPanel { Background = Ui.Brush("#007ACC"), LastChildFill = true };
            var position = ReferenceLabel("  " + selectionState.I("solved") + " / " + selectionState.I("total", 20) + "   ·   Ошибки: " + selectionState.I("errors"), 12, Brushes.White, false);
            position.Margin = new Thickness(8, 3, 0, 3); status.Children.Add(position);
            AutomationProperties.SetAutomationId(position, "SelectionProgress"); Grid.SetRow(status, 2); editor.Children.Add(status);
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
            var summary = ReferenceLabel("Точность  " + report.N("accuracy").ToString("0.#") + "%     Ошибки  " + report.I("errors") + "     Время  " + report.N("seconds").ToString("0.#") + " с     Среднее на задание  " + report.N("averageSeconds").ToString("0.#") + " с", 17, ReferenceText, true);
            summary.Margin = new Thickness(0, 12, 0, 14); AutomationProperties.SetAutomationId(summary, "SelectionResult"); root.Children.Add(summary);
            var table = Stack(); table.MinWidth = 680;
            table.Children.Add(SelectionResultRow(new[] { "Сочетание", "Действие", "Задания", "Ошибки", "Точность", "Время" }, -1, ""));
            int rowIndex = 0;
            foreach (var item in report.Items("byShortcut"))
            {
                string rowName = item.S("label") + "  ·  " + item.S("title") + "     Заданий: " + item.I("tasks") + "  ·  Ошибок: " + item.I("errors") + "  ·  Точность: " + item.N("accuracy").ToString("0.#") + "%  ·  " + item.N("averageSeconds").ToString("0.#") + " с";
                table.Children.Add(SelectionResultRow(new[] { item.S("label"), item.S("title"), item.I("tasks").ToString(), item.I("errors").ToString(), item.N("accuracy").ToString("0.#") + "%", item.N("averageSeconds").ToString("0.#") + " с" }, rowIndex++, rowName));
            }
            var tableFrame = new Border { Child = table, Padding = new Thickness(10, 7, 10, 7), Background = Ui.Brush("#191A24"), CornerRadius = new CornerRadius(5) };
            var tableScroll = new ScrollViewer { Content = tableFrame, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
            root.Children.Add(tableScroll);
            var weak = report.Items("weakest").Select(x => x.Value()).ToArray();
            if (weak.Length > 0) { var w = ReferenceLabel("Сложнее всего: " + string.Join(", ", weak), 14, ReferenceAccent, true); w.Margin = new Thickness(0, 12, 0, 0); root.Children.Add(w); }
            var best = report.D("best");
            if (best.Exists) { var record = ReferenceLabel((report.B("newRecord") ? "Новый рекорд!  " : "Рекорд  ") + best.N("accuracy").ToString("0.#") + "% · Ошибок: " + best.I("errors") + " · " + best.N("seconds").ToString("0.#") + " с", 14, ReferenceAccent, true); AutomationProperties.SetAutomationId(record, "SelectionRecord"); record.Margin = new Thickness(0, 9, 0, 0); root.Children.Add(record); }
            if (!report.B("saved"))
            {
                root.Children.Add(ReferenceLabel(report.S("saveError", "Не удалось сохранить результат."), 14, Error, false));
                root.Children.Add(ActionButton("Повторить сохранение", delegate { var next = Request("selection-result"); if (next.Exists) { selectionState = next; RenderSelectionResult(); } }));
            }
            var actions = Stack(true); actions.Margin = new Thickness(0, 18, 0, 0);
            var again = ActionButton("Повторить", RestartSelection); AutomationProperties.SetAutomationId(again, "SelectionRepeat"); actions.Children.Add(again);
            var back = ActionButton("К тренировкам", LeaveSelection); back.Margin = new Thickness(10, 0, 0, 0); actions.Children.Add(back); root.Children.Add(actions);
            var scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; center.Content = scroll;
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

    internal sealed class SelectionCodeSurface : FrameworkElement
    {
        private readonly string text; private readonly int anchor, caret; private readonly string[] lines;
        private const double LineHeight = 23, FontSizeValue = 15, Gutter = 58;
        private static readonly Typeface Face = new Typeface(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private static readonly Regex Token = new Regex(@"#.*|(?:'[^']*'|\""[^\""]*\"")|\b(?:def|class|return|from|import|if|else|for|in|with|as|None|True|False|self|and|or|not|raise|try|except)\b|\b\d+\b", RegexOptions.Compiled);
        internal double CaretY { get; private set; }
        internal double CaretX { get; private set; }
        internal SelectionCodeSurface(string content, int start, int end)
        {
            text = content ?? ""; anchor = Math.Max(0, Math.Min(text.Length, start)); caret = Math.Max(0, Math.Min(text.Length, end)); lines = text.Split('\n');
            Width = Math.Max(500, Gutter + lines.Max(x => x.Length) * 11 + 40); Height = Math.Max(200, 20 + lines.Length * LineHeight);
            CaretY = 10 + text.Substring(0, caret).Count(c => c == '\n') * LineHeight;
            int lineStart = caret == 0 ? -1 : text.LastIndexOf('\n', caret - 1);
            CaretX = Gutter + (caret - lineStart - 1) * DrawText("M", Brushes.White, 1).WidthIncludingTrailingWhitespace;
            AutomationProperties.SetAutomationId(this, "SelectionCodeSurface");
            AutomationProperties.SetName(this, "Редактор Python, каретка " + caret + ", выделение от " + anchor + " до " + caret);
        }
        protected override AutomationPeer OnCreateAutomationPeer() { return new SelectionSurfacePeer(this); }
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
            dc.DrawRectangle(Ui.Brush("#1E1E1E"), null, new Rect(0, 0, ActualWidth, ActualHeight));
            int offset = 0, low = Math.Min(anchor, caret), high = Math.Max(anchor, caret);
            for (int row = 0; row < lines.Length; row++)
            {
                string line = lines[row]; double y = 10 + row * LineHeight;
                dc.DrawText(DrawText((row + 1).ToString().PadLeft(3), Ui.Brush("#858585"), dpi), new Point(10, y));
                int a = Math.Max(low, offset), b = Math.Min(high, offset + line.Length);
                if (b > a) dc.DrawRectangle(Ui.Brush("#264F78"), null, new Rect(Gutter + (a - offset) * charWidth, y, (b - a) * charWidth, LineHeight));
                if (high > offset + line.Length && low <= offset + line.Length && row + 1 < lines.Length) dc.DrawRectangle(Ui.Brush("#264F78"), null, new Rect(Gutter + line.Length * charWidth, y, charWidth * .6, LineHeight));
                dc.DrawText(DrawText(line, Ui.Brush("#D4D4D4"), dpi), new Point(Gutter, y));
                foreach (Match m in Token.Matches(line))
                {
                    string v = m.Value; Brush color = Ui.Brush(v.StartsWith("#") ? "#6A9955" : v.StartsWith("\"") || v.StartsWith("'") ? "#CE9178" : char.IsDigit(v[0]) ? "#B5CEA8" : "#C586C0");
                    dc.DrawText(DrawText(v, color, dpi), new Point(Gutter + m.Index * charWidth, y));
                }
                if (caret >= offset && (caret <= offset + line.Length)) dc.DrawRectangle(Ui.Brush("#AEAFAD"), null, new Rect(Gutter + (caret - offset) * charWidth, y, 1.5, LineHeight));
                offset += line.Length + 1;
            }
        }
    }
}
