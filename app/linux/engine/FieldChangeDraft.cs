using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed record FieldDraftChange(string Caption, string Initial, string Value, string[] ShortForms,
    FieldPage Source, string Lookup);

internal sealed partial class FieldBoard
{
    private const int ChangeLine = 1;
    private const int ChangeLineLimit = 96;
    private QuickInput changeDraft;
    private sealed record ChangeEdit(string Text, int Anchor, int Caret, bool FromCurrentRecord = false);
    private readonly List<ChangeEdit> changeUndo = [];
    private bool changeTyping, changeReviewEditing, changeFromCurrentRecord;

    private bool EditingChangeDraft => changeDraft != null && At(Desk) &&
        Goal?.Action is FieldOp.Save or FieldOp.Send;
    private bool ChangeCaretVisible => EditingChangeDraft && (Goal.Action == FieldOp.Save || changeReviewEditing);

    private void PrepareChangeDraft()
    {
        if (plan.DraftChange is not { } change) return;
        messageLines.Add(change.Caption);
        messageLines.Add(change.Initial);
        changeDraft = new(ChangeLineLimit, change.Initial);
        changeDraft.Select(change.Initial.Length, change.Initial.Length);
    }

    private string ChangeDraftProblem()
    {
        if (plan.DraftChange is not { } change) return "";
        string value = string.Join(' ', changeDraft.Text.Trim().TrimEnd('.').Split((char[])null,
            StringSplitOptions.RemoveEmptyEntries));
        if (value.Length == 0) return $"Строка пуста. Впишите данные из записи «{change.Lookup}»";
        if (string.Equals(value, change.Value, StringComparison.OrdinalIgnoreCase) ||
            change.ShortForms.Contains(value, StringComparer.OrdinalIgnoreCase)) return "";
        return $"Данные в письме расходятся с записью «{change.Lookup}»";
    }

    private bool? ChangeDraftKey(EditorKey key)
    {
        if (!EditingChangeDraft) return null;
        if (key.Control && key.Key == "S")
        {
            changeTyping = false;
            string problem = ChangeDraftProblem();
            if (problem.Length > 0) { Reject(problem); return false; }
            bool wasEditing = changeReviewEditing;
            changeReviewEditing = false;
            if (Goal.Action == FieldOp.Save)
            {
                if (changeFromCurrentRecord)
                {
                    Practice?.Used(LiveSkillMap.Select);
                    Practice?.Used(LiveSkillMap.Copy);
                    Practice?.Used(LiveSkillMap.Text);
                }
                Accept();
                return true;
            }
            Notice("Черновик сохранён");
            return wasEditing;
        }
        if (key.Control && key.Enter)
        {
            changeTyping = false;
            if (Goal.Action == FieldOp.Save)
            {
                Notice("Сначала сохраните уточнение через Ctrl+S");
                return false;
            }
            string problem = ChangeDraftProblem();
            if (problem.Length > 0) { Reject(problem); return false; }
            Accept();
            return true;
        }
        if (key.Enter && key.Bare)
        {
            Notice("Сохранить черновик — Ctrl+S. Отправить письмо — Ctrl+Enter");
            return false;
        }
        if (key.Control && key.Key == "Z")
        {
            changeTyping = false;
            if (changeUndo.Count == 0) return false;
            var previous = changeUndo[^1];
            changeUndo.RemoveAt(changeUndo.Count - 1);
            changeDraft = new(ChangeLineLimit, previous.Text);
            changeDraft.Select(previous.Anchor, previous.Caret);
            changeFromCurrentRecord = previous.FromCurrentRecord;
            changeReviewEditing = true;
            messageLines[ChangeLine] = changeDraft.Text;
            Notice("Последняя правка строки отменена");
            return true;
        }

        bool printable = key.Printable.HasValue;
        bool motion = !key.Alt && key.Key is "Left" or "Right" or "Home" or "End";
        bool delete = (key.Bare || key.Control) && key.Key is "Backspace" or "Delete";
        bool command = key.Control && key.Key is "A" or "C" or "X" or "V";
        if (!(printable || motion || delete || command)) return null;

        var before = new ChangeEdit(changeDraft.Text, changeDraft.Anchor, changeDraft.Caret, changeFromCurrentRecord);
        bool appliedSource = false;
        if (key.Control && key.Key is "C" or "X")
        {
            changeTyping = false;
            string selected = changeDraft.Selected;
            if (selected.Length == 0) return false;
            clip = new(Desk, [[selected]], false, false, selected, revision, Partial: true);
            if (key.Key == "C")
            {
                changeReviewEditing = true;
                Notice("Фрагмент черновика скопирован");
                return true;
            }
            changeDraft.Insert("");
        }
        else if (key.Control && key.Key == "V")
        {
            if (clip?.Text is not { Length: > 0 } pasted || pasted.Any(char.IsControl))
            {
                Notice("Для этой строки нужен короткий фрагмент текста");
                return false;
            }
            if (changeDraft.Text.Length - changeDraft.Selected.Length + pasted.Length > ChangeLineLimit)
            {
                Notice("Скопируйте только текст после «Действует»");
                return false;
            }
            changeDraft.Insert(pasted);
            var change = plan.DraftChange;
            // Keep evidence for the exact fragment only, not a typist's
            // correct answer, an identical neighbouring record, or a no-op.
            appliedSource = clip is { Partial: true, Rows: [var row] } &&
                clip.Page == change.Source && clip.Revision == revision &&
                row[0].StartsWith(change.Lookup + ": ", StringComparison.Ordinal) &&
                pasted == change.Value && changeDraft.Text == change.Value;
        }
        else if (printable && changeDraft.Text.Length == ChangeLineLimit && changeDraft.Anchor == changeDraft.Caret)
        {
            Notice("Строка заполнена. Выделите текст, который хотите заменить");
            return false;
        }
        else changeDraft.Edit(key);

        bool changedText = before.Text != changeDraft.Text;
        if (changedText)
        {
            changeFromCurrentRecord = appliedSource;
            if (!printable || !changeTyping)
            {
                if (changeUndo.Count == 64) changeUndo.RemoveAt(0);
                changeUndo.Add(before);
            }
            messageLines[ChangeLine] = changeDraft.Text;
        }
        changeTyping = printable && (changedText || changeTyping);
        bool changed = changedText || before.Anchor != changeDraft.Anchor || before.Caret != changeDraft.Caret ||
            motion && !ChangeCaretVisible;
        if (changed)
        {
            changeReviewEditing = true;
            Notice("");
        }
        return changed;
    }
}
