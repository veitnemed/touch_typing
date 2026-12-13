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
        for (int length = 3; length <= 5 && length < title.Length; length++)
        {
            for (int start = 0; start + length <= title.Length; start++)
            {
                string fragment = title.Substring(start, length);
                if (fragment.All(char.IsLetter) && Hits(fragment) is [var i] && Page.Rows[i] == goal.Row)
                    return fragment;
            }
        }
        return title;
    }
}
