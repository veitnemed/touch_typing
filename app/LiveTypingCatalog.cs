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
            Option[] freeOptions, FrameworkElement practiceOptions)
        {
            if (typingCourseLanguage != "RU" && typingCourseLanguage != "EN") typingCourseLanguage = CurrentLayout();

            var catalog = Stack();
            var sections = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, 0, 12) };
            var languages = new WrapPanel { Margin = new Thickness(0, 0, 0, 3) };
            var content = Stack();
            var buttons = new Dictionary<string, Button>();
            var languageButtons = new Dictionary<string, Button>();
            catalog.Children.Add(sections);
            catalog.Children.Add(languages);
            catalog.Children.Add(practiceOptions);
            catalog.Children.Add(content);

            Action show = delegate
            {
                typingRows.Clear();
                content.Children.Clear();
                string section = typingCatalogSection;
                languages.Visibility = section == "lessons" ? Visibility.Visible : Visibility.Collapsed;
                practiceOptions.Visibility = section == "exams" ? Visibility.Collapsed : Visibility.Visible;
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
            };

            Action redraw = delegate { show(); RefreshTypingRecords(); };
            if (course.Length > 0)
                AddTypingTab("lessons", "Курс", sections, buttons, delegate { typingCatalogSection = "lessons"; redraw(); });
            AddTypingTab("free", "Практика", sections, buttons, delegate { typingCatalogSection = "free"; redraw(); });
            if (library.D("typing").Items("exams").Any())
                AddTypingTab("exams", "Экзамены", sections, buttons, delegate { typingCatalogSection = "exams"; redraw(); });
            AddTypingTab("RU", "Русская", languages, languageButtons, delegate { typingCourseLanguage = "RU"; redraw(); });
            AddTypingTab("EN", "Английская", languages, languageButtons, delegate { typingCourseLanguage = "EN"; redraw(); });
            show();
            return catalog;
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
            button.Margin = new Thickness(0, 0, 6, 0);
            button.MinHeight = 38;
            button.MinWidth = 111;
            AutomationProperties.SetAutomationId(button, "TypingCatalog-" + id);
            AutomationProperties.SetName(button, label);
            buttons.Add(id, button);
            panel.Children.Add(button);
        }

        private static void SetTypingTabState(Button button, bool selected)
        {
            button.Background = selected ? ReferencePrimary : ReferencePanel;
            button.BorderBrush = selected ? ReferenceAccent : ReferenceEdge;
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
            card.GotKeyboardFocus += delegate { typingSelect.SelectedItem = option; };
            var row = new TypingRow { Button = card, Mode = option.Value, Name = name,
                RoundProgress = "Пройдено подходов " + completed + " из " + total + "." };
            typingRows.Add(row);
            var layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition());
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var title = Label(name, 16, ReferenceText, true);
            title.VerticalAlignment = VerticalAlignment.Center;
            row.CourseHeader = new Border { Padding = new Thickness(12, 8, 12, 8), MinHeight = 58, Child = title };
            layout.Children.Add(row.CourseHeader);
            var count = ReferenceLabel(completed.ToString(), 55, ReferenceText, false);
            count.FontFamily = LiveArcadeStyle.Mono;
            count.VerticalAlignment = VerticalAlignment.Center;
            count.HorizontalAlignment = HorizontalAlignment.Center;
            var ring = new Grid { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            ring.Children.Add(new LiveArcadeMedal { Progress = (double)completed / Math.Max(1, total), IsHitTestVisible = false });
            ring.Children.Add(count);
            Grid.SetRow(ring, 1);
            layout.Children.Add(ring);

            var metrics = new Grid();
            metrics.ColumnDefinitions.Add(new ColumnDefinition());
            metrics.ColumnDefinitions.Add(new ColumnDefinition());
            row.Seconds = CourseMetric(metrics, 0, "clock", "Время");
            row.Accuracy = CourseMetric(metrics, 1, "practice", "Точность");
            row.CourseFooter = new Border { Padding = new Thickness(8, 9, 8, 9), MinHeight = 44, Child = metrics };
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
            string body = "#1C1829", top = "#30243F", bottom = "#261E34";
            string lightBody = "#FFFAFF", lightTop = "#EEE3F8", lightBottom = "#E7DBF4";
            if (band == "green")
            {
                body = "#193233"; top = "#1D4344"; bottom = "#214A47";
                lightBody = "#EBFBF5"; lightTop = "#DDF4EC"; lightBottom = "#CEF0E3";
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
            row.Button.Background = LivePalette.Paint(body, lightBody);
            row.CourseHeader.Background = LivePalette.Paint(top, lightTop);
            row.CourseFooter.Background = LivePalette.Paint(bottom, lightBottom);
        }
    }
}
