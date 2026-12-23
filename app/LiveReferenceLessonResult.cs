using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private bool HandleReferenceResultKey(Key key)
        {
            if (referenceErrorReview == null || !referenceErrorReview.IsKeyboardFocusWithin ||
                Keyboard.Modifiers != ModifierKeys.None || (key != Key.Space && key != Key.Enter)) return false;
            referenceErrorReview.IsExpanded = !referenceErrorReview.IsExpanded;
            return true;
        }

        private FrameworkElement MakeReferenceLabResult(Data result, FrameworkElement backdrop)
        {
            var outer = new Grid { Background = Brushes.Transparent };
            if (backdrop != null && LivePalette.IsLight)
            {
                backdrop.IsHitTestVisible = false;
                backdrop.IsEnabled = false;
                outer.Children.Add(backdrop);
                outer.Children.Add(new Border { Background = LivePalette.Paint("#D008050C", "#C8D3E2DE") });
            }
            bool examFailed = result.B("examFailed");
            bool complete = result.B("completed") || examFailed;
            bool exam = result.B("examMode") || InLiveExam;
            int count = result.I("solved"), seconds = result.I("seconds"), errors = result.I("errors");
            string title = exam ? ExamVerdict(complete, result.B("examPassed")) : "Результат";
            string summary = state.S("scenario", ReferenceAppTitle());
            if (string.IsNullOrWhiteSpace(summary)) summary = ReferenceAppTitle();
            if (exam) summary = ExamSubject(state) + "  ·  " + ExamLevels[labLevel] +
                "  ·  Для зачёта " + result.I("examRequired") + " из " + result.I("examTotal") + " верных ответов";
            if (examFailed) summary += ". Лимит подсказок исчерпан.";
            if (!exam && state.S("routeKind") == "recorded-loop") summary += "   ·   Пройдено кругов " + state.I("recordedLaps");
            var card = Stack();
            KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.Continue);

            var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 17) };
            var badge = new Border { Width = 56, Height = 56,
                CornerRadius = new CornerRadius(10), Background = SystemParameters.HighContrast ? SystemColors.ControlBrush : WarmPanel,
                Child = new TextBlock { Text = exam && !result.B("examPassed") ? "—" : "✓", FontSize = 30,
                    Foreground = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : WarmAccent,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            badge.Margin = new Thickness(0, 0, 17, 0);
            badge.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(badge, Dock.Left);
            heading.Children.Add(badge);
            var headingText = Stack();
            headingText.VerticalAlignment = VerticalAlignment.Center;
            var titleLabel = ReferenceLabel(title, 29, ReferenceText, true);
            AutomationProperties.SetAutomationId(titleLabel, "LabResult");
            if (labDesktop != null && labDesktop.WitnessPythonEditor)
            {
                var snapshot = state.D("scene");
                var selected = snapshot.Items("windows").FirstOrDefault(item => item.B("active") && item.S("app") == "code");
                AutomationProperties.SetItemType(titleLabel, result.I("solved").ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    ":" + labDesktop.PythonEditorWitness(snapshot, selected));
            }
            if (verifyMode && labDesktop != null &&
                Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_BROWSER_CLONE") == "1")
                AutomationProperties.SetItemType(titleLabel, labDesktop.BrowserPracticeWitness(state.D("scene")));
            if (HasNotebookHandoffWitness(state))
                AutomationProperties.SetItemType(titleLabel, NotebookHandoffWitness(state));
            AutomationProperties.SetHelpText(titleLabel, exam ? summary : "Выполнено " + count + ". Ошибки " + errors + ". Рекорд " +
                result.I("record") + ". " + (complete ? "Цель занятия выполнена." : "Занятие сохранено."));
            headingText.Children.Add(titleLabel);
            headingText.Children.Add(ReferenceLabel(summary, 16, ReferenceMuted, false));
            heading.Children.Add(headingText);
            card.Children.Add(heading);

            var metrics = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -9, 17) };
            metrics.Children.Add(ReferenceResultMetric("time", "Время", (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00"), ""));
            metrics.Children.Add(exam ? ReferenceResultMetric("count", "Верных ответов",
                result.I("examCorrect") + " / " + result.I("examTotal"), "") : ReferenceResultMetric("count", "Действия", count.ToString(), ""));
            metrics.Children.Add(exam ? ReferenceResultMetric("accuracy", "Ошибки", errors.ToString(), "") :
                ReferenceResultMetric("speed", "Темп", Format(count * 60.0 / Math.Max(1, seconds)), "д/мин"));
            card.Children.Add(metrics);

            if (result.D("sourceReview").Exists)
            {
                var source = result.D("sourceReview");
                var receipt = Stack();
                var sourceCode = ReferenceLabel("Код сверки: " + source.S("code"),15,LivePalette.Paint("#79DDFE", "#2B6547"),true);
                AutomationProperties.SetAutomationId(sourceCode, "LabSourceReviewCode");
                receipt.Children.Add(sourceCode);
                var address = ReferenceLabel(source.S("url"),13,ReferenceMuted,false);
                AutomationProperties.SetAutomationId(address, "LabSourceReviewAddress");
                address.TextWrapping = TextWrapping.Wrap;
                receipt.Children.Add(address);
                receipt.Margin = new Thickness(0,0,0,11);
                card.Children.Add(receipt);
            }

            if (result.S("diskCapacityConclusion").Length > 0)
            {
                var verdict = ReferenceLabel(result.S("diskCapacityConclusion"), 14, ReferenceText, false);
                verdict.Margin = new Thickness(0, 0, 0, 11);
                AutomationProperties.SetAutomationId(verdict, "LabDiskCapacityConclusion");
                card.Children.Add(verdict);
            }

            if (!exam)
            {
                var details = new Expander { Header = ReferenceLabel("Работа над ошибками", 16, ReferenceText, true),
                    Foreground = ReferenceText, Padding = new Thickness(12), IsExpanded = false };
                AutomationProperties.SetAutomationId(details, "LabErrorReview");
                AutomationProperties.SetName(details, "Работа над ошибками");
                referenceErrorReview = details;
                var expanded = Stack();
                var accuracy = ReferenceLabel("Точность: " + Format(result.N("accuracy")) + "%", 15, ReferenceText, true);
                AutomationProperties.SetAutomationId(accuracy, "ResultMetric-accuracy");
                expanded.Children.Add(accuracy);
                expanded.Children.Add(ReferenceLabel("Ошибки: " + errors + "   ·   Рекорд: " + result.D("record").Value("—"), 14, ReferenceMuted, false));
                foreach (var mistake in result.Items("weak").Take(5))
                    expanded.Children.Add(ReferenceLabel(mistake.S("title", mistake.S("id")) + " ×" + mistake.I("errors"), 13, ReferenceMuted, false));
                expanded.Margin = new Thickness(7, 8, 7, 3);
                // Do not attach hidden review metrics to the running or collapsed automation tree.
                details.Expanded += delegate { details.Content = expanded; };
                details.Collapsed += delegate { details.Content = null; };
                var review = ArcadeCardPanel(details, new Thickness(4, 6, 4, 6), 12, WarmPanel, WarmEdge);
                review.MinHeight = 56;
                review.Margin = new Thickness(0, 1, 0, 17);
                card.Children.Add(review);
            }

            if (exam && result.Items("weak").Any())
            {
                var missed = Stack();
                missed.Children.Add(ReferenceLabel("Что повторить", 16, ReferenceText, true));
                foreach (var question in result.Items("weak"))
                    missed.Children.Add(Label(question.S("title"), 14, ReferenceMuted));
                var review = ArcadeCardPanel(missed, new Thickness(13), 10, WarmPanel, WarmEdge);
                review.Margin = new Thickness(0, 0, 0, 12);
                card.Children.Add(review);
            }

            var actions = new UniformGrid { Columns = exam ? 2 : 3, Margin = new Thickness(0, 0, -8, 0) };
            string backTitle = LabBackTitle;
            var exit = ReferenceResultAction(backTitle, ReturnToLabSelection, "LabChooseClass", 0, true);
            var restart = ReferenceResultAction(exam ? "Сдать ещё раз" : "Начать сначала", RestartLab, "LabRepeat", 1, true);
            beginControl = restart;
            actions.Children.Add(exit); actions.Children.Add(restart);
            actions.Columns = actions.Children.Count;
            card.Children.Add(actions);

            var inner = ArcadeCardPanel(card, new Thickness(20), 12, WarmPanel, WarmEdge);
            var scroll = new ScrollViewer { Content = inner, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Stretch, MaxWidth = 614, Margin = new Thickness(16), Focusable = false };
            ApplyLiveScrollStyle(scroll);
            outer.Children.Add(scroll);
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(delegate
            { if (ReferenceEquals(center.Content, outer)) restart.Focus(); }));
            return outer;
        }

        private static BitmapSource ResultIcon(string name)
        {
            var source = new BitmapImage();
            using (var stream = typeof(LiveStudio).Assembly.GetManifestResourceStream("TouchTyping.Result." + name + ".png"))
            {
                if (stream == null) throw new InvalidOperationException("Отсутствует значок результата: " + name);
                source.BeginInit();
                source.CacheOption = BitmapCacheOption.OnLoad;
                source.StreamSource = stream;
                source.EndInit();
            }
            source.Freeze();
            return source;
        }

        private static FrameworkElement ReferenceResultMetric(string icon, string title, string value, string unit, string explanation = null)
        {
            var stack = Stack();
            stack.VerticalAlignment = VerticalAlignment.Center;
            var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 5),
                HorizontalAlignment = HorizontalAlignment.Center };
            var image = new Image { Source = ResultIcon(icon), Width = 18, Height = 18,
                Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(image, Dock.Left);
            heading.Children.Add(image);
            heading.Children.Add(ReferenceLabel(title, 13, ReferenceMuted, false));
            stack.Children.Add(heading);
            var valueText = ReferenceLabel(value, 29, SystemParameters.HighContrast ? SystemColors.WindowTextBrush : WarmAccent, true);
            valueText.TextAlignment = TextAlignment.Center;
            AutomationProperties.SetAutomationId(valueText, "ResultMetric-" + icon);
            AutomationProperties.SetName(valueText, title + " " + value + (unit.Length == 0 ? "" : " " + unit));
            stack.Children.Add(new Viewbox { Child = valueText, Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center });
            var unitText = ReferenceLabel(unit, 12, ReferenceMuted, false);
            if (explanation != null) unitText.ToolTip = explanation;
            unitText.Visibility = unit.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            unitText.TextAlignment = TextAlignment.Center;
            stack.Children.Add(unitText);
            var frame = ArcadeCardPanel(stack, fill: WarmPanel, edge: WarmEdge);
            frame.Padding = new Thickness(11);
            frame.MinHeight = 96;
            frame.Margin = new Thickness(0, 0, 9, 0);
            return frame;
        }

        private static Button ReferenceResultAction(string title, Action action, string id, int role, bool result = false)
        {
            var button = ReferenceButton(action, 7);
            bool warm = result && !SystemParameters.HighContrast;
            bool emphasized = role == 2 || result && role == 1;
            var ink = warm && emphasized ? WarmActionInk : role == 2 ? PrimaryInk : ReferenceText;
            var text = ReferenceLabel(title, 15, ink, true);
            text.TextAlignment = TextAlignment.Center;
            button.Content = text;
            button.Margin = new Thickness(0, 0, 8, 0);
            button.Padding = new Thickness(6, 6, 6, 6);
            button.MinHeight = 51;
            button.Background = warm ? emphasized ? WarmAction : WarmPanel :
                role == 2 ? PrimaryFill : role == 1 ? ReferencePrimary : ReferencePanel;
            button.BorderBrush = warm ? emphasized ? WarmAction : WarmEdge : role == 2 ? PrimaryFill : ReferenceEdge;
            button.BorderThickness = new Thickness(1);
            AutomationProperties.SetAutomationId(button, id);
            AutomationProperties.SetName(button, title);
            return button;
        }
    }
}
