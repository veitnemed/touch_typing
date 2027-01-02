using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private Grid BuildResult(Data result, FrameworkElement backdrop)
        {
            bool live = page == HotkeysPage;
            var score = result.D(live ? "score" : "state");
            int seconds = live ? result.I("seconds") : score.I("seconds");
            int count = live ? result.I("solved") : score.I("count");
            double speed = live ? result.N("actionsPerMinute") : score.N("cpm");
            var series = result.Items("series").ToArray();
            double?[] tempo;
            double[] errors;
            if (live)
            {
                tempo = series.Select(point => point.Exists && point.Number() > 0
                    ? (double?)(60000.0 / point.Number()) : null).ToArray();
                errors = series.Select(point => point.Exists ? 0.0 : 1.0).ToArray();
            }
            else
            {
                tempo = series.Select(point => (double?)point.N("speed")).ToArray();
                int previous = 0;
                errors = series.Select(point =>
                {
                    int current = point.I("errors");
                    int difference = Math.Max(0, current - previous);
                    previous = current;
                    return (double)difference;
                }).ToArray();
            }
            return BuildPracticeResult(backdrop, score, seconds, count, speed, tempo, errors, live, result.S("presetTitle"),
                live ? result : score);
        }

        private Grid BuildPracticeResult(FrameworkElement backdrop, Data score, int seconds, int count,
            double speed, double?[] tempo, double[] errors, bool shortcuts, string presetTitle, Data examState)
        {
            var root = new Grid { Background = Brushes.Transparent };
            if (backdrop != null && LivePalette.IsLight)
            {
                backdrop.IsHitTestVisible = false;
                backdrop.IsEnabled = false;
                root.Children.Add(backdrop);
                root.Children.Add(new Border { Background = LivePalette.Paint("#D008050C", "#C8D3E2DE") });
            }
            bool countsActions = shortcuts || score.B("hasCommands");
            string countTitle = shortcuts ? "Выполнено" : countsActions ? "Действия" : "Знаки";
            int misses = shortcuts ? Math.Max(0, score.I("count") - score.I("correct")) : score.I("errors");
            string prefix = shortcuts ? "Shortcut" : "Typing";
            var card = Stack();
            bool exam = examState.B("examMode") || examState.B("isExam");
            var heading = ReferenceLabel(exam ? ExamVerdict(examState.B("finished"), examState.B("examPassed")) : "Результат", 29, ReferenceText, true);
            AutomationProperties.SetAutomationId(heading, "PracticeResult");
            AutomationProperties.SetHelpText(heading, countTitle + " " + count + ". Ошибки " + misses + ".");
            card.Children.Add(heading);
            string name = shortcuts ? (presetTitle.Length > 0 ? presetTitle : "Сочетания") : score.S("title", TypingPage);
            if (shortcuts && examState.D("shortcutReview").Exists)
                name = "Работа над ошибками  ·  " + ShortcutReviewPosition(examState.D("shortcutReview"));
            if (!shortcuts && score.B("isReview"))
            {
                int stage = Math.Max(1, score.I("reviewStage"));
                int total = Math.Max(stage, score.I("reviewTotalStages", 3));
                name = "Этап " + stage + "/" + total + "  ·  " + name;
            }
            if (exam)
            {
                if (examState.B("examTimed"))
                {
                    string failure = examState.S("examFailureReason");
                    if (failure == "time") name += "  ·  Время истекло";
                    if (failure == "errors") name += "  ·  Превышен лимит ошибок";
                }
                else
                {
                    name += "  ·  Подсказки: " + examState.I("examHintsUsed") + "/3";
                    if (examState.I("examHintsUsed") == 3) name += "  ·  Лимит подсказок исчерпан";
                }
            }
            var subtitle = ReferenceLabel(name, 15, ReferenceMuted, false);
            subtitle.Margin = new Thickness(0, 3, 0, 14);
            card.Children.Add(subtitle);
            int threshold = score.I("requiredAccuracy");
            if (exam && (threshold > 0 || examState.B("examTimed")))
            {
                double shortfall = Math.Max(0, threshold - score.N("accuracy"));
                string comparison = examState.B("examTimed") ? "Темп от " + examState.I("minimumCpm") +
                    " зн/мин  ·  Ошибки · " + misses + " при лимите " + examState.I("errorLimit") :
                    "Точность " + score.S("accuracyLabel") + "  ·  Порог " + threshold + "%";
                if (examState.B("finished") && shortfall > 0)
                    comparison += "  ·  Не хватило " + shortfall.ToString("0.##", CultureInfo.CurrentCulture) + " п. п.";
                var text = ReferenceLabel(comparison, 17,
                    SystemParameters.HighContrast ? SystemColors.WindowTextBrush : WarmAccent, true);
                AutomationProperties.SetAutomationId(text, "PracticeResultThreshold");
                var thresholdCard = ArcadeCardPanel(text, new Thickness(12, 9, 12, 9), 8, WarmPanel, WarmEdge);
                thresholdCard.Margin = new Thickness(0, 0, 0, 14);
                card.Children.Add(thresholdCard);
            }
            if (!shortcuts && score.S("examFeedback").Length > 0)
            {
                var feedback = ReferenceLabel(score.S("examFeedback"), 14, ReferenceText, true);
                feedback.TextWrapping = TextWrapping.Wrap;
                feedback.Margin = new Thickness(0, 0, 0, 12);
                AutomationProperties.SetAutomationId(feedback, "TypingExamFeedback");
                card.Children.Add(feedback);
            }
            if (!shortcuts && score.B("isReview"))
            {
                var penalty = ReferenceLabel("После ошибки обязательная пауза не менее 2 с", 12, ReferenceMuted, false);
                penalty.Margin = new Thickness(0, -6, 0, 12);
                card.Children.Add(penalty);
            }
            var metrics = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, -9, 14) };
            string time = shortcuts && count > 0 && seconds == 0 ? "< 1 с" :
                (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
            metrics.Children.Add(ReferenceResultMetric("time", "Время", time, ""));
            metrics.Children.Add(ReferenceResultMetric("count", countTitle, count.ToString(), ""));
            if (!shortcuts && score.D("textWpm").Exists)
                metrics.Children.Add(ReferenceResultMetric("speed", "Слов/мин", Format(score.N("textWpm")),
                    Format(score.N("textCpm")) + " зн/мин", "Одно условное слово — пять знаков."));
            else if (shortcuts && !examState.D("actionsPerMinute").Exists)
                metrics.Children.Add(ReferenceResultMetric("speed", "Действий/мин", "—",
                    count < 2 ? "От 2 действий" : "Интервал < 1 с"));
            else
                metrics.Children.Add(ReferenceResultMetric("speed", "Скорость", Format(speed), "действий/мин"));
            metrics.Children.Add(ReferenceResultMetric("accuracy", "Точность", shortcuts ? (score.I("count") > 0 ? Format(score.N("accuracy")) + "%" : "—") : score.S("accuracyLabel"), ""));
            card.Children.Add(metrics);
            if (!shortcuts && score.D("navigationStats").Exists)
                card.Children.Add(NavigationReport(score.D("navigationStats"), score.S("mode") == "NavigationSelection"));
            if (shortcuts)
            {
                var shortcutMistakes = examState.Items("shortcutMistakes").Take(3).ToArray();
                if (shortcutMistakes.Length > 0)
                {
                    var summary = Stack();
                    summary.Margin = new Thickness(0, 0, 0, 12);
                    var caption = ReferenceLabel("Частые промахи", 15, ReferenceText, true);
                    AutomationProperties.SetAutomationId(caption, "ShortcutMistakeSummary");
                    summary.Children.Add(caption);
                    foreach (var mistake in shortcutMistakes)
                        summary.Children.Add(ReferenceLabel(mistake.S("title") + "  ·  " + DisplayLabGesture(mistake.S("keys")) +
                            (mistake.S("sideHint").Length > 0 ? "  ·  " + mistake.S("sideHint") : "") +
                            "  ·  Ошибок " + mistake.I("errors"), 13, ReferenceMuted, false));
                    card.Children.Add(summary);
                }
            }
            else if (misses > 0)
            {
                card.Children.Add(ResultErrorBars(score, misses));
                if (score.S("focusSummary").Length > 0)
                    card.Children.Add(ReferenceLabel(score.S("focusSummary"), 14, ReferenceMuted, false));
            }
            else if (!shortcuts && count > 0 && score.B("finished"))
            {
                var clean = ReferenceLabel("Ни одной ошибки", 15, SystemParameters.HighContrast ? SystemColors.WindowTextBrush : WarmAccent, true);
                clean.Margin = new Thickness(0, 0, 0, 10);
                card.Children.Add(clean);
            }
            if (!shortcuts)
            {
                var slowKeys = score.Items("slowKeys").Take(2).ToArray();
                var slowPairs = score.Items("slowPairs").Take(1).ToArray();
                if (slowKeys.Length + slowPairs.Length > 0)
                {
                    string summary = "Медленно: " + string.Join("  ·  ", slowKeys.Select(item => TypingTimingBrief(item))
                        .Concat(slowPairs.Select(item => TypingTimingBrief(item, "pair"))));
                    var focus = ReferenceLabel(summary, 13, ReferenceMuted, false);
                    focus.Margin = new Thickness(0, 0, 0, 10);
                    card.Children.Add(focus);
                }
            }
            var details = ArcadeSection(ReferenceLabel("Разбор попытки", 15, ReferenceText, true), null);
            if (!SystemParameters.HighContrast)
            {
                details.Background = WarmPanel;
                details.BorderBrush = WarmEdge;
            }
            details.Focusable = true;
            referenceErrorReview = null;
            AutomationProperties.SetAutomationId(details, prefix + "ErrorReview");
            AutomationProperties.SetName(details, "Разбор попытки");
            var review = Stack();
            if (shortcuts)
                review.Children.Add(ReferenceLabel("Ошибки · " + misses, 14, ReferenceMuted, false));
            var confusions = shortcuts ? new Data[0] : score.Items("confusions").ToArray();
            if (confusions.Length > 0)
            {
                var confusionTitle = ReferenceLabel("Путаница клавиш · ожидалось → введено", 13, ReferenceText, true);
                confusionTitle.Margin = new Thickness(0, 10, 0, 4);
                review.Children.Add(confusionTitle);
                foreach (var item in confusions)
                    review.Children.Add(ReferenceLabel(item.S("layout") + " · " +
                        TypingTimingSymbol(item.S("expected")) + " → " + TypingTimingSymbol(item.S("typed")) +
                        " · ×" + item.I("count"), 12, ReferenceMuted, false));
            }
            if (tempo.Length > 0)
            {
                review.Children.Add(new LiveResultChart(tempo, errors) { Height = 130, Margin = new Thickness(0, 4, 0, 0) });
                review.Children.Add(ReferenceLabel("Скорость и ошибки по ходу занятия", 12, ReferenceMuted, false));
            }
            if (!shortcuts)
            {
                var timings = score.Items("keyTimings").ToArray();
                if (timings.Length > 0)
                {
                    var timingTitle = ReferenceLabel("Время по клавишам · медиана между принятыми нажатиями", 13, ReferenceText, true);
                    timingTitle.Margin = new Thickness(0, 10, 0, 4);
                    review.Children.Add(timingTitle);
                    foreach (var item in timings)
                        review.Children.Add(ReferenceLabel(TypingTimingText(item), 12, ReferenceMuted, false));
                }
                var pairs = score.Items("slowPairs").ToArray();
                if (pairs.Length > 0)
                {
                    var pairTitle = ReferenceLabel("Медленные связки", 13, ReferenceText, true);
                    pairTitle.Margin = new Thickness(0, 10, 0, 4);
                    review.Children.Add(pairTitle);
                    foreach (var item in pairs)
                        review.Children.Add(ReferenceLabel(TypingTimingText(item, "pair"), 12, ReferenceMuted, false));
                }
            }
            if (review.Children.Count > 0)
            {
                referenceErrorReview = details;
                details.Expanded += delegate { details.Content = review; };
                details.Collapsed += delegate { details.Content = null; };
                var reviewFrame = ArcadeCardPanel(details, new Thickness(10), 10, WarmPanel, WarmEdge);
                reviewFrame.Margin = new Thickness(0, 0, 0, 14);
                card.Children.Add(reviewFrame);
            }
            bool corrected = score.B("isReview") || score.B("isHistory");
            string nextRound = score.S("nextReviewId");
            bool followUp = nextRound.Length > 0, offered = shortcuts ? examState.B("reviewAvailable") : followUp || score.B("reviewAvailable");
            if (!shortcuts && score.B("examTimed") && score.B("examPassed") && !followUp) offered = false;
            Button corrective = null;
            if (shortcuts && offered)
            {
                corrective = ReferenceResultAction("Работа над ошибками", delegate { StartShortcutReview(examState.S("session")); },
                    "ShortcutStartReview", 2, true);
                corrective.Margin = new Thickness(0, 0, 0, 8);
                corrective.ToolTip = "40 сочетаний за три этапа";
                card.Children.Add(corrective);
            }
            else if (offered)
            {
                string sourceId = followUp ? nextRound : score.S("attemptId");
                string caption = followUp ? score.S("nextReviewCaption") :
                    score.B("examTimed") ? (score.S("examFailureReason") == "time" && misses == 0 ? "Тренировать темп" : "Разобрать ошибки") : "Работа над ошибками";
                corrective = ReferenceResultAction(caption, delegate {
                    StartMistakeReview(sourceId, score.B(followUp ? "nextReviewRequiresCapture" : "reviewRequiresCapture"));
                }, followUp ? "TypingNextReview" : "TypingStartReview", 2, true);
                corrective.Margin = new Thickness(0, 0, 0, 8);
                corrective.ToolTip = followUp && score.S("sourceMode").StartsWith("exam:", StringComparison.Ordinal) ?
                    "Контрольный этап проверит сложные клавиши и связки." :
                    followUp ? "Следующий этап того же объёма. Повторите трудные клавиши и связки." :
                    score.B("examTimed") ? "Два этапа тренировки по этой попытке" : "Три этапа по трудным клавишам и связкам этой попытки";
                card.Children.Add(corrective);
            }
            var actions = new UniformGrid { Margin = new Thickness(0, 0, -8, 0) };
            string sourceMode = score.B("isReview") ? score.S("sourceMode") : score.S("mode");
            bool catalogExam = !shortcuts && sourceMode.StartsWith("exam:", StringComparison.Ordinal);
            bool retryExam = catalogExam && (score.B("isReview") || !examState.B("examPassed"));
            Action chooseAction = ReturnToPracticeCatalog;
            if (catalogExam && score.B("isReview"))
            {
                chooseAction = delegate {
                    practiceCatalog = TypingPage;
                    typingCatalogSection = "exams";
                    var original = library.D("typing").Items("exams").Concat(library.D("typing").Items("practicalExams")).FirstOrDefault(item => item.S("id") == sourceMode);
                    if (original != null) typingCourseLanguage = original.S("language", typingCourseLanguage);
                    practiceOriginButton = "TypingExam-" + sourceMode;
                    ReturnToPracticeCatalog();
                };
            }
            var choose = ReferenceResultAction(practiceCatalog == PlanPage ? "К плану" : catalogExam ? "К экзаменам" : practiceCatalog == HotkeysPage ? "К сочетаниям" :
                practiceCatalog == EditorPage || practiceOriginButton == PythonStartId ? "В редактор" : practiceCatalog == ProgressPage ? "К прогрессу" :
                IsNavigationEditor(score.S("mode")) ? "К практике" : "К урокам",
                chooseAction, prefix + "Choose", corrective == null && !retryExam && !shortcuts ? 2 : 0, true);
            actions.Children.Add(choose);
            Button repeat = null;
            if (!corrected || catalogExam && score.B("isReview"))
            {
                Action retry = catalogExam ? (Action)delegate { StartTypingExam(sourceMode); } : RepeatStudioPractice;
                bool same = !shortcuts && score.B("canRepeatText");
                if (same)
                    actions.Children.Add(ReferenceResultAction("Тот же текст", () =>
                        StartTypingAttempt(score.S("mode"), score.I("level"), score.I("cycles") - 1, 0,
                            repeatSource: score.S("attemptId")), prefix + "SameText", 0, true));
                repeat = ReferenceResultAction(catalogExam ? "Пересдать" : same ? "Новый текст" : "Начать сначала", retry, prefix + "Repeat",
                    corrective == null && (retryExam || shortcuts) ? 2 : 0, true);
                actions.Children.Add(repeat);
            }
            actions.Columns = actions.Children.Count;
            card.Children.Add(actions);
            var primary = corrective ?? (retryExam || shortcuts ? repeat : choose) ?? choose;
            beginControl = primary;
            var scroll = new ScrollViewer { Content = ArcadeCardPanel(card, new Thickness(20), 12, WarmPanel, WarmEdge),
                MaxWidth = 735, Margin = new Thickness(16), VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Stretch, Focusable = false,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            ApplyLiveScrollStyle(scroll);
            root.Children.Add(scroll);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            { if (ReferenceEquals(center.Content, root)) primary.Focus(); }));
            return root;
        }

        private static string TypingTimingSymbol(string value)
        {
            string symbol = value == "·" || value == " " ? "Пробел" :
                value.Replace(" ", "␣").Replace("\n", "↵").Replace("\t", "⇥");
            return symbol.Length == 0 ? "—" : symbol;
        }

        private static string TypingTimingBrief(Data item, string field = "key")
        {
            int median = item.I("medianMs");
            return TypingTimingSymbol(item.S(field)) + " " + (median > 0 ? median + " мс" : "нет замера");
        }

        private static string TypingTimingText(Data item, string field = "key")
        {
            return TypingTimingSymbol(item.S(field)) + " · " +
                (item.I("medianMs") > 0 ? item.I("medianMs") + " мс" : "нет замера") +
                " · замеров: " + item.I("count") + " · ошибок: " + item.I("errors");
        }

        private static FrameworkElement ResultErrorBars(Data score, int total)
        {
            var rows = score.Items("errorBars").Take(3).ToArray();
            var content = Stack();
            var chartTitle = ReferenceLabel("Ошибки · " + total, 14, ReferenceText, true);
            AutomationProperties.SetAutomationId(chartTitle, "TypingErrorBars");
            AutomationProperties.SetHelpText(chartTitle, string.Join(", ", rows.Select(row => row.S("symbol") + " · " + row.I("count"))));
            content.Children.Add(chartTitle);
            foreach (var row in rows)
            {
                var line = new Grid { Margin = new Thickness(0, 5, 0, 0) };
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(98) });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
                var label = ReferenceLabel(row.S("symbol"), 13, ReferenceText, false);
                label.TextWrapping = TextWrapping.NoWrap;
                label.TextTrimming = TextTrimming.CharacterEllipsis;
                line.Children.Add(label);
                double fraction = Math.Max(0, Math.Min(1, row.N("count") / total));
                var track = new Grid
                {
                    Height = 6, VerticalAlignment = VerticalAlignment.Center
                };
                track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(fraction, GridUnitType.Star) });
                track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - fraction, GridUnitType.Star) });
                var trough = new Border { Background = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : WarmEdge, CornerRadius = new CornerRadius(3) };
                Grid.SetColumnSpan(trough, 2);
                track.Children.Add(trough);
                track.Children.Add(new Border { Background = SystemParameters.HighContrast ? SystemColors.HighlightBrush : WarmAccent, CornerRadius = new CornerRadius(3) });
                Grid.SetColumn(track, 1);
                line.Children.Add(track);
                var count = ReferenceLabel(row.I("count").ToString(), 13, ReferenceText, true);
                count.TextAlignment = TextAlignment.Right;
                Grid.SetColumn(count, 2);
                line.Children.Add(count);
                line.ToolTip = row.S("symbol") + " · " + row.I("count") + " из " + total;
                content.Children.Add(line);
            }
            var frame = ArcadeCardPanel(content, new Thickness(12, 9, 12, 9), 9, WarmPanel, WarmEdge);
            frame.Margin = new Thickness(0, 0, 0, 10);
            return frame;
        }
    }
}
