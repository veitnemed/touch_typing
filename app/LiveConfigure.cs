using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private string LiveOptionId { get { return labDesktopProfile + "/" + labApp; } }


        private void OpenLiveConfigure(string app)
        {
            if (!legacyLiveTraining) { if (app == "code") OpenSelectionCatalog(); return; }
            if (active || !EnsureMenuEngine()) return;
            labApp = app;
            NavigateReference(ConfigurePage);
        }

        private FrameworkElement BuildLiveConfigure()
        {
            var catalog = Request("lab-catalog", "desktopProfile", labDesktopProfile);
            var savedOptions = Request("mode-options", "scope", "live", "mode", LiveOptionId);
            var course = catalog.Items("classes").FirstOrDefault(item => item.S("id") == labApp);
            string title = course != null ? course.S("title") : ReferenceAppTitle();
            var stack = Stack();
            stack.MaxWidth = 1440;
            stack.Margin = new Thickness(34, 17, 34, 20);
            var back = ReferenceButton(ReturnToLiveCatalog, 8);
            back.Content = "‹  К списку Live";
            back.Padding = new Thickness(10, 6, 10, 6);
            back.Foreground = ReferenceText;
            back.Background = LivePalette.Paint("#2D243D", "#F1ECF8");
            back.HorizontalAlignment = HorizontalAlignment.Left;
            AutomationProperties.SetAutomationId(back, "LiveConfigureBack");
            var header = new DockPanel();
            if (catalog.Items("exams").Any(exam => exam.S("app") == labApp))
            {
                var exams = ActionButton("Экзамены по уровням", delegate { ShowPage(LiveExamPage); });
                AutomationProperties.SetAutomationId(exams, "LiveExams-" + labApp);
                DockPanel.SetDock(exams, Dock.Right);
                header.Children.Add(exams);
            }
            header.Children.Add(back);
            stack.Children.Add(header);
            var heading = TerminalHeading("Настроить · " + title);
            heading.Margin = new Thickness(0, 12, 0, 16);
            AutomationProperties.SetAutomationId(heading, "LiveConfigureHeading");
            stack.Children.Add(heading);

            var form = Stack();
            var fields = new Grid();
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var choice = Stack();
            var guide = Stack();
            Grid.SetColumn(guide, 2);
            var divider = new Border { Width = 1, Background = ReferenceEdge, Margin = new Thickness(22, 0, 22, 0) };
            Grid.SetColumn(divider, 1);
            fields.Children.Add(choice);
            fields.Children.Add(divider);
            fields.Children.Add(guide);
            form.Children.Add(fields);
            var choiceGroup = ConfigureGroup(choice, "Упражнение");
            var mission = LiveSelect("Поручение", "LabMission", new string[0], -1);
            var level = LiveSelect("Сложность", "LabLevel", new[] { "Базовый", "Средний", "Сложный" }, savedOptions.I("level"));
            ConfigureField(choiceGroup, "Поручение", mission);
            ConfigureField(choiceGroup, "Сложность", level);
            var guideGroup = ConfigureGroup(guide, "Как тренироваться");
            var mode = LiveSelect("Режим подсказок", "LabMode", new[] { "По шагам", "Самостоятельно", "Разбор и закрепление" }, savedOptions.I("variant", 2));
            ConfigureField(guideGroup, "Подсказки", mode);
            var durationGroup = ConfigureGroup(guide, "Длительность");
            var actions = LiveSelect("Лимит действий", "LabDuration",
                new[] { "Без лимита", "20 действий", "40 действий", "60 действий", "100 действий" }, savedOptions.I("length"));
            var timer = LiveSelect("Таймер", "LabTimer", new[] { "Без таймера", "3 минуты", "10 минут" }, savedOptions.I("timer"));
            var durations = new UniformGrid { Columns = 2 };
            var actionField = Stack();
            actionField.Margin = new Thickness(0, 0, 7, 0);
            var timerField = Stack();
            timerField.Margin = new Thickness(7, 0, 0, 0);
            ConfigureField(actionField, "Действия", actions);
            ConfigureField(timerField, "Таймер", timer);
            durations.Children.Add(actionField);
            durations.Children.Add(timerField);
            durationGroup.Children.Add(durations);
            stack.Children.Add(ReferenceLessonPanel(form, new Thickness(22, 16, 22, 16), 14));
            Option[] missions = new Option[0];
            Action refresh = delegate
            {
                missions = new[] { new Option("", "Последовательная практика") }.Concat(catalog.Items("missions")
                    .Where(item => item.S("app") == labApp && item.I("level") == level.SelectedIndex && UsesSelectedDesktop(item))
                    .Select(item => new Option(item.S("id"), item.S("title")))).ToArray();
                mission.ItemsSource = missions;
                mission.SelectedIndex = Pick(missions, savedOptions.S("mission"));
            };
            refresh();
            bool reloadingMissions = false;
            Action persist = delegate
            {
                if (reloadingMissions || mission.SelectedIndex < 0) return;
                var saved = Request("mode-options", "scope", "live", "mode", LiveOptionId,
                    "level", level.SelectedIndex, "length", actions.SelectedIndex, "timer", timer.SelectedIndex,
                    "variant", mode.SelectedIndex, "mission", Get(mission));
                if (saved.Exists && string.IsNullOrWhiteSpace(engine.Notice)) savedOptions = saved;
            };
            level.SelectionChanged += delegate
            {
                reloadingMissions = true;
                try { refresh(); }
                finally { reloadingMissions = false; }
                persist();
            };
            mission.SelectionChanged += delegate { persist(); };
            mode.SelectionChanged += delegate { persist(); };
            actions.SelectionChanged += delegate { persist(); };
            timer.SelectionChanged += delegate { persist(); };
            Action<bool> launch = exam =>
            {
                labLevel = Math.Max(0, level.SelectedIndex);
                labMode = exam || mode.SelectedIndex == 1 ? "drill" : "sandbox";
                lastLabLimit = Math.Max(0, actions.SelectedIndex);
                lastLabTimer = Math.Max(0, timer.SelectedIndex);
                string liveConfiguredMission = Get(mission);
                StartLabAttempt(liveConfiguredMission, string.IsNullOrEmpty(liveConfiguredMission) ? "course" : "mission",
                    actionOverride: exam ? (int?)0 : null, timeOverride: exam ? (int?)0 : null,
                    adaptiveGuide: !exam && mode.SelectedIndex == 2, examMode: exam);
            };
            var start = ReferenceButton(delegate { launch(false); }, 10);
            start.Content = "Начать";
            start.IsDefault = true;
            start.FontFamily = LiveUiFont.ForWeight(FontWeights.Bold);
            start.FontWeight = FontWeights.Bold;
            start.IsEnabled = course != null;
            start.Padding = new Thickness(25, 10, 25, 10);
            start.HorizontalAlignment = HorizontalAlignment.Left;
            start.Background = PrimaryFill;
            start.Foreground = PrimaryInk;
            AutomationProperties.SetAutomationId(start, "LabStart");
            beginControl = start;
            var examButton = ReferenceButton(delegate { launch(true); }, 10);
            examButton.Content = "Экзамен";
            examButton.IsEnabled = course != null;
            examButton.Padding = new Thickness(20, 10, 20, 10);
            examButton.ToolTip = "Выбранный маршрут без ответов. Третья подсказка завершает экзамен.";
            examButton.Margin = new Thickness(0, 0, 8, 0);
            AutomationProperties.SetAutomationId(examButton, "LabStartExam");
            var startRow = new StackPanel { Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 13, 0, 0) };
            startRow.Children.Add(examButton);
            startRow.Children.Add(start);
            form.Children.Add(startRow);
            foreach (var recorded in catalog.Items("recordedMissions").Where(item => item.S("app") == labApp))
            {
                var route = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) };
                string recordedTitle = recorded.S("title");
                var run = ActionButton(recordedTitle, delegate { LaunchRecordedPractice(recorded, false); });
                AutomationProperties.SetAutomationId(run, "RecordedStart-" + recorded.S("id"));
                run.ToolTip = "Бесконечная практика с меняющимся порядком этапов";
                route.Children.Add(run);
                var test = ActionButton("Экзамен по циклу", delegate { LaunchRecordedPractice(recorded, true); });
                AutomationProperties.SetName(test, "Экзамен · " + recordedTitle);
                AutomationProperties.SetAutomationId(test, "RecordedExam-" + recorded.S("id"));
                route.Children.Add(test);
                var region = ArcadeCardPanel(route);
                region.Margin = new Thickness(0, 12, 0, 0);
                stack.Children.Add(region);
            }

            var scroll = new ScrollViewer { Content = stack, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = ReferenceHomeSurface(), Focusable = false };
            ApplyLiveScrollStyle(scroll);
            AutomationProperties.SetAutomationId(scroll, "LiveConfigurePanel");
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(delegate
            { if (ReferenceEquals(center.Content, scroll)) back.Focus(); }));
            return scroll;
        }

        private void LaunchRecordedPractice(Data mission, bool exam)
        {
            labApp = mission.S("app");
            labLevel = mission.I("level");
            labMode = "sandbox";
            StartLabAttempt(mission.S("id"), "recorded-loop", actionOverride: 0, timeOverride: 0, examMode: exam);
        }

        private void SaveLiveOption(string key, string value)
        {
            var updated = Request("settings", key, value);
            if (updated.Exists && string.IsNullOrWhiteSpace(engine.Notice)) library = updated;
        }

        private static StackPanel ConfigureGroup(StackPanel form, string title)
        {
            var group = Stack();
            var heading = ReferenceLabel(title, 16, ReferenceText, true);
            heading.Margin = new Thickness(0, 9, 0, 3);
            group.Children.Add(heading);
            form.Children.Add(group);
            return group;
        }

        private static void ConfigureField(Panel group, string label, Control editor)
        {
            var text = ReferenceLabel(label, 12, ReferenceMuted, false);
            text.Margin = new Thickness(0, 5, 0, 3);
            group.Children.Add(text);
            group.Children.Add(editor);
        }

        private static ComboBox LiveSelect(string title, string id, string[] options, int index)
        {
            var box = new ComboBox
            {
                Style = null, FontFamily = LiveUiFont.Sans, FontSize = 14,
                Foreground = ReferenceText, Background = ArcadeInset, BorderBrush = ReferenceEdge,
                MinHeight = 34, MaxDropDownHeight = 216, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                ItemsSource = options.Select((value, i) => new Option(i.ToString(), value)).ToArray(),
                SelectedIndex = index, Template = LiveSelectTemplate(), ItemContainerStyle = LiveSelectItemStyle()
            };
            AutomationProperties.SetName(box, title);
            AutomationProperties.SetAutomationId(box, id);
            return box;
        }

        private static Binding LiveSelectBind(string path)
        { return new Binding(path) { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) }; }

        private static void ApplyShortcutPickerStyle(ComboBox picker)
        {
            picker.Template = LiveSelectTemplate(shortcut: true);
            picker.ItemContainerStyle = LiveSelectItemStyle(shortcut: true);
        }

        private static ControlTemplate LiveSelectTemplate(bool shortcut = false)
        {
            Brush surface = shortcut ? PlumPanel : ArcadeInset;
            Brush edge = shortcut ? PlumEdge : ReferenceEdge;
            Brush selection = shortcut ? PlumSelection : ReferencePrimary;
            Brush focusColor = shortcut && !SystemParameters.HighContrast ? PlumAccent : ReferenceAccent;
            var template = new ControlTemplate(typeof(ComboBox));
            var grid = new FrameworkElementFactory(typeof(Grid));
            var toggle = new FrameworkElementFactory(typeof(ToggleButton), "LivePickerToggle");
            toggle.SetValue(Control.FocusableProperty, false);
            toggle.SetValue(KeyboardNavigation.IsTabStopProperty, false);
            toggle.SetValue(ToggleButton.ClickModeProperty, ClickMode.Press);
            var open = LiveSelectBind("IsDropDownOpen");
            open.Mode = BindingMode.TwoWay;
            toggle.SetBinding(ToggleButton.IsCheckedProperty, open);
            var buttonTemplate = new ControlTemplate(typeof(ToggleButton));
            var tint = new FrameworkElementFactory(typeof(Border), "LivePickerEdge");
            tint.SetValue(Border.BackgroundProperty, SystemParameters.HighContrast ? SystemColors.ControlBrush : surface);
            tint.SetValue(Border.BorderBrushProperty, edge);
            tint.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            tint.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            var arrow = new FrameworkElementFactory(typeof(TextBlock));
            arrow.SetValue(TextBlock.TextProperty, "⌄");
            arrow.SetValue(TextBlock.FontSizeProperty, 17.0);
            arrow.SetValue(TextBlock.ForegroundProperty, ReferenceText);
            arrow.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            arrow.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            arrow.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 10, 0));
            tint.AppendChild(arrow);
            buttonTemplate.VisualTree = tint;
            foreach (DependencyProperty property in new[] { UIElement.IsMouseOverProperty, ToggleButton.IsCheckedProperty })
            {
                var over = new Trigger { Property = property, Value = true };
                over.Setters.Add(new Setter(Border.BackgroundProperty, SystemParameters.HighContrast ? ReferencePrimary : selection, "LivePickerEdge"));
                over.Setters.Add(new Setter(Border.BorderBrushProperty, focusColor, "LivePickerEdge"));
                buttonTemplate.Triggers.Add(over);
            }
            toggle.SetValue(Control.TemplateProperty, buttonTemplate);
            grid.AppendChild(toggle);
            var label = new FrameworkElementFactory(typeof(ContentPresenter));
            label.SetBinding(ContentPresenter.ContentProperty, LiveSelectBind("SelectionBoxItem"));
            label.SetValue(UIElement.IsHitTestVisibleProperty, false);
            label.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            label.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 0, 33, 0));
            grid.AppendChild(label);
            var frame = new FrameworkElementFactory(typeof(Border), "LivePickerKeyboardFocus");
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            frame.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            frame.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            frame.SetValue(UIElement.IsHitTestVisibleProperty, false);
            grid.AppendChild(frame);

            var popup = new FrameworkElementFactory(typeof(Popup), "PART_Popup");
            popup.SetValue(Popup.PlacementProperty, PlacementMode.Bottom);
            popup.SetValue(Popup.AllowsTransparencyProperty, true);
            popup.SetValue(Popup.FocusableProperty, false);
            popup.SetBinding(Popup.IsOpenProperty, LiveSelectBind("IsDropDownOpen"));
            var panel = new FrameworkElementFactory(typeof(Border));
            panel.SetBinding(FrameworkElement.MinWidthProperty, LiveSelectBind("ActualWidth"));
            panel.SetBinding(FrameworkElement.MaxHeightProperty, LiveSelectBind("MaxDropDownHeight"));
            panel.SetValue(Border.BackgroundProperty, SystemParameters.HighContrast ? SystemColors.WindowBrush : shortcut ? PlumPanel : ArcadePanelFill);
            panel.SetValue(Border.BorderBrushProperty, edge);
            panel.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            panel.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            panel.SetValue(Border.PaddingProperty, new Thickness(3));
            var scroll = new FrameworkElementFactory(typeof(ScrollViewer));
            scroll.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
            scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            scroll.SetValue(KeyboardNavigation.DirectionalNavigationProperty, KeyboardNavigationMode.Contained);
            var items = new FrameworkElementFactory(typeof(ItemsPresenter));
            scroll.AppendChild(items);
            panel.AppendChild(scroll); popup.AppendChild(panel); grid.AppendChild(popup);
            template.VisualTree = grid;
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusWithinProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, focusColor, "LivePickerKeyboardFocus"));
            template.Triggers.Add(focus);
            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .55));
            template.Triggers.Add(disabled);
            return template;
        }

        private static Style LiveSelectItemStyle(bool shortcut = false)
        {
            return LiveChoiceStyle(typeof(ComboBoxItem), shortcut);
        }

        private static Style LiveChoiceStyle(Type itemType, bool shortcut = false)
        {
            var template = new ControlTemplate(itemType);
            var box = new FrameworkElementFactory(typeof(Border), "ItemEdge");
            box.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            box.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            box.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            box.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            box.SetValue(Border.PaddingProperty, new Thickness(8, 4, 8, 4));
            var item = new FrameworkElementFactory(typeof(ContentPresenter));
            item.SetValue(ContentPresenter.ContentSourceProperty, "Content");
            var row = new FrameworkElementFactory(typeof(DockPanel));
            var indicator = new FrameworkElementFactory(typeof(TextBlock), "SelectedIndicator");
            indicator.SetValue(TextBlock.TextProperty, "✓");
            indicator.SetValue(TextBlock.ForegroundProperty, ReferenceText);
            indicator.SetValue(TextBlock.MarginProperty, new Thickness(8, 0, 0, 0));
            indicator.SetValue(DockPanel.DockProperty, Dock.Right);
            indicator.SetValue(UIElement.VisibilityProperty, Visibility.Hidden);
            row.AppendChild(indicator);
            row.AppendChild(item);
            box.AppendChild(row);
            template.VisualTree = box;
            var chosen = new Trigger { Property = Selector.IsSelectedProperty, Value = true };
            chosen.Setters.Add(new Setter(Border.BackgroundProperty, shortcut && !SystemParameters.HighContrast ? PlumSelection : ReferencePrimary, "ItemEdge"));
            chosen.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "SelectedIndicator"));
            template.Triggers.Add(chosen);
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, shortcut ? ReferenceAccent : LivePalette.Paint("#CC9BFF", "#6534A2"), "ItemEdge"));
            template.Triggers.Add(hover);
            if (itemType == typeof(ComboBoxItem))
            {
                var focus = new Trigger { Property = ComboBoxItem.IsHighlightedProperty, Value = true };
                focus.Setters.Add(new Setter(Border.BorderBrushProperty, shortcut ? SystemParameters.HighContrast ? ReferenceAccent : PlumAccent :
                    LivePalette.Paint("#AFEAD8", "#438574"), "ItemEdge"));
                template.Triggers.Add(focus);
            }
            var keyboard = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            keyboard.Setters.Add(new Setter(Border.BorderBrushProperty, LivePalette.Paint("#F5F1FA", "#2B2038"), "ItemEdge"));
            template.Triggers.Add(keyboard);
            var style = new Style(itemType);
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            style.Setters.Add(new Setter(Control.ForegroundProperty, ReferenceText));
            return style;
        }
    }
}
