using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private void RenderTerminalCoach(Grid frame, Data state)
        {
            var coach = state.D("coach");
            bool finished = state.B("finished");
            if (finished)
            {
                var result = new StackPanel { Margin = new Thickness(18, 12, 18, 12) };
                CoachLine(result, coach.S("summary", state.S("feedback", state.S("task"))), 17, "#d9f1e4", true, "FieldResult");
                bool unsaved = SelectionHasUnsavedResult();
                selectionSaveRetry = null;
                if (unsaved)
                {
                    CoachLine(result, SelectionSaveMessage(), 12, "#ef9696", false, "TerminalCoachSaveError");
                    AppendSelectionSaveActions(result);
                }
                else
                {
                    string action = (coach.S("nextId").Length > 0 ? "Enter — следующий урок" : "Enter — в каталог") + "  ·  Ctrl+R — повторить  ·  Esc — в каталог";
                    CoachLine(result, action, 12, "#b5c5d4", false, "SelectionHint");
                }
                Grid.SetRow(result, 1); frame.Children.Add(result);
            }
            center.Content = frame; frame.Focus();
            if (SelectionHasUnsavedResult()) FocusSelectionSaveRetry();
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
            if (SelectionHasUnsavedResult()) { SelectionSaveBlocked(); return; }
            string nextId = selectionState.D("coach").S("nextId");
            if (nextId.Length == 0) { LeaveSelection(); return; }
            StartSelection(nextId);
        }

        private void RestartTerminalCoach()
        {
            if (SelectionHasUnsavedResult()) { SelectionSaveBlocked(); return; }
            string id = selectionLessonId;
            StartSelection(id, true);
        }
    }
}
