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
                if (!supplemental) page.Children.Add(groupTitle);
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
                    string status = exam.B("passed") ? "Сдан" : exam.I("attempts") > 0 ? "Повторить" : "Впереди";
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
                    var card = ArcadeCard(delegate { StartTypingExam(mode); });
                    card.MinHeight = 0;
                    card.Padding = new Thickness(12, 8, 12, 8);
                    ModeCard(card, Ui.Brush("#211f27"), Ui.Brush("#50485a"));
                    var body = Stack();
                    var header = new DockPanel();
                    var badge = Label(status, 12, Ui.Brush("#c9acf1"), true);
                    badge.Margin = new Thickness(10, 0, 0, 0); DockPanel.SetDock(badge, Dock.Right); header.Children.Add(badge);
                    var number = Label(exam.I("stage").ToString("00") + " / 07", 11, ReferenceMuted, true); header.Children.Add(number); body.Children.Add(header);
                    var content = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                    content.ColumnDefinitions.Add(new ColumnDefinition());
                    content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var labels = Stack(); labels.VerticalAlignment = VerticalAlignment.Center;
                    var title = Label(exam.S("title"), 15, ReferenceText, true);
                    title.TextWrapping = TextWrapping.Wrap; labels.Children.Add(title);
                    string visualRule = exam.I("minimumCpm") > 0 ? "От\u00a0" + exam.I("minimumCpm") + "\u00a0зн/мин\u00a0· до\u00a0" +
                        exam.I("errorLimit") + "\u00a0ошибок" : rule;
                    var ruleLabel = Label(visualRule, 12, ReferenceMuted); ruleLabel.TextWrapping = TextWrapping.Wrap;
                    ruleLabel.Margin = new Thickness(0, 4, 0, 0); labels.Children.Add(ruleLabel);
                    content.Children.Add(labels);
                    var picture = new TypingExamLandscape(exam.I("stage")) { Width = 128, Height = 70, Margin = new Thickness(8, 0, 0, 0) };
                    card.SizeChanged += delegate {
                        double artWidth = Math.Max(78, Math.Min(128, (card.ActualWidth - 180) * .65));
                        picture.Width = artWidth; picture.Height = 70 * artWidth / 128;
                    };
                    Grid.SetColumn(picture, 1); content.Children.Add(picture); body.Children.Add(content);
                    string history = string.Join(" · ", new[] { record, last }.Where(value => value.Length > 0));
                    if (history.Length > 0) card.ToolTip = history;
                    card.Content = body;
                    AutomationProperties.SetAutomationId(card, "TypingExam-" + mode);
                    AutomationProperties.SetName(card, string.Join(". ", new[] { exam.S("title"), language, rule, status, record, last }
                        .Where(value => value.Length > 0)));
                    grid.Children.Add(card);
                }
                ArrangeTypingCards(grid, true, supplemental || group.Length == 5 ? 2 : 3);
                FrameworkElement groupContent = grid;
                if (supplemental)
                {
                    var section = Stack();
                    section.Children.Add(groupTitle); section.Children.Add(grid);
                    groupContent = section;
                }
                if ((supplemental || group.Length == 5) && grid.Children.Count == 2)
                {
                    var centered = groupContent; centered.HorizontalAlignment = HorizontalAlignment.Center;
                    Action fit = delegate { double width = page.ActualWidth; if (width > 0) centered.Width = width >= 675 ? (width - 24) * 2 / 3 + 12 : width; };
                    page.SizeChanged += delegate { fit(); }; fit();
                }
                page.Children.Add(groupContent);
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
    internal sealed class TypingExamLandscape : FrameworkElement
    {
        private readonly int stage;
        internal TypingExamLandscape(int value) { stage = Math.Max(1, Math.Min(7, value)); IsHitTestVisible = false; }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (ActualWidth <= 0 || ActualHeight <= 0) return;
            dc.PushTransform(new ScaleTransform(ActualWidth / 128, ActualHeight / 70));
            var mask = new LinearGradientBrush();
            mask.StartPoint = new Point(0, 0); mask.EndPoint = new Point(1, 0);
            mask.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
            mask.GradientStops.Add(new GradientStop(Colors.White, .14));
            mask.GradientStops.Add(new GradientStop(Colors.White, .88));
            mask.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            dc.PushOpacityMask(mask);
            var verticalMask = new LinearGradientBrush();
            verticalMask.StartPoint = new Point(0, 0); verticalMask.EndPoint = new Point(0, 1);
            verticalMask.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
            verticalMask.GradientStops.Add(new GradientStop(Colors.White, .14));
            verticalMask.GradientStops.Add(new GradientStop(Colors.White, .80));
            verticalMask.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            dc.PushOpacityMask(verticalMask);
            string[] ambient = { "#B5786E", "#787094", "#7A6685", "#6E5B8C", "#8A6687", "#8F6B87", "#C4797A" };
            string[] lights = { "#FFBF7A", "#D6D4E8", "#E0C4C4", "#C9C7F5", "#FFC78E", "#FAC399", "#FFC985" };
            Brush dark = Ui.Brush("#29293B"), pale = Ui.Brush("#DED1D4"), ink = Ui.Brush("#51445F"), light = Ui.Brush(lights[stage - 1]);
            var haze = new RadialGradientBrush((Color)ColorConverter.ConvertFromString(ambient[stage - 1]), Colors.Transparent);
            haze.Opacity = .44; dc.DrawEllipse(haze, null, new Point(70, 38), 67, 55);
            Action<string, Brush, double> shape = delegate(string path, Brush brush, double opacity)
            { dc.PushOpacity(opacity); dc.DrawGeometry(brush, null, Geometry.Parse(path)); dc.Pop(); };
            Action<double, double, double, double, Brush, double> rect = delegate(double x, double y, double w, double h, Brush brush, double opacity)
            { dc.PushOpacity(opacity); dc.DrawRectangle(brush, null, new Rect(x, y, w, h)); dc.Pop(); };
            Action<double, double, double, double, Brush, double, double> line = delegate(double x1, double y1, double x2, double y2, Brush brush, double opacity, double width)
            { dc.PushOpacity(opacity); dc.DrawLine(new Pen(brush, width), new Point(x1, y1), new Point(x2, y2)); dc.Pop(); };
            Action<double, double, double, Brush, double> circle = delegate(double x, double y, double radius, Brush brush, double opacity)
            { dc.PushOpacity(opacity); dc.DrawEllipse(brush, null, new Point(x, y), radius, radius); dc.Pop(); };
            if (stage == 1)
            {
                circle(87, 30, 18, light, .10); shape("M 13,61 L 37,51 75,53 111,63 128,70 0,70 Z", ink, .78);
                shape("M 65,36 L 84,23 105,37 Z", dark, .95); rect(69, 36, 32, 23, pale, .75); rect(81, 41, 9, 10, light, .96); rect(94, 44, 5, 15, dark, .75);
                line(14,58,61,58,pale,.55,2); foreach (int x in new[] { 23,38,53 }) line(x,59,x,68,pale,.38,1.4);
            }
            else if (stage == 2)
            {
                circle(91,13,4,light,.75); line(15,58,113,58,ink,.66,1.4);
                shape("M 28,54 L 101,54 91,63 41,63 Z", dark,.95); line(65,13,65,53,pale,.95,1.7);
                shape("M 61,17 L 61,50 31,50 Z",pale,.92); shape("M 70,20 L 70,50 94,50 Z",light,.74); line(42,67,88,67,light,.35,1);
            }
            else if (stage == 3)
            {
                circle(101,13,4,light,.68); rect(8,41,112,12,pale,.75);
                shape("M 40,53 C 42,40 86,40 88,53 Z",dark,.94); line(8,40,120,40,light,.76,2);
                foreach (int x in new[] { 20,42,86,108 }) line(x,33,x,40,pale,.7,1.3); line(16,63,112,63,ink,.65,1);
            }
            else if (stage == 4)
            {
                shape("M 7,65 L 34,55 55,58 83,49 119,62 128,70 0,70 Z",ink,.86); rect(45,37,38,21,pale,.74);
                shape("M 45,37 A 19,19 0 0 1 83,37 Z",pale,.87); line(64,19,64,37,dark,.8,2); rect(60,45,8,13,dark,.75);
                line(86,9,111,3,light,.85,1.8); circle(85,9,2,light,.9); circle(18,15,1,pale,.75); circle(33,7,1,pale,.75); circle(112,25,1,pale,.75);
            }
            else if (stage == 5)
            {
                circle(79,24,21,light,.10); shape("M 29,70 L 43,53 58,50 71,54 94,47 116,65 128,70 Z",ink,.95);
                shape("M 61,54 L 65,19 76,19 80,54 Z",pale,.93); rect(63,16,15,4,dark,.95); rect(66,12,9,5,light,1);
                shape("M 64,12 L 70.5,7 77,12 Z",dark,.95); rect(69,35,4,8,dark,.8); shape("M 62,16 L 39,11 39,22 Z",light,.16);
            }
            else if (stage == 6)
            {
                line(9,57,119,57,pale,.44,1.2); shape("M 14,50 L 24,36 91,36 108,40 117,50 117,54 14,54 Z",pale,.86);
                shape("M 25,39 L 46,39 46,45 20,45 Z",dark,.82); foreach (int x in new[] { 51,65,79,93 }) rect(x,39,9,6,dark,.77);
                line(17,51,110,51,light,.75,1.4); foreach (int x in new[] { 34,59,85,105 }) circle(x,56,2.5,dark,.9); line(4,62,38,62,ink,.6,1);
            }
            else
            {
                circle(61,52,16,light,.80); shape("M 0,60 L 25,54 50,59 82,54 109,57 128,54 128,70 0,70 Z",ink,.73);
                circle(94,22,12,light,.90); shape("M 83,24 L 105,24 99,35 89,35 Z",light,.90);
                line(89,35,91,41,pale,.8,1); line(91,41,97,41,pale,.8,1); line(97,41,99,35,pale,.8,1); rect(91,41,6,3,dark,.9); line(26,64,73,64,light,.35,1);
            }
            dc.Pop(); dc.Pop(); dc.Pop();
        }
    }

}
