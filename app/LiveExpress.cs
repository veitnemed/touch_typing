using System;
using System.Linq;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private UIElement expressHeader;
        private double expressNotebookScroll;
        private int expressNotebookCell = -1;
        private string expressNotebookSignature = "";
        private static bool ExpressVisualEqual(Data left, Data right)
        {
            if (!SelectionVisualEqual(left, right)) return false;
            var a = left.D("find");
            var b = right.D("find");
            if (a.Exists != b.Exists || !SelectionFieldsEqual(a, b, new[] { "query", "anchor", "caret", "index", "count", "focused" }) ||
                !SelectionItemsEqual(a.Items("matches"), b.Items("matches"), new[] { "start", "end" })) return false;
            a = left.D("notebook");
            b = right.D("notebook");
            if (!SelectionFieldsEqual(a, b, new[] { "selected", "count", "quantityLabel", "firstQuantityLabel" }) ||
                !SelectionItemsEqual(a.Items("cells"), b.Items("cells"), new[] { "code", "execution", "output", "status", "pasted" })) return false;
            var firstInvoice = a.D("invoice");
            var secondInvoice = b.D("invoice");
            return firstInvoice.Exists == secondInvoice.Exists && SelectionFieldsEqual(firstInvoice, secondInvoice,
                new[] { "order", "train", "city", "time", "quantity", "firstOrder", "firstTrain", "firstCity", "firstTime", "firstQuantity" });
        }
        private void ExpressEngineFailure()
        {
            StopSelectionPolling();
            StopSelectionDemo(false, false);
            if (selectionCapture != null) selectionCapture.Dispose();
            selectionCapture = null;
            selectionRunning = false;
            selectionState = Data.Empty;
            SetExpressShell(false);
            var panel = Stack();
            panel.MaxWidth = 540;
            panel.VerticalAlignment = VerticalAlignment.Center;
            panel.Children.Add(TerminalHeading("Связь с тренировкой потеряна"));
            var message = ReferenceLabel("Вернитесь в каталог и попробуйте ещё раз.", 15, ReferenceMuted, false);
            message.TextWrapping = TextWrapping.Wrap;
            message.Margin = new Thickness(0, 10, 0, 18);
            panel.Children.Add(message);
            var back = ActionButton("К каталогу тренировок", OpenSelectionCatalog);
            panel.Children.Add(back);
            center.Content = panel;
            back.Focus();
        }
        private void SetExpressShell(bool enabled)
        {
            var surface = VisualTreeHelper.GetParent(center) as Grid;
            var shell = surface == null ? null : VisualTreeHelper.GetParent(surface) as DockPanel;
            if (enabled && shell != null && shell.Children.Count > 0)
            {
                expressHeader = shell.Children[0];
                expressHeader.Visibility = Visibility.Collapsed;
                expressNotebookScroll = 0;
                expressNotebookCell = -1;
                expressNotebookSignature = "";
            }
            else if (!enabled && expressHeader != null)
            {
                expressHeader.Visibility = Visibility.Visible;
                expressHeader = null;
            }
        }
        private static TextBlock ExpressText(string text, double size, string color, bool bold = false, bool mono = false)
        {
            return new TextBlock
            {
                Text = text, FontSize = size, Foreground = Ui.Brush(color),
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                FontFamily = new FontFamily(mono ? "Consolas" : "Segoe UI"),
                VerticalAlignment = VerticalAlignment.Center
            };
        }
        private static Border ExpressLine(UIElement child, string bg, Thickness padding)
        {
            return new Border { Child = child, Background = Ui.Brush(bg), Padding = padding };
        }
        private void RenderExpress()
        {
            var files = selectionState.Items("files").ToArray();
            int activeFile = selectionState.I("active");
            if (activeFile < 0 || activeFile >= files.Length) return;
            var frame = new Grid { Background = Ui.Brush("#090e15"), Focusable = true };
            frame.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            frame.RowDefinitions.Add(new RowDefinition());
            frame.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            BuildExpressMenu(frame);
            var workspace = new Grid();
            workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(185) });
            workspace.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetRow(workspace, 1);
            frame.Children.Add(workspace);
            BuildExpressRail(workspace);
            BuildExpressExplorer(workspace, files, activeFile);
            BuildExpressEditor(workspace, files, activeFile);
            BuildExpressStatus(frame, activeFile);
            BuildExpressSwitcher(frame, files);
            center.Content = frame;
            frame.Focus();
        }
        private void BuildExpressMenu(Grid frame)
        {
            var menu = new Grid { Background = Ui.Brush("#10151d") };
            menu.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            menu.ColumnDefinitions.Add(new ColumnDefinition());
            menu.Children.Add(ExpressText("  ◈   File    Edit    Selection    View    Go    Run    Terminal    Help     ←   →", 13, "#e4e6eb"));
            var search = new Border
            {
                Child = ExpressText("⌕   " + selectionState.S("lessonTitle", "Ночной экспресс"), 13, "#d8dce2"),
                Background = Ui.Brush("#20252d"), BorderBrush = Ui.Brush("#505761"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
                Padding = new Thickness(14, 2, 14, 2), HorizontalAlignment = HorizontalAlignment.Stretch,
                MaxWidth = 310, Margin = new Thickness(0, 3, 0, 3)
            };
            Grid.SetColumn(search, 1);
            menu.Children.Add(search);
            frame.Children.Add(menu);
        }
        private static void BuildExpressRail(Grid workspace)
        {
            var rail = new DockPanel { Background = Ui.Brush("#10151d") };
            var railTop = new StackPanel();
            foreach (string glyph in new[] { "▧", "⌕", "⑂", "▷", "▦" })
            {
                var t = ExpressText(glyph, 25, "#d6dbe0");
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.Margin = new Thickness(0, 8, 0, 8);
                railTop.Children.Add(t);
            }
            DockPanel.SetDock(railTop, Dock.Top);
            rail.Children.Add(railTop);
            var railBottom = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            foreach (string glyph in new[] { "◎", "⚙" })
            {
                var t = ExpressText(glyph, 24, "#cbd1d7");
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.Margin = new Thickness(0, 6, 0, 6);
                railBottom.Children.Add(t);
            }
            rail.Children.Add(railBottom);
            workspace.Children.Add(rail);
        }
        private void BuildExpressExplorer(Grid workspace, Data[] files, int activeFile)
        {
            var explorer = new DockPanel { Background = Ui.Brush("#0c1118"), LastChildFill = true };
            Grid.SetColumn(explorer, 1);
            workspace.Children.Add(explorer);
            var exBottom = ExpressText("›  OUTLINE\n›  TIMELINE", 11, "#cfd3da", true);
            exBottom.Margin = new Thickness(9, 0, 0, 6);
            DockPanel.SetDock(exBottom, Dock.Bottom);
            explorer.Children.Add(exBottom);
            var exList = new StackPanel();
            exList.Children.Add(ExpressLine(ExpressText("EXPLORER                        ···", 11, "#d6dbe1"), "#0c1118", new Thickness(18, 12, 4, 12)));
            exList.Children.Add(ExpressLine(ExpressText("⌄  " + selectionState.S("lessonTitle", "Ночной экспресс").ToUpperInvariant(), 12, "#d6dbe1", true), "#0c1118", new Thickness(8, 5, 0, 5)));
            for (int i = 0; i < files.Length; i++)
            {
                var label = ExpressText((i == 0 ? "▣  " : "▦  ") + files[i].S("name"), 13, i == 0 ? "#75baff" : "#d9e3dd");
                var row = ExpressLine(label, i == activeFile ? "#282e38" : "#0c1118", new Thickness(24, 4, 0, 4));
                exList.Children.Add(row);
            }
            explorer.Children.Add(exList);
        }
        private void BuildExpressEditor(Grid workspace, Data[] files, int activeFile)
        {
            var editor = new Grid();
            editor.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
            editor.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
            editor.RowDefinitions.Add(new RowDefinition());
            Grid.SetColumn(editor, 2);
            workspace.Children.Add(editor);
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Background = Ui.Brush("#0d1219") };
            AutomationProperties.SetAutomationId(tabs, "SelectionWorkspace");
            for (int i = 0; i < files.Length; i++)
            {
                var label = ExpressText((i == 0 ? "▣  " : "▦  ") + files[i].S("name") + (i == activeFile ? "   ×" : ""), 13, "#e0e3e7", i == activeFile);
                AutomationProperties.SetAutomationId(label, "SelectionTab-" + files[i].S("name"));
                var tab = ExpressLine(label, i == activeFile ? "#111821" : "#0d1219", new Thickness(13, 0, 13, 0));
                tab.BorderBrush = Ui.Brush(i == activeFile ? "#168cf3" : "#242b34");
                tab.BorderThickness = new Thickness(0, i == activeFile ? 2 : 0, 1, 0);
                tabs.Children.Add(tab);
            }
            editor.Children.Add(new ScrollViewer { Content = tabs, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false });
            string toolbarText = activeFile == 0 ? "＋  Code      ＋  Markdown      │     ▷  Run All       ···" :
                selectionState.S("lessonTitle", "Ночной экспресс").ToUpperInvariant() + "   ›   ▦  " + files[activeFile].S("name");
            var toolbar = ExpressLine(ExpressText(toolbarText, 13, "#d8dce2"), "#111720", new Thickness(15, 0, 0, 0));
            Grid.SetRow(toolbar, 1);
            editor.Children.Add(toolbar);
            if (activeFile == 0) RenderExpressNotebook(editor);
            else RenderExpressCsv(editor, files[activeFile]);
        }
        private void BuildExpressStatus(Grid frame, int activeFile)
        {
            if (selectionState.B("finished"))
            {
                var result = ExpressText("Enter — ещё раз  ·  Esc — в каталог", 12, "#d8dde3");
                AutomationProperties.SetAutomationId(result, "SelectionHint");
                Grid.SetRow(result, 2); frame.Children.Add(result);
            }
        }
        private void BuildExpressSwitcher(Grid frame, Data[] files)
        {
            var switcher = selectionState.D("switcher");
            if (switcher.Exists)
            {
                var list = new StackPanel();
                list.Children.Add(ExpressText("ОТКРЫТЫЕ РЕДАКТОРЫ", 11, "#b3b8c0"));
                foreach (var item in switcher.Items("order"))
                {
                    int index = item.Integer(-1);
                    if (index >= 0 && index < files.Length)
                    {
                        string background = index == switcher.I("selected") ? "#164e78" : "#242a32";
                        list.Children.Add(ExpressLine(ExpressText(files[index].S("name"), 13, "#eeeeee"),
                            background, new Thickness(12, 6, 45, 6)));
                    }
                }
                var overlay = new Border { Child = list, Background = Ui.Brush("#242a32"), Padding = new Thickness(10), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetAutomationId(overlay, "SelectionSwitcher");
                Grid.SetRow(overlay, 1);
                frame.Children.Add(overlay);
            }
        }
        private void RenderExpressNotebook(Grid editor)
        {
            var notebook = selectionState.D("notebook");
            var cells = notebook.Items("cells").ToArray();
            int selected = notebook.I("selected");
            var stack = new StackPanel { Margin = new Thickness(8, 15, 12, 24) };
            var title = ExpressText(selectionState.S("lessonTitle", "Ночной экспресс"), 27, "#e4e6eb", true);
            title.Margin = new Thickness(26, 0, 0, 22);
            stack.Children.Add(title);
            FrameworkElement selectedElement = null, previousElement = null;
            for (int i = 0; i < cells.Length; i++)
            {
                int solved = selectionState.I("solved");
                if (i >= 3 && i > solved) break;
                var cell = cells[i];
                var block = new Grid { Margin = new Thickness(0, 0, 0, 16) };
                block.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
                block.ColumnDefinitions.Add(new ColumnDefinition());
                var gutter = ExpressText("▷   [" + (cell.I("execution") == 0 ? " " : cell.I("execution").ToString()) + "]", 14, "#dadde0", false, true);
                gutter.VerticalAlignment = VerticalAlignment.Top;
                gutter.Margin = new Thickness(10, 10, 0, 0);
                block.Children.Add(gutter);
                var code = ExpressCode(cell.S("code"));
                AutomationProperties.SetAutomationId(code, "ExpressCell-" + i);
                AutomationProperties.SetName(code, cell.S("code"));
                code.Margin = new Thickness(25, 7, 12, 7);
                var codeFrame = new Border { Child = code, Background = Ui.Brush("#111820"), BorderBrush = Ui.Brush("#343d47"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2) };
                var content = new StackPanel();
                content.Children.Add(codeFrame);
                string output = cell.S("output");
                var invoice = notebook.D("invoice");
                if (i == cells.Length - 1 && invoice.Exists) content.Children.Add(ExpressInvoice(invoice, notebook.S("quantityLabel", "посылок"), notebook.S("firstQuantityLabel", "посылок")));
                else if (!String.IsNullOrEmpty(output))
                {
                    var outputText = ExpressOutput(output, cell.S("status"));
                    AutomationProperties.SetAutomationId(outputText, "ExpressOutput-" + i);
                    AutomationProperties.SetName(outputText, output);
                    outputText.Margin = new Thickness(8, 7, 0, 0);
                    content.Children.Add(outputText);
                }
                Grid.SetColumn(content, 1);
                block.Children.Add(content);
                if (i == selected - 1) previousElement = block;
                if (i == selected)
                {
                    block.Children.Add(new Border { Background = Ui.Brush("#168cf3"), Width = 3, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Stretch });
                    selectedElement = block;
                }
                stack.Children.Add(block);
            }
            var scroll = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            AutomationProperties.SetAutomationId(scroll, "SelectionEditor");
            Grid.SetRow(scroll, 2);
            editor.Children.Add(scroll);
            string signature = selected >= 0 && selected < cells.Length ? selected + ":" + cells[selected].S("code") + ":" + cells[selected].S("output") + ":" + notebook.D("invoice").S("order") : "";
            bool restoreApplied = false;
            scroll.ScrollChanged += delegate
            {
                if (restoreApplied) expressNotebookScroll = scroll.VerticalOffset;
            };
            scroll.Loaded += delegate
            {
                scroll.ScrollToVerticalOffset(expressNotebookScroll);
                restoreApplied = true;
                if ((selected != expressNotebookCell || signature != expressNotebookSignature) && selectedElement != null)
                {
                    if (previousElement == null) selectedElement.BringIntoView();
                    else
                    {
                        // Retain the preceding output while revealing the newly selected cell.
                        double previousBottom = previousElement.TranslatePoint(new Point(0, previousElement.ActualHeight), stack).Y;
                        double selectedBottom = selectedElement.TranslatePoint(new Point(0, selectedElement.ActualHeight), stack).Y;
                        scroll.ScrollToVerticalOffset(Math.Max(0, Math.Min(previousBottom - 50, selectedBottom - scroll.ViewportHeight)));
                    }
                    expressNotebookCell = selected;
                    expressNotebookSignature = signature;
                }
            };
        }
        private static UIElement ExpressInvoice(Data invoice, string quantityLabel, string firstQuantityLabel)
        {
            var panel = new StackPanel { Margin = new Thickness(8, 8, 0, 0), MaxWidth = 540, HorizontalAlignment = HorizontalAlignment.Left };
            bool hasFirst = invoice.I("firstOrder") > 0;
            var heading = ExpressText(hasFirst ? "✓  Накладные №" + invoice.I("firstOrder") + " и №" + invoice.I("order") : "✓  Накладная №" + invoice.I("order"), 17, "#e4e6eb", true);
            heading.TextWrapping = TextWrapping.Wrap;
            AutomationProperties.SetAutomationId(heading, "ExpressInvoice");
            panel.Children.Add(heading);
            panel.Children.Add(new Border { Background = Ui.Brush("#9299a2"), Height = 1, Margin = new Thickness(0, 6, 0, 5) });
            var table = new Grid();
            foreach (double width in new[] { .18, .27, .27, .28 }) table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star), MinWidth = 75 });
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            if (hasFirst) table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            string[] headings = { "Поезд", "Назначение", "Отправление", "Груз" };
            string[] values = { "№" + invoice.I("train"), invoice.S("city"), invoice.S("time"), invoice.I("quantity") + " " + quantityLabel };
            string[] firstValues = { "№" + invoice.I("firstTrain"), invoice.S("firstCity"), invoice.S("firstTime"), invoice.I("firstQuantity") + " " + firstQuantityLabel };
            for (int i = 0; i < 4; i++)
            {
                var h = ExpressText(headings[i], 12, "#a9aeb6");
                h.Margin = new Thickness(0, 0, 8, 2);
                Grid.SetColumn(h, i);
                table.Children.Add(h);
                var v = ExpressText(values[i], 14, "#e4e6eb", false, true);
                v.TextWrapping = TextWrapping.Wrap;
                v.Margin = new Thickness(0, 0, 8, 0);
                Grid.SetColumn(v, i);
                Grid.SetRow(v, hasFirst ? 2 : 1);
                table.Children.Add(v);
                if (hasFirst)
                {
                    var first = ExpressText(firstValues[i], 14, "#e4e6eb", false, true);
                    first.TextWrapping = TextWrapping.Wrap; first.Margin = new Thickness(0, 0, 8, 3);
                    Grid.SetColumn(first, i); Grid.SetRow(first, 1); table.Children.Add(first);
                }
            }
            panel.Children.Add(table);
            var done = ExpressText(hasFirst ? "Обе партии посылок отправлены" : "Партия посылок отправлена", 14, "#79dfa0", false, true);
            done.TextWrapping = TextWrapping.Wrap;
            done.Margin = new Thickness(0, 10, 0, 0);
            panel.Children.Add(done);
            return panel;
        }
        private static TextBlock ExpressCode(string text)
        {
            var result = ExpressText("", 17, "#e3e5e9", false, true);
            result.TextWrapping = TextWrapping.NoWrap;
            var regex = new Regex("(\\\"[^\\\"]*\\\"|'[^']*'|\\b(?:from|import)\\b|\\b(?:next_order|check_order|check_cargo|dispatch)\\b)");
            int last = 0;
            foreach (Match m in regex.Matches(text))
            {
                if (m.Index > last) result.Inlines.Add(new Run(text.Substring(last, m.Index - last)));
                var run = new Run(m.Value);
                run.Foreground = Ui.Brush(m.Value.StartsWith("\"") || m.Value.StartsWith("'") ? "#e89b69" : m.Value == "from" || m.Value == "import" ? "#c99adb" : "#4da9ef");
                result.Inlines.Add(run);
                last = m.Index + m.Length;
            }
            if (last < text.Length) result.Inlines.Add(new Run(text.Substring(last)));
            return result;
        }
        private static TextBlock ExpressOutput(string text, string status)
        {
            var result = ExpressText("", 16, status == "error" ? "#f08080" : "#e2e4e8", false, true);
            result.TextWrapping = TextWrapping.Wrap;
            var regex = new Regex(@"[\w-]+\.csv|№\d+|\b[A-Z]-\d+\b|✓|✔");
            int last = 0;
            foreach (Match m in regex.Matches(text))
            {
                if (m.Index > last) result.Inlines.Add(new Run(text.Substring(last, m.Index - last)));
                var run = new Run(m.Value);
                run.Foreground = Ui.Brush(m.Value.EndsWith(".csv") ? "#4da9ef" : m.Value == "✓" || m.Value == "✔" ? "#71dd91" : "#f0aa3e");
                if (m.Value.EndsWith(".csv")) run.TextDecorations = TextDecorations.Underline;
                result.Inlines.Add(run);
                last = m.Index + m.Length;
            }
            if (last < text.Length) result.Inlines.Add(new Run(text.Substring(last)));
            return result;
        }
        private void RenderExpressCsv(Grid editor, Data file)
        {
            string name = file.S("name");
            var surface = new ExpressCsvSurface(file, selectionState.D("find"));
            var scroll = new ScrollViewer
            {
                Content = surface, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalContentAlignment = HorizontalAlignment.Left,
                VerticalContentAlignment = VerticalAlignment.Top, Focusable = false
            };
            AutomationProperties.SetAutomationId(scroll, "SelectionEditor");
            AutomationProperties.SetName(scroll, name + "; выделение " + file.I("anchor") + "–" + file.I("caret"));
            Grid.SetRow(scroll, 2);
            editor.Children.Add(scroll);
            Point saved;
            if (!selectionScrollPositions.TryGetValue(name, out saved)) saved = new Point();
            bool reveal = selectionLastRenderedFile != name || selectionLastRenderedCaret != file.I("caret");
            selectionEditorScroll = scroll;
            selectionScrollFile = name;
            bool restored = false;
            scroll.ScrollChanged += delegate
            {
                if (restored && ReferenceEquals(selectionEditorScroll, scroll)) selectionScrollPositions[name] = new Point(scroll.HorizontalOffset, scroll.VerticalOffset);
            };
            scroll.Loaded += delegate
            {
                if (!ReferenceEquals(selectionEditorScroll, scroll)) return;
                double y = saved.Y;
                if (reveal && (surface.CaretY < y || surface.CaretY + 23 > y + scroll.ViewportHeight)) y = Math.Max(0, surface.CaretY - scroll.ViewportHeight / 2);
                scroll.ScrollToVerticalOffset(y);
                scroll.ScrollToHorizontalOffset(saved.X);
                selectionScrollPositions[name] = new Point(saved.X, y);
                selectionLastRenderedFile = name;
                selectionLastRenderedCaret = file.I("caret");
                restored = true;
            };
            var find = selectionState.D("find");
            if (find.Exists)
            {
                var box = ExpressText(find.S("query") + "     Aa  a̲b  .*     " + find.I("index") + " of " + find.I("count") + "       ↑    ↓    ×", 13, "#e4e6ea");
                box.TextTrimming = TextTrimming.CharacterEllipsis;
                AutomationProperties.SetAutomationId(box, "SelectionFind");
                AutomationProperties.SetName(box, find.S("query") + "; " + find.I("index") + " of " + find.I("count"));
                var popup = new Border
                {
                    Child = box, Background = Ui.Brush("#20262f"), BorderBrush = Ui.Brush("#414b59"),
                    BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(10, 7, 10, 7), HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 18, 0), MinWidth = 300
                };
                Action fitFind = delegate { popup.MaxWidth = Math.Max(0, editor.ActualWidth - 36); };
                popup.MinWidth = 0;
                editor.SizeChanged += delegate { fitFind(); };
                popup.Loaded += delegate { fitFind(); };
                AutomationProperties.SetAutomationId(popup, "SelectionFind");
                Grid.SetRow(popup, 2);
                editor.Children.Add(popup);
            }
        }
    }
    internal sealed class ExpressCsvSurface : FrameworkElement
    {
        private readonly string text, filename;
        private readonly string[] lines;
        private readonly int anchor, caret;
        private readonly Data find;
        private const double LineHeight = 23, Gutter = 70, FontSizeValue = 16;
        private static readonly Typeface Face = new Typeface(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        internal double CaretY
        {
            get;
            private set;
        }
        internal ExpressCsvSurface(Data file, Data findState)
        {
            text = file.S("text");
            filename = file.S("name");
            lines = text.Split('\n');
            anchor = Math.Max(0, Math.Min(text.Length, file.I("anchor")));
            caret = Math.Max(0, Math.Min(text.Length, file.I("caret")));
            find = findState;
            Width = Math.Max(800, Gutter + lines.Max(x => x.Length) * 11 + 50);
            Height = Math.Max(400, 8 + lines.Length * LineHeight);
            CaretY = 8 + text.Substring(0, caret).Count(c => c == '\n') * LineHeight;
            AutomationProperties.SetAutomationId(this, "SelectionCodeSurface");
        }
        private static FormattedText Text(string value, Brush color, double dpi)
        {
            return new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, FontSizeValue, color, dpi);
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip, cw = Text("M", Brushes.White, dpi).WidthIncludingTrailingWhitespace;
            dc.DrawRectangle(Ui.Brush("#090e15"), null, new Rect(0, 0, ActualWidth, ActualHeight));
            int offset = 0, low = Math.Min(anchor, caret), high = Math.Max(anchor, caret);
            for (int row = 0; row < lines.Length; row++)
            {
                string line = lines[row];
                double y = 8 + row * LineHeight;
                dc.DrawText(Text((row + 1).ToString().PadLeft(3), Ui.Brush("#858b94"), dpi), new Point(14, y));
                int a = Math.Max(low, offset), b = Math.Min(high, offset + line.Length);
                if (b > a) dc.DrawRectangle(Ui.Brush("#173e69"), null, new Rect(Gutter + (a - offset) * cw, y, (b - a) * cw, LineHeight));
                foreach (var match in find.Items("matches"))
                {
                    int ma = Math.Max(offset, match.I("start")), mb = Math.Min(offset + line.Length, match.I("end"));
                    if (mb > ma) dc.DrawRectangle(Ui.Brush("#76572d"), null, new Rect(Gutter + (ma - offset) * cw, y, (mb - ma) * cw, LineHeight));
                }
                dc.DrawText(Text(line, Ui.Brush("#e1e4e8"), dpi), new Point(Gutter, y));
                if (row > 0)
                {
                    string[] parts = line.Split(',');
                    int columnOffset = 0;
                    for (int c = 0; c < parts.Length; c++)
                    {
                        string part = parts[c];
                        string color = null;
                        if (part.Contains(":")) color = "#d8a8e8";
                        else if (Regex.IsMatch(part, @"^[A-Z]-\d+$")) color = "#8ec8f4";
                        else if (Regex.IsMatch(part, @"^\d+$") && c > 0) color = filename == "trains.csv" && c == parts.Length - 1 ? "#9ad6ee" : "#c2a5ee";
                        if (color != null) dc.DrawText(Text(part, Ui.Brush(color), dpi), new Point(Gutter + columnOffset * cw, y));
                        columnOffset += part.Length + 1;
                    }
                }
                if (caret >= offset && caret <= offset + line.Length && low == high) dc.DrawRectangle(Ui.Brush("#d0d5da"), null, new Rect(Gutter + (caret - offset) * cw, y, 1, LineHeight));
                offset += line.Length + 1;
            }
        }
    }
}
