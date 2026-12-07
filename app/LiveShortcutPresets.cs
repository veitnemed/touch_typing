using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private const int ShortcutPresetCapacity = 60;
        private static readonly int[] ShortcutPresetRepetitionChoices = { 4, 6, 10 };
        private ShortcutPresetDraft shortcutPresetDraft;
        private int shortcutPresetRepetitions = 6;
        private int lastShortcutPresetRepetitions;
        private string lastShortcutPreset = "";
        private string shortcutPresetFocus = "";
        private bool CreatingShortcutForPreset
        {
            get { return shortcutEditorSource && shortcutTab == ShortcutTab.Presets && shortcutPresetDraft != null; }
        }

        private sealed class ShortcutPresetItem
        {
            public readonly string Id;
            public int Weight;

            public ShortcutPresetItem(string id, int weight)
            {
                Id = id;
                Weight = weight;
            }
        }

        private sealed class ShortcutPresetDraft
        {
            public readonly Data Source;
            public readonly List<ShortcutPresetItem> Items;
            public string Title;

            public ShortcutPresetDraft(Data preset)
            {
                Source = preset;
                Title = preset.S("title");
                Items = preset.Items("items").Select(item => new ShortcutPresetItem(item.S("id"), item.I("weight", 1))).ToList();
            }
        }

        private FrameworkElement BuildShortcutPresets()
        {
            var root = Stack();
            var response = Request("shortcut-presets");
            if (!response.Exists)
            {
                root.Children.Add(PlumButton("Повторить загрузку наборов", delegate { ShowPage(HotkeysPage); }));
                return root;
            }
            var presets = response.Items("presets").ToArray();
            var repetitionsPicker = Select("Повторы каждого сочетания", ShortcutPresetRepetitionChoices
                .Select(count => new Option(count.ToString(), PresetCount(count, "повтор", "повтора", "повторов") +
                    " на команду")).ToArray(), shortcutPresetRepetitions.ToString(), 190);
            AutomationProperties.SetAutomationId(repetitionsPicker, "ShortcutPresetRepetitions");
            var control = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            DockPanel.SetDock(repetitionsPicker, Dock.Right);
            control.Children.Add(repetitionsPicker);
            shortcutExamToggle = PracticeExamOption("ShortcutPresetExamMode");
            DockPanel.SetDock(shortcutExamToggle, Dock.Right);
            control.Children.Add(shortcutExamToggle);
            var heading = ReferenceLabel("Готовые тренировки", 20, ReferenceText, true);
            heading.VerticalAlignment = VerticalAlignment.Center;
            control.Children.Add(heading);
            root.Children.Add(control);
            var totals = new List<Action>();
            root.Children.Add(ShortcutPresetGrid(presets.Where(preset => preset.B("builtin")), totals));
            var personal = presets.Where(preset => !preset.B("builtin")).ToArray();
            if (personal.Length > 0)
            {
                var title = ReferenceLabel("Свои наборы", 20, ReferenceText, true);
                title.Margin = new Thickness(0, 8, 0, 9);
                root.Children.Add(title);
                root.Children.Add(ShortcutPresetGrid(personal, totals));
            }
            repetitionsPicker.SelectionChanged += delegate
            {
                if (repetitionsPicker.SelectedIndex < 0) return;
                shortcutPresetRepetitions = ShortcutPresetRepetitionChoices[repetitionsPicker.SelectedIndex];
                foreach (var update in totals) update();
            };
            return root;
        }

        private FrameworkElement ShortcutPresetGrid(IEnumerable<Data> presets, List<Action> totals)
        {
            var grid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, -9, 0) };
            grid.SizeChanged += delegate(object sender, SizeChangedEventArgs args)
            {
                if (args.WidthChanged) grid.Columns = args.NewSize.Width >= 840 ? 3 : 2;
            };
            foreach (var preset in presets)
            {
                string id = preset.S("id"), title = preset.S("title");
                var contents = Stack();
                var details = LibraryNote(preset.S("description"));
                if (details.Text.Length > 0) contents.Children.Add(details);
                var sample = preset.Items("items").Where(item => item.B("available")).Select(item => DisplayLabGesture(item.S("keys")))
                    .Where(keys => keys.Length > 0).Take(3).ToArray();
                var total = ReferenceLabel("", 13, ReferenceText, false);
                AutomationProperties.SetAutomationId(total, "ShortcutPresetTotal-" + id);
                Action updateTotal = delegate
                {
                    int count = preset.I("count");
                    int length = preset.D("sessionLengths").I(shortcutPresetRepetitions.ToString(), count * shortcutPresetRepetitions);
                    total.Text = PresetCount(count) + "  ·  " + PresetCount(length, "задание", "задания", "заданий");
                };
                updateTotal();
                totals.Add(updateTotal);
                contents.Children.Add(total);
                if (sample.Length > 0)
                {
                    var line = ArcadeGesture(sample[0], PlumAccent);
                    line.Margin = new Thickness(0, 6, 0, 10);
                    line.ToolTip = string.Join("   ·   ", sample);
                    contents.Children.Add(line);
                }
                var actions = new WrapPanel();
                var start = PlumButton("Начать", delegate { StartShortcutPreset(id, examMode: shortcutExamToggle.IsChecked == true); }, true);
                start.IsEnabled = preset.I("count") > 0;
                AutomationProperties.SetName(start, "Начать тренировку «" + title + "»");
                AutomationProperties.SetAutomationId(start, "ShortcutPresetStart-" + id);
                actions.Children.Add(start);
                var edit = PlumButton("Настроить", delegate { OpenShortcutPreset(preset); });
                AutomationProperties.SetName(edit, "Настроить набор «" + title + "»");
                AutomationProperties.SetAutomationId(edit, "ShortcutPresetEdit-" + id);
                if (id == shortcutPresetFocus)
                {
                    edit.Loaded += delegate
                    {
                        edit.BringIntoView();
                        edit.Focus();
                        shortcutPresetFocus = "";
                    };
                }
                actions.Children.Add(edit);
                var card = ArcadeCardPanel(CatalogCardFace(ArcadeCardHeader(title, "keys", PlumAccent), contents, actions), fill: PlumPanel, edge: PlumEdge);
                card.Margin = new Thickness(0, 0, 9, 9);
                grid.Children.Add(card);
            }
            return grid;
        }

        private static string PresetCount(int count, string one = "сочетание", string few = "сочетания", string many = "сочетаний")
        {
            int last = count % 10;
            string suffix = count % 100 >= 11 && count % 100 <= 14 ? many :
                last == 1 ? one : last >= 2 && last <= 4 ? few : many;
            return count + " " + suffix;
        }

        private void OpenShortcutPreset(Data preset)
        {
            shortcutPresetDraft = new ShortcutPresetDraft(preset);
            ShowPage(HotkeysPage);
        }

        private FrameworkElement BuildShortcutPresetEditor()
        {
            var draft = shortcutPresetDraft;
            string presetId = draft.Source.S("id");
            var skills = library.Items("skills").Select(item => item.D("skill")).ToDictionary(skill => skill.S("id"));
            var previousItems = draft.Source.Items("items").ToDictionary(item => item.S("id"));
            var root = Stack();
            var title = ReferenceLabel(presetId.Length == 0 ? "Новый набор" : "Настройки набора", 22, ReferenceText, true);
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var back = PlumButton("К наборам", CloseShortcutPreset);
            DockPanel.SetDock(back, Dock.Right);
            header.Children.Add(back);
            header.Children.Add(title);
            root.Children.Add(header);

            var list = Stack();
            var listCard = Stack();
            var count = ReferenceLabel("", 16, ReferenceText, true);
            listCard.Children.Add(count);
            listCard.Children.Add(LibraryNote("Частота 1 оставляет базовое число повторов. Значения 2–5 добавляют от 1 до 4 повторов."));
            var listView = Scroll(list);
            listView.MaxHeight = 300;
            listView.Focusable = false;
            listCard.Children.Add(listView);

            var tools = Stack();
            var name = LibraryInput("Название набора", 80);
            name.Text = draft.Title;
            AutomationProperties.SetAutomationId(name, "ShortcutPresetTitle");
            tools.Children.Add(LibraryField("Название набора", name));
            var search = LibraryInput("Найти сочетание по действию или клавишам", 120);
            AutomationProperties.SetAutomationId(search, "ShortcutPresetSearch");
            tools.Children.Add(LibraryField("Найти сочетание", search));
            var available = Select("Подходящие сочетания", new Option[0], "", double.NaN);
            available.HorizontalAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetAutomationId(available, "ShortcutPresetAvailable");
            tools.Children.Add(LibraryField("Подходящие сочетания", available));
            var add = PlumButton("Добавить в набор", delegate { });
            AutomationProperties.SetAutomationId(add, "ShortcutPresetAddItem");
            var create = PlumButton("Создать сочетание", delegate { OpenShortcutEditor(""); });
            AutomationProperties.SetAutomationId(create, "ShortcutPresetCreateCommand");
            var save = PlumButton("Сохранить набор", delegate
            {
                var items = draft.Items.Select(item => new { id = item.Id, weight = item.Weight }).ToArray();
                SaveShortcutPreset("shortcut-preset-save", "id", presetId, "title", draft.Title.Trim(), "items", items);
            }, true);
            AutomationProperties.SetAutomationId(save, "ShortcutPresetSave");
            var addActions = new WrapPanel { Margin = new Thickness(0, 8, 0, 10) };
            addActions.Children.Add(add);
            addActions.Children.Add(create);
            tools.Children.Add(addActions);
            var actions = new WrapPanel();
            actions.Children.Add(save);
            if (draft.Source.B("builtin") && draft.Source.B("modified"))
            {
                actions.Children.Add(PlumButton("Восстановить исходный набор", delegate
                {
                    if (ShowStudioDialog("Восстановить исходный набор?", "", "Восстановить", true))
                        SaveShortcutPreset("shortcut-preset-reset", "id", presetId);
                }));
            }
            else if (presetId.Length > 0 && !draft.Source.B("builtin"))
            {
                var delete = PlumButton("Удалить набор", delegate
                {
                    if (ConfirmRemoval("Удалить набор «" + draft.Source.S("title") + "»?"))
                        SaveShortcutPreset("shortcut-preset-delete", "id", presetId);
                });
                AutomationProperties.SetAutomationId(delete, "ShortcutPresetDelete");
                actions.Children.Add(delete);
            }
            tools.Children.Add(actions);

            Action filter = delegate
            {
                string previous = Get(available), query = ShortcutSearchText(search.Text);
                var selected = new HashSet<string>(draft.Items.Select(item => item.Id), StringComparer.Ordinal);
                var matches = skills.Values.Where(skill => !skill.B("hidden") && !selected.Contains(skill.S("id")))
                    .Where(skill => new[] { skill.S("title"), skill.S("group"), skill.S("keys"), DisplayLabGesture(skill.S("keys")) }
                        .Any(candidate => ShortcutSearchText(candidate).Contains(query)))
                    .Select(skill => new Option(skill.S("id"), skill.S("title") + "  ·  " + DisplayLabGesture(skill.S("keys"))))
                    .ToArray();
                available.ItemsSource = matches;
                available.SelectedIndex = Pick(matches, previous);
                if (matches.Length == 0)
                {
                    available.ItemsSource = new[] { new Option("", "Совпадений нет") };
                    available.SelectedIndex = 0;
                }
                available.IsEnabled = matches.Length > 0;
                create.IsEnabled = draft.Items.Count < ShortcutPresetCapacity;
                add.IsEnabled = matches.Length > 0 && create.IsEnabled;
                add.ToolTip = create.ToolTip = create.IsEnabled ? null : "В наборе помещается до 60 сочетаний";
            };
            Action redraw = null;
            redraw = delegate
            {
                list.Children.Clear();
                count.Text = PresetCount(draft.Items.Count);
                if (draft.Items.Count == 0) list.Children.Add(LibraryNote("Найдите сочетание и добавьте его в набор."));
                foreach (var item in draft.Items)
                {
                    Data skill;
                    bool enabled = skills.TryGetValue(item.Id, out skill) && !skill.B("hidden");
                    if (skill == null) previousItems.TryGetValue(item.Id, out skill);
                    list.Children.Add(ShortcutPresetItemRow(item, skill ?? Data.Empty, enabled, delegate
                    {
                        draft.Items.Remove(item);
                        redraw();
                        search.Focus();
                    }));
                }
                filter();
            };
            add.Click += delegate
            {
                string id = Get(available);
                if (id.Length == 0 || draft.Items.Count >= ShortcutPresetCapacity || draft.Items.Any(item => item.Id == id)) return;
                draft.Items.Add(new ShortcutPresetItem(id, 1));
                redraw();
            };
            name.TextChanged += delegate
            {
                draft.Title = name.Text;
                save.IsEnabled = !string.IsNullOrWhiteSpace(draft.Title);
            };
            search.TextChanged += delegate { filter(); };
            save.IsEnabled = !string.IsNullOrWhiteSpace(draft.Title);
            redraw();

            var columns = new Grid();
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star), MinWidth = 260 });
            var left = ArcadeCardPanel(listCard, fill: PlumPanel, edge: PlumEdge);
            var right = ArcadeCardPanel(tools, fill: PlumPanel, edge: PlumEdge);
            right.VerticalAlignment = VerticalAlignment.Top;
            columns.Children.Add(left);
            Grid.SetColumn(right, 2);
            columns.Children.Add(right);
            root.Children.Add(columns);
            return root;
        }

        private FrameworkElement ShortcutPresetItemRow(ShortcutPresetItem item, Data skill, bool enabled, Action remove)
        {
            string title = skill.S("title", item.Id);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            var delete = PlumButton("Удалить", remove);
            AutomationProperties.SetName(delete, "Убрать «" + title + "» из набора");
            AutomationProperties.SetAutomationId(delete, "ShortcutPresetRemove-" + item.Id);
            delete.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(delete, Dock.Right);
            row.Children.Add(delete);
            var frequency = Select("Частота для «" + title + "»", Enumerable.Range(1, 5)
                .Select(weight => new Option(weight.ToString(), weight.ToString())).ToArray(), item.Weight.ToString(), 64);
            AutomationProperties.SetAutomationId(frequency, "ShortcutPresetWeight-" + item.Id);
            frequency.SelectionChanged += delegate
            {
                if (frequency.SelectedIndex >= 0) item.Weight = frequency.SelectedIndex + 1;
            };
            frequency.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(frequency, Dock.Right);
            row.Children.Add(frequency);
            var labels = Stack();
            labels.Margin = new Thickness(0, 4, 5, 4);
            var name = ReferenceLabel(title, 14, ReferenceText, true);
            name.TextWrapping = TextWrapping.Wrap;
            labels.Children.Add(name);
            string keys = DisplayLabGesture(skill.S("keys"));
            string detail = enabled ? keys : keys + (keys.Length == 0 ? "" : "  ·  ") + "Сейчас недоступно";
            if (detail.Length > 0) labels.Children.Add(LibraryNote(detail));
            row.Children.Add(labels);
            return row;
        }

        private void SaveShortcutPreset(string command, params object[] fields)
        {
            var response = Request(command, fields);
            if (!response.Exists || !string.IsNullOrEmpty(engine.Notice)) return;
            shortcutPresetFocus = response.S("selectedId", command == "shortcut-preset-delete" ? "" : shortcutPresetDraft.Source.S("id"));
            CloseShortcutPreset();
        }

        private void CloseShortcutPreset()
        {
            shortcutPresetDraft = null;
            ShowPage(HotkeysPage);
        }

        private void StartShortcutPreset(string id, int? repetitions = null, bool examMode = false)
        {
            if ((active && practicePause == null) || !EnsureMenuEngine()) return;
            int selectedRepetitions = repetitions ?? shortcutPresetRepetitions;
            var answer = Request("shortcut-start", "preset", id, "repetitions", selectedRepetitions, "examMode", examMode);
            if (!answer.Exists) return;
            lastShortcutPreset = id;
            lastShortcutPresetRepetitions = selectedRepetitions;
            lastShortcutExam = examMode;
            page = HotkeysPage;
            practiceCatalog = HotkeysPage;
            StartSession(answer);
        }
    }
}
