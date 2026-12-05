using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        internal static readonly Brush ArcadePanelFill = ReferenceGradient("#1C1724", "#15121B", 115, "#FFFFFF", "#F5EFF9");
        internal static readonly Brush ArcadePanelEdge = LivePalette.Paint("#53465E", "#C7BBD2");
        private static readonly Brush ArcadeInset = LivePalette.Paint("#100C17", "#EDE6F2");
        private static readonly Brush ArcadeMint = Ui.Brush("#8CE7C3");
        private static readonly Brush ArcadeMintInk = Ui.Brush("#142820");
        private static readonly Brush ArcadeMintStem = Ui.Brush("#245B49");
        private static readonly Brush ArcadeReadingFill = ReferenceGradient("#522637", "#341C2A", 115, "#F8DBE6", "#E8C5D4");
        private static readonly Brush ArcadeReadingEdge = LivePalette.Paint("#A36A82", "#825269");
        private static readonly Brush ArcadeReadingInset = LivePalette.Paint("#21131D", "#FFEFF6");
        private static readonly Brush ArcadePassFill = ReferenceGradient("#16362D", "#10231F", 115, "#DCF2E8", "#CFE8DF");
        private static readonly Brush ArcadePassEdge = LivePalette.Paint("#5B8C7B", "#528370");
        private static readonly Brush ArcadeCautionFill = ReferenceGradient("#3C2E20", "#271D17", 115, "#FFF0CE", "#F4E2B7");
        private static readonly Brush ArcadeCautionEdge = LivePalette.Paint("#A58252", "#8C6B38");
        private static readonly Brush ArcadeRetryFill = ReferenceGradient("#412230", "#2E1824", 115, "#FBE5EA", "#EDCED7");
        private static readonly Brush ArcadeRetryEdge = LivePalette.Paint("#A4667B", "#895267");

        private static void SetArcadeCardTone(Button card, string band, bool reading, bool selected)
        {
            card.Background = SystemParameters.HighContrast ? SystemColors.WindowBrush :
                reading ? ArcadeReadingFill : band == "green" ? ArcadePassFill : band == "orange" ? ArcadeCautionFill :
                band == "red" ? ArcadeRetryFill : selected ? ReferencePrimary : ArcadePanelFill;
            card.BorderBrush = selected ? ReferenceAccent : SystemParameters.HighContrast ? SystemColors.WindowTextBrush :
                reading ? ArcadeReadingEdge : band == "green" ? ArcadePassEdge : band == "orange" ? ArcadeCautionEdge :
                band == "red" ? ArcadeRetryEdge : ArcadePanelEdge;
        }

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
            card.BorderThickness = new Thickness(1);
            card.SnapsToDevicePixels = true;
            SetArcadeCardTone(card, "", false, selected);
            return card;
        }

        private static Border ArcadeCardPanel(UIElement body, Thickness? padding = null, double radius = 10)
        {
            return new Border { Child = body, CornerRadius = new CornerRadius(radius),
                Background = SystemParameters.HighContrast ? SystemColors.WindowBrush : ArcadePanelFill,
                BorderBrush = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : ArcadePanelEdge,
                BorderThickness = new Thickness(1), Padding = padding ?? new Thickness(16, 14, 16, 14),
                SnapsToDevicePixels = true };
        }

        private static Expander ArcadeSection(object header, UIElement content)
        {
            var expander = new Expander { Header = header, Content = content, Foreground = ReferenceText,
                FontFamily = LiveUiFont.ForWeight(FontWeights.Medium), FontSize = 14 };
            var template = new ControlTemplate(typeof(Expander));
            var frame = new FrameworkElementFactory(typeof(Border));
            frame.SetValue(Border.BackgroundProperty, SystemParameters.HighContrast ? SystemColors.WindowBrush : ArcadePanelFill);
            frame.SetValue(Border.BorderBrushProperty, SystemParameters.HighContrast ? SystemColors.WindowTextBrush : ArcadePanelEdge);
            frame.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            var stack = new FrameworkElementFactory(typeof(StackPanel));
            var toggle = new FrameworkElementFactory(typeof(ToggleButton), "HeaderSite");
            toggle.SetValue(Control.ForegroundProperty, ReferenceText);
            toggle.SetValue(Control.BackgroundProperty, Brushes.Transparent);
            toggle.SetValue(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch);
            toggle.SetValue(Control.PaddingProperty, new Thickness(13, 8, 13, 8));
            toggle.SetValue(Control.TemplateProperty, ArcadeSectionHeaderTemplate());
            toggle.SetValue(ContentControl.ContentProperty, new TemplateBindingExtension(HeaderedContentControl.HeaderProperty));
            toggle.SetBinding(ToggleButton.IsCheckedProperty, new Binding("IsExpanded") {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent), Mode = BindingMode.TwoWay });
            stack.AppendChild(toggle);
            var body = new FrameworkElementFactory(typeof(ContentPresenter), "ExpandSite");
            body.SetValue(ContentPresenter.ContentSourceProperty, "Content");
            body.SetValue(FrameworkElement.MarginProperty, new Thickness(13, 2, 13, 12));
            body.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            stack.AppendChild(body);
            frame.AppendChild(stack);
            template.VisualTree = frame;
            var expanded = new Trigger { Property = Expander.IsExpandedProperty, Value = true };
            expanded.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "ExpandSite"));
            template.Triggers.Add(expanded);
            expander.Template = template;
            return expander;
        }

        private static ControlTemplate ArcadeSectionHeaderTemplate()
        {
            var template = new ControlTemplate(typeof(ToggleButton));
            var frame = new FrameworkElementFactory(typeof(Border), "SectionHeader");
            frame.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            frame.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            frame.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var row = new FrameworkElementFactory(typeof(DockPanel));
            var mark = new FrameworkElementFactory(typeof(TextBlock), "SectionMark");
            mark.SetValue(DockPanel.DockProperty, Dock.Right);
            mark.SetValue(FrameworkElement.MarginProperty, new Thickness(14, 0, 0, 0));
            mark.SetValue(TextBlock.ForegroundProperty, ReferenceAccent);
            mark.SetValue(TextBlock.TextProperty, "⌄");
            row.AppendChild(mark);
            row.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            frame.AppendChild(row);
            template.VisualTree = frame;
            var opened = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            opened.Setters.Add(new Setter(TextBlock.TextProperty, "⌃", "SectionMark"));
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, ReferencePrimary, "SectionHeader"));
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, ReferenceAccent, "SectionHeader"));
            template.Triggers.Add(opened);
            template.Triggers.Add(hover);
            template.Triggers.Add(focus);
            return template;
        }

        private static Border FilterGroup(UIElement choices)
        {
            var frame = ArcadeCardPanel(choices, new Thickness(3), 8);
            frame.HorizontalAlignment = HorizontalAlignment.Left;
            frame.VerticalAlignment = VerticalAlignment.Center;
            return frame;
        }

        private static DockPanel ArcadeCardHeader(string title, string icon, Brush color = null, bool large = false)
        {
            var row = new DockPanel();
            var badge = new Border
            {
                Width = large ? 42 : 32, Height = large ? 42 : 32, CornerRadius = new CornerRadius(6),
                Background = SystemParameters.HighContrast ? SystemColors.ControlBrush : ArcadeInset,
                BorderBrush = ReferenceEdge, BorderThickness = new Thickness(1),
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

        private static FrameworkElement ArcadeGesture(string gesture)
        {
            var line = Stack(true);
            foreach (var key in ShortcutKeycap.Parse(gesture, null))
            {
                if (key.Separator)
                {
                    var sign = ReferenceLabel(key.Label, 12, ReferenceMuted, true);
                    sign.VerticalAlignment = VerticalAlignment.Center;
                    sign.Margin = new Thickness(2, 0, 2, 0);
                    line.Children.Add(sign);
                }
                else line.Children.Add(new ShortcutLessonKey(key));
            }
            return new Viewbox { Child = line, StretchDirection = StretchDirection.DownOnly,
                Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center };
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
