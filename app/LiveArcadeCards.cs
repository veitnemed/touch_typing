using System;
using System.Windows;
using System.Windows.Automation;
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

        private static readonly Brush WarmPanel = ReferenceGradient("#35271E", "#21191A", 115, "#FFFDF7", "#F8EDD8");
        private static readonly Brush WarmEdge = LivePalette.Paint("#826144", "#9B7755");
        private static readonly Brush WarmAccent = LivePalette.Paint("#FFD291", "#754819");
        private static readonly Brush WarmGoodInk = LivePalette.Paint("#9FE4BE", "#226640");
        private static readonly Brush WarmRetryInk = LivePalette.Paint("#FFA7B8", "#8A2843");
        private static readonly Brush WarmAction = LivePalette.Paint("#FFC880", "#8C531D");
        private static readonly Brush WarmActionInk = LivePalette.Paint("#2B1B13", "#FFFFFF");
        private static readonly Brush LilacPanel = ReferenceGradient("#332543", "#22192F", 115, "#FBF5FF", "#EFE6F6");
        private static readonly Brush LilacEdge = LivePalette.Paint("#856EA1", "#88749D");
        private static readonly Brush LilacAccent = LivePalette.Paint("#DDC1FF", "#674197");
        private static readonly Brush PlumPanel = ReferenceGradient("#382331", "#251823", 115, "#FFF8FB", "#EDDCE5");
        private static readonly Brush PlumEdge = LivePalette.Paint("#78536E", "#936981");
        private static readonly Brush PlumAccent = LivePalette.Paint("#EDACCF", "#802B59");
        private static readonly Brush PlumSelection = LivePalette.Paint("#533348", "#F4D6E4");
        private static readonly Brush PlumAction = LivePalette.Paint("#E8A6CA", "#8A3E68");
        private static readonly Brush PlumActionInk = LivePalette.Paint("#2E1625", "#FFFFFF");

        private static void ModeCard(Button card, Brush fill, Brush edge)
        {
            if (SystemParameters.HighContrast) return;
            card.Background = fill;
            card.BorderBrush = edge;
        }

        private static Button PlumButton(string title, Action action, bool primary = false)
        {
            var button = ActionButton(title, action, primary);
            if (SystemParameters.HighContrast) return button;
            button.Background = primary ? PlumAction : PlumPanel;
            button.BorderBrush = primary ? PlumAction : PlumEdge;
            if (primary) button.Foreground = PlumActionInk;
            return button;
        }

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

        private static Border ArcadeCardPanel(UIElement body, Thickness? padding = null, double radius = 10, Brush fill = null, Brush edge = null)
        {
            return new Border { Child = body, CornerRadius = new CornerRadius(radius),
                Background = SystemParameters.HighContrast ? SystemColors.WindowBrush : fill ?? ArcadePanelFill,
                BorderBrush = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : edge ?? ArcadePanelEdge,
                BorderThickness = new Thickness(1), Padding = padding ?? new Thickness(16, 14, 16, 14),
                SnapsToDevicePixels = true };
        }

        private static Expander ArcadeSection(object header, UIElement content)
        {
            var expander = new Expander { Header = header, Content = content, Foreground = ReferenceText,
                Background = SystemParameters.HighContrast ? SystemColors.WindowBrush : ArcadePanelFill,
                BorderBrush = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : ArcadePanelEdge,
                FontFamily = LiveUiFont.ForWeight(FontWeights.Medium), FontSize = 14 };
            var template = new ControlTemplate(typeof(Expander));
            var frame = new FrameworkElementFactory(typeof(Border));
            frame.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            frame.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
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

        private static Border FilterGroup(UIElement choices, Brush fill = null, Brush edge = null)
        {
            var frame = ArcadeCardPanel(choices, new Thickness(3), 8, fill, edge);
            frame.HorizontalAlignment = HorizontalAlignment.Left;
            frame.VerticalAlignment = VerticalAlignment.Center;
            return frame;
        }

        private static Border FilterPill(Panel choices, string label)
        {
            var frame = FilterGroup(choices);
            frame.CornerRadius = new CornerRadius(19);
            AutomationProperties.SetName(frame, label);
            return frame;
        }

        private static Button FilterPillButton(string caption, Action select, double minimumWidth)
        {
            var button = ReferenceButton(select, 15);
            button.Content = caption;
            button.FontFamily = LiveUiFont.ForWeight(FontWeights.Medium);
            button.FontWeight = FontWeights.Medium;
            button.FontSize = 13;
            button.MinWidth = minimumWidth;
            button.MinHeight = 32;
            button.Padding = new Thickness(10, 2, 10, 2);
            button.Margin = new Thickness(1, 0, 1, 0);
            return button;
        }

        private static DockPanel ArcadeCardHeader(string title, string icon, Brush color = null, bool large = false, Brush titleColor = null,
            bool trimTitle = false)
        {
            var row = new DockPanel();
            var badge = new Border
            {
                Width = large ? 42 : 32, Height = large ? 42 : 32, CornerRadius = new CornerRadius(6),
                Background = SystemParameters.HighContrast ? SystemColors.ControlBrush : ArcadeInset,
                BorderBrush = ReferenceEdge, BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 10, 0),
                Child = ReferenceIcon(icon, large ? 29 : 19, color: SystemParameters.HighContrast ? SystemColors.WindowTextBrush : color ?? ReferenceMuted)
            };
            DockPanel.SetDock(badge, Dock.Left);
            row.Children.Add(badge);
            var label = ReferenceLabel(title, large ? 21 : 17, titleColor ?? ReferenceText, true);
            label.VerticalAlignment = VerticalAlignment.Center;
            if (trimTitle)
            {
                label.MaxHeight = label.LineHeight * 2;
                label.TextTrimming = TextTrimming.CharacterEllipsis;
                label.ToolTip = title;
            }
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

        private static FrameworkElement ArcadeGesture(string gesture, Brush face = null)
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
                else line.Children.Add(new ShortcutLessonKey(key, face));
            }
            return new Viewbox { Child = line, StretchDirection = StretchDirection.DownOnly,
                Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center };
        }

        private static string TypingCardIcon(string mode)
        {
            if (mode == "CodeAssist") return "code-assist";
            if (IsCodeTypingMode(mode)) return "code-practice";
            if (IsTerminalTypingMode(mode)) return "terminal";
            switch (mode)
            {
                case "Bilingual": return "language";
                case "BilingualDigits": return "digits";
                case "BilingualSymbols": return "punctuation";
                case "ShortsArrows": return "direction";
                case "NavigationFlow":
                case "NavigationSelection": return "edit";
                case "navigation-text": return "document";
                case "navigation-switch": return "language";
                case "Digits": return "digits";
                case "TopRow": return "number-row";
                case "WordsDigits": return "words-digits";
                case "Symbols": return "punctuation";
                case "WordsRU": case "WordsEN": return "words";
                case "WeakRU": case "WeakEN": return "practice";
                default: return "document";
            }
        }

        private static Grid ResponsiveColumns(FrameworkElement rail, FrameworkElement main, double breakpoint, double railWidth,
            bool railOnLeft = true)
        {
            var grid = new Grid();
            var first = new ColumnDefinition();
            var second = new ColumnDefinition();
            grid.ColumnDefinitions.Add(first);
            grid.ColumnDefinitions.Add(second);
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rail.VerticalAlignment = main.VerticalAlignment = railWidth > 0 ? VerticalAlignment.Top : VerticalAlignment.Stretch;
            grid.Children.Add(railOnLeft ? rail : main);
            grid.Children.Add(railOnLeft ? main : rail);
            Action<bool> arrange = delegate(bool wide)
            {
                var wideWidth = railWidth > 0 ? new GridLength(railWidth) : new GridLength(1, GridUnitType.Star);
                first.Width = wide ? railOnLeft ? wideWidth : new GridLength(1, GridUnitType.Star) : new GridLength(0);
                second.Width = wide && !railOnLeft ? wideWidth : new GridLength(1, GridUnitType.Star);
                Grid.SetColumn(rail, wide && !railOnLeft ? 1 : 0);
                Grid.SetColumn(main, wide && railOnLeft ? 1 : 0);
                Grid.SetColumnSpan(rail, wide ? 1 : 2);
                Grid.SetColumnSpan(main, wide ? 1 : 2);
                Grid.SetRow(rail, !wide && !railOnLeft ? 1 : 0);
                Grid.SetRow(main, !wide && railOnLeft ? 1 : 0);
                rail.Margin = wide ? railOnLeft ? new Thickness(0, 0, 18, 0) : new Thickness(18, 0, 0, 0) :
                    railOnLeft ? new Thickness(0, 0, 0, 15) : new Thickness(0, 15, 0, 0);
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
