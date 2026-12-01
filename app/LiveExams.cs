using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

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
            string id, Action start)
        {
            var button = ReferenceButton(start, 12);
            button.Padding = new Thickness(16);
            button.Background = ReferencePanel;
            button.BorderBrush = ReferenceEdge;
            button.BorderThickness = new Thickness(1);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.VerticalContentAlignment = VerticalAlignment.Stretch;
            var body = new DockPanel();
            var footer = Label(rule, 13, ReferenceAccent, true);
            footer.Margin = new Thickness(0, 14, 0, 0);
            DockPanel.SetDock(footer, Dock.Bottom);
            body.Children.Add(footer);
            var copy = Stack();
            if (status.Length > 0)
            {
                var label = Label(status, 12, ReferenceMuted);
                label.Margin = new Thickness(0, 0, 0, 4);
                copy.Children.Add(label);
            }
            copy.Children.Add(Label(name, 19, ReferenceText, true));
            if (description.Length > 0)
            {
                var line = Label(description, 14, ReferenceMuted);
                line.Margin = new Thickness(0, 5, 0, 0);
                copy.Children.Add(line);
            }
            body.Children.Add(copy);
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
                }));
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

        private FrameworkElement BuildTypingExamCatalog()
        {
            var body = Stack();
            foreach (var group in library.D("typing").Items("exams").GroupBy(exam => exam.S("language")))
            {
                string heading = group.Key == "RU" ? "Русская раскладка" :
                    group.Key == "EN" ? "Английская раскладка" : "Смена раскладки · RU ⇄ EN";
                body.Children.Add(TypingSectionHeading(heading));
                var grid = new Grid();
                foreach (var exam in group.OrderBy(item => item.I("stage")))
                {
                    string mode = exam.S("id");
                    string status = "Уровень " + exam.I("stage") +
                        (exam.B("passed") ? "   ·   Сдан" : exam.I("attempts") > 0 ? "   ·   Попыток " + exam.I("attempts") : "");
                    grid.Children.Add(ExamCard(exam.S("title"), exam.S("description"),
                        "Точность от " + exam.I("requiredAccuracy") + "%", status,
                        "TypingExam-" + mode, delegate { StartTypingExam(mode); }));
                }
                ArrangeTypingCards(grid, false);
                body.Children.Add(grid);
            }
            return body;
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
            var root = new Grid { Focusable = true, Background = ReferenceHomeSurface() };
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
            actions.Children.Add(back);
            actions.Children.Add(finish);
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
