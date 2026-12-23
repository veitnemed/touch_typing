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
        private static readonly Brush MenuCaption = SystemParameters.HighContrast ? SystemColors.MenuTextBrush :
            Ui.Brush("#FFFFFF");
        private static readonly Brush MenuGesture = SystemParameters.HighContrast ? SystemColors.MenuTextBrush :
            Ui.Brush("#D5CDE1");

        private static MenuItem MenuAction(ContextMenu menu, string title, Action click, string iconName = null, string gesture = null)
        {
            var item = new MenuItem { Header = title, Style = StudioMenuItemStyle() };
            if (iconName != null)
            {
                var heading = new DockPanel { MinWidth = 238 };
                if (!SystemParameters.HighContrast)
                {
                    var icon = ReferenceIcon(iconName, 17, new Thickness(0, 0, 9, 0), MenuGesture);
                    DockPanel.SetDock(icon, Dock.Left);
                    heading.Children.Add(icon);
                }
                if (gesture != null)
                {
                    var key = new TextBlock { Text = gesture, FontSize = 13,
                        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
                    if (!SystemParameters.HighContrast) key.Foreground = MenuGesture;
                    DockPanel.SetDock(key, Dock.Right);
                    heading.Children.Add(key);
                    AutomationProperties.SetAcceleratorKey(item, gesture);
                }
                heading.Children.Add(new TextBlock { Text = title, FontSize = 14,
                    VerticalAlignment = VerticalAlignment.Center });
                item.Header = heading;
            }
            AutomationProperties.SetName(item, title);
            item.Click += delegate { click(); };
            menu.Items.Add(item);
            return item;
        }

        private static ContextMenu StudioMenu(FrameworkElement anchor)
        {
            var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
            var template = new ControlTemplate(typeof(ContextMenu));
            var frame = new FrameworkElementFactory(typeof(Border));
            frame.SetValue(Border.BackgroundProperty, SystemParameters.HighContrast ? SystemColors.MenuBrush : Ui.Brush("#1B1622"));
            frame.SetValue(Border.BorderBrushProperty, SystemParameters.HighContrast ? SystemColors.MenuTextBrush : Ui.Brush("#53465E"));
            frame.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            frame.SetValue(Border.PaddingProperty, new Thickness(6));
            var items = new FrameworkElementFactory(typeof(ItemsPresenter));
            items.SetValue(KeyboardNavigation.DirectionalNavigationProperty, KeyboardNavigationMode.Cycle);
            frame.AppendChild(items);
            template.VisualTree = frame;
            menu.Template = template;
            return menu;
        }

        private static Separator StudioMenuSeparator()
        {
            var separator = new Separator { Margin = new Thickness(8, 8, 8, 8) };
            var style = new Style(typeof(Separator));
            var template = new ControlTemplate(typeof(Separator));
            var line = new FrameworkElementFactory(typeof(Border));
            line.SetValue(FrameworkElement.HeightProperty, 1d);
            line.SetValue(Border.BackgroundProperty, Ui.Brush("#473A54"));
            template.VisualTree = line;
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            separator.Style = style;
            return separator;
        }

        private static Style StudioMenuItemStyle()
        {
            var style = new Style(typeof(MenuItem));
            style.Setters.Add(new Setter(Control.ForegroundProperty, MenuCaption));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            var template = new ControlTemplate(typeof(MenuItem));
            var frame = new FrameworkElementFactory(typeof(Border), "MenuActionFrame");
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            frame.SetValue(Border.PaddingProperty, new Thickness(9, 5, 9, 5));
            frame.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            frame.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            frame.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            var caption = new FrameworkElementFactory(typeof(ContentPresenter));
            caption.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            frame.AppendChild(caption);
            template.VisualTree = frame;
            var highlight = new Trigger { Property = MenuItem.IsHighlightedProperty, Value = true };
            highlight.Setters.Add(new Setter(Border.BackgroundProperty,
                SystemParameters.HighContrast ? SystemColors.HighlightBrush : Ui.Brush("#30223D"), "MenuActionFrame"));
            highlight.Setters.Add(new Setter(Border.BorderBrushProperty,
                SystemParameters.HighContrast ? SystemColors.HighlightTextBrush : Ui.Brush("#E1CAFF"), "MenuActionFrame"));
            if (SystemParameters.HighContrast)
                highlight.Setters.Add(new Setter(Control.ForegroundProperty, SystemColors.HighlightTextBrush));
            template.Triggers.Add(highlight);
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private FrameworkElement BuildStudioSettings()
        {
            var panel = Stack();
            panel.MaxWidth = 1160;
            panel.Margin = new Thickness(28, 17, 28, 24);
            panel.Children.Add(TerminalHeading("Настройки"));
            var fields = Stack();
            fields.Children.Add(ArcadeCardHeader("Клавиатура", "keyboard-aid", ReferenceAccent));
            var zoom = LiveSelect("Масштаб интерфейса", "StudioInterfaceScale",
                InterfaceScale.Percentages.Select(value => value == 0 ? "Автоматически" : value + "%").ToArray(),
                Array.IndexOf(InterfaceScale.Percentages, uiScale.Percent));
            ConfigureField(fields, "Масштаб интерфейса", zoom);
            var scaleStatus = ReferenceLabel("", 13, ReferenceMuted, false);
            scaleStatus.TextWrapping = TextWrapping.Wrap;
            AutomationProperties.SetAutomationId(scaleStatus, "StudioScaleStatus");
            AutomationProperties.SetLiveSetting(scaleStatus, AutomationLiveSetting.Polite);
            var retry = ActionButton("Повторить сохранение", delegate { });
            AutomationProperties.SetAutomationId(retry, "StudioScaleRetry");
            retry.HorizontalAlignment = HorizontalAlignment.Left;
            fields.Children.Add(scaleStatus);
            fields.Children.Add(retry);
            Action refreshScale = delegate
            {
                int actual = (int)Math.Round(uiScale.Factor * 100);
                int requested = uiScale.Percent == 0 ? 100 : uiScale.Percent;
                scaleStatus.Text = "В окне " + actual + "%" + (actual < requested ? " · ограничено размером окна" : "") +
                    (uiScale.SaveFailed ? "\nНе удалось сохранить масштаб. Он действует до закрытия окна." : "");
                retry.Visibility = uiScale.SaveFailed ? Visibility.Visible : Visibility.Collapsed;
            };
            scaleStatus.Loaded += delegate { uiScale.Changed += refreshScale; refreshScale(); };
            scaleStatus.Unloaded += delegate { uiScale.Changed -= refreshScale; };
            retry.Click += delegate
            {
                uiScale.SetPercent(uiScale.Percent);
                refreshScale();
                if (!uiScale.SaveFailed) zoom.Focus();
            };
            zoom.SelectionChanged += delegate
            {
                if (zoom.SelectedIndex >= 0 && zoom.SelectedIndex < InterfaceScale.Percentages.Length)
                    uiScale.SetPercent(InterfaceScale.Percentages[zoom.SelectedIndex]);
                refreshScale();
            };
            refreshScale();
            var keyboardProfiles = library.Items("keyboardProfiles").ToArray();
            int currentKeyboard = Array.FindIndex(keyboardProfiles, item => item.S("id") == library.S("keyboardProfile"));
            var keyboardProfile = LiveSelect("Модель экранной клавиатуры", "LiveHardwareKeyboard",
                keyboardProfiles.Select(item => item.S("title")).ToArray(), Math.Max(0, currentKeyboard));
            var fn = LiveSelect("Режим Fn", "LiveHardwareFn", new[] { "Мультимедиа без Fn", "F1–F12 без Fn" },
                library.S("fnMode") == "functions" ? 1 : 0);
            fn.IsEnabled = keyboardProfile.SelectedIndex == 0;
            ConfigureField(fields, "Модель экранной клавиатуры", keyboardProfile);
            ConfigureField(fields, "Верхний ряд F1–F12", fn);
            var palette = LiveSelect("Цвет клавиатуры", "LiveKeyboardPalette",
                new[] { "Цветные зоны", "Только нужные клавиши" }, library.B("monochromeKeyboard") ? 1 : 0);
            ConfigureField(fields, "Цвет клавиатуры", palette);
            palette.SelectionChanged += delegate
            {
                if (palette.SelectedIndex < 0 || (palette.SelectedIndex == 1) == library.B("monochromeKeyboard")) return;
                var saved = Request("settings", "monochromeKeyboard", palette.SelectedIndex == 1);
                if (saved.Exists && string.IsNullOrWhiteSpace(engine.Notice)) library = saved;
                palette.SelectedIndex = library.B("monochromeKeyboard") ? 1 : 0;
            };
            keyboardProfile.SelectionChanged += delegate {
                if (keyboardProfile.SelectedIndex < 0) return;
                string selected = keyboardProfiles[keyboardProfile.SelectedIndex].S("id");
                if (library.S("keyboardProfile") != selected) SaveLiveOption("keyboardProfile", selected);
                int current = Array.FindIndex(keyboardProfiles, item => item.S("id") == library.S("keyboardProfile"));
                keyboardProfile.SelectedIndex = Math.Max(0, current);
                fn.IsEnabled = keyboardProfile.SelectedIndex == 0;
            };
            fn.SelectionChanged += delegate { SaveLiveOption("fnMode", fn.SelectedIndex == 1 ? "functions" : "hotkeys"); };
            var aids = Stack();
            aids.Children.Add(ArcadeCardHeader("Подсказки в занятии", "hand-aid", ReferenceAccent));
            var table = new Grid { Margin = new Thickness(0, 8, 0, 6) };
            table.ColumnDefinitions.Add(new ColumnDefinition());
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            for (int i = 0; i < 3; i++) table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Action<FrameworkElement, int, int> cell = (item, row, column) =>
            {
                Grid.SetRow(item, row);
                Grid.SetColumn(item, column);
                item.VerticalAlignment = VerticalAlignment.Center;
                item.Margin = new Thickness(0, 2, 10, 2);
                table.Children.Add(item);
            };
            cell(ReferenceLabel("Печать и сочетания", 12, ReferenceMuted, false), 0, 1);
            cell(ReferenceLabel("Live", 12, ReferenceMuted, false), 0, 2);
            cell(ReferenceLabel("Клавиатура", 14, ReferenceText, false), 1, 0);
            cell(ReferenceLabel("Руки", 14, ReferenceText, false), 2, 0);
            cell(SettingsAid("Клавиатура в печати и сочетаниях", "keys", "showKeys", true), 1, 1);
            cell(SettingsAid("Клавиатура в Live", "liveKeys", "liveShowKeys", false), 1, 2);
            cell(SettingsAid("Руки в печати и сочетаниях", "hands", "showHands", true), 2, 1);
            cell(SettingsAid("Руки в Live", "liveHands", "liveShowHands", false), 2, 2);
            aids.Children.Add(table);
            var mistake = SettingsAid("Подсвечивать неверную клавишу", "mistakeKeys", "showMistakeKey", true);
            mistake.Content = "Подсвечивать неверную клавишу";
            mistake.HorizontalAlignment = HorizontalAlignment.Left;
            aids.Children.Add(mistake);
            var pauseSeconds = LiveSelect("Усложнение после ошибки", "StudioTypingErrorPause",
                Enumerable.Range(0, TypingErrorPauseMax + 1).Select(seconds => seconds == 0 ? "Выключено" : seconds + " с").ToArray(),
                TypingErrorPauseSeconds);
            ConfigureField(aids, "Усложнение после ошибки", pauseSeconds);
            pauseSeconds.SelectionChanged += delegate
            {
                if (pauseSeconds.SelectedIndex < 0 || pauseSeconds.SelectedIndex == TypingErrorPauseSeconds) return;
                SaveTypingErrorPause(pauseSeconds.SelectedIndex);
                pauseSeconds.SelectedIndex = TypingErrorPauseSeconds;
            };
            var top = ResponsiveColumns(ArcadeCardPanel(fields, new Thickness(20)), ArcadeCardPanel(aids, new Thickness(20)), 850, 0);
            top.Margin = new Thickness(0, 12, 0, 0);
            panel.Children.Add(top);
            panel.Children.Add(BuildMouseRestrictionSettings());
            panel.Children.Add(BuildShortcutPresetSettings());
            panel.Children.Add(BuildTypingEffectsSettings());
            var dictionaries = ArcadeCard(OpenComponents);
            dictionaries.MinHeight = 58;
            dictionaries.Margin = new Thickness(0, 11, 0, 0);
            dictionaries.Content = ArcadeCardHeader("Словари", "learn", ReferenceAccent);
            AutomationProperties.SetName(dictionaries, "Словари");
            AutomationProperties.SetAutomationId(dictionaries, "StudioDictionaries");
            panel.Children.Add(dictionaries);
            panel.Children.Add(NewUpdateCard());
            return Scroll(panel);
        }

        private FrameworkElement BuildShortcutPresetSettings()
        {
            var catalog = Request("shortcut-presets");
            int minimum = catalog.I("minimumLength", 50), maximum = catalog.I("maximumLength", 200);
            int step = catalog.I("lengthStep", 10), current = catalog.I("sessionLength", 100);
            var lengths = Enumerable.Range(0, (maximum - minimum) / step + 1).Select(offset => minimum + offset * step).ToArray();
            var fields = Stack();
            fields.Children.Add(ArcadeCardHeader("Горячие клавиши", "keyboard-aid", ReferenceAccent));
            var picker = LiveSelect("Длина тренировки набора", "StudioShortcutPresetLength", lengths.Select(length => length + " заданий").ToArray(),
                Array.IndexOf(lengths, current));
            ConfigureField(fields, "Длина тренировки набора", picker);
            picker.SelectionChanged += delegate
            {
                if (picker.SelectedIndex < 0 || lengths[picker.SelectedIndex] == current) return;
                var saved = Request("shortcut-preset-settings", "sessionLength", lengths[picker.SelectedIndex]);
                if (saved.Exists && string.IsNullOrWhiteSpace(engine.Notice)) current = saved.I("sessionLength", current);
                picker.SelectedIndex = Array.IndexOf(lengths, current);
            };
            var card = ArcadeCardPanel(fields, new Thickness(20));
            card.Margin = new Thickness(0, 11, 0, 0);
            return card;
        }

        private CheckBox SettingsAid(string name, string key, string property, bool fallback)
        {
            var check = SettingsSwitch(null, library.B(property, fallback));
            check.HorizontalAlignment = HorizontalAlignment.Center;
            AutomationProperties.SetName(check, name);
            AutomationProperties.SetAutomationId(check, "StudioAid-" + key);
            RoutedEventHandler change = delegate
            {
                if ((check.IsChecked == true) == library.B(property, fallback)) return;
                var updated = Request("settings", key, check.IsChecked == true);
                if (updated.Exists && string.IsNullOrWhiteSpace(engine.Notice)) library = updated;
                check.IsChecked = library.B(property, fallback);
            };
            check.Checked += change;
            check.Unchecked += change;
            return check;
        }

        private static CheckBox SettingsSwitch(string caption, bool enabled)
        {
            var check = new CheckBox { Content = caption, IsChecked = enabled, Foreground = ReferenceText,
                FontFamily = LiveUiFont.Sans, FontSize = 14, MinHeight = 25, HorizontalAlignment = HorizontalAlignment.Left };
            var template = new ControlTemplate(typeof(CheckBox));
            var layout = new FrameworkElementFactory(typeof(StackPanel));
            layout.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            layout.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
            var track = new FrameworkElementFactory(typeof(Border), "Track");
            track.SetValue(FrameworkElement.WidthProperty, 33d);
            track.SetValue(FrameworkElement.HeightProperty, 19d);
            track.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            track.SetValue(Border.BackgroundProperty, SystemParameters.HighContrast ? SystemColors.ControlBrush : ArcadeInset);
            track.SetValue(Border.BorderBrushProperty, ReferenceMuted);
            track.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            track.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            var thumb = new FrameworkElementFactory(typeof(Border), "Thumb");
            thumb.SetValue(FrameworkElement.WidthProperty, 11d);
            thumb.SetValue(FrameworkElement.HeightProperty, 11d);
            thumb.SetValue(FrameworkElement.MarginProperty, new Thickness(3, 0, 3, 0));
            thumb.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            thumb.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            thumb.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            thumb.SetValue(Border.BackgroundProperty, ReferenceMuted);
            track.AppendChild(thumb);
            layout.AppendChild(track);
            var label = new FrameworkElementFactory(typeof(ContentPresenter));
            label.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            label.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 0, 0));
            layout.AppendChild(label);
            template.VisualTree = layout;
            var on = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            on.Setters.Add(new Setter(Border.BackgroundProperty, SystemParameters.HighContrast ? SystemColors.HighlightBrush : ArcadeMint, "Track"));
            on.Setters.Add(new Setter(Border.BorderBrushProperty, SystemParameters.HighContrast ? SystemColors.HighlightBrush : ArcadeMint, "Track"));
            on.Setters.Add(new Setter(Border.BackgroundProperty, SystemParameters.HighContrast ? SystemColors.HighlightTextBrush : ArcadeMintInk, "Thumb"));
            on.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right, "Thumb"));
            template.Triggers.Add(on);
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, ReferenceText, "Track"));
            focus.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(2), "Track"));
            template.Triggers.Add(focus);
            check.Template = template;
            return check;
        }
    }
}
