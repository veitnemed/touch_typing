using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private void RenderTerminalCoach(Grid frame, Data state)
        {
            var coach = state.D("coach");
            bool finished = state.B("finished"), saved = state.B("saved", true);
            var footer = new Grid { Background = Ui.Brush("#202a37"), MinHeight = 126 };
            if (!finished || selectionDemoActive) footer.Height = 150;
            footer.ColumnDefinitions.Add(new ColumnDefinition());
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var messages = new StackPanel { Margin = new Thickness(18, 8, 12, 8) };
            if (finished)
            {
                string result = coach.S("summary");
                if (String.IsNullOrWhiteSpace(result)) result = state.S("feedback", state.S("task"));
                CoachLine(messages, result, 15, "#d9f1e4", true, "FieldResult");
                string keys = coach.S("keys");
                if (keys.Length > 0) CoachLine(messages, "Памятка: " + keys, 13, "#e4e9ef", false, "TerminalCoachKeys");
                CoachLine(messages, state.I("errors") + " ошибок  ·  " + state.N("seconds").ToString("0.#") + " с" + (state.B("newRecord") ? "  ·  Новый рекорд" : ""), 12, "#b5c5d4", false, null);
                if (!saved) CoachLine(messages, state.S("saveError", "Не удалось сохранить результат."), 12, "#ef9696", false, "TerminalCoachSaveError");
                string action = !saved ? "Enter / Ctrl+S — повторить сохранение  ·  Esc — в каталог" :
                    (coach.S("nextId").Length > 0 ? "Enter — следующий урок" : "Enter — в каталог") + "  ·  Ctrl+R — повторить  ·  Esc — в каталог";
                CoachLine(messages, action, 12, "#b5c5d4", false, "SelectionHint");
            }
            else
            {
                CoachLine(messages, state.S("task"), 15, "#edf2f7", true, "SelectionTask");
                CoachLine(messages, coach.S("explanation"), 13, "#c5d0dc", false, "TerminalCoachExplanation");
                string command = coach.S("command");
                if (command.Length > 0)
                {
                    var example = new TextBlock { Text = command + "  ↵ Enter", FontFamily = new FontFamily("Consolas"), FontSize = 14,
                        Foreground = Ui.Brush("#e8f3ec"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
                    AutomationProperties.SetAutomationId(example, "TerminalCoachCommand");
                    messages.Children.Add(example);
                }
                string feedback = state.S("feedback");
                if (feedback == "Готово к работе") feedback = "";
                if (feedback.Length > 0) CoachLine(messages, feedback, 12, state.B("failed") ? "#ef9696" : "#b5d8c3", false, "TerminalCoachFeedback");
                string help = coach.S("help");
                if (help.Length > 0 && !String.Equals(help, feedback, StringComparison.OrdinalIgnoreCase))
                    CoachLine(messages, help, 12, "#c7d4e0", false, "TerminalCoachHelp");
                CoachLine(messages, "F1 — подсказка  ·  " + (state.B("consumesEscape") ? "Esc — отмена" : "Esc — пауза"), 12, "#aebecd", false, "SelectionHint");
            }
            var scroll = new ScrollViewer { Content = messages, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, MaxHeight = 192, Focusable = false };
            footer.Children.Add(scroll);
            var progress = new StackPanel { Margin = new Thickness(8, 9, 18, 8), VerticalAlignment = VerticalAlignment.Top };
            CoachLine(progress, "УРОК  " + coach.I("number") + " / 10", 12, "#afbecd", true, "SelectionProgress");
            CoachLine(progress, coach.S("shell"), 12, "#afbecd", false, "TerminalCoachShell");
            if (!finished) progress.Children.Add(SelectionDemoButton());
            Grid.SetColumn(progress, 1); footer.Children.Add(progress);
            Grid.SetRow(footer, 1); frame.Children.Add(footer);
            if (finished) frame.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.IsRepeat) return;
                bool unsaved = !selectionState.B("saved", true);
                if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None) { e.Handled = true; LeaveSelection(); }
                else if (unsaved && (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None || e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control))
                { e.Handled = true; RetryFieldSave(); }
                else if (!unsaved && e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
                { e.Handled = true; AdvanceTerminalCoach(); }
                else if (!unsaved && e.Key == Key.R && Keyboard.Modifiers == ModifierKeys.Control)
                { e.Handled = true; RestartTerminalCoach(); }
            };
            center.Content = frame; frame.Focus();
        }

        private static void CoachLine(Panel target, string value, double size, string color, bool bold, string id)
        {
            if (String.IsNullOrWhiteSpace(value)) return;
            var text = ExpressText(value, size, color, bold);
            text.TextWrapping = TextWrapping.Wrap; text.Margin = new Thickness(0, 2, 0, 0);
            if (id != null) AutomationProperties.SetAutomationId(text, id);
            target.Children.Add(text);
        }

        private void AdvanceTerminalCoach()
        {
            string nextId = selectionState.D("coach").S("nextId");
            if (nextId.Length == 0) { LeaveSelection(); return; }
            if (selectionCapture != null) selectionCapture.Dispose(); selectionCapture = null;
            selectionRunning = false; StartSelection(nextId);
        }

        private void RestartTerminalCoach()
        {
            string id = selectionLessonId;
            if (selectionCapture != null) selectionCapture.Dispose(); selectionCapture = null;
            selectionRunning = false; StartSelection(id, true);
        }
    }
}
