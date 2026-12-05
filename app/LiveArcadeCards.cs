using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private static DockPanel CatalogCardFace(FrameworkElement header, FrameworkElement middle, FrameworkElement footer)
        {
            var face = new DockPanel();
            DockPanel.SetDock(header, Dock.Top);
            DockPanel.SetDock(footer, Dock.Bottom);
            middle.VerticalAlignment = VerticalAlignment.Center;
            face.Children.Add(header);
            face.Children.Add(footer);
            face.Children.Add(middle);
            return face;
        }

        private static Button ArcadeCard(Action action, bool selected = false)
        {
            var card = ReferenceButton(action, 11);
            card.Padding = new Thickness(16, 14, 16, 14);
            card.MinHeight = 108;
            card.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            card.VerticalContentAlignment = VerticalAlignment.Stretch;
            card.Background = selected ? ReferencePrimary : ReferencePanel;
            card.BorderBrush = selected ? ReferenceAccent : ReferenceEdge;
            card.BorderThickness = new Thickness(1);
            return card;
        }

        private static Border ArcadeCardPanel(UIElement body)
        {
            return new Border { Child = body, CornerRadius = new CornerRadius(11), Background = ReferencePanel, BorderBrush = ReferenceEdge,
                BorderThickness = new Thickness(1), Padding = new Thickness(14, 12, 14, 12), MinHeight = 108 };
        }

        private static Border FilterGroup(UIElement choices)
        {
            return new Border { Child = choices, Background = ReferencePanel, BorderBrush = ReferenceEdge,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(3),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        }

        private static DockPanel ArcadeCardHeader(string title, string icon, Brush color = null, bool large = false)
        {
            var row = new DockPanel();
            var badge = new Border
            {
                Width = large ? 42 : 32, Height = large ? 42 : 32, CornerRadius = new CornerRadius(7), Background = ReferenceField,
                Margin = new Thickness(0, 0, 10, 0),
                Child = ReferenceIcon(icon, large ? 29 : 19, color: color ?? ReferenceMuted)
            };
            DockPanel.SetDock(badge, Dock.Left);
            row.Children.Add(badge);
            var label = ReferenceLabel(title, large ? 21 : 17, ReferenceText, true);
            label.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(label);
            return row;
        }

        private static DockPanel ArcadeCardFooter(FrameworkElement data)
        {
            var footer = new DockPanel { Margin = new Thickness(0, 9, 0, 0) };
            data.VerticalAlignment = VerticalAlignment.Center;
            footer.Children.Add(data);
            return footer;
        }

        private static string TypingCardIcon(string mode)
        {
            if (mode == "Project" || mode.StartsWith("project:", StringComparison.Ordinal)) return "code";
            if (mode == "Digits" || mode == "TopRow" || mode == "WordsDigits" || mode == "Symbols") return "digits";
            if (IsShortcutTypingMode(mode)) return "keys";
            if (mode == "Bilingual") return "language";
            return "learn";
        }

        private static Grid ResponsiveColumns(FrameworkElement rail, FrameworkElement main, double breakpoint, double railWidth)
        {
            var grid = new Grid();
            var first = new ColumnDefinition();
            grid.ColumnDefinitions.Add(first);
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rail.VerticalAlignment = main.VerticalAlignment = railWidth > 0 ? VerticalAlignment.Top : VerticalAlignment.Stretch;
            grid.Children.Add(rail);
            grid.Children.Add(main);
            Action<bool> arrange = delegate(bool wide)
            {
                var wideWidth = railWidth > 0 ? new GridLength(railWidth) : new GridLength(1, GridUnitType.Star);
                first.Width = wide ? wideWidth : new GridLength(0);
                Grid.SetColumnSpan(rail, wide ? 1 : 2);
                Grid.SetColumn(main, wide ? 1 : 0);
                Grid.SetColumnSpan(main, wide ? 1 : 2);
                Grid.SetRow(main, wide ? 0 : 1);
                rail.Margin = wide ? new Thickness(0, 0, 18, 0) : new Thickness(0, 0, 0, 15);
            };
            arrange(false);
            grid.SizeChanged += delegate(object sender, SizeChangedEventArgs e)
            {
                if (e.WidthChanged) arrange(e.NewSize.Width >= breakpoint);
            };
            return grid;
        }
    }
}
