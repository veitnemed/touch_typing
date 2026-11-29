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
            typingCatalogSection = selectedTyping == "Bilingual" ? "mixed" : lesson == null ? "free" : lesson.S("language");
        }

        private FrameworkElement BuildTypingCatalog(Data[] course, Dictionary<string, Option> options,
            Option[] freeOptions, int mainCount, FrameworkElement practiceOptions)
        {
            var catalog = Stack();
            var sections = new UniformGrid { Rows = 1, Margin = new Thickness(0, 17, 0, 0) };
            var content = Stack();
            catalog.Children.Add(sections);
            catalog.Children.Add(content);
            var buttons = new Dictionary<string, Button>();
            FrameworkElement bilingualSection = null;

            Action show = delegate
            {
                typingRows.Clear();
                content.Children.Clear();
                bool exams = typingCatalogSection == "exams";
                practiceOptions.Visibility = exams ? Visibility.Collapsed : Visibility.Visible;
                foreach (var pair in buttons)
                {
                    bool selected = pair.Key == typingCatalogSection;
                    pair.Value.Background = selected ? ReferencePrimary : ReferencePanel;
                    pair.Value.BorderBrush = selected ? ReferenceAccent : ReferenceEdge;
                    AutomationProperties.SetItemStatus(pair.Value, selected ? "Открыта" : "");
                }
                if (exams)
                {
                    content.Children.Add(BuildTypingExamCatalog());
                    return;
                }
                if (typingCatalogSection == "mixed")
                {
                    var mode = options["Bilingual"];
                    typingSelect.SelectedItem = mode;
                    if (bilingualSection == null) bilingualSection = BuildBilingualSection(mode);
                    content.Children.Add(bilingualSection);
                    return;
                }
                if (typingCatalogSection == "free")
                {
                    content.Children.Add(TypingSectionHeading("Упражнения"));
                    content.Children.Add(BuildTypingGrid(freeOptions.Take(mainCount)));
                    if (freeOptions.Length > mainCount)
                    {
                        var more = new Expander
                        {
                            Header = Label("Дополнительные уроки и материалы", 14, ReferenceText, true),
                            Content = BuildTypingGrid(freeOptions.Skip(mainCount)),
                            Foreground = ReferenceText
                        };
                        AutomationProperties.SetAutomationId(more, "TypingMore");
                        content.Children.Add(more);
                    }
                    if (!freeOptions.Contains(typingSelect.SelectedItem))
                        typingSelect.SelectedItem = freeOptions.FirstOrDefault();
                    return;
                }

                var lessons = course.Where(item => item.S("language") == typingCatalogSection).ToArray();
                if (lessons.Any(item => item.I("sourceLessonId") > 0))
                {
                    var hint = Label("Карточка запускает тренировку в приложении. Оригинал урока открывается в браузере.", 14, ReferenceMuted);
                    hint.Margin = new Thickness(0, 12, 0, 0);
                    content.Children.Add(hint);
                }
                foreach (var group in lessons.GroupBy(item => item.S("group")))
                {
                    var heading = TypingSectionHeading(group.First().S("groupTitle"));
                    AutomationProperties.SetAutomationId(heading, "TypingGroup-" + group.Key);
                    content.Children.Add(heading);
                    var grid = new Grid();
                    foreach (var lesson in group)
                        grid.Children.Add(BuildCourseCard(lesson, options[lesson.S("id")]));
                    ArrangeTypingCards(grid, true);
                    content.Children.Add(grid);
                }
                if (lessons.Length > 0 && !lessons.Any(item => item.S("id") == Get(typingSelect)))
                    typingSelect.SelectedItem = options[lessons[0].S("id")];
            };
            string[] ids = options.ContainsKey("Bilingual") ? new[] { "RU", "EN", "mixed", "free" } : new[] { "RU", "EN", "free" };
            string[] labels = ids.Length == 4 ? new[] { "Русская раскладка", "Английская раскладка", "RU ⇄ EN", "Свободная практика" } : new[] { "Русская раскладка", "Английская раскладка", "Свободная практика" };
            if (library.D("typing").Items("exams").Any())
            {
                ids = ids.Concat(new[] { "exams" }).ToArray();
                labels = labels.Concat(new[] { "Экзамены" }).ToArray();
            }
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                var tab = ReferenceButton(delegate
                {
                    if (typingCatalogSection == id) return;
                    typingCatalogSection = id;
                    show();
                    RefreshTypingRecords();
                }, 8);
                tab.Content = Label(labels[i], 14, ReferenceText, true);
                tab.Margin = new Thickness(0, 0, i == ids.Length - 1 ? 0 : 7, 0);
                tab.MinHeight = 42;
                tab.BorderThickness = new Thickness(1);
                AutomationProperties.SetAutomationId(tab, "TypingCatalog-" + id);
                AutomationProperties.SetName(tab, labels[i]);
                buttons.Add(id, tab);
                sections.Children.Add(tab);
            }
            sections.Visibility = course.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            show();
            return catalog;
        }

        private FrameworkElement BuildBilingualSection(Option mode)
        {
            var section = Stack();
            var selector = Stack(true);
            selector.Margin = new Thickness(0, 16, 0, 0);
            section.Children.Add(selector);
            var levelTitle = Label("Уровень", 14, ReferenceMuted, true);
            levelTitle.Margin = new Thickness(0, 0, 12, 0);
            levelTitle.VerticalAlignment = VerticalAlignment.Center;
            selector.Children.Add(levelTitle);
            string[] levels = { "Буквы", "Слова", "Фразы" };
            string[] english = { "as", "river", "Open the file" };
            string[] russian = { "фы", "река", "Открой файл" };
            var choices = new Button[levels.Length];
            for (int i = 0; i < choices.Length; i++)
            {
                int index = i;
                var button = ActionButton(levels[i], delegate { typingLevel.SelectedIndex = index; });
                button.MinWidth = 76;
                AutomationProperties.SetAutomationId(button, "BilingualLevel-" + i);
                choices[i] = button;
                selector.Children.Add(button);
            }

            var card = ReferenceButton(delegate { typingSelect.SelectedItem = mode; StartTyping(); }, 16);
            card.Margin = new Thickness(0, 16, 0, 0);
            card.Padding = new Thickness(24);
            card.Background = ReferenceGradient("#253D41", "#1D2B36", 22, "#EAF6F0", "#F4F8F9");
            card.BorderBrush = LivePalette.Paint("#426469", "#A0BDB4");
            card.BorderThickness = new Thickness(1);
            card.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetAutomationId(card, "TypingRow-Bilingual");
            var copy = Stack();
            copy.Children.Add(Label(mode.Caption, 24, ReferenceText, true));
            var description = Label("Переключайте раскладку привычным сочетанием Windows, когда меняется язык.", 15, ReferenceMuted);
            description.Margin = new Thickness(0, 5, 0, 20);
            copy.Children.Add(description);
            var sample = Stack(true);
            var enSample = Label("", 24, ReferenceAccent);
            var ruSample = Label("", 24, ReferenceText);
            sample.Children.Add(enSample);
            sample.Children.Add(Label("   ⇄   ", 20, ReferenceMuted));
            sample.Children.Add(ruSample);
            var start = Label("Начать   →", 16, ReferenceAccent, true);
            start.VerticalAlignment = VerticalAlignment.Bottom;
            var footer = new DockPanel();
            DockPanel.SetDock(start, Dock.Right);
            footer.Children.Add(start);
            footer.Children.Add(sample);
            copy.Children.Add(footer);
            card.Content = copy;
            section.Children.Add(card);

            Action refresh = delegate
            {
                int level = Math.Max(0, typingLevel.SelectedIndex);
                enSample.Text = english[level];
                ruSample.Text = russian[level];
                AutomationProperties.SetName(card, "Начать упражнение «" + mode.Caption + "». " +
                    levels[level] + ". " + english[level] + " ⇄ " + russian[level]);
                for (int i = 0; i < choices.Length; i++)
                {
                    bool selected = i == level;
                    choices[i].Background = selected ? ReferencePrimary : ReferencePanel;
                    choices[i].BorderBrush = selected ? ReferenceAccent : ReferenceEdge;
                    AutomationProperties.SetItemStatus(choices[i], selected ? "Выбрано" : "");
                }
            };
            typingLevel.SelectionChanged += delegate { refresh(); };
            refresh();
            return section;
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
            var card = ReferenceButton(delegate
            {
                typingSelect.SelectedItem = option;
                StartTyping();
            }, 12);
            card.BorderThickness = new Thickness(0);
            card.Padding = new Thickness(0);
            card.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            card.VerticalContentAlignment = VerticalAlignment.Stretch;
            AutomationProperties.SetAutomationId(card, "TypingRow-" + option.Value);
            var row = new TypingRow { Button = card, Mode = option.Value, Name = name,
                RoundProgress = "Пройдено подходов " + completed + " из " + total + "." };
            typingRows.Add(row);
            var layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition());
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var title = Label(name, 16, ReferenceText, true);
            title.VerticalAlignment = VerticalAlignment.Center;
            row.CourseHeader = new Border { Padding = new Thickness(12, 8, 12, 8), MinHeight = 58,
                CornerRadius = new CornerRadius(12, 12, 0, 0), Child = title };
            layout.Children.Add(row.CourseHeader);
            var count = ReferenceLabel(completed.ToString(), 55, ReferenceText, false);
            count.VerticalAlignment = VerticalAlignment.Center;
            count.HorizontalAlignment = HorizontalAlignment.Center;
            var ring = new Border { CornerRadius = new CornerRadius(200), BorderBrush = ReferenceText,
                BorderThickness = new Thickness(3), Child = count, VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center };
            Grid.SetRow(ring, 1);
            layout.Children.Add(ring);

            var metrics = new Grid();
            metrics.ColumnDefinitions.Add(new ColumnDefinition());
            metrics.ColumnDefinitions.Add(new ColumnDefinition());
            row.Seconds = CourseMetric(metrics, 0, "clock", "Время");
            row.Accuracy = CourseMetric(metrics, 1, "practice", "Точность");
            row.CourseFooter = new Border { Padding = new Thickness(8, 9, 8, 9), MinHeight = 44,
                CornerRadius = new CornerRadius(0, 0, 12, 12), Child = metrics };
            Grid.SetRow(row.CourseFooter, 2);
            layout.Children.Add(row.CourseFooter);
            card.Content = layout;
            card.SizeChanged += delegate
            {
                double width = card.ActualWidth;
                if (width <= 0) return;
                card.Height = Math.Max(225, Math.Min(386, Math.Round(width * 1.47)));
                double diameter = Math.Max(88, Math.Min(172, Math.Round(width * .64)));
                ring.Width = ring.Height = diameter;
                count.FontSize = Math.Round(diameter * .44);
                count.LineHeight = count.FontSize * 1.17;
            };
            card.Height = 254;
            ring.Width = ring.Height = 110;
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
            original.Content = Label("Оригинал в Stamina ↗", 13, ReferenceAccent);
            original.HorizontalAlignment = HorizontalAlignment.Left;
            original.Background = Brushes.Transparent;
            original.BorderThickness = new Thickness(0);
            original.Padding = new Thickness(6, 4, 6, 4);
            original.MinHeight = 32;
            original.ToolTip = url;
            AutomationProperties.SetName(original, "Оригинал урока «" + name + "» в Stamina. Открыть в браузере");
            AutomationProperties.SetHelpText(original, url);
            AutomationProperties.SetAutomationId(original, "TypingOriginal-" + option.Value);
            var tile = Stack();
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
            var value = Label("—", 14, ReferenceText);
            value.TextWrapping = TextWrapping.NoWrap;
            AutomationProperties.SetName(value, name);
            row.Children.Add(value);
            Grid.SetColumn(row, column);
            grid.Children.Add(row);
            return value;
        }

        private static void PaintCourseRecord(TypingRow row, string band)
        {
            string body = "#253B49", top = "#304B59", bottom = "#304957";
            string lightBody = "#F4F9FB", lightTop = "#E4EDF2", lightBottom = "#D7E7ED";
            if (band == "green")
            {
                body = "#204D3F"; top = "#286451"; bottom = "#30745E";
                lightBody = "#EAF6F0"; lightTop = "#D8EFE4"; lightBottom = "#CAE8D9";
            }
            if (band == "orange")
            {
                body = "#554022"; top = "#6B512F"; bottom = "#775835";
                lightBody = "#FCF5E7"; lightTop = "#F8EBD4"; lightBottom = "#F3E3C7";
            }
            if (band == "red")
            {
                body = "#513338"; top = "#6F4149"; bottom = "#78464F";
                lightBody = "#FAEDF0"; lightTop = "#F7E2E7"; lightBottom = "#F2D8DE";
            }
            row.Button.Background = ReferenceGradient(top, body, 80, lightTop, lightBody);
            row.CourseHeader.Background = LivePalette.Paint(top, lightTop);
            row.CourseFooter.Background = LivePalette.Paint(bottom, lightBottom);
        }
    }
}
