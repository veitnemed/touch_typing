using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        // The engine owns order, expansion, selection and focus. This view only
        // draws the current tree and keeps the selected row in its viewport.
        private FrameworkElement SelectionProblemsPanel(Data problems)
        {
            var rows = problems.Items("rows").ToArray();
            string selected = problems.S("selected"); bool focused = problems.S("focus") == "problems";
            var body = new Grid { Background = Ui.Brush("#0D1117"), ClipToBounds = true };
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            body.RowDefinitions.Add(new RowDefinition());
            var header = new DockPanel { LastChildFill = false, Margin = new Thickness(14, 0, 0, 0) };
            var title = ReferenceLabel("ПРОБЛЕМЫ", 12, Ui.Brush("#E6EDF3"), true);
            title.VerticalAlignment = VerticalAlignment.Center; header.Children.Add(title);
            var count = ReferenceLabel(problems.I("errors").ToString(CultureInfo.InvariantCulture), 12, Ui.Brush("#C9D1D9"), false);
            count.Margin = new Thickness(9, 0, 0, 0); count.VerticalAlignment = VerticalAlignment.Center; header.Children.Add(count);
            body.Children.Add(header);
            var list = new StackPanel(); int selectedIndex = -1; SelectionProblemRow selectedRow = null;
            if (rows.Length == 0)
            {
                var empty = ReferenceLabel(problems.I("errors") == 0 ? "Проблем не найдено" : "Список проблем недоступен", 13, Ui.Brush("#8B949E"), false);
                empty.Margin = new Thickness(17, 7, 0, 0); AutomationProperties.SetAutomationId(empty, "SelectionProblemsEmpty"); list.Children.Add(empty);
            }
            for (int i = 0; i < rows.Length; i++)
            {
                Data row = rows[i]; bool group = row.S("kind") == "file", isSelected = row.S("id") == selected && selected.Length > 0;
                if (isSelected) selectedIndex = i;
                var line = new Grid { Height = 25, Margin = new Thickness(1, 0, 1, 0) };
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(group ? 29 : 49) });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                line.ColumnDefinitions.Add(new ColumnDefinition());
                var mark = new Canvas { Width = 13, Height = 13, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), IsHitTestVisible = false };
                if (group)
                {
                    var arrow = new Path { Data = Geometry.Parse(row.B("expanded") ? "M 2 4 L 6 8 L 10 4" : "M 4 2 L 8 6 L 4 10"),
                        Stroke = Ui.Brush("#8B949E"), StrokeThickness = 1.3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
                    mark.Children.Add(arrow);
                }
                else
                {
                    var ring = new Ellipse { Width = 11, Height = 11, Stroke = Ui.Brush("#F85149"), StrokeThickness = 1.1 };
                    Canvas.SetLeft(ring, 1); Canvas.SetTop(ring, 1); mark.Children.Add(ring);
                    var cross = new Path { Data = Geometry.Parse("M 4 4 L 9 9 M 9 4 L 4 9"), Stroke = Ui.Brush("#F85149"), StrokeThickness = 1.1 };
                    mark.Children.Add(cross);
                }
                line.Children.Add(mark);
                string main = group ? row.S("file") : row.S("message");
                var label = ReferenceLabel(main, group ? 13 : 14, Ui.Brush(group ? "#C9D1D9" : "#E6EDF3"), group);
                label.VerticalAlignment = VerticalAlignment.Center; label.TextTrimming = TextTrimming.CharacterEllipsis; label.ToolTip = main;
                line.SizeChanged += delegate { label.MaxWidth = Math.Max(40, line.ActualWidth - (group ? 45 : 150)); };
                Grid.SetColumn(label, 1); line.Children.Add(label);
                string position = group ? "" : "стр. " + row.I("line") + ", стб. " + row.I("column");
                if (!group)
                {
                    var coordinates = ReferenceLabel(position, 12, Ui.Brush("#8B949E"), false);
                    coordinates.Margin = new Thickness(12, 0, 12, 0); coordinates.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(coordinates, 2); line.Children.Add(coordinates);
                }
                var frame = new SelectionProblemRow { Child = line, BorderThickness = new Thickness(1), Focusable = isSelected && focused,
                    BorderBrush = isSelected && focused ? Ui.Brush("#58A6FF") : Brushes.Transparent,
                    Background = isSelected ? Ui.Brush("#30363D") : Brushes.Transparent };
                if (isSelected) selectedRow = frame;
                string accessible = group ? row.S("file") + (row.B("expanded") ? ", раскрыто" : ", свёрнуто") :
                    row.S("file") + ", строка " + row.I("line") + ", столбец " + row.I("column") + ": " + row.S("message");
                AutomationProperties.SetAutomationId(frame, "SelectionProblemRow-" + i);
                AutomationProperties.SetName(frame, accessible);
                AutomationProperties.SetItemStatus(frame, isSelected ? (focused ? "Выбрано, фокус в панели" : "Выбрано") : "");
                list.Children.Add(frame);
            }
            var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            Grid.SetRow(scroll, 1); body.Children.Add(scroll); ApplyLiveScrollStyle(scroll);
            int reveal = selectedIndex; var selectedElement = selectedRow;
            scroll.Loaded += delegate {
                if (reveal < 0) return;
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate {
                    if (!scroll.IsVisible) return;
                    double top = reveal * 27, bottom = top + 27;
                    if (bottom > scroll.VerticalOffset + scroll.ViewportHeight) scroll.ScrollToVerticalOffset(bottom - scroll.ViewportHeight);
                    else if (top < scroll.VerticalOffset) scroll.ScrollToVerticalOffset(top);
                    if (focused && selectedElement != null && selectedElement.IsVisible &&
                        (selectionDemoActive || selectionState.D("problems").S("focus") == "problems")) selectedElement.Focus();
                }));
            };
            var border = new SelectionProblemsFrame { Child = body, Background = Ui.Brush("#0D1117"), BorderBrush = Ui.Brush("#30363D"), BorderThickness = new Thickness(0, 1, 0, 0), ClipToBounds = true, Focusable = focused && selectedRow == null };
            if (focused && selectedRow == null) border.Loaded += delegate { if (border.IsVisible && (selectionDemoActive || selectionState.D("problems").S("focus") == "problems")) border.Focus(); };
            AutomationProperties.SetAutomationId(border, "SelectionProblems");
            AutomationProperties.SetName(border, "Проблемы: " + problems.I("errors"));
            AutomationProperties.SetHelpText(border, focused ? "Фокус в панели проблем" : "Фокус в редакторе");
            AutomationProperties.SetItemStatus(border, "focus=" + (focused ? "problems" : "editor") + ";selected=" + selected + ";errors=" + problems.I("errors") + ";rows=" + rows.Length + ";scale=" + uiScale.Factor.ToString("0.###", CultureInfo.InvariantCulture));
            return border;
        }
    }

    internal sealed class SelectionProblemsFrame : Border
    {
        protected override AutomationPeer OnCreateAutomationPeer() { return new SelectionProblemsFramePeer(this); }
        private sealed class SelectionProblemsFramePeer : FrameworkElementAutomationPeer
        {
            internal SelectionProblemsFramePeer(SelectionProblemsFrame owner) : base(owner) { }
            protected override string GetClassNameCore() { return "SelectionProblems"; }
            protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.Pane; }
        }
    }

    internal sealed class SelectionProblemRow : Border
    {
        protected override AutomationPeer OnCreateAutomationPeer() { return new SelectionProblemRowPeer(this); }
        private sealed class SelectionProblemRowPeer : FrameworkElementAutomationPeer
        {
            internal SelectionProblemRowPeer(SelectionProblemRow owner) : base(owner) { }
            protected override string GetClassNameCore() { return "SelectionProblemRow"; }
            protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.TreeItem; }
        }
    }
}
