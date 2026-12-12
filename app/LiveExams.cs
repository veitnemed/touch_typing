using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private static readonly string[] ExamLevels = { "Базовый", "Средний", "Продвинутый" };
        private TextBlock liveExamPosition;

        private static string ExamVerdict(bool complete, bool passed)
        {
            return !complete ? "Экзамен прерван" : passed ? "Экзамен сдан" : "Экзамен не сдан";
        }

        private static string LiveExamNotice(Data snapshot)
        {
            return "Ошибки в задании: " + snapshot.I("examStepErrors") + " из " + snapshot.I("examAttemptsPerHint", 3) +
                "   ·   Подсказки: " + snapshot.I("examHintsUsed") + " из " + snapshot.I("examHintLimit", 3);
        }

        private static Button ExamCard(string name, string description, string rule, string status,
            string id, Action start, string icon = "practice", double? progress = null, bool typing = false)
        {
            var button = ArcadeCard(start);
            var body = Stack();
            if (typing) ModeCard(button, LilacPanel, LilacEdge);
            body.Children.Add(ArcadeCardHeader(name, icon, typing ? LilacAccent : null));
            if (status.Length > 0)
            {
                var label = Label(status, 12, typing && !SystemParameters.HighContrast ? LilacAccent : ReferenceMuted, typing);
                label.Margin = new Thickness(0, 6, 0, 0);
                body.Children.Add(label);
            }
            if (description.Length > 0)
            {
                var line = Label(description, 13, ReferenceMuted);
                line.Margin = new Thickness(0, 6, 0, 0);
                body.Children.Add(line);
            }
            var details = Stack();
            details.Children.Add(Label(rule, 13, ReferenceText));
            if (progress.HasValue) details.Children.Add(new LiveArcadeRail { Progress = progress.Value,
                Margin = new Thickness(0, 7, 0, 0), Tint = typing ? LilacAccent : LiveArcadeStyle.Aqua });
            body.Children.Add(ArcadeCardFooter(details));
            button.Content = body;
            AutomationProperties.SetAutomationId(button, id);
            AutomationProperties.SetName(button, string.Join(". ", new[] { name, description, rule, status }
                .Where(value => value.Length > 0)));
            return button;
        }

        private FrameworkElement BuildLiveExamCatalog()
        {
            var catalog = Request("lab-catalog", "desktopProfile", labDesktopProfile);
            var app = catalog.Items("classes").FirstOrDefault(item => item.S("id") == labApp);
            var pageBody = PagePanel("Экзамен · " + (app == null ? ReferenceAppTitle() : app.S("title")),
                "После трёх ошибок в одном задании появляется подсказка. Третья подсказка завершает экзамен.");
            var back = ActionButton("‹  К списку Live", ReturnToLiveCatalog);
            back.HorizontalAlignment = HorizontalAlignment.Left;
            back.Margin = new Thickness(0, 0, 0, 14);
            AutomationProperties.SetAutomationId(back, "LiveExamsBack");
            pageBody.Children.Insert(0, back);
            var grid = new Grid();
            foreach (var exam in catalog.Items("exams").Where(item => item.S("app") == labApp).OrderBy(item => item.I("level")))
            {
                int level = exam.I("level");
                string rule = "Для зачёта · " + exam.I("required") + " из " + exam.I("total") + " верных ответов";
                string best = exam.B("passed") ? "Сдан" : exam.D("bestCorrect").Exists ?
                    "Лучший результат · " + exam.I("bestCorrect") + " из " + exam.I("total") : "";
                grid.Children.Add(ExamCard(ExamLevels[level], "", rule, best, "LiveExamLevel-" + level, delegate
                {
                    labLevel = level;
                    labMode = "drill";
                    StartLabAttempt("", "exam", actionOverride: 0, timeOverride: 0);
                }, progress: (double)exam.I("bestCorrect") / Math.Max(1, exam.I("total"))));
            }
            ArrangeTypingCards(grid, false);
            pageBody.Children.Add(grid);
            grid.Loaded += delegate
            {
                if (grid.Children.Count > 0)
                    grid.Children[Math.Min(Math.Max(labLevel, 0), grid.Children.Count - 1)].Focus();
            };
            return Scroll(pageBody);
        }

        private FrameworkElement BuildTypingExamCatalog(string language)
        {
            var exams = library.D("typing").Items("exams").Where(item => item.S("language") == language)
                .OrderBy(item => item.I("stage")).ToArray();
            var page = Stack();
            foreach (bool supplemental in new[] { false, true })
            {
                var group = exams.Where(item => item.B("supplemental") == supplemental).ToArray();
                if (group.Length == 0) continue;
                int passed = exams.Count(item => item.B("passed"));
                string heading = supplemental ? "ИСПЫТАНИЯ НА СКОРОСТЬ" : passed == 7 ? "РАССВЕТ  ·  Все 7 экзаменов сданы" :
                    "ОСНОВНОЙ ПУТЬ  ·  Всего сдано " + passed + " из 7";
                var groupTitle = Label(heading, 12, ReferenceMuted, true);
                groupTitle.Margin = new Thickness(0, supplemental ? 4 : 12, 0, 6);
                page.Children.Add(groupTitle);
                var grid = new Grid();
                int index = 0;
                foreach (var exam in group)
                {
                    if (!supplemental && group.Length == 5 && index == 3)
                    {
                        ArrangeTypingCards(grid, true, 3);
                        page.Children.Add(grid);
                        grid = new Grid();
                    }
                    index++;
                    string mode = exam.S("id");
                    string status = exam.B("passed") ? "Сдан" : exam.I("attempts") > 0 ? "Повторить" : "";
                    string rule = exam.I("minimumCpm") > 0 ? "От " + exam.I("minimumCpm") + " зн/мин  ·  до " +
                        exam.I("errorLimit") + " ошибок" : "Точность от " + exam.I("requiredAccuracy") + "%";
                    string record = exam.D("bestCpm").Exists ? "Рекорд · " + exam.I("bestCpm") + " зн/мин" : "";
                    string last = "";
                    if (exam.D("lastPassed").Exists)
                    {
                        string reason = exam.S("lastReason");
                        if (!exam.B("lastPassed") && reason == "time") last = "Не хватило времени";
                        else if (!exam.B("lastPassed") && reason == "errors") last = "Ошибки · " + exam.I("lastErrors") + " при лимите " + exam.I("errorLimit");
                        else
                        {
                            last = exam.B("lastPassed") ? "Сдан" : "Не сдан";
                            if (exam.D("lastCpm").Exists) last += " · " + exam.I("lastCpm") + " зн/мин";
                        }
                        if (exam.D("lastDone").Exists && exam.I("lastTotal") > 0) last += " · " + exam.I("lastDone") + "/" + exam.I("lastTotal");
                        last = "Последняя · " + last;
                    }
                    string[] examples = language == "RU" ? new[] { "дом · свет · путь", "Имена и заглавные буквы", "Реплики, запятые, точки", "Даты · время · суммы", "Скобки · проценты · №", "Короткие слова в быстром ритме", "Заглавные на скорости" } :
                        new[] { "sky · home · path", "Names and capital letters", "Quotes, commas, apostrophes", "Dates · time · amounts", "Brackets · addresses · symbols", "Short words at speed", "Capitals at speed" };
                    string[] marks = { "◇", "◒", "✧", "△", "✦", "↗", "»" };
                    string mark = marks[Math.Max(0, Math.Min(marks.Length - 1, exam.I("stage") - 1))];
                    var card = ArcadeCard(delegate { StartTypingExam(mode); });
                    card.MinHeight = 0;
                    card.Padding = new Thickness(12, 8, 12, 8);
                    ModeCard(card, LilacPanel, LilacEdge);
                    var body = Stack();
                    var header = new DockPanel();
                    var badge = Label(status, 12, LilacAccent, true);
                    badge.Margin = new Thickness(10, 0, 0, 0);
                    DockPanel.SetDock(badge, Dock.Right);
                    if (status.Length > 0) header.Children.Add(badge);
                    var title = Label(mark + "   " + exam.S("title"), 15, ReferenceText, true);
                    title.TextWrapping = TextWrapping.Wrap;
                    header.Children.Add(title);
                    body.Children.Add(header);
                    foreach (var line in new[] { examples[Math.Max(0, Math.Min(examples.Length - 1, exam.I("stage") - 1))], rule, record, last }.Where(value => value.Length > 0))
                    {
                        var label = Label(line, 13, line == record ? ReferenceText : ReferenceMuted);
                        label.TextWrapping = TextWrapping.Wrap;
                        label.Margin = new Thickness(0, 4, 0, 0);
                        body.Children.Add(label);
                    }
                    card.Content = body;
                    AutomationProperties.SetAutomationId(card, "TypingExam-" + mode);
                    AutomationProperties.SetName(card, string.Join(". ", new[] { exam.S("title"), language, rule, status, record, last }));
                    grid.Children.Add(card);
                }
                ArrangeTypingCards(grid, true, supplemental || group.Length == 5 ? 2 : 3);
                page.Children.Add(grid);
            }
            return page;
        }

        private void StartTypingExam(string mode)
        {
            if (!active && EnsureMenuEngine()) StartTypingAttempt(mode, 0, 0, 0);
        }

        private string ExamSubject(Data snapshot)
        {
            return labApp == "workday" ? ReferenceAppTitle() : snapshot.S("scenario", ReferenceAppTitle());
        }

        private FrameworkElement BuildLiveExamSession(Data initial)
        {
            // An exam has no simulated work surface, answer keycaps or F-key helpers.
            labDesktop = null;
            referenceHelpOpen = false;
            referenceErrorReview = null;
            var root = new Grid { Focusable = true, Background = Brushes.Transparent };
            var box = Stack();
            var heading = new DockPanel();
            labPause = ActionButton("Пауза · Esc", ToggleLabPause);
            AutomationProperties.SetAutomationId(labPause, "LabPause");
            DockPanel.SetDock(labPause, Dock.Right);
            heading.Children.Add(labPause);
            var topic = Label("Экзамен  /  " + ExamSubject(initial) + "  /  " + ExamLevels[labLevel], 15, ReferenceMuted, true);
            topic.VerticalAlignment = VerticalAlignment.Center;
            heading.Children.Add(topic);
            box.Children.Add(heading);
            liveExamPosition = Label("", 16, ReferenceAccent, true);
            liveExamPosition.Margin = new Thickness(0, 28, 0, 6);
            AutomationProperties.SetAutomationId(liveExamPosition, "LiveExamPosition");
            box.Children.Add(liveExamPosition);
            labTask = Label("", 32, ReferenceText, true);
            labTask.Height = 85;
            labTask.TextTrimming = TextTrimming.CharacterEllipsis;
            AutomationProperties.SetLiveSetting(labTask, AutomationLiveSetting.Polite);
            AutomationProperties.SetAutomationId(labTask, "LabTask");
            box.Children.Add(labTask);
            referenceScenarioProgress = new ProgressBar { Height = 8, Minimum = 0, Maximum = 1,
                Margin = new Thickness(0, 24, 0, 7), Foreground = ReferenceAccent, Background = ReferenceField,
                Template = ReferenceProgressTemplate() };
            AutomationProperties.SetAutomationId(referenceScenarioProgress, "LabScenarioProgress");
            box.Children.Add(referenceScenarioProgress);
            labStatus = Label("", 14, ReferenceMuted);
            AutomationProperties.SetAutomationId(labStatus, "LabStatus");
            box.Children.Add(labStatus);
            var actions = new WrapPanel { Margin = new Thickness(0, 18, 0, 0) };
            var back = ActionButton("К экзаменам", BackFromLab);
            var finish = ActionButton("Завершить", FinishLab);
            AutomationProperties.SetAutomationId(back, "LabBack");
            AutomationProperties.SetAutomationId(finish, "LabFinish");
            typingPaintControl = BuildTypingPaintControl();
            actions.Children.Add(back);
            actions.Children.Add(finish);
            actions.Children.Add(typingPaintControl);
            box.Children.Add(actions);
            var effects = new Grid();
            effects.Children.Add(box);
            referenceLabPulse = new LiveArcadePulse();
            effects.Children.Add(referenceLabPulse);
            var card = ReferenceLessonPanel(effects, new Thickness(28), 16);
            card.Margin = new Thickness(22);
            card.MaxWidth = 840;
            card.VerticalAlignment = VerticalAlignment.Center;
            root.Children.Add(card);
            CreateWorkoutPaint(root, root, null, card);
            return root;
        }

        private void RenderLiveExam()
        {
            int current = state.I("scenarioStep"), total = state.I("scenarioLength");
            liveExamPosition.Text = "Задание " + current + " из " + total +
                (labApp == "workday" ? "   ·   " + state.S("scenario") : "");
            labTask.Text = state.D("task").S("title");
            referenceScenarioProgress.Maximum = Math.Max(1, total);
            referenceScenarioProgress.Value = Math.Max(0, current - 1);
            UpdateLiveArcade(Math.Max(0, current - 1), total);
            string hint = state.S("examHintKeys", state.S("examHintText"));
            if (hint.Length == 0) hint = state.S("examHintText");
            labStatus.Text = paused ? "Пауза" : (hint.Length > 0 ? "Подсказка: " + hint + "   ·   " : "") + LiveExamNotice(state);
            labStatus.Foreground = state.S("feedback") == "error" ? Error : ReferenceMuted;
            labPause.Content = paused ? "Продолжить" : "Пауза · Esc";
        }
    }
}
