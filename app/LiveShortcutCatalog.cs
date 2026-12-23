using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private bool shortcutEditorSource, showHiddenShortcuts;
        private enum ShortcutTab { Presets, Commands }
        private ShortcutTab shortcutTab;
        private const string AllShortcutGroups = "*";
        private string practiceCatalog = TypingPage;
        private string[] lastShortcutIds = new string[0];
        private int lastShortcutLevel, lastShortcutLimit;
        private bool lastShortcutAdaptive, lastShortcutStudied;

        private static bool IsShortcutTypingMode(string mode)
        { return mode == "Hotkeys" || mode == "WordsDigitsHotkeys" || mode == SystemTypingMode; }

        private static string ShortcutSearchText(string value)
        {
            string text = value.ToLowerInvariant().Replace("windows", "super").Replace("win", "super").Replace("⊞", "super");
            return string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
        }

        private void OpenShortcutEditor(string id)
        {
            shortcutEditorSource = true;
            editorSection = "Сочетания";
            editorShortcutId = id;
            editorNotice = "";
            ShowPage(EditorPage);
        }

        private FrameworkElement BuildShortcutCatalog()
        {
            beginControl = null;
            var root = PagePanel(HotkeysPage, "Выберите готовую тренировку или соберите свой набор.");
            var tools = new WrapPanel { Margin = new Thickness(0, 0, 0, 14), HorizontalAlignment = HorizontalAlignment.Center };
            var tabs = new WrapPanel();
            tools.Children.Add(tabs);
            if (shortcutTab == ShortcutTab.Presets && shortcutPresetDraft == null)
            {
                var create = PlumButton("+ Свой набор", delegate { OpenShortcutPreset(Data.Empty); }, true);
                AutomationProperties.SetAutomationId(create, "ShortcutPresetNew");
                create.VerticalAlignment = VerticalAlignment.Center;
                tools.Children.Add(create);
            }
            var sections = Stack(true);
            sections.Children.Add(ShortcutTabButton("Наборы", ShortcutTab.Presets, "ShortcutPresets"));
            sections.Children.Add(ShortcutTabButton("Команды", ShortcutTab.Commands, "ShortcutGroups"));
            tabs.Children.Add(FilterGroup(sections, PlumPanel, PlumEdge));
            root.Children.Add(tools);
            if (shortcutTab == ShortcutTab.Presets)
            {
                root.Children.Add(shortcutPresetDraft == null ? BuildShortcutPresets() : BuildShortcutPresetEditor());
                return Scroll(root);
            }
            var catalog = library.Items("skills").ToArray();
            var entries = catalog.Select(row => row.D("skill")).ToArray();
            var searchable = entries.ToDictionary(skill => skill.S("id"), skill => string.Join("\n",
                new[] { skill.S("title"), skill.S("group"), skill.S("keys"), DisplayLabGesture(skill.S("keys")) }.Select(ShortcutSearchText)));
            bool canReview = catalog.Count(item => !item.D("skill").B("hidden") && item.D("score").I("correct") > 0) >= 2;
            var groups = new[] { new Option(AllShortcutGroups, "Все группы") }.Concat(entries.GroupBy(skill => skill.S("group")).Select(group =>
                new Option(group.Key, group.Key + "   ·   " + group.Count(skill => !skill.B("hidden"))))).ToArray();
            groupSelect = Select("Группа сочетаний", groups, selectedGroup, 240);
            AutomationProperties.SetAutomationId(groupSelect, "ShortcutGroup");
            taskSelect = Select("Сочетание для повтора", new Option[0], "", 260);
            kindSelect = Select("Подбор", new[] { "Одно сочетание", "Вся группа", "Изученные сочетания" }, selectedLiveKind, 170);
            AutomationProperties.SetAutomationId(kindSelect, "ShortcutSelectionMode");
            levelSelect = Select("Сложность", new[] { "Авто", "Базовый", "Средний", "Продвинутый" }, selectedLiveLevel, 135);
            measureSelect = Select("Длина серии", new[] { "10 заданий", "20 заданий", "40 заданий" }, selectedMeasure, 125);
            foreach (var picker in new[] { groupSelect, taskSelect, kindSelect, levelSelect, measureSelect })
                ApplyShortcutPickerStyle(picker);
            var controls = new WrapPanel();

            beginControl = PlumButton("Начать серию · F5", StartLive, true);
            AutomationProperties.SetAutomationId(beginControl, "ShortcutStart");

            var add = PlumButton("+ Добавить сочетание", delegate { OpenShortcutEditor(""); });
            AutomationProperties.SetAutomationId(add, "ShortcutAdd");
            controls.Children.Add(add);
            root.Children.Add(controls);

            var fields = new WrapPanel { Margin = new Thickness(0, 8, 0, 2) };
            foreach (var field in new[] { kindSelect, taskSelect, levelSelect, measureSelect })
            {
                var stack = Stack();
                ConfigureField(stack, AutomationProperties.GetName(field), field);
                fields.Children.Add(stack);
            }

            Button technique = null;
            technique = PlumButton(Technique(), delegate
            {
                var changed = Request("settings", "paired", !library.B("rightHandChord", true));
                if (changed.Exists) { library = changed; technique.Content = Technique(); }
            });
            technique.VerticalAlignment = VerticalAlignment.Bottom;
            fields.Children.Add(technique);

            var head = new DockPanel();
            var hidden = new CheckBox { Content = "Показывать скрытые", IsChecked = showHiddenShortcuts,
                VerticalAlignment = VerticalAlignment.Center, Foreground = ReferenceMuted, Margin = new Thickness(12, 0, 0, 0) };
            AutomationProperties.SetAutomationId(hidden, "ShortcutShowHidden");
            DockPanel.SetDock(hidden, Dock.Right);
            head.Children.Add(hidden);
            var heading = ReferenceLabel("Библиотека команд", 20, ReferenceText, true);
            head.Children.Add(heading);
            var rows = Stack();
            var body = Stack();
            body.Children.Add(head);
            var search = LibraryInput("Найти действие или сочетание", 120);
            AutomationProperties.SetAutomationId(search, "ShortcutSearch");
            body.Children.Add(LibraryField("Найти действие или сочетание", search));
            body.Children.Add(LibraryField("Группа", groupSelect));
            body.Children.Add(rows);
            var options = Stack();
            var selection = ReferenceLabel("", 21, ReferenceText, true);
            selection.Margin = new Thickness(0, 0, 0, 12);
            options.Children.Add(selection);
            var settings = ArcadeSection("Параметры тренировки", fields);
            if (!SystemParameters.HighContrast)
            {
                settings.Background = PlumPanel;
                settings.BorderBrush = PlumEdge;
            }
            settings.IsExpanded = true;
            AutomationProperties.SetAutomationId(settings, "ShortcutParameters");
            options.Children.Add(settings);
            beginControl.Margin = new Thickness(0, 12, 0, 0);
            options.Children.Add(beginControl);
            var optionCard = ArcadeCardPanel(options, fill: PlumPanel, edge: PlumEdge);
            var libraryCard = ArcadeCardPanel(body, fill: PlumPanel, edge: PlumEdge);
            var columns = ResponsiveColumns(optionCard, libraryCard, 790, 352, railOnLeft: false);
            columns.SizeChanged += delegate
            {
                if (columns.ActualWidth >= 790) return;
                Grid.SetRow(optionCard, 0); Grid.SetRow(libraryCard, 1);
                optionCard.Margin = new Thickness(0, 0, 0, 15);
            };
            root.Children.Add(columns);

            Data[] visible = new Data[0];
            bool updatingTasks = false;
            Action redraw = delegate
            {
                rows.Children.Clear();
                string group = Get(groupSelect);
                selection.Text = kindSelect.SelectedIndex == 2 ? "Изученные сочетания" :
                    kindSelect.SelectedIndex == 1 ? group == AllShortcutGroups ? "Все группы" : group :
                        taskSelect.SelectedItem == null ? "Выберите команду" : taskSelect.SelectedItem.ToString();
                technique.Visibility = groupSkills.Any(s => s.S("id").StartsWith("terminal-", StringComparison.Ordinal)) ?
                    Visibility.Visible : Visibility.Collapsed;
                foreach (var skill in visible) rows.Children.Add(ShortcutCatalogRow(skill));
                if (visible.Length == 0) rows.Children.Add(LibraryNote(string.IsNullOrWhiteSpace(search.Text) ? "В этой группе пока нет доступных сочетаний." : "Совпадений нет."));
                beginControl.IsEnabled = kindSelect.SelectedIndex == 2 ? canReview : groupSkills.Length > 0;
                taskSelect.IsEnabled = kindSelect.SelectedIndex == 0;
                beginControl.Content = kindSelect.SelectedIndex == 1 ? "Тренировать группу · F5" :
                    kindSelect.SelectedIndex == 2 ? "Повторить изученное · F5" : "Начать выбранное · F5";
                beginControl.ToolTip = kindSelect.SelectedIndex == 0 && taskSelect.SelectedItem != null ? taskSelect.SelectedItem.ToString() : group;
            };
            Action filter = delegate
            {
                selectedGroup = Get(groupSelect);
                string query = ShortcutSearchText(search.Text);
                visible = entries.Where(item => (selectedGroup == AllShortcutGroups || item.S("group") == selectedGroup) &&
                    (showHiddenShortcuts || !item.B("hidden")) && searchable[item.S("id")].Contains(query)).ToArray();
                groupSkills = visible.Where(item => !item.B("hidden")).ToArray();
                var tasks = groupSkills.Select(skill => new Option(skill.S("id"), skill.S("title"))).ToArray();
                updatingTasks = true;
                taskSelect.ItemsSource = tasks;
                taskSelect.SelectedIndex = Pick(tasks, selectedSkill);
                updatingTasks = false;
                redraw();
            };
            hidden.Click += delegate { showHiddenShortcuts = hidden.IsChecked == true; filter(); };
            search.TextChanged += delegate { filter(); };
            groupSelect.SelectionChanged += delegate { filter(); };
            taskSelect.SelectionChanged += delegate
            {
                if (updatingTasks) return;
                selectedSkill = Get(taskSelect);
                redraw();
            };
            kindSelect.SelectionChanged += delegate { redraw(); };
            BindPracticeOptions("shortcuts", groupSelect, new Dictionary<string, ComboBox> {
                { "level", levelSelect }, { "length", measureSelect }, { "variant", kindSelect } });
            filter();
            return Scroll(root);
        }

        private Button ShortcutTabButton(string title, ShortcutTab tab, string automationId)
        {
            var button = PlumButton(title, delegate
            {
                shortcutTab = tab;
                shortcutPresetDraft = null;
                ShowPage(HotkeysPage);
            });
            button.Margin = new Thickness(1, 0, 1, 0);
            SetTypingTabState(button, shortcutTab == tab);
            if (shortcutTab == tab && !SystemParameters.HighContrast)
            {
                button.Background = PlumAction;
                button.BorderBrush = PlumAction;
                button.Foreground = PlumActionInk;
            }
            AutomationProperties.SetAutomationId(button, automationId);
            return button;
        }

        private void OpenHotkeys()
        {
            shortcutTab = ShortcutTab.Presets;
            shortcutPresetDraft = null;
            ShowPage(HotkeysPage);
        }

        private FrameworkElement ShortcutCatalogRow(Data skill)
        {
            string id = skill.S("id"), title = skill.S("title");
            bool hidden = skill.B("hidden");
            var row = new DockPanel { Margin = new Thickness(0, 7, 0, 7) };
            var more = PlumButton("⋯", delegate { });
            more.FontSize = 18;
            more.MinWidth = 38;
            AutomationProperties.SetAutomationId(more, "ShortcutActions-" + id);
            AutomationProperties.SetName(more, "Действия · " + title);
            more.ToolTip = "Изменить, скрыть или удалить";
            var menu = StudioMenu(more);
            AutomationProperties.SetAutomationId(MenuAction(menu, "Открыть в редакторе",
                delegate { OpenShortcutEditor(id); }), "ShortcutEdit-" + id);
            MenuAction(menu, hidden ? "Вернуть в занятия" : "Скрыть из занятий",
                delegate { UpdateShortcutCatalog(Request("shortcut-hide", "id", id, "hide", !hidden)); });
            if (!skill.B("builtIn"))
            {
                MenuAction(menu, "Удалить сочетание", delegate
                {
                    if (ConfirmRemoval("Удалить сочетание «" + title + "»?"))
                        UpdateShortcutCatalog(Request("shortcut-delete", "id", id));
                });
            }
            more.ContextMenu = menu;
            more.Click += delegate { menu.IsOpen = true; };
            DockPanel.SetDock(more, Dock.Right);
            row.Children.Add(more);
            if (!hidden)
            {
                var pin = PinControl("command", id, title);
                DockPanel.SetDock(pin, Dock.Right);
                row.Children.Add(pin);
            }
            if (!hidden && skill.B("canRecall"))
            {
                var names = NamesButton("command:" + id, delegate {
                    selectedSkill = id;
                    StartShortcutSeries(new[] { skill }, Math.Max(0, levelSelect.SelectedIndex - 1),
                        levelSelect.SelectedIndex == 0, false, new[] { 10, 20, 40 }[Math.Max(0, measureSelect.SelectedIndex)], true);
                });
                DockPanel.SetDock(names, Dock.Right);
                row.Children.Add(names);
            }
            bool selected = kindSelect.SelectedIndex == 0 && Get(taskSelect) == id;
            var launch = ArcadeCard(delegate
            {
                selectedSkill = id;
                StartShortcutSeries(new[] { skill }, Math.Max(0, levelSelect.SelectedIndex - 1), levelSelect.SelectedIndex == 0,
                    false, new[] { 10, 20, 40 }[Math.Max(0, measureSelect.SelectedIndex)]);
            }, selected);
            ModeCard(launch, selected ? PlumSelection : PlumPanel, selected ? PlumAccent : PlumEdge);
            AutomationProperties.SetAutomationId(launch, "ShortcutTrain-" + id);
            string gesture = DisplayLabGesture(skill.S("keys"));
            AutomationProperties.SetName(launch, title + " · " + gesture);
            launch.IsEnabled = !hidden;
            launch.ToolTip = hidden ? "Сочетание скрыто" : "Тренировать это сочетание";
            launch.MinHeight = 38;
            AutomationProperties.SetItemStatus(launch, selected ? "Выбрано для запуска" : "");
            launch.Padding = new Thickness(12, 8, 12, 8);
            var contents = new Grid();
            contents.ColumnDefinitions.Add(new ColumnDefinition());
            contents.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            contents.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            contents.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var titleLabel = ReferenceLabel(title, 14, ReferenceText, true);
            titleLabel.TextWrapping = TextWrapping.Wrap;
            contents.Children.Add(titleLabel);
            var keys = ArcadeGesture(gesture, PlumAccent);
            keys.HorizontalAlignment = HorizontalAlignment.Right;
            keys.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(keys, 1);
            contents.Children.Add(keys);
            contents.SizeChanged += delegate
            {
                bool narrow = contents.ActualWidth < 310;
                Grid.SetColumn(keys, narrow ? 0 : 1);
                Grid.SetColumnSpan(titleLabel, narrow ? 2 : 1);
                Grid.SetColumnSpan(keys, narrow ? 2 : 1);
                Grid.SetRow(keys, narrow ? 1 : 0);
                keys.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                keys.Margin = narrow ? new Thickness(0, 6, 0, 0) : new Thickness(8, 0, 0, 0);
            };
            launch.Content = contents;
            row.Children.Add(launch);
            return row;
        }

        private void UpdateShortcutCatalog(Data changed)
        {
            if (!changed.Exists || !String.IsNullOrEmpty(engine.Notice)) return;
            library = changed;
            ShowPage(HotkeysPage);
        }
    }
}
