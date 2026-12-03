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
            var gallery = MenuAction(menu, "Рассмотреть обои", "", ShowWallpaperGallery);
            AutomationProperties.SetAutomationId(gallery, "OpenWallpaperGallery");
            menu.Opened += delegate { gallery.Visibility = active ? Visibility.Collapsed : Visibility.Visible; };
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

        private void ShowWallpaperGallery()
        {
            if (active) return;
            var scenes = new[] { CultureScene.Network, CultureScene.Press, CultureScene.Keys,
                CultureScene.Lesson, CultureScene.Result, CultureScene.Archive };
            string[] names = { "Live", "Каталог печати", "Горячие клавиши", "Урок печати", "Результат", "Мои занятия" };
            int index = Math.Max(0, Array.IndexOf(scenes, wallpaper.Current ?? CultureScene.Network));
            var dialog = new Window { Owner = this, Title = "Рассмотреть обои", WindowStyle = WindowStyle.None,
                WindowState = WindowState.Maximized, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false, UseLayoutRounding = true, Background = Brushes.Black, Foreground = Ink,
                FontFamily = LiveUiFont.Sans };
            AutomationProperties.SetAutomationId(dialog, "WallpaperGallery");
            var root = new DockPanel();
            var header = new DockPanel { Background = ReferencePanel, LastChildFill = true };
            var controls = Stack(true);
            controls.Margin = new Thickness(6, 8, 10, 8);
            DockPanel.SetDock(controls, Dock.Right);
            header.Children.Add(controls);
            var title = ReferenceLabel("", 20, ReferenceText, true);
            title.VerticalAlignment = VerticalAlignment.Center;
            title.Margin = new Thickness(18, 0, 0, 0);
            header.Children.Add(title);
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);
            var picture = new Image { Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.NearestNeighbor);
            root.Children.Add(picture);
            Action<int> move = delegate(int delta)
            {
                index = (index + delta + scenes.Length) % scenes.Length;
                picture.Source = SceneWallpaper.Picture(scenes[index]);
                title.Text = names[index] + "   " + (index + 1) + " / " + scenes.Length;
                AutomationProperties.SetName(picture, "Обои · " + names[index]);
            };
            var previous = ActionButton("← Назад", delegate { move(-1); });
            var next = ActionButton("Дальше →", delegate { move(1); });
            var close = ActionButton("Закрыть · Esc", delegate { dialog.Close(); });
            AutomationProperties.SetAutomationId(previous, "WallpaperPrevious");
            AutomationProperties.SetAutomationId(next, "WallpaperNext");
            AutomationProperties.SetAutomationId(close, "WallpaperClose");
            controls.Children.Add(previous);
            controls.Children.Add(next);
            controls.Children.Add(close);
            dialog.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { e.Handled = true; dialog.Close(); }
                else if (e.Key == Key.Left || e.Key == Key.Right)
                { e.Handled = true; move(e.Key == Key.Left ? -1 : 1); }
            };
            dialog.Content = root;
            move(0);
            dialog.Loaded += delegate { next.Focus(); };
            dialog.ShowDialog();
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
            panel.Children.Add(ReferenceLabel("Настройки", 30, ReferenceText, true));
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
            var keyboardProfile = LiveSelect("Профиль клавиатуры", "LiveHardwareKeyboard", new[] { "MateBook D16", "Стандартная" },
                library.S("keyboardProfile") == "standard" ? 1 : 0);
            var fn = LiveSelect("Режим Fn", "LiveHardwareFn", new[] { "Мультимедиа без Fn", "F1–F12 без Fn" },
                library.S("fnMode") == "functions" ? 1 : 0);
            ConfigureField(fields, "Клавиатура", keyboardProfile);
            ConfigureField(fields, "Fn", fn);
            keyboardProfile.SelectionChanged += delegate { SaveLiveOption("keyboardProfile", keyboardProfile.SelectedIndex == 1 ? "standard" : "matebook-d16"); };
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
