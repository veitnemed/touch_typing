using System;
using System.Collections.Generic;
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
        private ShortcutPresetDraft shortcutPresetDraft;
        private Action cancelShortcutPresetCapture;

        private bool CreatingShortcutForPreset
        {
            get { return shortcutEditorSource && shortcutTab == ShortcutTab.Presets && shortcutPresetDraft != null; }
        }

        private void OpenShortcutPreset(Data preset)
        {
            shortcutPresetDraft = new ShortcutPresetDraft(preset);
            ShowPage(HotkeysPage);
        }

        private FrameworkElement BuildShortcutPresetEditor()
        {
            var draft = shortcutPresetDraft;
            var rules = library.D("shortcutPresetRules");
            int capacity = rules.I("capacity");
            var frequencies = rules.Items("frequencies").Select(item => item.Value()).ToArray();
            var groupOrder = rules.Items("groupOrder").Select(item => item.Value()).ToList();
            string presetId = draft.Source.S("id");
            var skills = library.Items("skills").Select(item => item.D("skill")).ToDictionary(skill => skill.S("id"));
            var previousItems = draft.Source.Items("items").ToDictionary(item => item.S("id"));
            var root = Stack();
            var title = ReferenceLabel(presetId.Length == 0 ? "Новый набор" : "Настройки набора", 22, ReferenceText, true);
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var back = PlumButton("К наборам", CloseShortcutPreset);
            DockPanel.SetDock(back, Dock.Left);
            header.Children.Add(back);
            title.HorizontalAlignment = HorizontalAlignment.Center;
            root.Children.Add(header);

            var list = Stack();
            var listCard = new DockPanel();
            var count = ReferenceLabel("", 16, ReferenceText, true);
            count.Margin = new Thickness(0, 0, 0, 9);
            DockPanel.SetDock(count, Dock.Top);
            listCard.Children.Add(count);
            var listView = Scroll(list);
            listView.MaxHeight = 480;
            listView.Focusable = false;
            listCard.Children.Add(listView);

            var tools = Stack();
            var name = LibraryInput("Название набора", 80);
            name.Text = draft.Title;
            AutomationProperties.SetAutomationId(name, "ShortcutPresetTitle");
            tools.Children.Add(LibraryField("Название набора", name));
            var actionName = LibraryInput("Название действия в этом наборе", 80);
            AutomationProperties.SetAutomationId(actionName, "ShortcutPresetActionTitle");
            var actionKeys = LibraryNote("");
            AutomationProperties.SetAutomationId(actionKeys, "ShortcutPresetActionKeys");
            var actionField = Stack();
            actionField.Children.Add(actionKeys);
            actionField.Children.Add(LibraryField("Название действия (обязательно)", actionName));
            var categories = new[] { "Выберите категорию", "VS Code", "Chrome", "Windows", "Терминал", "Общие" }
                .Concat(skills.Values.Select(skill => skill.S("category", skill.S("group"))))
                .Concat(draft.Items.Select(item => item.Category ?? "")).Where(value => value.Length > 0).Distinct().ToArray();
            var category = LibraryCombo("Категория команды", categories);
            actionField.Children.Add(LibraryField("Категория команды", category));
            tools.Children.Add(actionField);
            var search = LibraryInput("Найти сочетание по действию или клавишам", 120);
            AutomationProperties.SetAutomationId(search, "ShortcutPresetSearch");
            tools.Children.Add(LibraryField("Найти сочетание", search));
            var available = ShortcutPresetChoices();
            AutomationProperties.SetName(available, "Доступные сочетания по группам");
            AutomationProperties.SetAutomationId(available, "ShortcutPresetAvailable");
            var noMatches = LibraryNote("Совпадений нет");
            tools.Children.Add(LibraryField("Доступные сочетания", available));
            tools.Children.Add(noMatches);
            var add = PlumButton("Добавить в набор", delegate { });
            AutomationProperties.SetAutomationId(add, "ShortcutPresetAddItem");
            var create = PlumButton("Создать сочетание", delegate { OpenShortcutEditor(""); });
            AutomationProperties.SetAutomationId(create, "ShortcutPresetCreateCommand");
            Action saveDraft = delegate
            {
                var items = draft.Items.Select(item => new { id = item.Id, weight = item.Weight, customTitle = item.CustomTitle, customCategory = item.Category }).ToArray();
                var recorded = draft.Recorded.Select(item => new { id = item.Key, keys = item.Value }).ToArray();
                SaveShortcutPreset("shortcut-preset-save", "id", presetId, "title", draft.Title.Trim(), "items", items,
                    "recorded", recorded, "frequencyLevels", frequencies.Length);
            };
            var save = PlumButton("Сохранить набор · Ctrl+S", saveDraft, true);
            AutomationProperties.SetAutomationId(save, "ShortcutPresetSave");
            AutomationProperties.SetAcceleratorKey(save, "Ctrl+S");
            DockPanel.SetDock(save, Dock.Right);
            header.Children.Add(save);
            header.Children.Add(title);
            root.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (cancelShortcutPresetCapture != null || e.Key != Key.S || Keyboard.Modifiers != ModifierKeys.Control) return;
                e.Handled = true;
                if (!e.IsRepeat && save.IsEnabled) saveDraft();
            };
            var addActions = new UniformGrid { Rows = 1, Columns = 2, Margin = new Thickness(0, 8, 0, 10) };
            add.Margin = new Thickness(0, 0, 3, 0);
            create.Margin = new Thickness(3, 0, 0, 0);
            foreach (var action in new[] { add, create })
            {
                string caption = (string)action.Content;
                AutomationProperties.SetName(action, caption);
                action.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                action.Content = new TextBlock { Text = caption, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
            }
            addActions.Children.Add(add);
            addActions.Children.Add(create);
            tools.Children.Add(addActions);
            save.Margin = new Thickness(0);
            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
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
            if (actions.Children.Count > 0) tools.Children.Add(actions);

            Action redraw = null;
            var refreshTitles = new Dictionary<ShortcutPresetItem, Action>();
            Func<ShortcutPresetItem, Data> itemSkill = item =>
            {
                string recordedKeys;
                if (draft.Recorded.TryGetValue(item.Id, out recordedKeys))
                    return new Data(new Dictionary<string, object> { { "keys", recordedKeys } });
                Data skill;
                previousItems.TryGetValue(item.Id, out skill);
                if (skill == null) skills.TryGetValue(item.Id, out skill);
                return skill ?? Data.Empty;
            };
            bool loadingAction = false;
            Action<ShortcutPresetItem> select = item =>
            {
                ShortcutPresetItem previous = draft.Selected;
                draft.Selected = item;
                loadingAction = true;
                actionField.Visibility = item == null ? Visibility.Collapsed : Visibility.Visible;
                if (item != null)
                {
                    Data skill = itemSkill(item);
                    actionKeys.Text = DisplayLabGesture(skill.S("keys"));
                    actionName.Text = item.CustomTitle ?? ShortcutPresetActionTitle(skill);
                    string group = item.Category ?? skill.S("category", skill.S("group"));
                    category.SelectedIndex = Math.Max(0, Array.IndexOf(categories, group));
                }
                loadingAction = false;
                Action refresh;
                if (previous != null && previous != item && refreshTitles.TryGetValue(previous, out refresh)) refresh();
                if (item != null && refreshTitles.TryGetValue(item, out refresh)) refresh();
            };
            Action updateSave = delegate
            {
                save.IsEnabled = !string.IsNullOrWhiteSpace(draft.Title) && draft.Items.All(item =>
                    !draft.Recorded.ContainsKey(item.Id) || !string.IsNullOrWhiteSpace(item.CustomTitle) && !string.IsNullOrWhiteSpace(item.Category));
            };
            category.SelectionChanged += delegate
            {
                if (loadingAction || draft.Selected == null) return;
                draft.Selected.Category = category.SelectedIndex > 0 ? (string)category.SelectedItem : null;
                Action refresh;
                if (refreshTitles.TryGetValue(draft.Selected, out refresh)) refresh();
                updateSave();
            };
            actionName.TextChanged += delegate
            {
                var item = draft.Selected;
                if (loadingAction || item == null) return;
                string text = actionName.Text.Trim();
                item.CustomTitle = text.Length == 0 || text == ShortcutPresetActionTitle(itemSkill(item)) ? null : text;
                Action refresh;
                if (refreshTitles.TryGetValue(item, out refresh)) refresh();
                updateSave();
            };
            Button record;
            tools.Children.Insert(1, ShortcutPresetRecorder(keys =>
            {
                string message = AddShortcutPresetRecording(draft, keys, itemSkill, capacity);
                redraw();
                return message;
            }, out record));
            Action filter = delegate
            {
                var previousChoice = available.SelectedItem as ShortcutPresetChoice;
                string previous = previousChoice == null ? "" : previousChoice.Id;
                string query = ShortcutSearchText(search.Text);
                var selected = new HashSet<string>(draft.Items.Select(item => item.Id), StringComparer.Ordinal);
                var matches = skills.Values.Where(skill => !skill.B("hidden") && !selected.Contains(skill.S("id")))
                    .Where(skill => new[] { skill.S("title"), skill.S("group"), skill.S("keys"), DisplayLabGesture(skill.S("keys")) }
                        .Any(candidate => ShortcutSearchText(candidate).Contains(query)))
                    .Select(skill => new ShortcutPresetChoice(skill, DisplayLabGesture(skill.S("keys"))))
                    .OrderBy(choice =>
                    {
                        int index = groupOrder.IndexOf(choice.Group);
                        return index < 0 ? groupOrder.Count : index;
                    })
                    .ToArray();
                var grouped = new ListCollectionView(matches);
                grouped.GroupDescriptions.Add(new PropertyGroupDescription("Group"));
                available.ItemsSource = grouped;
                available.SelectedItem = matches.FirstOrDefault(choice => choice.Id == previous) ?? matches.FirstOrDefault();
                available.Visibility = matches.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                noMatches.Visibility = matches.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                record.IsEnabled = create.IsEnabled = draft.Items.Count < capacity;
                add.ToolTip = create.ToolTip = record.ToolTip = create.IsEnabled ? null : "В наборе помещается до " + capacity + " сочетаний";
            };
            redraw = delegate
            {
                list.Children.Clear();
                refreshTitles.Clear();
                count.Text = PresetCount(draft.Items.Count);
                if (draft.Items.Count == 0) list.Children.Add(LibraryNote("Запишите сочетание с клавиатуры или выберите его из библиотеки."));
                foreach (var item in draft.Items)
                {
                    Data skill;
                    bool enabled = draft.Recorded.ContainsKey(item.Id) || skills.TryGetValue(item.Id, out skill) && !skill.B("hidden");
                    Action refresh;
                    list.Children.Add(ShortcutPresetItemRow(item, itemSkill(item), frequencies, enabled, () => draft.Selected == item,
                        delegate { select(item); actionName.Focus(); }, delegate
                        {
                            draft.Recorded.Remove(item.Id);
                            draft.Items.Remove(item);
                            if (draft.Selected == item) draft.Selected = draft.Items.FirstOrDefault();
                            redraw();
                            search.Focus();
                        }, out refresh));
                    refreshTitles.Add(item, refresh);
                }
                select(draft.Selected ?? draft.Items.FirstOrDefault());
                filter();
                updateSave();
            };
            available.SelectionChanged += delegate
            {
                add.IsEnabled = available.SelectedItem != null && draft.Items.Count < capacity;
            };
            add.Click += delegate
            {
                var choice = available.SelectedItem as ShortcutPresetChoice;
                if (choice == null || draft.Items.Count >= capacity || draft.Items.Any(item => item.Id == choice.Id)) return;
                draft.Selected = new ShortcutPresetItem { Id = choice.Id };
                draft.Items.Add(draft.Selected);
                redraw();
            };
            name.TextChanged += delegate
            {
                draft.Title = name.Text;
                updateSave();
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
            AutomationProperties.SetAutomationId(left, "ShortcutPresetMembersCard");
            AutomationProperties.SetAutomationId(right, "ShortcutPresetToolsCard");
            columns.Children.Add(left);
            Grid.SetColumn(right, 2);
            columns.Children.Add(right);
            root.Children.Add(columns);
            return root;
        }

        private static ListBox ShortcutPresetChoices()
        {
            var list = new ListBox
            {
                MaxHeight = 208,
                Background = SystemParameters.HighContrast ? SystemColors.WindowBrush : ShortcutPresetFill,
                BorderBrush = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : PlumEdge,
                ItemContainerStyle = LiveChoiceStyle(typeof(ListBoxItem), shortcut: true)
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            var heading = new FrameworkElementFactory(typeof(TextBlock));
            heading.SetBinding(TextBlock.TextProperty, new Binding("Name"));
            heading.SetValue(TextBlock.ForegroundProperty, SystemParameters.HighContrast ? SystemColors.WindowTextBrush : PlumAccent);
            heading.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            heading.SetValue(FrameworkElement.MarginProperty, new Thickness(9, 8, 9, 2));
            list.GroupStyle.Add(new GroupStyle { HeaderTemplate = new DataTemplate { VisualTree = heading } });
            var caption = new FrameworkElementFactory(typeof(TextBlock));
            caption.SetBinding(TextBlock.TextProperty, new Binding("Caption"));
            caption.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            list.ItemTemplate = new DataTemplate { VisualTree = caption };
            return list;
        }

        private string AddShortcutPresetRecording(ShortcutPresetDraft draft, string gesture, Func<ShortcutPresetItem, Data> itemSkill,
            int capacity)
        {
            if (draft.Items.Count >= capacity) return "В наборе уже " + capacity + " сочетаний.";
            var result = Request("shortcut-preset-inspect", "keys", gesture, "preset", draft.Source.S("id"), "title", draft.Title);
            if (!result.Exists || !string.IsNullOrEmpty(engine.Notice)) return "Не удалось записать сочетание. Попробуйте ещё раз.";
            string keys = result.S("keys", gesture);
            string id = "recorded/" + ++draft.RecordSequence, title = result.S("title");
            draft.Recorded.Add(id, keys);
            draft.Selected = new ShortcutPresetItem { Id = id, CustomTitle = string.IsNullOrEmpty(title) ? null : title };
            draft.Items.Add(draft.Selected);
            return "Добавлено · " + DisplayLabGesture(keys);
        }

        private FrameworkElement ShortcutPresetRecorder(Func<string, string> append, out Button record)
        {
            var panel = Stack();
            panel.Margin = new Thickness(0, 0, 0, 12);
            var capture = LibraryInput("Поле записи сочетаний", 250);
            capture.Text = "Нажмите сочетание…";
            capture.IsReadOnly = true;
            capture.Visibility = Visibility.Collapsed;
            AutomationProperties.SetAutomationId(capture, "ShortcutPresetCapture");
            var notice = LibraryNote("");
            AutomationProperties.SetLiveSetting(notice, AutomationLiveSetting.Polite);
            AutomationProperties.SetAutomationId(notice, "ShortcutPresetCaptureStatus");
            var held = new HashSet<string>();
            var chord = new List<string>();
            bool releasing = false;
            bool incomplete = false;
            Button start = null, done = null;
            Action stop = null;
            stop = delegate
            {
                held.Clear();
                chord.Clear();
                releasing = incomplete = false;
                if (cancelShortcutPresetCapture == stop) cancelShortcutPresetCapture = null;
                capture.Visibility = done.Visibility = Visibility.Collapsed;
                start.Visibility = Visibility.Visible;
            };
            start = PlumButton("Записать сочетания", delegate
            {
                cancelShortcutPresetCapture = stop;
                capture.Visibility = done.Visibility = Visibility.Visible;
                notice.Text = "Отпускайте все клавиши после каждого сочетания. Esc завершает запись.";
                if (capture.Focus()) start.Visibility = Visibility.Collapsed;
                else stop();
            });
            AutomationProperties.SetAutomationId(start, "ShortcutPresetRecordKeys");
            done = PlumButton("Закончить запись", delegate
            {
                stop();
                start.Focus();
            });
            done.Focusable = false;
            done.Visibility = Visibility.Collapsed;
            AutomationProperties.SetAutomationId(done, "ShortcutPresetStopCapture");
            capture.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                e.Handled = true;
                if (e.IsRepeat) return;
                Key key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Escape && held.Count == 0)
                {
                    stop();
                    start.Focus();
                    return;
                }
                string physical = PhysicalKey(key);
                bool reserved = key == Key.LWin || key == Key.RWin || key == Key.PrintScreen ||
                    key == Key.F4 && (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
                if (reserved || physical.Length == 0)
                {
                    incomplete = true;
                    notice.Text = "Введите системное сочетание через «Создать сочетание».";
                }
                if (held.Add(physical) && !releasing) chord.Add(physical);
            };
            capture.PreviewKeyUp += delegate(object sender, KeyEventArgs e)
            {
                e.Handled = true;
                Key key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (!held.Remove(PhysicalKey(key))) return;
                releasing = held.Count > 0;
                if (releasing) return;
                if (!incomplete && chord.Count > 0)
                    notice.Text = append(string.Join("+", chord.OrderBy(keyName => !IsModifier(keyName))));
                chord.Clear();
                incomplete = false;
            };
            capture.LostKeyboardFocus += delegate
            {
                if (cancelShortcutPresetCapture == stop) stop();
            };
            capture.Unloaded += delegate
            {
                if (cancelShortcutPresetCapture == stop) stop();
            };
            panel.Children.Add(start);
            panel.Children.Add(capture);
            panel.Children.Add(done);
            panel.Children.Add(notice);
            record = start;
            return panel;
        }

        private string ShortcutPresetActionTitle(Data skill)
        {
            string title = skill.S("title"), keys = skill.S("keys");
            return !skill.B("builtIn") && (title == keys || title == DisplayLabGesture(keys)) ? "" : title;
        }

        private FrameworkElement ShortcutPresetItemRow(ShortcutPresetItem item, Data skill, string[] frequencies, bool enabled,
            Func<bool> selected, Action edit, Action remove, out Action refresh)
        {
            string gesture = DisplayLabGesture(skill.S("keys"));
            string actionTitle = ShortcutPresetActionTitle(skill);
            string fallback = actionTitle.Length > 0 ? actionTitle : skill.S("title", gesture.Length > 0 ? gesture : item.Id);
            string title = item.CustomTitle ?? fallback;
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            var delete = PlumButton("×", remove);
            delete.Width = 28;
            delete.MinHeight = 28;
            delete.FontSize = 17;
            delete.Padding = new Thickness(0);
            delete.ToolTip = "Убрать из набора";
            AutomationProperties.SetName(delete, "Убрать «" + title + "» из набора");
            AutomationProperties.SetAutomationId(delete, "ShortcutPresetRemove-" + item.Id);
            delete.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(delete, Dock.Right);
            row.Children.Add(delete);
            var frequency = ShortcutPresetFrequency(item, title, frequencies);
            DockPanel.SetDock(frequency, Dock.Right);
            row.Children.Add(frequency);
            var open = ReferenceButton(edit, 5);
            open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            open.Padding = new Thickness(0, 4, 3, 4);
            open.Margin = new Thickness(0, 0, 5, 0);
            open.ToolTip = "Изменить название действия в этом наборе";
            AutomationProperties.SetAutomationId(open, "ShortcutPresetEditAction-" + item.Id);
            var labels = Stack();
            var name = ReferenceLabel("", 14, ReferenceText, true);
            name.TextWrapping = TextWrapping.Wrap;
            labels.Children.Add(name);
            var detail = LibraryNote(enabled ? gesture : gesture + (gesture.Length == 0 ? "" : "  ·  ") + "Сейчас недоступно");
            labels.Children.Add(detail);
            var icon = new ContentControl { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) };
            var labeled = new DockPanel();
            DockPanel.SetDock(icon, Dock.Left);
            labeled.Children.Add(icon);
            labeled.Children.Add(labels);
            open.Content = labeled;
            row.Children.Add(open);
            refresh = delegate
            {
                name.Text = item.CustomTitle ?? fallback;
                icon.Content = ReferenceIcon(ShortcutCategoryIcon(item.Category ?? skill.S("category", skill.S("group"))), 21, color: PlumAccent);
                detail.Visibility = detail.Text.Length > 0 && detail.Text != name.Text ? Visibility.Visible : Visibility.Collapsed;
                open.Background = selected() ? ShortcutPresetFill : Brushes.Transparent;
                AutomationProperties.SetName(open, "Изменить название «" + name.Text + "»");
                AutomationProperties.SetName(delete, "Убрать «" + name.Text + "» из набора");
            };
            refresh();
            return row;
        }

        private static FrameworkElement ShortcutPresetFrequency(ShortcutPresetItem item, string title, string[] captions)
        {
            var horizontal = new FrameworkElementFactory(typeof(UniformGrid));
            horizontal.SetValue(UniformGrid.RowsProperty, 1);
            horizontal.SetValue(UniformGrid.ColumnsProperty, captions.Length);
            var choices = new ListBox
            {
                Width = captions.Length * 30, Height = 28, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Padding = new Thickness(0), ItemsPanel = new ItemsPanelTemplate(horizontal), ItemContainerStyle = ShortcutFrequencyStyle()
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(choices, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(choices, ScrollBarVisibility.Disabled);
            AutomationProperties.SetName(choices, "Частота для «" + title + "»");
            AutomationProperties.SetAutomationId(choices, "ShortcutPresetWeight-" + item.Id);
            for (int position = 0; position < captions.Length; position++)
            {
                string weight = (position + 1).ToString();
                var segment = new ListBoxItem { Content = weight, ToolTip = captions[position] };
                AutomationProperties.SetHelpText(segment, captions[position]);
                AutomationProperties.SetAutomationId(segment, "ShortcutPresetFrequency-" + item.Id + "-" + weight);
                choices.Items.Add(segment);
            }
            choices.SelectedIndex = Math.Max(0, Math.Min(captions.Length - 1, item.Weight - 1));
            choices.SelectionChanged += delegate
            {
                if (choices.SelectedIndex >= 0) item.Weight = choices.SelectedIndex + 1;
            };
            var field = ArcadeCardPanel(choices, new Thickness(1), 7, ShortcutPresetFill, PlumEdge);
            field.VerticalAlignment = VerticalAlignment.Center;
            field.Margin = new Thickness(0, 0, 4, 0);
            return field;
        }

        private static Style ShortcutFrequencyStyle()
        {
            var frame = new FrameworkElementFactory(typeof(Border), "FrequencyCell");
            frame.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            frame.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            frame.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.ContentSourceProperty, "Content");
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            frame.AppendChild(content);
            var template = new ControlTemplate(typeof(ListBoxItem)) { VisualTree = frame };
            var selected = new Trigger { Property = Selector.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Border.BackgroundProperty,
                SystemParameters.HighContrast ? SystemColors.HighlightBrush : PlumAction, "FrequencyCell"));
            selected.Setters.Add(new Setter(Control.ForegroundProperty,
                SystemParameters.HighContrast ? SystemColors.HighlightTextBrush : PlumActionInk));
            template.Triggers.Add(selected);
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty,
                SystemParameters.HighContrast ? SystemColors.WindowTextBrush : PlumAccent, "FrequencyCell"));
            template.Triggers.Add(focus);
            var style = new Style(typeof(ListBoxItem));
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            style.Setters.Add(new Setter(Control.ForegroundProperty, ReferenceText));
            style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold));
            return style;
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
    }
}
