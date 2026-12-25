using System;
using System.Collections.Generic;
using System.Globalization;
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
        private static readonly string[] EditorFingerNames =
        {
            "Авто", "Левый мизинец", "Левый безымянный", "Левый средний", "Левый указательный",
            "Правый указательный", "Правый средний", "Правый безымянный", "Правый мизинец",
            "Левый большой", "Правый большой"
        };

        private string editorSection = "Сочетания", editorShortcutId = "", editorSetId = "";
        private string editorNotice = "";

        private FrameworkElement BuildEditor()
        {
            bool forPreset = CreatingShortcutForPreset;
            var page = LibraryPage(forPreset ? "Новое сочетание" : editorSection == "Сочетания" ? "Редактор сочетаний" : "Редактор",
                forPreset ? "Запишите сочетание или введите клавиши вручную." : "Соберите свою коллекцию упражнений для клавиатуры.");
            page.MaxWidth = 1360;
            var tabs = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 13) };
            if (shortcutEditorSource)
            {
                var back = PlumButton(forPreset ? "← В набор" : "← К сочетаниям", delegate { ShowPage(HotkeysPage); });
                AutomationProperties.SetAutomationId(back, "ShortcutEditorBack");
                tabs.Children.Add(back);
            }
            if (forPreset)
            {
                page.Children.Add(tabs);
                page.Children.Add(BuildShortcutEditor(forPreset: true));
                return LibraryViewport(page);
            }
            foreach (string section in new[] { "Сочетания", "Тексты и символы", "Раскладка Windows" })
            {
                string choice = section;
                var tab = ActionButton(choice, delegate
                {
                    editorSection = choice;
                    editorNotice = "";
                    ShowPage("Редактор");
                }, choice == editorSection);
                if (choice == "Тексты и символы") AutomationProperties.SetAutomationId(tab, "EditorTextSets");
                tabs.Children.Add(tab);
            }
            page.Children.Add(tabs);
            if (editorSection == "Тексты и символы") page.Children.Add(BuildTextSetEditor());
            else if (editorSection == "Раскладка Windows") page.Children.Add(BuildLayoutEditor());
            else page.Children.Add(BuildShortcutEditor());
            return LibraryViewport(page);
        }

        private FrameworkElement EditorWorkspace(string heading, ComboBox selector, FrameworkElement form, bool shortcuts = false)
        {
            var rail = Stack();
            rail.Children.Add(ReferenceLabel(heading, 20, ReferenceText, true));
            var compact = LibraryField("Выбрать", selector);
            rail.Children.Add(compact);
            var libraryList = Stack();
            var search = LibraryInput("Поиск в библиотеке", 120);
            libraryList.Children.Add(LibraryField("Найти упражнение", search));
            var add = ActionButton(selector.Items[0].ToString(), delegate
            {
                search.Clear();
                selector.SelectedIndex = 0;
                form.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            });
            add.Margin = new Thickness(0, 10, 0, 7);
            libraryList.Children.Add(add);
            var list = new ListBox { Background = Night, Foreground = Ink, BorderThickness = new Thickness(0),
                Height = 246, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetAutomationId(list, "EditorMaterials");
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            list.ItemContainerStyle = LiveChoiceStyle(typeof(ListBoxItem));
            var blank = LibraryNote("");
            libraryList.Children.Add(list);
            libraryList.Children.Add(blank);
            rail.Children.Add(libraryList);
            var choices = selector.Items.Cast<object>().Skip(1)
                .Select((item, index) => new Option((index + 1).ToString(CultureInfo.InvariantCulture), item.ToString())).ToArray();
            Action refresh = delegate
            {
                var filtered = choices.Where(item => item.Caption.IndexOf(search.Text.Trim(),
                    StringComparison.CurrentCultureIgnoreCase) >= 0).ToArray();
                list.ItemsSource = filtered;
                list.SelectedItem = choices.ElementAtOrDefault(selector.SelectedIndex - 1);
                list.Visibility = filtered.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                blank.Text = choices.Length == 0 ? "Сохранённые материалы появятся здесь." : "Совпадений нет.";
                blank.Visibility = filtered.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            };
            search.TextChanged += delegate { refresh(); };
            list.SelectionChanged += delegate
            {
                var item = list.SelectedItem as Option;
                if (item != null) selector.SelectedIndex = int.Parse(item.Value, CultureInfo.InvariantCulture);
            };
            selector.SelectionChanged += delegate { list.SelectedItem = choices.ElementAtOrDefault(selector.SelectedIndex - 1); };
            refresh();
            var workspace = ResponsiveColumns(LibraryCard(rail, shortcuts), form, 850, 340);
            compact.Visibility = Visibility.Visible;
            libraryList.Visibility = Visibility.Visible;
            workspace.SizeChanged += delegate(object sender, SizeChangedEventArgs e)
            {
                if (!e.WidthChanged) return;
                bool wide = e.NewSize.Width >= 850;
                compact.Visibility = wide ? Visibility.Collapsed : Visibility.Visible;
                libraryList.Visibility = Visibility.Visible;
                list.Height = wide ? Math.Max(240, Math.Min(480, ActualHeight - 290)) : 160;
            };
            return workspace;
        }

        private FrameworkElement BuildShortcutEditor(bool forPreset = false)
        {
            var panel = Stack();
            var items = library.Items("skills").ToArray();
            var selector = LibraryCombo("Сочетание", new[] { "Новое сочетание" }.Concat(items.Select(item =>
            {
                var skill = item.D("skill");
                return skill.S("group") + "  ·  " + skill.S("title") + (skill.B("hidden") ? "  ·  скрыто" : "");
            })));

            var form = Stack();
            panel.Children.Add(ReferenceLabel("Сочетание", 21, ReferenceText, true));
            form.Margin = new Thickness(0, 7, 0, 0);
            panel.Children.Add(form);
            var title = LibraryInput("Название сочетания", 80);
            var group = LibraryInput("Группа сочетания", 50);
            var keys = LibraryInput("Клавиши сочетания", 250);
            var categories = LibraryCombo("Категория", new[] { "Своя категория", "VS Code", "Chrome", "Windows", "Терминал", "Общие" });
            categories.SelectedIndex = 0;
            categories.SelectionChanged += delegate { if (categories.SelectedIndex > 0) group.Text = (string)categories.SelectedItem; };
            AutomationProperties.SetAutomationId(title, "ShortcutEditorTitle");
            AutomationProperties.SetAutomationId(group, "ShortcutEditorGroup");
            AutomationProperties.SetAutomationId(keys, "ShortcutEditorKeys");
            form.Children.Add(LibraryPair(LibraryField("Название действия (обязательно)", title),
                LibraryField("Категория / своя группа", group)));
            form.Children.Add(LibraryField("Выберите категорию", categories));
            CollectionField(form, "Клавиши");
            form.Children.Add(keys);
            form.Children.Add(LibraryNote("Например, RCtrl+Shift+V или Ctrl+T → Ctrl+W."));
            var commandRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            form.Children.Add(commandRow);
            var fingers = new WrapPanel { Margin = new Thickness(0, 0, 0, 9) };
            form.Children.Add(fingers);
            var notice = Label(editorNotice, 12, Accent);
            form.Children.Add(notice);
            var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            form.Children.Add(actions);
            var assignments = new Dictionary<string, ComboBox>(StringComparer.Ordinal);
            var recorded = new List<string>();
            var held = new HashSet<string>();
            bool recording = false;
            string inspectedKeys = "";
            Func<string> assignmentsText = delegate
            {
                return string.Join("\n", assignments.Where(pair => pair.Value.SelectedIndex > 0)
                    .Select(pair => pair.Key + "=" + (pair.Value.SelectedIndex - 1).ToString(CultureInfo.InvariantCulture)));
            };
            Action<string> loadFingers = delegate(string source)
            {
                assignments.Clear();
                fingers.Children.Clear();
                inspectedKeys = "";
                if (string.IsNullOrWhiteSpace(keys.Text)) return;
                var inspected = Request("inspect", "keys", keys.Text, "fingers", source);
                if (!inspected.Exists) return;
                inspectedKeys = keys.Text;
                foreach (var choice in inspected.Items("choices"))
                {
                    string key = choice.S("key");
                    var picker = LibraryCombo("Палец для " + EditorPhysicalLabel(key), EditorFingerNames);
                    picker.Width = 154;
                    picker.SelectedIndex = choice.B("custom") ? Math.Max(0, Math.Min(EditorFingerNames.Length - 1, choice.I("finger") + 1)) : 0;
                    var field = LibraryField(EditorPhysicalLabel(key), picker);
                    field.Margin = new Thickness(0, 0, 9, 0);
                    assignments[key] = picker;
                    fingers.Children.Add(field);
                }
            };
            var recordButton = PlumButton("Записать нажатием", delegate
            {
                recording = true;
                recorded.Clear();
                held.Clear();
                notice.Text = "Нажмите сочетание и отпустите все клавиши. Win, PrtSc и Alt+F4 введите вручную.";
            });
            commandRow.Children.Add(recordButton);
            commandRow.Children.Add(PlumButton("Настроить пальцы", delegate
            {
                loadFingers(inspectedKeys == keys.Text ? assignmentsText() : "");
                if (assignments.Count > 0) assignments.First().Value.Focus();
            }));
            recordButton.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (!recording) return;
                Key key = e.Key == Key.System ? e.SystemKey : e.Key;
                e.Handled = true;
                string canonical = PhysicalKey(key);
                bool reserved = key == Key.LWin || key == Key.RWin || key == Key.PrintScreen ||
                    (key == Key.F4 && (Keyboard.Modifiers & ModifierKeys.Alt) != 0);
                if (key == Key.Escape || reserved || string.IsNullOrEmpty(canonical))
                {
                    recording = false;
                    held.Clear();
                    // Keep the initiating button from starting a new recording on this key release.
                    keys.Focus();
                    notice.Text = reserved ? "Введите системное сочетание вручную." : "Запись отменена.";
                    return;
                }
                if (!e.IsRepeat && held.Add(canonical)) recorded.Add(canonical);
            };
            recordButton.PreviewKeyUp += delegate(object sender, KeyEventArgs e)
            {
                if (!recording) return;
                e.Handled = true;
                Key key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (!held.Remove(PhysicalKey(key)) || held.Count != 0) return;
                recording = false;
                string gesture = string.Join("+", recorded);
                var result = Request("inspect", "keys", gesture, "fingers", "");
                if (!result.Exists)
                {
                    notice.Text = "Запишите сочетание заново или введите клавиши текстом.";
                    return;
                }
                keys.Text = result.S("keys", gesture);
                keys.Focus();
                loadFingers("");
                notice.Text = "Сочетание записано.";
            };
            recordButton.LostKeyboardFocus += delegate
            {
                if (!recording) return;
                recording = false;
                held.Clear();
                notice.Text = "Запись отменена.";
            };

            Action<int, bool> load = null;
            load = delegate(int index, bool copy)
            {
                recording = false;
                Data item = index > 0 && index <= items.Length ? items[index - 1] : library.D("__empty");
                Data skill = item.D("skill");
                string id = skill.S("id");
                editorShortcutId = id;
                title.Text = skill.S("title");
                group.Text = !skill.Exists && !forPreset && shortcutEditorSource && selectedGroup.Length > 0 && selectedGroup != AllShortcutGroups ? selectedGroup :
                    !skill.Exists || copy ? "Мои сочетания" : skill.S("group");
                keys.Text = skill.S("keys");
                bool editable = !skill.Exists || copy || item.B("editable");
                title.IsReadOnly = group.IsReadOnly = keys.IsReadOnly = !editable;
                categories.IsEnabled = editable;
                categories.SelectedIndex = 0;
                commandRow.IsEnabled = editable;
                fingers.IsEnabled = editable;
                loadFingers(skill.S("fingers"));
                actions.Children.Clear();
                notice.Text = editorNotice;
                if (!editable && notice.Text.Length == 0)
                    notice.Text = "Встроенные сочетания можно скрыть или сохранить как личную копию.";
                if (!editable && !forPreset && skill.B("canRecall"))
                {
                    title.IsReadOnly = false;
                    if (editorNotice.Length == 0)
                        notice.Text = "Измените название действия. Сочетание останется прежним.";
                    Action<bool> rename = reset => {
                        var changed = Request("shortcut-title", "id", id, "title", title.Text, "reset", reset);
                        UpdateEditor(changed, reset ? "Исходное название восстановлено." : "Название сохранено.");
                    };
                    var saveTitle = PlumButton("Сохранить название", delegate { rename(false); }, true);
                    AutomationProperties.SetAutomationId(saveTitle, "ShortcutTitleSave");
                    actions.Children.Add(saveTitle);
                    if (skill.B("renamed"))
                    {
                        var restore = PlumButton("Вернуть исходное", delegate { rename(true); });
                        AutomationProperties.SetAutomationId(restore, "ShortcutTitleReset");
                        actions.Children.Add(restore);
                    }
                }
                if (editable)
                {
                    var save = PlumButton(forPreset ? "Создать и добавить" : "Сохранить сочетание", delegate
                    {
                        var changed = Request("shortcut-save", "id", copy ? "" : id, "title", title.Text,
                            "presetCommand", forPreset, "group", group.Text, "keys", keys.Text,
                            "fingers", inspectedKeys == keys.Text ? assignmentsText() : "");
                        if (!changed.Exists || !String.IsNullOrEmpty(engine.Notice)) return;
                        editorShortcutId = changed.S("selectedId", id);
                        if (forPreset)
                        {
                            if (editorShortcutId.Length == 0) return;
                            string commandTitle = title.Text.Trim();
                            shortcutPresetDraft.Selected = new ShortcutPresetItem
                            {
                                Id = editorShortcutId,
                                CustomTitle = commandTitle.Length > 0 ? commandTitle : null,
                                Category = group.Text.Trim()
                            };
                            shortcutPresetDraft.Items.Add(shortcutPresetDraft.Selected);
                            UpdateShortcutCatalog(changed);
                        }
                        else if (shortcutEditorSource)
                        {
                            selectedGroup = group.Text.Trim();
                            selectedSkill = editorShortcutId;
                            UpdateShortcutCatalog(changed);
                        }
                        else UpdateEditor(changed, "Изменения сохранены.");
                    }, true);
                    AutomationProperties.SetAutomationId(save, "ShortcutEditorSave");
                    actions.Children.Add(save);
                }
                if (id.Length > 0 && !copy)
                {
                    bool hidden = skill.B("hidden");
                    actions.Children.Add(PlumButton(hidden ? "Показать" : "Скрыть", delegate
                    {
                        var changed = Request("shortcut-hide", "id", id, "hide", !hidden);
                        UpdateEditor(changed, hidden ? "Сочетание снова видно в занятиях." : "Сочетание скрыто.");
                    }));
                    if (editable)
                        actions.Children.Add(PlumButton("Удалить", delegate
                        {
                            if (!ConfirmRemoval("Удалить сочетание «" + skill.S("title") + "»?")) return;
                            var changed = Request("shortcut-delete", "id", id);
                            if (changed.Exists) editorShortcutId = "";
                            UpdateEditor(changed, "Сочетание удалено.");
                        }));
                    else if (keys.Text.Length > 0)
                        actions.Children.Add(PlumButton("Сделать личную копию", delegate
                        {
                            load(selector.SelectedIndex, true);
                            title.Focus();
                        }));
                }
            };
            selector.SelectedIndex = 1 + Array.FindIndex(items, item => item.D("skill").S("id") == editorShortcutId);
            selector.SelectionChanged += delegate { editorNotice = ""; load(selector.SelectedIndex, false); };
            load(selector.SelectedIndex, false);
            if (forPreset)
            {
                title.Loaded += delegate { title.Focus(); };
                return LibraryCard(panel, true);
            }
            var wrapper = Stack();
            wrapper.Children.Add(LibraryCard(panel, true));
            var previous = library.D("typing").Items("oldShortcuts").ToArray();
            if (previous.Length > 0)
            {
                var imports = Stack();
                CollectionField(imports, "Ранее сохранённые наборы");
                foreach (var item in previous)
                {
                    string id = item.S("id");
                    imports.Children.Add(PlumButton("Импортировать «" + item.S("title") + "»", delegate
                    {
                        var changed = Request("shortcut-import", "id", id);
                        if (!changed.Exists) return;
                        editorShortcutId = NewLibraryId(changed.Items("skills").Select(i => i.D("skill")), items.Select(i => i.D("skill")));
                        UpdateEditor(changed, "Набор добавлен в Live.");
                    }));
                }
                wrapper.Children.Add(LibraryCard(imports, true));
            }
            return EditorWorkspace("Библиотека сочетаний", selector, wrapper, true);
        }

        private FrameworkElement BuildTextSetEditor()
        {
            var panel = Stack();
            var items = library.D("typing").Items("sets").ToArray();
            panel.Children.Add(ReferenceLabel("Текст для печати", 21, ReferenceText, true));
            var selector = LibraryCombo("Набор", new[] { "Новый набор" }.Concat(items.Select(set => set.S("title"))));
            AutomationProperties.SetAutomationId(selector, "EditorSetSelect");
            var title = LibraryInput("Название набора печати", 70);
            var kind = LibraryCombo("Тип набора", new[] { "Текст или код", "Символы" });
            panel.Children.Add(LibraryPair(LibraryField("Название", title), LibraryField("Тип", kind)));
            var body = LibraryInput("Содержимое набора", 12000);
            body.Height = 185;
            body.AcceptsReturn = true;
            body.TextWrapping = TextWrapping.Wrap;
            body.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            body.FontFamily = new FontFamily("Cascadia Mono, Consolas");
            body.VerticalContentAlignment = VerticalAlignment.Top;
            panel.Children.Add(LibraryField("Содержимое", body));
            panel.Children.Add(LibraryNote("Пустая строка разделяет фрагменты. Для символов используйте одну группу на строку."));
            var notice = Label(editorNotice, 12, Accent);
            panel.Children.Add(notice);
            var actions = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) };
            panel.Children.Add(actions);
            Action<int> load = delegate(int index)
            {
                Data item = index > 0 && index <= items.Length ? items[index - 1] : library.D("__empty");
                string id = item.S("id");
                string raw = id.StartsWith("set:", StringComparison.Ordinal) ? id.Substring(4) : id;
                editorSetId = id;
                title.Text = item.S("title");
                body.Text = item.S("content");
                kind.SelectedIndex = item.S("kind") == "Symbols" ? 1 : 0;
                notice.Text = editorNotice;
                actions.Children.Clear();
                actions.Children.Add(ActionButton("Сохранить набор", delegate
                {
                    var changed = Request("typing-save-set", "id", raw, "title", title.Text,
                        "symbols", kind.SelectedIndex == 1, "content", body.Text);
                    if (!changed.Exists) return;
                    editorSetId = id.Length == 0 ? NewLibraryId(changed.D("typing").Items("sets"), items) : id;
                    UpdateEditor(changed, "Набор сохранён.");
                }, true));
                if (id.Length > 0)
                {
                    var launch = ActionButton("Тренировать", delegate { OpenTypingSet(id); });
                    AutomationProperties.SetAutomationId(launch, "TypingSetLaunch-" + id);
                    actions.Children.Add(launch);
                    var trueType = ActionButton("True Type", delegate { OpenTypingSet(id, true); });
                    trueType.ToolTip = "Печатайте дальше после ошибки. Исправляйте символы клавишей Backspace.";
                    AutomationProperties.SetAutomationId(trueType, "TypingSetTrueType-" + id);
                    AutomationProperties.SetHelpText(trueType, (string)trueType.ToolTip);
                    actions.Children.Add(trueType);
                    actions.Children.Add(ActionButton("Удалить", delegate
                    {
                        if (!ConfirmRemoval("Удалить набор «" + item.S("title") + "»?")) return;
                        var changed = Request("typing-delete-set", "id", raw);
                        if (changed.Exists) editorSetId = "";
                        UpdateEditor(changed, "Набор удалён.");
                    }));
                }
            };
            selector.SelectedIndex = 1 + Array.FindIndex(items, item => item.S("id") == editorSetId);
            selector.SelectionChanged += delegate { editorNotice = ""; load(selector.SelectedIndex); };
            load(selector.SelectedIndex);
            return EditorWorkspace("Мои материалы", selector, LibraryCard(panel));
        }

        private FrameworkElement BuildLayoutEditor()
        {
            var panel = Stack();
            var forward = LibraryInput("Смена раскладки вперёд", 60);
            var backward = LibraryInput("Смена раскладки назад", 60);
            forward.Text = library.S("forward", "Super+Space").Replace("Super", "Win");
            backward.Text = library.S("backward", "Super+Space").Replace("Super", "Win");
            panel.Children.Add(LibraryPair(LibraryField("Следующая раскладка", forward),
                LibraryField("Предыдущая раскладка", backward)));
            panel.Children.Add(LibraryNote("Введите сочетания из настроек Windows, например Win+Space или Alt+Shift. Live проверит смену раскладки по фактическому вводу."));
            var notice = Label(editorNotice, 12, Accent);
            panel.Children.Add(notice);
            var actions = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) };
            actions.Children.Add(ActionButton("Сохранить подсказки", delegate
            {
                var changed = Request("settings", "forward", forward.Text, "backward", backward.Text);
                UpdateEditor(changed, "Подсказки сохранены.");
            }, true));
            panel.Children.Add(actions);
            return LibraryCard(panel);
        }

        private bool ConfirmRemoval(string prompt)
        {
            return ShowStudioDialog(prompt, "", "Удалить", true);
        }

        private void UpdateEditor(Data changed, string notice)
        {
            if (!changed.Exists) return;
            library = changed;
            editorNotice = notice;
            ShowPage("Редактор");
        }

        private static string NewLibraryId(IEnumerable<Data> current, IEnumerable<Data> previous)
        {
            var known = new HashSet<string>(previous.Select(item => item.S("id")), StringComparer.Ordinal);
            return current.Select(item => item.S("id")).FirstOrDefault(id => !known.Contains(id)) ?? "";
        }

        private StackPanel LibraryPage(string title, string subtitle)
        {
            var page = Stack();
            page.MaxWidth = 1000;
            page.Margin = new Thickness(24, 16, 24, 22);
            page.Children.Add(TerminalHeading(title));
            var note = Label(subtitle, 13, Dim);
            note.TextAlignment = TextAlignment.Center;
            note.Margin = new Thickness(0, 3, 0, 16);
            page.Children.Add(note);
            return page;
        }

        private FrameworkElement LibraryViewport(FrameworkElement child)
        {
            var viewer = new ScrollViewer
            {
                Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false
            };
            ApplyLiveScrollStyle(viewer);
            return viewer;
        }

        private Border LibraryCard(UIElement child, bool shortcuts = false)
        {
            var card = ArcadeCardPanel(child, fill: shortcuts ? PlumPanel : null, edge: shortcuts ? PlumEdge : null);
            card.Margin = new Thickness(0, 0, 0, 10);
            return card;
        }

        private static Grid LibraryPair(FrameworkElement left, FrameworkElement right)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.Children.Add(left); row.Children.Add(right);
            Action<bool> arrange = delegate(bool wide)
            {
                row.ColumnDefinitions[1].Width = new GridLength(wide ? 12 : 0);
                row.ColumnDefinitions[2].Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
                Grid.SetColumnSpan(left, wide ? 1 : 3);
                Grid.SetColumn(right, wide ? 2 : 0);
                Grid.SetColumnSpan(right, wide ? 1 : 3);
                Grid.SetRow(right, wide ? 0 : 1);
            };
            arrange(false);
            row.SizeChanged += delegate { arrange(row.ActualWidth >= 480); };
            return row;
        }

        private FrameworkElement LibraryField(string caption, FrameworkElement control)
        {
            var group = Stack();
            CollectionField(group, caption);
            group.Children.Add(control);
            return group;
        }

        private void CollectionField(Panel group, string caption)
        {
            var label = Label(caption, 12, Dim, true);
            label.Margin = new Thickness(0, 8, 0, 4);
            group.Children.Add(label);
        }

        private TextBlock LibraryNote(string message)
        {
            var label = Label(message, 12, Dim);
            label.TextWrapping = TextWrapping.Wrap;
            label.Margin = new Thickness(0, 5, 0, 3);
            return label;
        }

        private TextBox LibraryInput(string name, int maximum)
        {
            var field = new TextBox
            {
                MaxLength = maximum, Foreground = Ink, CaretBrush = Ink, Background = ReferenceField,
                SelectionBrush = ReferencePrimary, SelectionOpacity = 1, BorderBrush = Edge, BorderThickness = new Thickness(1), Padding = new Thickness(9, 5, 9, 5),
                FontSize = 14, MinHeight = 32, VerticalContentAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(field, name);
            return field;
        }

        private ComboBox LibraryCombo(string name, IEnumerable<string> values)
        {
            var combo = new ComboBox
            {
                ItemsSource = values.ToArray(), MinHeight = 32, Padding = new Thickness(9, 0, 9, 0),
                Foreground = Ink, FontSize = 14, Background = Background, BorderBrush = Edge,
                MaxDropDownHeight = 320, VerticalContentAlignment = VerticalAlignment.Center, IsTextSearchEnabled = true
            };
            combo.ItemContainerStyle = LiveSelectItemStyle();
            combo.Template = LiveSelectTemplate();
            AutomationProperties.SetName(combo, name);
            return combo;
        }

        private static string EditorPhysicalLabel(string key)
        {
            switch (key)
            {
                case "LCtrl": return "Левый Ctrl";
                case "RCtrl": return "Правый Ctrl";
                case "LShift": return "Левый Shift";
                case "RShift": return "Правый Shift";
                case "LAlt": return "Левый Alt";
                case "RAlt": return "Правый Alt";
                case "LSuper": return "Левый Win";
                case "RSuper": return "Правый Win";
                case "Print": return "PrtSc";
                case "Space": return "Пробел";
                default: return key;
            }
        }

    }
}
