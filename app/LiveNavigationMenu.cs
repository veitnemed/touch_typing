using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private CheckBox studioThemeCheck;

        private Button BuildStudioMenu()
        {
            var button = ReferenceHeaderButton("Меню", "menu", null);
            AutomationProperties.SetAutomationId(button, "ReferenceMenu");
            var menu = StudioMenu(button);
            MenuAction(menu, "Прогресс", "Alt+4", delegate { NavigateReference(ProgressPage); });
            MenuAction(menu, "Редактор упражнений", "Alt+3", delegate { NavigateReference(EditorPage); });
            MenuAction(menu, "Настройки", "", delegate { NavigateReference(SettingsPage); });
            referenceTheme = MenuAction(menu, "Сменить тему", "", ToggleStudioTheme);
            AutomationProperties.SetAutomationId(referenceTheme, "HomeAppearance");
            button.ContextMenu = menu;
            button.Click += delegate { menu.IsOpen = true; };
            return button;
        }

        private static MenuItem MenuAction(ContextMenu menu, string title, string hotkey, Action click)
        {
            var item = new MenuItem { Header = title, InputGestureText = hotkey };
            item.Click += delegate { click(); };
            menu.Items.Add(item);
            return item;
        }

        private static ContextMenu StudioMenu(FrameworkElement anchor)
        {
            var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
            var template = new ControlTemplate(typeof(ContextMenu));
            var frame = new FrameworkElementFactory(typeof(Border));
            frame.SetValue(Border.BackgroundProperty, ReferencePanel);
            frame.SetValue(Border.BorderBrushProperty, ReferenceEdge);
            frame.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            frame.SetValue(Border.PaddingProperty, new Thickness(5));
            var items = new FrameworkElementFactory(typeof(ItemsPresenter));
            items.SetValue(KeyboardNavigation.DirectionalNavigationProperty, KeyboardNavigationMode.Cycle);
            frame.AppendChild(items);
            template.VisualTree = frame;
            menu.Template = template;
            menu.ItemContainerStyle = StudioMenuItemStyle();
            return menu;
        }

        private static Style StudioMenuItemStyle()
        {
            var style = new Style(typeof(MenuItem));
            style.Setters.Add(new Setter(Control.ForegroundProperty, ReferenceText));
            var template = new ControlTemplate(typeof(MenuItem));
            var frame = new FrameworkElementFactory(typeof(Border), "MenuActionFrame");
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            frame.SetValue(Border.PaddingProperty, new Thickness(11, 7, 11, 7));
            frame.SetValue(Border.BackgroundProperty, System.Windows.Media.Brushes.Transparent);
            var row = new FrameworkElementFactory(typeof(DockPanel));
            var shortcut = new FrameworkElementFactory(typeof(TextBlock));
            shortcut.SetValue(TextBlock.TextProperty, new TemplateBindingExtension(MenuItem.InputGestureTextProperty));
            shortcut.SetValue(TextBlock.ForegroundProperty, ReferenceMuted);
            shortcut.SetValue(DockPanel.DockProperty, Dock.Right);
            shortcut.SetValue(FrameworkElement.MarginProperty, new Thickness(18, 0, 0, 0));
            row.AppendChild(shortcut);
            var caption = new FrameworkElementFactory(typeof(ContentPresenter));
            caption.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            row.AppendChild(caption);
            frame.AppendChild(row);
            template.VisualTree = frame;
            var highlight = new Trigger { Property = MenuItem.IsHighlightedProperty, Value = true };
            highlight.Setters.Add(new Setter(Border.BackgroundProperty,
                SystemParameters.HighContrast ? SystemColors.HighlightBrush : ReferencePrimary, "MenuActionFrame"));
            if (SystemParameters.HighContrast)
                highlight.Setters.Add(new Setter(Control.ForegroundProperty, SystemColors.HighlightTextBrush));
            template.Triggers.Add(highlight);
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private FrameworkElement BuildStudioSettings()
        {
            var panel = Stack();
            panel.MaxWidth = 560;
            panel.Margin = new Thickness(24, 21, 24, 24);
            panel.Children.Add(TerminalHeading("Настройки"));
            var fields = Stack();
            studioThemeCheck = new CheckBox { Content = "Светлая тема", IsChecked = LivePalette.IsLight,
                Foreground = ReferenceText, Margin = new Thickness(0, 0, 0, 13) };
            studioThemeCheck.Click += delegate
            {
                ToggleStudioTheme();
                studioThemeCheck.IsChecked = LivePalette.IsLight;
            };
            AutomationProperties.SetAutomationId(studioThemeCheck, "StudioLightTheme");
            fields.Children.Add(studioThemeCheck);
            var pauseSeconds = LiveSelect("Усложнение после ошибки", "StudioTypingErrorPause",
                Enumerable.Range(0, TypingErrorPauseMax + 1).Select(seconds => seconds == 0 ? "Выключено" : seconds + " с").ToArray(),
                TypingErrorPauseSeconds);
            ConfigureField(fields, "Усложнение после ошибки", pauseSeconds);
            pauseSeconds.SelectionChanged += delegate
            {
                if (pauseSeconds.SelectedIndex < 0 || pauseSeconds.SelectedIndex == TypingErrorPauseSeconds) return;
                SaveTypingErrorPause(pauseSeconds.SelectedIndex);
                pauseSeconds.SelectedIndex = TypingErrorPauseSeconds;
            };
            var keyboardProfile = LiveSelect("Модель экранной клавиатуры", "LiveHardwareKeyboard", new[] { "HUAWEI MateBook D 16", "Стандартная" },
                library.S("keyboardProfile") == "standard" ? 1 : 0);
            var fn = LiveSelect("Режим Fn", "LiveHardwareFn", new[] { "Мультимедиа без Fn", "F1–F12 без Fn" },
                library.S("fnMode") == "functions" ? 1 : 0);
            fn.IsEnabled = keyboardProfile.SelectedIndex == 0;
            ConfigureField(fields, "Модель экранной клавиатуры", keyboardProfile);
            ConfigureField(fields, "Fn", fn);
            keyboardProfile.SelectionChanged += delegate {
                if (keyboardProfile.SelectedIndex < 0) return;
                string selected = keyboardProfile.SelectedIndex == 1 ? "standard" : "matebook-d16";
                if (library.S("keyboardProfile") != selected) SaveLiveOption("keyboardProfile", selected);
                keyboardProfile.SelectedIndex = library.S("keyboardProfile") == "standard" ? 1 : 0;
                fn.IsEnabled = keyboardProfile.SelectedIndex == 0;
            };
            fn.SelectionChanged += delegate { SaveLiveOption("fnMode", fn.SelectedIndex == 1 ? "functions" : "hotkeys"); };
            var card = ArcadeCardPanel(fields);
            card.Padding = new Thickness(19, 15, 19, 17);
            card.Margin = new Thickness(0, 13, 0, 0);
            panel.Children.Add(card);
            panel.Children.Add(BuildTypingEffectsSettings());
            return Scroll(panel);
        }
    }
}
