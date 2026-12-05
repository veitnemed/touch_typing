using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private FrameworkElement BuildPersonalCircle()
        {
            var root = Stack();
            root.Margin = new Thickness(24, 22, 24, 20);
            root.MaxWidth = 720;
            var back = ActionButton("‹  К списку Live", ReturnToLiveCatalog);
            AutomationProperties.SetAutomationId(back, "CircleCatalogBack");
            back.HorizontalAlignment = HorizontalAlignment.Left;
            back.Margin = new Thickness(0, 0, 0, 16);
            root.Children.Add(back);
            root.Children.Add(BuildCirclePanel());
            return Scroll(root);
        }

        private FrameworkElement BuildCirclePanel()
        {
            var settings = Request("circle-settings");
            var content = Stack();
            var title = TerminalHeading("Мой круг");
            AutomationProperties.SetAutomationId(title, "CircleTitle");
            content.Children.Add(title);
            var intro = ReferenceLabel("Повторяйте короткие сценарии в случайном порядке столько, сколько хотите.", 15, ReferenceMuted, false);
            intro.TextAlignment = TextAlignment.Center;
            intro.Margin = new Thickness(0, 5, 0, 12);
            content.Children.Add(intro);
            var tuning = Stack();
            var settingsPanel = new Expander { Header = ReferenceLabel("Разделы и сложность", 15, ReferenceText, true),
                Foreground = ReferenceText, Content = tuning, Margin = new Thickness(0, 0, 0, 12) };
            AutomationProperties.SetAutomationId(settingsPanel, "CircleSettings");
            content.Children.Add(settingsPanel);
            string[] ids = { "windowsLevel", "chromeLevel", "codeLevel" };
            string[] names = { "Окна Windows", "Chrome", "VS Code" };
            string[] counts = { "windowsCompleted", "chromeCompleted", "codeCompleted" };
            string[] summaries = { "Запуск приложений, окна и рабочий стол", "Новая вкладка, адрес и переходы",
                "Папки проектов, проводник, создание файлов, группы редакторов и запуск кода" };
            string[] icons = { "windows", "chrome", "code" };
            var levels = new ComboBox[3];
            var warning = ReferenceLabel("", 13, LivePalette.Paint("#FFBF91", "#89451E"), false);
            warning.Visibility = Visibility.Collapsed;
            var start = ReferenceResultAction("Начать круг", StartPersonalCircle, "CircleStart", 2);
            start.MinHeight = 43;
            start.HorizontalAlignment = HorizontalAlignment.Stretch;
            bool restoring = false;
            for (int i = 0; i < ids.Length; i++)
            {
                int index = i;
                var area = new DockPanel();
                var emblem = ReferenceIcon(icons[i], 24, new Thickness(0, 0, 10, 0));
                DockPanel.SetDock(emblem, Dock.Left);
                area.Children.Add(emblem);
                var words = Stack();
                var heading = new DockPanel();
                var count = ReferenceLabel("Пройдено · " + settings.I(counts[i]), 12, ReferenceAccent, true);
                count.Margin = new Thickness(9, 0, 0, 0);
                DockPanel.SetDock(count, Dock.Right);
                AutomationProperties.SetAutomationId(count, "Circle-" + counts[i]);
                heading.Children.Add(count);
                heading.Children.Add(ReferenceLabel(names[i], 16, ReferenceText, true));
                words.Children.Add(heading);
                words.Children.Add(ReferenceLabel(summaries[i], 13, ReferenceMuted, false));
                area.Children.Add(words);
                tuning.Children.Add(area);
                var level = LiveSelect(names[i] + " · сложность", "Circle-" + ids[i],
                    new[] { "Выключено", "Базовый", "Средний", "Сложный" }, settings.I(ids[i], 0) + 1);
                level.Margin = new Thickness(34, 5, 0, 12);
                levels[i] = level;
                tuning.Children.Add(level);
                level.SelectionChanged += delegate
                {
                    if (restoring || levels.Any(item => item == null)) return;
                    if (levels.All(item => item.SelectedIndex == 0))
                    {
                        restoring = true;
                        levels[index].SelectedIndex = settings.I(ids[index], 0) + 1;
                        restoring = false;
                        warning.Text = "Включите хотя бы один раздел.";
                        warning.Visibility = Visibility.Visible;
                        return;
                    }
                    var saved = Request("circle-settings", ids[index], levels[index].SelectedIndex - 1);
                    bool success = saved.Exists && string.IsNullOrWhiteSpace(engine.Notice);
                    if (success) settings = saved;
                    else
                    {
                        restoring = true;
                        levels[index].SelectedIndex = settings.I(ids[index], 0) + 1;
                        restoring = false;
                    }
                    warning.Text = success ? "" : "Не удалось сохранить уровень.";
                    warning.Visibility = success ? Visibility.Collapsed : Visibility.Visible;
                };
            }
            bool? wasWide = null;
            content.SizeChanged += delegate(object sender, SizeChangedEventArgs e)
            {
                bool wide = ActualWidth >= 1060;
                if (wasWide != wide) settingsPanel.IsExpanded = wide;
                wasWide = wide;
            };
            start.IsEnabled = settings.Exists;
            content.Children.Add(warning);
            content.Children.Add(start);
            var exam = ReferenceResultAction("Экзамен", delegate { StartPersonalCircle(true); }, "CircleExam", 3);
            exam.IsEnabled = settings.Exists;
            content.Children.Add(exam);
            int completed = counts.Sum(key => settings.I(key));
            var totalNote = ReferenceLabel("Пройдено сценариев: " + completed, 12, ReferenceMuted, false);
            AutomationProperties.SetAutomationId(totalNote, "CircleTotal");
            totalNote.Margin = new Thickness(0, 7, 0, 0);
            totalNote.TextAlignment = TextAlignment.Center;
            content.Children.Add(totalNote);
            var frame = ArcadeCardPanel(content);
            frame.Padding = new Thickness(20);
            return frame;
        }

        private void StartPersonalCircle() { StartPersonalCircle(false); }

        private void StartPersonalCircle(bool examMode)
        {
            if (active || !EnsureMenuEngine()) return;
            labApp = "workday";
            labMode = "sandbox";
            labLevel = 0;
            StartLabAttempt("", "circle", actionOverride: 0, timeOverride: 0, examMode: examMode);
        }

    }
}
