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
        private void RememberTypingSection()
        {
            var lesson = library.D("typing").Items("lessons").FirstOrDefault(item =>
                item.S("id") == selectedTyping && item.S("group").Length > 0);
            typingCatalogSection = lesson == null ? "free" : "lessons";
            if (lesson != null) typingCourseLanguage = lesson.S("language");
        }

        private FrameworkElement BuildTypingCatalog(Data[] course, Dictionary<string, Option> options,
            Option[] freeOptions, FrameworkElement practiceOptions, Button begin)
        {
            if (typingCourseLanguage != "RU" && typingCourseLanguage != "EN") typingCourseLanguage = CurrentLayout();

            var catalog = Stack();
            var sections = new UniformGrid { Rows = 1, HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center };
            var languages = new WrapPanel();
            var content = Stack();
            var buttons = new Dictionary<string, Button>();
            var languageButtons = new Dictionary<string, Button>();
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
            var launch = Stack(true);
            DockPanel.SetDock(launch, Dock.Right);
            launch.Children.Add(typingExamToggle);
            launch.Children.Add(begin);
            header.Children.Add(launch);
            var title = ReferenceLabel(TypingPage, 32, ReferenceText, true);
            title.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(title);
            catalog.Children.Add(header);
            var filters = new DockPanel { LastChildFill = false };
            var sectionGroup = FilterGroup(sections);
            var languageGroup = FilterGroup(languages);
            DockPanel.SetDock(sectionGroup, Dock.Left);
            DockPanel.SetDock(languageGroup, Dock.Right);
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
                launch.Visibility = practiceOptions.Visibility;
                foreach (var pair in buttons) SetTypingTabState(pair.Value, pair.Key == section);
                foreach (var pair in languageButtons) SetTypingTabState(pair.Value, pair.Key == typingCourseLanguage);

                if (section == "exams")
                {
                    content.Children.Add(BuildTypingExamCatalog());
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
            };

            Action redraw = delegate { show(); RefreshTypingRecords(); };
            if (course.Length > 0)
                AddTypingTab("lessons", "Курс", sections, buttons, delegate { typingCatalogSection = "lessons"; redraw(); });
            AddTypingTab("free", "Практика", sections, buttons, delegate { typingCatalogSection = "free"; redraw(); });
            if (library.D("typing").Items("exams").Any())
                AddTypingTab("exams", "Экзамены", sections, buttons, delegate { typingCatalogSection = "exams"; redraw(); });
            AddTypingTab("RU", "Русская", languages, languageButtons, delegate { typingCourseLanguage = "RU"; redraw(); });
            AddTypingTab("EN", "Английская", languages, languageButtons, delegate { typingCourseLanguage = "EN"; redraw(); });
            typingSelect.SelectionChanged += delegate { RefreshSelectedCourseCard(); };
            show();
            return catalog;
        }

        private void RefreshSelectedCourseCard()
        {
            string current = Get(typingSelect);
            foreach (var row in typingRows)
            {
                if (row.SelectionMark == null) continue;
                bool selected = row.Mode == current;
                row.Button.Background = selected ? ReferencePrimary : ReferencePanel;
                row.Button.BorderBrush = selected ? ReferenceAccent : ReferenceEdge;
                row.SelectionMark.Visibility = selected ? Visibility.Visible : Visibility.Hidden;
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

        private static TextBlock TypingSectionHeading(string title)
        {
            var heading = Label(title, 21, ReferenceText, true);
            heading.Margin = new Thickness(0, 18, 0, 9);
            return heading;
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
            var body = Stack();
            row.SelectionMark = ReferenceLabel("✓", 16, ReferenceAccent, true);
            row.SelectionMark.VerticalAlignment = VerticalAlignment.Center;
            row.SelectionMark.Visibility = Visibility.Hidden;
            row.SelectionMark.Margin = new Thickness(5, 0, 0, 0);
            var header = new DockPanel();
            DockPanel.SetDock(row.SelectionMark, Dock.Right);
            header.Children.Add(row.SelectionMark);
            header.Children.Add(ReferenceLabel(name, 19, ReferenceText, true));
            body.Children.Add(header);
            var progress = Label(completed == 0 ? PresetCount(total, "подход", "подхода", "подходов") :
                "Пройдено " + completed + " из " + total, 13, ReferenceMuted);
            progress.Margin = new Thickness(0, 7, 0, 0);
            body.Children.Add(progress);
            if (completed > 0) body.Children.Add(new LiveArcadeRail { Progress = (double)completed / Math.Max(1, total),
                Tint = ReferenceAccent, Height = 3, Margin = new Thickness(0, 6, 25, 0) });

            var metrics = new Grid { Margin = new Thickness(0, 7, 24, 0), Visibility = Visibility.Collapsed };
            row.Metrics = metrics;
            metrics.ColumnDefinitions.Add(new ColumnDefinition());
            metrics.ColumnDefinitions.Add(new ColumnDefinition());
            row.Seconds = CourseMetric(metrics, 0, "clock", "Время");
            row.Accuracy = CourseMetric(metrics, 1, "practice", "Точность");
            body.Children.Add(metrics);
            card.Content = body;
            int sourceId = lesson.I("sourceLessonId");
            if (sourceId <= 0) return card;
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
            original.VerticalAlignment = VerticalAlignment.Bottom;
            original.Background = Brushes.Transparent;
            original.BorderThickness = new Thickness(0);
            original.Padding = new Thickness(5, 1, 5, 1);
            original.Margin = new Thickness(0, 0, 6, 4);
            original.MinWidth = original.MinHeight = 27;
            original.ToolTip = url;
            AutomationProperties.SetName(original, "Оригинал урока «" + name + "» в Stamina. Открыть в браузере");
            AutomationProperties.SetHelpText(original, url);
            AutomationProperties.SetAutomationId(original, "TypingOriginal-" + option.Value);
            var tile = new Grid();
            tile.Children.Add(card);
            tile.Children.Add(original);
            return tile;
        }

        private static TextBlock CourseMetric(Grid grid, int column, string icon, string name)
        {
            var row = Stack(true);
            row.HorizontalAlignment = column == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            row.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(ReferenceIcon(icon, 15, new Thickness(0, 0, 4, 0), ReferenceText));
            var value = Label("—", 13, ReferenceMuted);
            value.TextWrapping = TextWrapping.NoWrap;
            AutomationProperties.SetName(value, name);
            row.Children.Add(value);
            Grid.SetColumn(row, column);
            grid.Children.Add(row);
            return value;
        }

    }
}
