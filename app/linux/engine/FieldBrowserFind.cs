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
