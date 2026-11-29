using System;
using System.Collections.Generic;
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
        private Data journeyStep = Data.Empty;

        private FrameworkElement BuildJourney()
        {
            var journey = EnsureMenuEngine() ? Request("journey-state", "desktopProfile", labDesktopProfile) : Data.Empty;
            if (journey.Exists)
                return JourneyWorkspace(journey, journey.S("goal").Length == 0);

            var root = PagePanel(JourneyPage, "Не удалось загрузить план занятий.");
            root.Children.Add(ActionButton("Повторить", delegate { center.Content = BuildJourney(); }));
            return Scroll(root);
        }

        private FrameworkElement JourneyWorkspace(Data journey, bool chooseGoal)
        {
            var root = Stack();
            root.Margin = new Thickness(26, 17, 26, 22);
            root.MaxWidth = 1440;
            var route = chooseGoal ? JourneyChoices(journey) : JourneyDashboard(journey);
            var circle = BuildCirclePanel();
            root.Children.Add(ResponsiveColumns(circle, route, 990, 380));
            return Scroll(root);
        }

        // Both compact panels keep their logical and keyboard order as the window resizes.
        private static Grid ResponsiveColumns(FrameworkElement rail, FrameworkElement main, double breakpoint, double railWidth)
        {
            var grid = new Grid();
            var first = new ColumnDefinition();
            grid.ColumnDefinitions.Add(first);
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rail.VerticalAlignment = main.VerticalAlignment = VerticalAlignment.Top;
            grid.Children.Add(rail);
            grid.Children.Add(main);
            Action<bool> arrange = delegate(bool wide)
            {
                first.Width = wide ? new GridLength(railWidth) : new GridLength(0);
                Grid.SetColumn(rail, 0);
                Grid.SetColumnSpan(rail, wide ? 1 : 2);
                Grid.SetColumn(main, wide ? 1 : 0);
                Grid.SetColumnSpan(main, wide ? 1 : 2);
                Grid.SetRow(main, wide ? 0 : 1);
                rail.Margin = wide ? new Thickness(0, 0, 18, 0) : new Thickness(0, 0, 0, 15);
            };
            arrange(false);
            grid.SizeChanged += delegate(object sender, SizeChangedEventArgs e)
            {
                if (e.WidthChanged) arrange(e.NewSize.Width >= breakpoint);
            };
            return grid;
        }

        private FrameworkElement BuildCirclePanel()
        {
            var settings = Request("circle-settings");
            var content = Stack();
            var title = ReferenceLabel("Мой круг", 28, ReferenceText, true);
            AutomationProperties.SetAutomationId(title, "CircleTitle");
            content.Children.Add(title);
            var intro = ReferenceLabel("Повторяйте короткие сценарии в случайном порядке столько, сколько хотите.", 15, ReferenceMuted, false);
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
            var xpNote = ReferenceLabel("Пройдено сценариев: " + completed + "   ·   5 XP за каждый", 12, ReferenceMuted, false);
            AutomationProperties.SetAutomationId(xpNote, "CircleTotal");
            xpNote.Margin = new Thickness(0, 7, 0, 0);
            xpNote.TextAlignment = TextAlignment.Center;
            content.Children.Add(xpNote);
            return new Border { Background = ReferenceGradient("#21463D", "#202E37", 70, "#E1F2E8", "#F0F7F5"), BorderBrush = LivePalette.Paint("#466B60", "#A9C4B8"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(20), Child = content };
        }

        private void StartPersonalCircle() { StartPersonalCircle(false); }

        private void StartPersonalCircle(bool examMode)
        {
            if (active || !EnsureMenuEngine()) return;
            journeyStep = new Data(new Dictionary<string, object> { { "kind", "circle" } });
            labApp = "workday";
            labMode = "sandbox";
            labLevel = 0;
            StartLabAttempt("", "circle", actionOverride: 0, timeOverride: 0, examMode: examMode);
            if (!active) journeyStep = Data.Empty;
        }

        private FrameworkElement JourneyChoices(Data journey)
        {
            string selected = journey.S("goal");
            string layout = selected.Length == 0 ? CurrentLayout() : journey.S("layout");
            var root = PagePanel("Чему хотите научиться?", "Выберите цель для своего плана занятий.");
            root.Margin = new Thickness(0, 3, 0, 0);
            AutomationProperties.SetAutomationId(root, "JourneyOnboarding");
            var choices = new UniformGrid { Columns = 2 };
            var buttons = new Dictionary<string, Button>();
            var langs = new Dictionary<string, Button>();
            Button confirm = null;
            var preview = Stack();
            var previewState = journey.S("layout") == layout ? journey :
                Request("journey-state", "desktopProfile", labDesktopProfile, "layout", layout);
            var goals = (previewState.Exists ? previewState : journey).Items("goals").ToArray();
            Action refresh = delegate
            {
                foreach (var pair in buttons) JourneyChoiceStyle(pair.Value, selected == pair.Key);
                foreach (var pair in langs) JourneyChoiceStyle(pair.Value, layout == pair.Key);
                confirm.IsEnabled = selected.Length > 0;
                var course = goals.FirstOrDefault(item => item.S("id") == selected) ?? goals.FirstOrDefault();
                preview.Children.Clear();
                if (course == null || !course.Items("steps").Any()) return;
                var caption = ReferenceLabel("Маршрут · " + course.S("title"), 17, ReferenceText, true);
                caption.Margin = new Thickness(0, 0, 0, 7);
                preview.Children.Add(caption);
                int position = 1;
                foreach (var stage in course.Items("steps"))
                {
                    var line = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                    var number = ReferenceLabel(position.ToString("00"), 13, ReferenceAccent, true);
                    number.Width = 30;
                    DockPanel.SetDock(number, Dock.Left);
                    line.Children.Add(number);
                    line.Children.Add(ReferenceLabel(stage.S("title"), 14, ReferenceMuted, false));
                    preview.Children.Add(line);
                    position++;
                }
            };

            foreach (var goal in goals)
            {
                string id = goal.S("id");
                var choice = ReferenceButton(delegate { selected = id; refresh(); }, 12);
                choice.Padding = new Thickness(16, 13, 16, 13);
                choice.MinHeight = 90;
                choice.Margin = new Thickness(0, 0, 9, 9);
                choice.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                var detail = Stack();
                detail.Children.Add(ReferenceLabel(goal.S("title"), 18, ReferenceText, true));
                var description = Label(goal.S("description"), 14, ReferenceMuted);
                description.Margin = new Thickness(0, 5, 0, 0);
                detail.Children.Add(description);
                choice.Content = detail;
                AutomationProperties.SetName(choice, goal.S("title"));
                AutomationProperties.SetHelpText(choice, goal.S("description"));
                AutomationProperties.SetAutomationId(choice, "JourneyGoal-" + id);
                buttons.Add(id, choice);
                choices.Children.Add(choice);
            }
            root.Children.Add(choices);
            root.Children.Add(TypingSectionHeading("На какой раскладке будете печатать?"));
            var layoutRow = Stack(true);
            foreach (string language in new[] { "RU", "EN" })
            {
                string code = language;
                var choice = ActionButton(code == "RU" ? "Русская" : "Английская",
                    delegate
                    {
                        if (layout != code)
                        {
                            var localized = Request("journey-state", "desktopProfile", labDesktopProfile, "layout", code);
                            if (!localized.Exists) return;
                            goals = localized.Items("goals").ToArray();
                            layout = code;
                        }
                        refresh();
                    });
                choice.MinWidth = 112;
                choice.MinHeight = 39;
                AutomationProperties.SetAutomationId(choice, "JourneyLayout-" + code);
                layoutRow.Children.Add(choice);
                langs.Add(code, choice);
            }
            root.Children.Add(layoutRow);
            var actions = Stack(true);
            actions.Margin = new Thickness(0, 22, 0, 0);
            confirm = ActionButton(selected.Length == 0 ? "Построить план" : "Сохранить план", delegate
            {
                if (!EnsureMenuEngine()) return;
                var saved = Request("journey-select", "goal", selected, "layout", layout, "desktopProfile", labDesktopProfile);
                if (saved.Exists && saved.S("goal") == selected && saved.S("layout") == layout && string.IsNullOrEmpty(engine.Notice))
                    center.Content = JourneyWorkspace(saved, false);
            }, true);
            confirm.MinHeight = 40;
            confirm.Padding = new Thickness(16, 7, 16, 7);
            AutomationProperties.SetAutomationId(confirm, "JourneyConfirm");
            actions.Children.Add(confirm);
            if (journey.S("goal").Length > 0)
            {
                var cancel = ActionButton("Отмена", delegate { center.Content = BuildJourney(); });
                AutomationProperties.SetAutomationId(cancel, "JourneyCancel");
                actions.Children.Add(cancel);
            }
            root.Children.Add(actions);
            var coursePreview = ReferenceLessonPanel(preview, new Thickness(16, 13, 16, 13), 11);
            coursePreview.Margin = new Thickness(0, 14, 0, 0);
            AutomationProperties.SetAutomationId(coursePreview, "JourneyRoutePreview");
            root.Children.Add(coursePreview);
            refresh();
            return root;
        }

        private static void JourneyChoiceStyle(Button button, bool selected)
        {
            button.Background = selected ? ReferencePrimary : ReferencePanel;
            button.Foreground = ReferenceText;
            button.BorderBrush = selected ? ReferenceAccent : ReferenceEdge;
            button.BorderThickness = new Thickness(1);
            AutomationProperties.SetItemStatus(button, selected ? "Выбрано" : "");
        }

        private FrameworkElement JourneyDashboard(Data journey)
        {
            var root = Stack();
            root.Margin = new Thickness(0, 3, 0, 0);
            root.MaxWidth = 1060;
            AutomationProperties.SetAutomationId(root, "JourneyDashboard");
            var titleBar = new DockPanel();
            var edit = ActionButton("Изменить цель", delegate { center.Content = JourneyWorkspace(journey, true); });
            edit.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetAutomationId(edit, "JourneyEdit");
            DockPanel.SetDock(edit, Dock.Right);
            titleBar.Children.Add(edit);
            titleBar.Children.Add(ReferenceLabel(JourneyPage, 30, ReferenceText, true));
            root.Children.Add(titleBar);

            var hero = new Grid();
            hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            var course = Stack();
            course.Margin = new Thickness(0, 0, 20, 0);
            var title = ReferenceLabel(journey.S("title"), 24, ReferenceText, true);
            course.Children.Add(title);
            var stats = Label((journey.S("layout") == "RU" ? "Русская" : "Английская") + " раскладка   ·   Этапы "
                + journey.I("done") + " / " + journey.I("total"), 15, ReferenceMuted);
            stats.Margin = new Thickness(0, 6, 0, 10);
            course.Children.Add(stats);
            course.Children.Add(ReferenceProgress(100 * journey.I("done") / Math.Max(1, journey.I("total"))));
            hero.Children.Add(course);
            var reward = Stack();
            reward.Children.Add(ReferenceLabel("Уровень " + journey.S("level"), 20, ReferenceAccent, true));
            var xp = Label(journey.S("xp") + " XP всего", 14, ReferenceText);
            xp.Margin = new Thickness(0, 3, 0, 0);
            AutomationProperties.SetAutomationId(xp, "JourneyXP");
            reward.Children.Add(xp);
            reward.Children.Add(Label("До следующего уровня · " + Math.Max(0, journey.I("levelTarget") - journey.I("levelXp")) + " XP", 13, ReferenceMuted));
            var rewardPanel = new Border { Child = reward, BorderBrush = LivePalette.Paint("#4B6A63", "#B6CFC5"),
                BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(20, 0, 0, 0) };
            Grid.SetColumn(rewardPanel, 1);
            hero.Children.Add(rewardPanel);
            root.Children.Add(new Border { Child = hero, CornerRadius = new CornerRadius(15),
                Background = ReferenceGradient("#23463E", "#23343C", 12, "#E3F2E9", "#EFF7F4"), BorderBrush = LivePalette.Paint("#3F6359", "#A6C4B8"),
                BorderThickness = new Thickness(1), Margin = new Thickness(0, 14, 0, 0), Padding = new Thickness(20) });

            var next = journey.D("next");
            root.Children.Add(TypingSectionHeading(next.Exists ? "Ваши занятия" : "Маршрут пройден"));
            int index = 0;
            foreach (var step in journey.Items("steps"))
            {
                index++;
                bool current = next.Exists && step.S("id") == next.S("id");
                bool done = step.B("done");
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var number = Label(done ? "✓" : index.ToString(), 19, current || done ? PrimaryInk : ReferenceText, true);
                number.HorizontalAlignment = HorizontalAlignment.Center;
                number.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18),
                    Background = done || current ? PrimaryFill : ReferenceField, Child = number,
                    VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) });
                var text = Stack();
                string kind = step.S("kind");
                string mode = kind == "typing" ? "Печать" : kind == "live" ? "Live" : "Сочетания";
                text.Children.Add(Label(mode + (done ? "   ·   Пройдено" : current ? "   ·   Следующий этап" : ""),
                    12, current || done ? ReferenceAccent : ReferenceMuted, true));
                text.Children.Add(ReferenceLabel(step.S("title"), 17, ReferenceText, true));
                text.Children.Add(Label(step.S("description"), 13, ReferenceMuted));
                Grid.SetColumn(text, 1);
                row.Children.Add(text);
                var start = ActionButton(done ? "Повторить" : current ? "Начать этап" : "Начать", delegate { StartJourneyStep(step); }, current);
                start.VerticalAlignment = VerticalAlignment.Center;
                start.Margin = new Thickness(12, 0, 0, 0);
                start.Padding = new Thickness(13, 7, 13, 7);
                AutomationProperties.SetName(start, (done ? "Повторить" : "Начать") + " · " + step.S("title"));
                AutomationProperties.SetAutomationId(start, "JourneyStart-" + step.S("id"));
                AutomationProperties.SetItemType(start, kind);
                Grid.SetColumn(start, 2);
                row.Children.Add(start);
                var panel = new Border { Child = row, Background = current ? LivePalette.Paint("#203831", "#E1F0E9") : ReferencePanel,
                    BorderBrush = current ? LivePalette.Paint("#588978", "#6DA68F") : ReferenceEdge, BorderThickness = new Thickness(1),
                    Padding = new Thickness(14, 12, 14, 12), CornerRadius = new CornerRadius(11), Margin = new Thickness(0, 0, 0, 7) };
                root.Children.Add(panel);
            }
            var rules = Label(journey.S("xpHint"), 14, ReferenceMuted);
            rules.Margin = new Thickness(8, 7, 0, 6);
            root.Children.Add(new Expander { Header = Label("Как начисляется опыт", 14, ReferenceText, true),
                Content = rules, Foreground = ReferenceText, Margin = new Thickness(0, 7, 0, 0) });
            return root;
        }

        private void StartJourneyStep(Data step)
        {
            if (active || !EnsureMenuEngine()) return;
            var origin = journeyStep;
            journeyStep = step;
            switch (step.S("kind"))
            {
                case "typing":
                    StartTypingAttempt(step.S("target"), 0, 0, 0);
                    break;
                case "live":
                    labApp = step.S("target");
                    labMode = "sandbox";
                    labLevel = step.I("level");
                    StartLabAttempt(step.S("mission"), "mission", actionOverride: 0, timeOverride: 0, adaptiveGuide: true);
                    break;
                case "shortcuts":
                    var skills = library.Items("skills").Select(entry => entry.D("skill")).Where(item => !item.B("hidden")).ToArray();
                    var tabs = skills.Where(item => item.S("group") == "Вкладки" && item.I("tier") == 0).ToArray();
                    StartShortcutSeries(tabs.Length > 0 ? tabs : skills, 0, true, false, 5);
                    break;
            }
            if (!active) journeyStep = origin;
        }
    }
}
