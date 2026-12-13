using System;
using System.Collections.Generic;
using System.Globalization;

namespace TouchTypingStudio;

internal sealed partial class FieldTerminal
{
    private readonly TerminalReuse reuse = new();
    internal TerminalReuse.Source ApplyKey(EditorKey key) => reuse.Apply(this, key);

    private sealed record LineEdit(string Before, int UndoCaret, TerminalReuse.Source[] BeforeOrigins,
        string After, int RedoCaret, TerminalReuse.Source[] AfterOrigins);
    private LineEdit[] savedDraftEdits;
    private int savedDraftIndex;
    private readonly List<LineEdit> lineEdits = [];
    private int lineEditIndex;

    private void EditLine(Action edit, bool completion = false)
    {
        if (!windows)
        {
            edit();
            return;
        }
        string before = Input;
        int caret = Caret, anchor = Anchor;
        edit();
        if (Input == before && (completion || caret == anchor || Caret != Anchor)) return;
        var origins = reuse.LineOrigins;
        if (origins.Length != 0 || completion)
            reuse.Edit(before, Input, Math.Min(caret, anchor), Caret,
                completion ? TerminalReuse.Source.Completion : TerminalReuse.Source.Typed);

        int removed = before.Length - Input.Length;
        int undoCaret = caret != anchor ? Math.Max(caret, anchor) : removed > 0 ? Caret + removed : caret;
        lineEdits.RemoveRange(lineEditIndex, lineEdits.Count - lineEditIndex);
        lineEdits.Add(new(before, undoCaret, origins, Input, Caret, reuse.LineOrigins));
        if (lineEdits.Count > InputLimit) lineEdits.RemoveAt(0);
        lineEditIndex = lineEdits.Count;
    }

    private void RestoreLineEdit(bool redo)
    {
        if (redo)
        {
            if (lineEditIndex == lineEdits.Count) return;
            var edit = lineEdits[lineEditIndex++];
            scene.SetFieldLine(edit.After, edit.RedoCaret);
            reuse.LineOrigins = edit.AfterOrigins;
        }
        else
        {
            if (lineEditIndex == 0) return;
            var edit = lineEdits[--lineEditIndex];
            scene.SetFieldLine(edit.Before, edit.UndoCaret);
            reuse.LineOrigins = edit.BeforeOrigins;
        }
    }

    private void ClearLineEdits()
    {
        savedDraftEdits = null;
        lineEdits.Clear();
        lineEditIndex = 0;
    }

    private void CancelLine(bool interrupt)
    {
        ClearLineEdits();
        reuse.Clear();
        scene.CancelFieldTerminal(interrupt);
    }

    private void RecallLine(Action recall)
    {
        bool recalled = Recalled;
        string before = Input;
        recall();
        if (!windows || recalled == Recalled && Input == before) return;
        if (!recalled && Recalled)
        {
            savedDraftEdits = lineEdits.ToArray();
            savedDraftIndex = lineEditIndex;
        }
        lineEdits.Clear();
        lineEditIndex = 0;
        if (recalled && !Recalled && savedDraftEdits != null)
        {
            lineEdits.AddRange(savedDraftEdits);
            lineEditIndex = savedDraftIndex;
            savedDraftEdits = null;
        }
    }
}

internal sealed partial class LabScene
{
    private sealed record FieldHistorySearch(string Prefix, string Draft, int Caret);
    private FieldHistorySearch fieldHistorySearch;
    private readonly bool fieldPowerShellHistory;
    private StringComparison TerminalHistoryComparison => fieldPowerShellHistory
        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    internal void SetFieldLine(string line, int caret)
    {
        TerminalInput = line;
        Active.Cursor = caret;
        Active.Status = "";
        Version++;
    }

    internal void EndFieldPrefixHistory() => fieldHistorySearch = null;

    internal void FieldPrefixHistory(bool forward)
    {
        if (commands.Count == 0) return;
        fieldHistorySearch ??= new(TerminalInput[..Active.Cursor], TerminalInput, Active.Cursor);
        if (commandIndex == commands.Count) historyDraft = TerminalInput;
        int direction = forward ? 1 : -1;
        for (int i = commandIndex + direction; i >= 0 && i < commands.Count; i += direction)
        {
            if (!commands[i].StartsWith(fieldHistorySearch.Prefix, StringComparison.OrdinalIgnoreCase)) continue;
            commandIndex = i;
            SetFieldLine(commands[i], fieldHistorySearch.Caret);
            return;
        }
        if (!forward || commandIndex == commands.Count) return;
        commandIndex = commands.Count;
        SetFieldLine(fieldHistorySearch.Draft, fieldHistorySearch.Caret);
    }

    internal void AcceptFieldHistoryMatch(string key)
    {
        // Accepting a match for editing exits at the search hit. Only Enter
        // invokes the command, through FieldTerminal.Submit.
        int hit = TerminalInput.IndexOf(Active.Query, TerminalHistoryComparison);
        Text("Right", "");
        Active.Cursor = key switch
        {
            "Left" => PreviousBoundary(TerminalInput, hit),
            "Right" => NextBoundary(TerminalInput, hit),
            _ => hit
        };
    }

    private const string PowerShellWordDelimiters = ";:,.[]{}()/\\|!?^&*-=+'\"–—―";

    private int FieldPowerShellWordEdge(bool left)
    {
        string line = TerminalInput;
        int[] starts = StringInfo.ParseCombiningCharacters(line);
        int index = ElementAtOrBefore(starts, line.Length, Active.Cursor);
        bool Word(int at) => !char.IsWhiteSpace(line[starts[at]]) && !PowerShellWordDelimiters.Contains(line[starts[at]]);
        if (left)
        {
            while (index > 0 && !Word(index - 1)) index--;
            while (index > 0 && Word(index - 1)) index--;
        }
        else
        {
            while (index < starts.Length && Word(index)) index++;
            while (index < starts.Length && !Word(index)) index++;
        }
        return index == starts.Length ? line.Length : starts[index];
    }

    internal void MoveFieldPowerShellWord(bool left, bool extend)
    {
        int position = FieldPowerShellWordEdge(left);
        Active.Select(extend ? Active.Anchor : position, position);
        Version++;
    }
}
