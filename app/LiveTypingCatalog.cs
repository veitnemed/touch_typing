using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private string TypingCourseLayout()
        {
            if (typingCourseLanguage != "RU" && typingCourseLanguage != "EN") typingCourseLanguage = CurrentLayout();
            return typingCourseLanguage;
        }

        private void ApplyStudioTheme()
        {
            bool locked = active && !labActive && page == TypingPage;
            if (locked && state.S("expectedKind") == "command") typingAttemptLanguage = "EN";
            if (locked && state.S("expectedKind") != "command")
            {
                string target = state.S("trueTypeTarget");
                if (target.Length == 0) target = state.S("expected");
                if (target.Length != 1 && state.S("trueTypeTarget").Length == 0) target = state.S("after");
                if (target.Length > 0)
                {
                    var script = CodeText.Language(target[0]);
                    if (script == Layout.Russian) typingAttemptLanguage = "RU";
                    else if (script == Layout.English) typingAttemptLanguage = "EN";
                }
            }
            string language = locked ? typingAttemptLanguage ?? TypingCourseLayout() : null;
            bool light = locked && language == "RU";
            bool changed = LivePalette.IsLight != light;
            if (changed && themeSurface != null && WindowState != WindowState.Minimized)
            {
                if (TypingVisualEffectsEnabled) themeTransition.FadeFrom(themeSurface, Background);
                else themeTransition.Cancel();
            }
            LivePalette.SetLight(light);
            ApplyReferenceAppearance();
            AutomationProperties.SetItemStatus(this, locked ? "Печать · " + language + (light ? " · светлая тема" : " · тёмная тема") : "");
            if (!changed) return;
            if (keyboard != null) keyboard.InvalidateVisual();
            if (tape != null) tape.InvalidateVisual();
            if (labDesktop != null) labDesktop.InvalidateVisual();
        }

        private FrameworkElement BuildTypingCatalog(Data[] course, Dictionary<string, Option> options,
            Option[] freeOptions, FrameworkElement practiceOptions)
        {
            TypingCourseLayout();

            var catalog = Stack();
            var sections = new UniformGrid { Rows = 1, HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center };
            var languages = new UniformGrid { Rows = 1 };
            var content = Stack();
            var buttons = new Dictionary<string, Button>();
            var languageButtons = new Dictionary<string, Button>();
            var title = TerminalHeading(TypingPage);
            catalog.Children.Add(title);
            var filters = Stack();
            filters.HorizontalAlignment = HorizontalAlignment.Center;
            var sectionGroup = FilterGroup(sections);
            var languageGroup = FilterGroup(languages);
            sectionGroup.CornerRadius = new CornerRadius(14);
            sectionGroup.HorizontalAlignment = languageGroup.HorizontalAlignment = HorizontalAlignment.Center;
            languageGroup.Margin = new Thickness(0, 7, 0, 0);
            languageGroup.CornerRadius = new CornerRadius(19);
            AutomationProperties.SetName(languageGroup, "Раскладка курса печати");
            filters.Children.Add(sectionGroup);
            filters.Children.Add(languageGroup);
            catalog.Children.Add(new Border { Child = filters, BorderBrush = ReferenceEdge,
                BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 10) });
            catalog.Children.Add(practiceOptions);
            catalog.Children.Add(content);

            Action show = delegate
            {
                typingRows.Clear();
                content.Children.Clear();
                string section = typingCatalogSection;
                languageGroup.Visibility = section == "lessons" ? Visibility.Visible : Visibility.Collapsed;
                practiceOptions.Visibility = section == "exams" ? Visibility.Collapsed : Visibility.Visible;
                foreach (var pair in buttons) SetTypingTabState(pair.Value, pair.Key == section);
                foreach (var pair in languageButtons) SetTypingLanguageState(pair.Value, pair.Key == typingCourseLanguage);

                if (section == "exams")
                {
                    beginControl = null;
                    content.Children.Add(BuildTypingExamCatalog());
                    ApplyStudioTheme();
                    return;
                }
                if (section == "free")
                {
                    var groups = freeOptions.GroupBy(option => TypingPracticeGroup(option.Value))
                        .OrderBy(group => group.Key).ToArray();
                    string[] titles = { "Тексты и раскладки", "Числа и символы", "Код и свои тексты", "Текст и горячие клавиши" };
                    foreach (var group in groups)
                    {
                        content.Children.Add(TypingSectionHeading(titles[group.Key]));
                        content.Children.Add(BuildTypingGrid(group.OrderBy(option => option.Value == "Bilingual" ? 0 : 1)));
                    }
                    if (!freeOptions.Contains(typingSelect.SelectedItem))
                        typingSelect.SelectedItem = freeOptions.FirstOrDefault();
                    RefreshSelectedCourseCard();
                    ApplyStudioTheme();
                    return;
                }

                var lessons = course.Where(item => item.S("language") == typingCourseLanguage).ToArray();
                foreach (var group in lessons.GroupBy(item => item.S("group")))
                {
                    var heading = TypingSectionHeading(group.First().S("groupTitle"));
                    AutomationProperties.SetAutomationId(heading, "TypingGroup-" + group.Key);
                    content.Children.Add(heading);
                    var grid = new Grid();
                    foreach (var lesson in group) grid.Children.Add(BuildCourseCard(lesson, options[lesson.S("id")]));
                    ArrangeTypingCards(grid, true);
                    content.Children.Add(grid);
                }
                if (lessons.Length > 0 && !lessons.Any(item => item.S("id") == Get(typingSelect)))
                    typingSelect.SelectedItem = options[lessons[0].S("id")];
                RefreshSelectedCourseCard();
                ApplyStudioTheme();
            };

            Action redraw = delegate { show(); RefreshTypingRecords(); };
            if (course.Length > 0)
                AddTypingTab("lessons", "Курс", sections, buttons, delegate { typingCatalogSection = "lessons"; redraw(); });
            AddTypingTab("free", "Практика", sections, buttons, delegate { typingCatalogSection = "free"; redraw(); });
            if (library.D("typing").Items("exams").Any())
                AddTypingTab("exams", "Экзамены", sections, buttons, delegate { typingCatalogSection = "exams"; redraw(); });
            foreach (string layout in new[] { "RU", "EN" })
            {
                AddTypingTab(layout, layout, languages, languageButtons, delegate
                {
                    if (typingCourseLanguage == layout) return;
                    typingCourseLanguage = layout;
                    redraw();
                });
                var option = languageButtons[layout];
                option.MinWidth = 45;
                option.MinHeight = 32;
                option.Padding = new Thickness(8, 2, 8, 2);
                string description = layout == "RU" ? "Русская раскладка · светлая тема" : "Английская раскладка · тёмная тема";
                option.ToolTip = description;
                AutomationProperties.SetHelpText(option, description);
            }
            typingSelect.SelectionChanged += delegate
            {
                string mode = Get(typingSelect);
                var lesson = course.FirstOrDefault(item => item.S("id") == mode);
                string section = lesson == null ? "free" : "lessons";
                if (section != typingCatalogSection || lesson != null && lesson.S("language") != typingCourseLanguage)
                {
                    typingCatalogSection = section;
                    if (lesson != null) typingCourseLanguage = lesson.S("language");
                    redraw();
                }
                else RefreshSelectedCourseCard();
            };
            show();
            return catalog;
        }

        private void RefreshSelectedCourseCard()
        {
            string current = Get(typingSelect);
            var selectedRow = typingRows.FirstOrDefault(row => row.Mode == current);
            beginControl = selectedRow == null ? null : selectedRow.Button;
            foreach (var row in typingRows)
            {
                if (row.RoundProgress == null) continue;
                bool selected = row.Mode == current;
                row.Button.BorderBrush = selected ? ReferenceAccent : ReferenceEdge;
                AutomationProperties.SetItemStatus(row.Button, selected ? "Выбран" : "");
            }
        }

        private static int TypingPracticeGroup(string mode)
        {
            if (mode == "Digits" || mode == "TopRow" || mode == "WordsDigits" || mode == "Symbols") return 1;
            if (mode == "Project" || mode.StartsWith("project:", StringComparison.Ordinal) ||
                mode.StartsWith("set:", StringComparison.Ordinal) || mode.StartsWith("lesson:", StringComparison.Ordinal)) return 2;
            if (IsShortcutTypingMode(mode)) return 3;
            return 0;
        }

        private static void AddTypingTab(string id, string label, Panel panel, Dictionary<string, Button> buttons, Action select)
        {
            var button = ActionButton(label, select);
            button.Margin = new Thickness(1, 0, 1, 0);
            button.MinHeight = 34;
            button.MinWidth = 84;
            AutomationProperties.SetAutomationId(button, "TypingCatalog-" + id);
            AutomationProperties.SetName(button, label);
            buttons.Add(id, button);
            panel.Children.Add(button);
        }

        private static void SetTypingTabState(Button button, bool selected)
        {
            button.Background = selected ? ReferencePrimary : Brushes.Transparent;
            button.Foreground = selected ? ReferenceAccent : ReferenceMuted;
            if (selected && SystemParameters.HighContrast)
            {
                button.Background = SystemColors.HighlightBrush;
                button.Foreground = SystemColors.HighlightTextBrush;
            }
            button.BorderBrush = Brushes.Transparent;
            AutomationProperties.SetItemStatus(button, selected ? "Открыта" : "");
        }

        private static void SetTypingLanguageState(Button button, bool selected)
        {
            button.Background = selected ? PrimaryFill : Brushes.Transparent;
            button.Foreground = selected ? PrimaryInk : ReferenceText;
            button.BorderBrush = Brushes.Transparent;
            AutomationProperties.SetItemStatus(button, selected ? "Выбрана" : "");
        }

        private static TextBlock TypingSectionHeading(string title)
        {
            var heading = Label(title, 21, ReferenceText, true);
            heading.Margin = new Thickness(0, 18, 0, 9);
            return heading;
        }

        private Grid TypingCardWithMode(Button card, Option option)
        {
            var tile = new Grid();
            tile.Children.Add(card);
            if (IsShortcutTypingMode(option.Value)) return tile;
            // Keep the secondary action outside the main button for independent mouse and keyboard activation.
            var mode = ReferenceButton(delegate {
                typingSelect.SelectedItem = option;
                StartTyping(true);
            }, 10);
            mode.Content = "True Type";
            mode.FontFamily = LiveUiFont.Sans;
            mode.FontSize = 11;
            mode.Background = ReferenceField;
            mode.Foreground = ReferenceText;
            mode.BorderBrush = ReferenceEdge;
            mode.BorderThickness = new Thickness(1);
            mode.Margin = new Thickness(0, 0, 9, 8);
            mode.Padding = new Thickness(7, 2, 7, 2);
            mode.MinHeight = 24;
            mode.HorizontalAlignment = HorizontalAlignment.Right;
            mode.VerticalAlignment = VerticalAlignment.Bottom;
            mode.ToolTip = "Печатайте дальше после ошибки. Исправляйте символы клавишей Backspace.";
            AutomationProperties.SetAutomationId(mode, "TypingTrueType-" + option.Value);
            AutomationProperties.SetName(mode, "True Type · " + option.Caption);
            AutomationProperties.SetHelpText(mode, (string)mode.ToolTip);
            tile.Children.Add(mode);
            return tile;
        }

        private FrameworkElement BuildCourseCard(Data lesson, Option option)
        {
            string name = lesson.S("title");
            int total = lesson.I("roundCount");
            int completed = Math.Max(0, Math.Min(total, lesson.I("completedRounds")));
            var card = ArcadeCard(delegate
            {
                typingSelect.SelectedItem = option;
                StartTyping();
            });
            card.MinHeight = 100;
            AutomationProperties.SetAutomationId(card, "TypingRow-" + option.Value);
            card.GotKeyboardFocus += delegate { typingSelect.SelectedItem = option; };
            var row = new TypingRow { Button = card, Mode = option.Value, Name = name,
                RoundProgress = "Пройдено подходов " + completed + " из " + total + "." };
            typingRows.Add(row);
            var body = new Grid { Margin = new Thickness(0, 0, 0, 20) };
            body.RowDefinitions.Add(new RowDefinition());
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var groups = lesson.Items("keyGroups").ToArray();
            FrameworkElement title;
            if (groups.Length > 0)
            {
                var keyRow = new WrapPanel();
                foreach (var group in groups)
                {
                    var caps = Stack(true);
                    caps.Margin = new Thickness(0, 0, 5, 0);
                    foreach (char symbol in group.Value())
                    {
                        var hint = TypingKeyboard.Hint(symbol, lesson.S("language") == "RU" ? Layout.Russian : Layout.English);
                        var face = hint == null ? null : LiveKeyboard.Zone(hint.Cap.Finger);
                        caps.Children.Add(new ShortcutLessonKey(ShortcutKeycap.Key(symbol.ToString(), null), face) {
                            Width = 30, Height = 30, Margin = new Thickness(0, 0, 2, 0) });
                    }
                    keyRow.Children.Add(caps);
                }
                title = keyRow;
            }
            else title = ReferenceLabel(name, 19, ReferenceText, true);
            title.VerticalAlignment = VerticalAlignment.Center;
            body.Children.Add(title);

            var metrics = new Grid { Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
            row.Metrics = metrics;
            metrics.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            metrics.ColumnDefinitions.Add(new ColumnDefinition());
            var duration = Stack(true);
            duration.VerticalAlignment = VerticalAlignment.Center;
            duration.Children.Add(ReferenceIcon("clock", 14, new Thickness(0, 0, 5, 0), ReferenceMuted));
            row.Seconds = Label("", 17, ReferenceText);
            row.Seconds.TextWrapping = TextWrapping.NoWrap;
            duration.Children.Add(row.Seconds);
            metrics.Children.Add(duration);
            row.Accuracy = Label("", 25, ReferenceText, true);
            row.Accuracy.TextWrapping = TextWrapping.NoWrap;
            row.Accuracy.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(row.Accuracy, 1);
            metrics.Children.Add(row.Accuracy);
            Grid.SetRow(metrics, 1);
            body.Children.Add(metrics);
            card.Content = body;
            var tile = TypingCardWithMode(card, option);
            int sourceId = lesson.I("sourceLessonId");
            if (sourceId <= 0) return tile;
            string url = "https://stamina-online.com/ru/workout/lesson/" + sourceId.ToString(CultureInfo.InvariantCulture);
            var original = ReferenceButton(delegate
            {
                try
                {
                    using (Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { }
                }
                catch (Win32Exception) { SetNotice("Не удалось открыть урок в браузере. Адрес урока — " + url); }
                catch (InvalidOperationException) { SetNotice("Не удалось открыть урок в браузере. Адрес урока — " + url); }
            }, 5);
            original.Content = Label("↗", 15, ReferenceMuted);
            original.HorizontalAlignment = HorizontalAlignment.Right;
            original.VerticalAlignment = VerticalAlignment.Top;
            original.Background = Brushes.Transparent;
            original.BorderThickness = new Thickness(0);
            original.Padding = new Thickness(5, 1, 5, 1);
            original.Margin = new Thickness(0, 6, 6, 0);
            original.MinWidth = original.MinHeight = 27;
            original.ToolTip = url;
            AutomationProperties.SetName(original, "Оригинал урока «" + name + "» в Stamina. Открыть в браузере");
            AutomationProperties.SetHelpText(original, url);
            AutomationProperties.SetAutomationId(original, "TypingOriginal-" + option.Value);
            tile.Children.Insert(1, original);
            return tile;
        }

    }
}
