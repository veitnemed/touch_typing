using System;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class FieldBoard
{
    private (FieldPage Tab, string[] Row) browserFind;

    private bool CurrentBrowserFind => browserFind.Tab == Page && browserFind.Row != null &&
        Page.Current == browserFind.Row && browserFind.Row == Goal?.Row;

    private void ClearBrowserFind()
    {
        if (browserFind.Tab == Page) browserFind = default;
    }

    private void RememberBrowserFind()
    {
        if (!Page.Source.Browser) return;
        if (Page.Source == Goal?.Page && Page.Current == Goal.Row)
            browserFind = (Page, Page.Current);
        else ClearBrowserFind();
    }

    private void AcceptBrowserFind(FieldGoal goal)
    {
        bool used = goal.Action switch
        {
            FieldOp.Copy or FieldOp.Link => (pending ?? clip)?.FoundInPage == true,
            FieldOp.ReviseLink => clip?.FoundInPage == true,
            FieldOp.Bookmark => CurrentBrowserFind,
            _ => false
        };
        if (used) Practice?.Used(LiveSkillMap.Search);
        browserFind = default;
    }

    private string BrowserFindHint(WebDocument document)
    {
        var matches = document.Find(Page.Query);
        var goal = Goal;
        if (Page.Detail || Page.Source != goal.Page || goal.Row is not { Length: >= 3 })
            return matches.Length > 1 ? "F3 — следующее совпадение  ·  Esc — закрыть поиск" :
                "Esc — закрыть поиск";
        if (CurrentBrowserFind) return "Esc — закрыть поиск";
        if (BrowserQueryPointsToGoal(matches, goal))
            return "F3 — следующее совпадение  ·  Сверьте запись с заданием";
        string query = BrowserFindText(goal);
        bool selected = Math.Abs(input.Caret - input.Anchor) == input.Text.Length;
        return selected ? $"Введите «{query}»" : $"Ctrl+A — выделите запрос, затем введите «{query}»";
    }

    private bool BrowserQueryPointsToGoal(WebMatch[] matches, FieldGoal goal)
    {
        var targets = matches.Where(match => match.Row == goal.Index).ToArray();
        if (targets.Length == 0) return false;
        // A precise code, note fragment, or short name can already narrow the
        // list to the requested entry and its editions.
        if (matches.All(match => match.Row >= 0 && Page.Rows[match.Row][1] == goal.Row[1])) return true;
        // A fragment in an identifying field can help even with other hits.
        // A lone digit scattered through dates, codes and notes gives no cue.
        bool substantial = Page.Query.Count(char.IsLetterOrDigit) > 1;
        return targets.Any(match =>
            match.Node.EndsWith(".name", StringComparison.Ordinal) && (substantial || match.Length == goal.Row[1].Length) ||
            match.Node.EndsWith(".value", StringComparison.Ordinal) && (substantial || match.Length == goal.Row[2].Length) ||
            match.Node.EndsWith(".code", StringComparison.Ordinal) && match.Length == goal.Row[0].Length);
    }

    private string BrowserFindText(FieldGoal goal)
    {
        string title = goal.Row[1];
        if (DocumentFor(Page) is not { } document) return title;
        for (int length = 3; length <= 5 && length < title.Length; length++)
        {
            for (int start = 0; start + length <= title.Length; start++)
            {
                string fragment = title.Substring(start, length);
                if (!fragment.All(char.IsLetter)) continue;
                // Keep both showings. A useful cue teaches how to compare
                // the time or version, not how to look up a solution ID.
                var hits = document.Find(fragment);
                if (hits.Length > 0 && hits.All(m => m.Row >= 0 && m.Node.EndsWith(".name", StringComparison.Ordinal)
                    && Page.Rows[m.Row][1] == title)) return fragment;
            }
        }
        return title;
    }
}
