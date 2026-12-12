using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private bool selectionDemoActive, selectionDemoReady, selectionDemoIgnoreOpeningEnter;
        private Data[] selectionDemoSteps = new Data[0];
        private int selectionDemoIndex;
        private string selectionDemoTitle = "", selectionDemoObjective = "", selectionDemoFirstAction = "", selectionDemoFirstKeys = "", selectionDemoSession = "";
        private DispatcherTimer selectionDemoTimer;
        private double selectionDemoSavedNotebookScroll;
        private int selectionDemoSavedNotebookCell, selectionDemoSavedCaret;
        private string selectionDemoSavedNotebookSignature = "", selectionDemoSavedFile = "";
        private Dictionary<string, Point> selectionDemoSavedScroll;

        private Button SelectionDemoButton()
        {
            var button = ActionButton("Показать · F7", delegate { StartSelectionDemo(); });
            button.MinHeight = 24; button.Padding = new Thickness(7, 2, 7, 2);
            button.VerticalAlignment = VerticalAlignment.Top;
            button.FontSize = 11; button.Margin = new Thickness(0, 3, 0, 0);
            if (selectionDemoActive || selectionDemoReady) button.Visibility = Visibility.Hidden;
            AutomationProperties.SetAutomationId(button, "SelectionDemoShow");
            AutomationProperties.SetHelpText(button, "Посмотреть показ текущего задания, F7");
            return button;
        }

        private void StartSelectionDemo(bool ignoreOpeningEnter = false)
        {
            if (!selectionRunning || selectionState.B("paused") || selectionState.B("finished")) return;
            if (selectionDemoActive) StopSelectionDemo(true, false);
            var demo = Request("selection-demo");
            var steps = demo.Items("steps").Where(step => step.D("state").Exists).ToArray();
            if (steps.Length == 0) return;
            selectionDemoSteps = steps; selectionDemoIndex = 0;
            selectionDemoTitle = demo.S("title"); selectionDemoObjective = demo.S("objective"); selectionDemoFirstAction = steps[0].S("action");
            var firstKey = steps.FirstOrDefault(step => step.S("keys").Length > 0);
            selectionDemoFirstKeys = firstKey == null ? "" : firstKey.S("keys");
            if (selectionState.S("app") == "terminal")
            {
                var beforeEnter = steps.FirstOrDefault(step => step.S("keys") == "Enter" && step.D("state").S("input").Length > 0);
                if (beforeEnter != null) selectionDemoFirstKeys = beforeEnter.D("state").S("input");
            }
            selectionDemoSession = selectionState.S("session");
            selectionDemoSavedNotebookScroll = expressNotebookScroll; selectionDemoSavedNotebookCell = expressNotebookCell;
            selectionDemoSavedNotebookSignature = expressNotebookSignature; selectionDemoSavedFile = selectionLastRenderedFile;
            selectionDemoSavedCaret = selectionLastRenderedCaret;
            selectionDemoSavedScroll = new Dictionary<string, Point>(selectionScrollPositions);
            selectionDemoFieldScene = null;
            selectionDemoIgnoreOpeningEnter = ignoreOpeningEnter;
            selectionDemoReady = false; selectionDemoActive = true;
            if (selectionDemoTimer == null)
            {
                selectionDemoTimer = new DispatcherTimer(DispatcherPriority.Background);
                selectionDemoTimer.Tick += delegate
                {
                    if (!selectionDemoActive)
                    {
                        selectionDemoTimer.Stop();
                        if (selectionDemoReady) { selectionDemoReady = false; if (selectionRunning) RenderSelection(); }
                        return;
                    }
                    if (++selectionDemoIndex >= selectionDemoSteps.Length) { StopSelectionDemo(true, true); return; }
                    ShowSelectionDemoStep();
                };
            }
            ShowSelectionDemoStep();
        }

        private void ShowSelectionDemoStep()
        {
            if (!selectionDemoActive || selectionDemoIndex >= selectionDemoSteps.Length) return;
            selectionDemoTimer.Stop();
            int ms = Math.Max(300, Math.Min(2000, selectionDemoSteps[selectionDemoIndex].I("ms", 1700)));
            selectionDemoTimer.Interval = TimeSpan.FromMilliseconds(ms);
            RenderSelection();
            selectionDemoTimer.Start();
        }

        private void StopSelectionDemo(bool notifyEngine, bool redraw)
        {
            bool wasActive = selectionDemoActive;
            if (selectionDemoTimer != null) selectionDemoTimer.Stop();
            selectionDemoActive = false;
            selectionDemoIgnoreOpeningEnter = false;
            if (wasActive)
            {
                expressNotebookScroll = selectionDemoSavedNotebookScroll; expressNotebookCell = selectionDemoSavedNotebookCell;
                expressNotebookSignature = selectionDemoSavedNotebookSignature; selectionLastRenderedFile = selectionDemoSavedFile;
                selectionLastRenderedCaret = selectionDemoSavedCaret;
                selectionScrollPositions.Clear();
                if (selectionDemoSavedScroll != null) foreach (var item in selectionDemoSavedScroll) selectionScrollPositions[item.Key] = item.Value;
                selectionDemoSavedScroll = null; selectionDemoFieldScene = null;
            }
            selectionDemoReady = wasActive && notifyEngine && selectionRunning;
            selectionDemoSteps = new Data[0]; selectionDemoIndex = 0;
            if (wasActive && notifyEngine && selectionRunning)
                Request("selection-demo-end", "session", selectionDemoSession);
            selectionDemoSession = "";
            if (redraw && selectionRunning) RenderSelection();
            if (selectionDemoReady && selectionDemoTimer != null)
            { selectionDemoTimer.Interval = TimeSpan.FromMilliseconds(2400); selectionDemoTimer.Start(); }
        }

        private void DismissSelectionDemoReady()
        {
            if (!selectionDemoReady) return;
            selectionDemoReady = false;
            if (selectionDemoTimer != null) selectionDemoTimer.Stop();
        }

        private void RenderSelection()
        {
            if (!selectionRunning) return;
            Data original = selectionState;
            try
            {
                if (selectionDemoActive && selectionDemoIndex < selectionDemoSteps.Length)
                    selectionState = selectionDemoSteps[selectionDemoIndex].D("state");
                RenderSelectionCore();
            }
            finally { selectionState = original; }
            var frame = center.Content as Grid;
            if (frame == null || selectionState.B("paused") || selectionState.B("finished")) return;
            if (selectionDemoActive || selectionDemoReady) DrawSelectionDemoOverlay(frame);
        }

        private void DrawSelectionDemoOverlay(Grid frame)
        {
            int rows = Math.Max(1, frame.RowDefinitions.Count);
            if (selectionDemoActive)
            {
                var blocker = new Border { Background = Brushes.Transparent };
                Grid.SetRowSpan(blocker, rows);
                blocker.MouseDown += delegate(object sender, MouseButtonEventArgs e) { e.Handled = true; StopSelectionDemo(true, true); };
                frame.Children.Add(blocker);
            }
            bool field = selectionLessonId.StartsWith("field-");
            var panel = new Grid { Background = Ui.Brush("#1C2733"), MinHeight = field ? 0 : 65,
                VerticalAlignment = field ? VerticalAlignment.Stretch : VerticalAlignment.Bottom,
                Margin = new Thickness(0), ClipToBounds = true };
            panel.ColumnDefinitions.Add(new ColumnDefinition());
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var labels = new StackPanel { Margin = new Thickness(16, 5, 8, 5), VerticalAlignment = VerticalAlignment.Center };
            string caption = selectionDemoActive ? "ПОКАЗ  " + (selectionDemoIndex + 1) + " / " + selectionDemoSteps.Length +
                (selectionDemoObjective.Length > 0 ? "  ·  " + selectionDemoObjective : selectionDemoTitle.Length > 0 ? "  ·  " + selectionDemoTitle : "") :
                "ВАША ОЧЕРЕДЬ" + (selectionDemoObjective.Length > 0 ? "  ·  " + selectionDemoObjective : "");
            var heading = ExpressText(caption, 11, "#9fc9e3", true);
            heading.TextWrapping = TextWrapping.Wrap; heading.TextTrimming = TextTrimming.CharacterEllipsis; heading.MaxHeight = 30;
            heading.ToolTip = caption;
            AutomationProperties.SetAutomationId(heading, "SelectionDemoStatus"); labels.Children.Add(heading);
            string keys = selectionDemoActive ? selectionDemoSteps[selectionDemoIndex].S("keys") : selectionDemoFirstKeys;
            string action = selectionDemoActive ? selectionDemoSteps[selectionDemoIndex].S("action") : selectionDemoFirstAction;
            var instructionRow = new Grid { Margin = new Thickness(0, 3, 0, 0) };
            instructionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            instructionRow.ColumnDefinitions.Add(new ColumnDefinition());
            if (keys.Length > 0)
            {
                var keyText = ExpressText(keys, 12, "#d2edff", true);
                keyText.TextWrapping = TextWrapping.Wrap;
                AutomationProperties.SetAutomationId(keyText, "SelectionDemoKeys"); AutomationProperties.SetName(keyText, keys);
                var key = new Border { Child = keyText, Background = Ui.Brush("#36546b"), BorderBrush = Ui.Brush("#7299b2"),
                    BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 3, 7, 3),
                    Margin = new Thickness(0, 0, 9, 0), MaxWidth = 210, VerticalAlignment = VerticalAlignment.Center,
                    RenderTransform = new ScaleTransform(.94, .94), RenderTransformOrigin = new Point(.5, .5) };
                key.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(.35, 1, TimeSpan.FromMilliseconds(190)));
                ((ScaleTransform)key.RenderTransform).BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(.94, 1, TimeSpan.FromMilliseconds(190)));
                ((ScaleTransform)key.RenderTransform).BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(.94, 1, TimeSpan.FromMilliseconds(190)));
                instructionRow.Children.Add(key);
            }
            var instruction = new TextBlock { Text = action, TextWrapping = TextWrapping.Wrap, FontSize = 13,
                Foreground = Ui.Brush("#f0f5f8"), MaxHeight = field ? 38 : 44, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetAutomationId(instruction, "SelectionDemoAction"); Grid.SetColumn(instruction, 1); instructionRow.Children.Add(instruction);
            labels.Children.Add(instructionRow);
            panel.Children.Add(labels);
            var button = ActionButton(selectionDemoActive ? "Пропустить · F7" : "Показать · F7", delegate {
                if (selectionDemoActive) StopSelectionDemo(true, true); else StartSelectionDemo();
            });
            button.MinHeight = 29; button.VerticalAlignment = VerticalAlignment.Center; button.Margin = new Thickness(4, 4, 16, 4);
            AutomationProperties.SetAutomationId(button, selectionDemoActive ? "SelectionDemoSkip" : "SelectionDemoShow");
            Grid.SetColumn(button, 1); panel.Children.Add(button);
            if (field) Grid.SetRow(panel, Math.Min(1, rows - 1));
            else Grid.SetRowSpan(panel, rows);
            frame.Children.Add(panel);
        }
    }
}
