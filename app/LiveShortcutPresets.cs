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
        private const int ShortcutPresetCapacity = 60;
        private static readonly Brush ShortcutPresetFill = LivePalette.Paint("#301E2E", "#FCF2F7");
        private ShortcutPresetDraft shortcutPresetDraft;
        private Action cancelShortcutPresetCapture;
        private string lastShortcutPreset = "";
        private int lastShortcutPresetLength;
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
            public readonly Dictionary<string, string> Recorded = new Dictionary<string, string>();
            public int RecordSequence;
            public string Title;

            public ShortcutPresetDraft(Data preset)
            {
                Source = preset;
                Title = preset.S("title");
                Items = preset.Items("items").Select(item => new ShortcutPresetItem(item.S("id"), item.I("weight", 1))).ToList();
            }
        }

        private sealed class ShortcutPresetChoice
        {
            public string Group { get; private set; }
            public string Caption { get; private set; }
            public readonly string Id;

            public ShortcutPresetChoice(Data skill, string keys)
            {
                Id = skill.S("id");
                Group = skill.S("group", "Другие сочетания");
                Caption = skill.S("title") + (keys.Length > 0 ? "  ·  " + keys : "");
            }

            public override string ToString() { return Caption; }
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
            var heading = ReferenceLabel("Готовые тренировки", 20, ReferenceText, true);
            heading.Margin = new Thickness(0, 0, 0, 10);
            root.Children.Add(heading);
            root.Children.Add(ShortcutPresetGrid(presets.Where(preset => preset.B("builtin"))));
            var personal = presets.Where(preset => !preset.B("builtin")).ToArray();
            if (personal.Length > 0)
            {
                var title = ReferenceLabel("Свои наборы", 20, ReferenceText, true);
                title.Margin = new Thickness(0, 8, 0, 9);
                root.Children.Add(title);
                root.Children.Add(ShortcutPresetGrid(personal));
            }
            return root;
        }

        private static string ShortcutPresetIcon(string id)
        {
            switch (id)
            {
                case "editing": return "document";
                case "vscode": return "code-practice";
                case "browser": return "browser-tabs";
                case "desktop": return "window-stack";
                case "terminal": return "terminal";
                case "taskbar": return "taskbar";
                case "navigation": return "direction";
                case "digits": return "number-row";
                default: return "keys";
            }
        }

        private FrameworkElement ShortcutPresetGrid(IEnumerable<Data> presets)
        {
            var grid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, -9, 0) };
            grid.SizeChanged += delegate(object sender, SizeChangedEventArgs args)
            {
                if (args.WidthChanged) grid.Columns = args.NewSize.Width >= 840 ? 3 : args.NewSize.Width >= 520 ? 2 : 1;
            };
            foreach (var preset in presets)
            {
                string id = preset.S("id"), title = preset.S("title");
                var contents = Stack();
                var edit = PlumButton("Настроить", delegate { OpenShortcutPreset(preset); });
                edit.Content = ReferenceIcon("gear", 17, color: SystemParameters.HighContrast ? SystemColors.ControlTextBrush : PlumAccent);
                edit.Width = 32;
                edit.Padding = new Thickness(0);
                edit.Margin = new Thickness(8, 0, 0, 0);
                edit.VerticalAlignment = VerticalAlignment.Center;
                edit.ToolTip = "Настроить набор";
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
                var heading = new DockPanel { Height = 44 };
                DockPanel.SetDock(edit, Dock.Right);
                heading.Children.Add(edit);
                heading.Children.Add(ArcadeCardHeader(title, ShortcutPresetIcon(id), PlumAccent, trimTitle: true));
                contents.Children.Add(heading);

                var sample = preset.Items("items").Where(item => item.B("available"))
                    .Select(item => DisplayLabGesture(item.S("keys"))).Where(keys => keys.Length > 0).Take(3).ToArray();
                var preview = new Grid { Height = 53, Margin = new Thickness(0, 4, 0, 2) };
                if (sample.Length > 0)
                {
                    var keys = ArcadeGesture(sample[0], PlumAccent);
                    keys.HorizontalAlignment = HorizontalAlignment.Center;
                    keys.ToolTip = string.Join("   ·   ", sample);
                    preview.Children.Add(keys);
                }
                contents.Children.Add(preview);
                contents.Children.Add(ShortcutPresetRecord(preset));

                var start = PlumButton("Начать", delegate { StartShortcutPreset(id); }, true);
                start.HorizontalAlignment = HorizontalAlignment.Stretch;
                start.Margin = new Thickness(0, 7, 0, 0);
                start.IsEnabled = preset.I("count") > 0;
                AutomationProperties.SetName(start, "Начать тренировку «" + title + "»");
                AutomationProperties.SetAutomationId(start, "ShortcutPresetStart-" + id);
                contents.Children.Add(start);
                var card = ArcadeCardPanel(contents, fill: ShortcutPresetFill, edge: PlumEdge);
                if (preset.S("description").Length > 0) card.ToolTip = preset.S("description");
                card.Margin = new Thickness(0, 0, 9, 9);
                grid.Children.Add(card);
            }
            return grid;
        }

        private static FrameworkElement ShortcutPresetRecord(Data preset)
        {
            var record = preset.D("record");
            var row = new UniformGrid { Columns = 2, MinHeight = 24 };
            double seconds = record.N("seconds");
            string time = TimeSpan.FromSeconds(seconds).ToString(seconds < 3600 ? @"mm\:ss" : @"h\:mm\:ss");
            foreach (var metric in new[] {
                new[] { "practice", "Точность", record.Exists ? Format(record.N("accuracy")) + "%" : "—" },
                new[] { "clock", "Время", record.Exists ? time : "—" }
            })
            {
                var cell = Stack(true);
                cell.HorizontalAlignment = HorizontalAlignment.Center;
                cell.Children.Add(ReferenceIcon(metric[0], 14, new Thickness(0, 0, 5, 0), PlumAccent));
                var value = ReferenceLabel(metric[2], 13, ReferenceMuted, true);
                AutomationProperties.SetAutomationId(value, "ShortcutPresetRecord-" + metric[0] + "-" + preset.S("id"));
                AutomationProperties.SetName(value, metric[1] + " " + metric[2]);
                cell.Children.Add(value);
                cell.ToolTip = record.Exists ? metric[1] + " лучшей завершённой тренировки" : "Появится после завершённой тренировки";
                row.Children.Add(cell);
            }
            return row;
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
            count.Margin = new Thickness(0, 0, 0, 9);
            listCard.Children.Add(count);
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
            var save = PlumButton("Сохранить набор", delegate
            {
                var items = draft.Items.Select(item => new { id = item.Id, weight = item.Weight }).ToArray();
                var recorded = draft.Recorded.Select(item => new { id = item.Key, keys = item.Value }).ToArray();
                SaveShortcutPreset("shortcut-preset-save", "id", presetId, "title", draft.Title.Trim(), "items", items,
                    "recorded", recorded, "frequencyLevels", 3);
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

            Action redraw = null;
            Button record;
            tools.Children.Insert(1, ShortcutPresetRecorder(keys =>
            {
                string message = AddShortcutPresetRecording(draft, skills.Values, keys);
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
                    .ToArray();
                var grouped = new ListCollectionView(matches);
                grouped.GroupDescriptions.Add(new PropertyGroupDescription("Group"));
                available.ItemsSource = grouped;
                available.SelectedItem = matches.FirstOrDefault(choice => choice.Id == previous) ?? matches.FirstOrDefault();
                available.Visibility = matches.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                noMatches.Visibility = matches.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                record.IsEnabled = create.IsEnabled = draft.Items.Count < ShortcutPresetCapacity;
                add.ToolTip = create.ToolTip = record.ToolTip = create.IsEnabled ? null : "В наборе помещается до 60 сочетаний";
            };
            redraw = delegate
            {
                list.Children.Clear();
                count.Text = PresetCount(draft.Items.Count);
                if (draft.Items.Count == 0) list.Children.Add(LibraryNote("Запишите сочетание с клавиатуры или выберите его из библиотеки."));
                foreach (var item in draft.Items)
                {
                    Data skill;
                    bool enabled = skills.TryGetValue(item.Id, out skill) && !skill.B("hidden");
                    string recording;
                    if (draft.Recorded.TryGetValue(item.Id, out recording))
                    {
                        skill = new Data(new Dictionary<string, object> { { "title", DisplayLabGesture(recording) } });
                        enabled = true;
                    }
                    else if (skill == null) previousItems.TryGetValue(item.Id, out skill);
                    list.Children.Add(ShortcutPresetItemRow(item, skill ?? Data.Empty, enabled, delegate
                    {
                        draft.Recorded.Remove(item.Id);
                        draft.Items.Remove(item);
                        redraw();
                        search.Focus();
                    }));
                }
                filter();
            };
            available.SelectionChanged += delegate
            {
                add.IsEnabled = available.SelectedItem != null && draft.Items.Count < ShortcutPresetCapacity;
            };
            add.Click += delegate
            {
                var choice = available.SelectedItem as ShortcutPresetChoice;
                if (choice == null || draft.Items.Count >= ShortcutPresetCapacity || draft.Items.Any(item => item.Id == choice.Id)) return;
                draft.Items.Add(new ShortcutPresetItem(choice.Id, 1));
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
            left.VerticalAlignment = right.VerticalAlignment = VerticalAlignment.Top;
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

        private string AddShortcutPresetRecording(ShortcutPresetDraft draft, IEnumerable<Data> skills, string gesture)
        {
            if (draft.Items.Count >= ShortcutPresetCapacity) return "В наборе уже 60 сочетаний.";
            var result = Request("inspect", "keys", gesture, "fingers", "");
            if (!result.Exists || !string.IsNullOrEmpty(engine.Notice)) return "Не удалось записать сочетание. Попробуйте ещё раз.";
            string keys = result.S("keys", gesture);
            Data existing = skills.FirstOrDefault(skill => !skill.B("hidden") && skill.S("keys") == keys);
            string id = existing == null ? "" : existing.S("id");
            if (draft.Recorded.ContainsValue(keys) || id.Length > 0 && draft.Items.Any(item => item.Id == id))
                return DisplayLabGesture(keys) + " уже в наборе.";
            if (id.Length == 0)
            {
                id = "recorded/" + ++draft.RecordSequence;
                draft.Recorded.Add(id, keys);
            }
            draft.Items.Add(new ShortcutPresetItem(id, 1));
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

        private FrameworkElement ShortcutPresetItemRow(ShortcutPresetItem item, Data skill, bool enabled, Action remove)
        {
            string title = skill.S("title", item.Id);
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
            var frequency = ShortcutPresetFrequency(item, title);
            DockPanel.SetDock(frequency, Dock.Right);
            row.Children.Add(frequency);
            var labels = Stack();
            labels.Margin = new Thickness(0, 4, 5, 4);
            var name = ReferenceLabel(title, 14, ReferenceText, true);
            name.TextWrapping = TextWrapping.Wrap;
            labels.Children.Add(name);
            string keys = DisplayLabGesture(skill.S("keys"));
            string detail = enabled ? keys : keys + (keys.Length == 0 ? "" : "  ·  ") + "Сейчас недоступно";
            if (detail.Length > 0 && detail != title) labels.Children.Add(LibraryNote(detail));
            row.Children.Add(labels);
            return row;
        }

        private static FrameworkElement ShortcutPresetFrequency(ShortcutPresetItem item, string title)
        {
            var horizontal = new FrameworkElementFactory(typeof(UniformGrid));
            horizontal.SetValue(UniformGrid.RowsProperty, 1);
            horizontal.SetValue(UniformGrid.ColumnsProperty, 3);
            var choices = new ListBox
            {
                Width = 90, Height = 28, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Padding = new Thickness(0), ItemsPanel = new ItemsPanelTemplate(horizontal), ItemContainerStyle = ShortcutFrequencyStyle()
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(choices, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(choices, ScrollBarVisibility.Disabled);
            AutomationProperties.SetName(choices, "Частота для «" + title + "»");
            AutomationProperties.SetAutomationId(choices, "ShortcutPresetWeight-" + item.Id);
            var captions = new[] { "Редко", "Часто", "Очень часто" };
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

        private void StartShortcutPreset(string id, int previousLength = 0)
        {
            if ((active && practicePause == null) || !EnsureMenuEngine()) return;
            var answer = Request("shortcut-start", "preset", id, "fixedLength", true, "limit", previousLength);
            if (!answer.Exists) return;
            lastShortcutPreset = id;
            lastShortcutPresetLength = answer.I("limit");
            page = HotkeysPage;
            practiceCatalog = HotkeysPage;
            StartSession(answer);
        }
    }
}
