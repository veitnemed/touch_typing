using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class FieldBoard
{
    private const int BrowserInputLimit = 96, BrowserEditLimit = 48;
    private sealed record BrowserEdit(string Text, int Anchor, int Caret, Clip Paste);
    private readonly List<BrowserEdit> browserUndo = [], browserRedo = [];
    private readonly Dictionary<FieldPage, BrowserEdit> addressDrafts = [];
    private Clip pastedAddress;
    private bool VerifiedAddressPaste => CopiedFromDraft && ReferenceEquals(pastedAddress, clip) && input.Text == clip.Text;
    private string PageAddressText => Page.Source.Path == "about:blank" ? "" : BrowserAddress(Page);
    private string BrowserSelection => input.Text[Math.Min(input.Anchor, input.Caret)..Math.Max(input.Anchor, input.Caret)];

    private void ResetBrowserEdits()
    {
        browserUndo.Clear();
        browserRedo.Clear();
        pastedAddress = null;
    }

    private BrowserEdit BrowserInputBefore() => new(input.Text, input.Anchor, input.Caret, pastedAddress);

    private void RestoreBrowserEdit(BrowserEdit edit)
    {
        input = BuildInput(edit.Text);
        input.Select(edit.Anchor, edit.Caret);
        pastedAddress = edit.Paste;
    }

    private static void RememberBrowserEdit(List<BrowserEdit> history, BrowserEdit edit)
    {
        history.Add(edit);
        if (history.Count > BrowserEditLimit) history.RemoveAt(0);
    }

    private bool UndoBrowserEdit(bool redo)
    {
        var from = redo ? browserRedo : browserUndo;
        var to = redo ? browserUndo : browserRedo;
        if (from.Count == 0) return false;
        RememberBrowserEdit(to, BrowserInputBefore());
        RestoreBrowserEdit(from[^1]);
        from.RemoveAt(from.Count - 1);
        return true;
    }

    private bool ReplaceBrowserSelection(string value)
    {
        int first = Math.Min(input.Anchor, input.Caret), last = Math.Max(input.Anchor, input.Caret);
        string next = input.Text[..first] + value + input.Text[last..];
        if (next.Length > BrowserInputLimit) return false;
        int caret = first + value.Length;
        input = BuildInput(next);
        input.Select(caret, caret);
        return true;
    }

    private string BrowserClipboardText(string selection)
    {
        // Chrome expands bare addresses copied from the full omnibox.
        // Our lesson sites all use reserved .test hosts. Leave fragments,
        // search queries and filenames alone. This is never proof of a link.
        if (field == "address" && selection.Length == input.Text.Length && !selection.Any(char.IsWhiteSpace)
            && !selection.Contains("://") && Uri.TryCreate("http://" + selection, UriKind.Absolute, out var url)
            && url.UserInfo.Length == 0 && url.Host.EndsWith(".test", StringComparison.OrdinalIgnoreCase))
            return url.AbsoluteUri;
        return selection;
    }

    private void EditBrowserInput(EditorKey key)
    {
        var before = BrowserInputBefore();
        if (key.Control && key.Key is "Z" or "Y" || key.Ctrl && key.Shift && !key.Alt && key.Key == "Z")
        {
            if (UndoBrowserEdit(key.Shift || key.Key == "Y")) BrowserInputChanged();
            return;
        }
        if (key.Control && key.Key is "C" or "X")
        {
            string selection = BrowserSelection;
            if (selection.Length == 0) return;
            if (key.Key == "C" && field == "address" && Page.Source.Browser && Page.Detail && selection == Page.Address &&
                input.Text == Page.Address) Copy(false, true);
            else
            {
                string text = BrowserClipboardText(selection);
                clip = new(Page.Source, [[text]], false, false, text, revision, Partial: true);
            }
            if (key.Key == "C") return;
            ReplaceBrowserSelection("");
            pastedAddress = null;
        }
        else if (key.Control && key.Key == "V")
        {
            if (clip == null) return;
            string text = string.Concat(clip.Text.Where(c => !char.IsControl(c)));
            if (text.Length == 0) return;
            if (!ReplaceBrowserSelection(text))
            {
                Notice("Текст целиком не помещается в поле");
                return;
            }
            pastedAddress = field == "address" && CopiedFromDraft && input.Text == clip.Text ? clip : null;
        }
        else
        {
            input.Edit(key);
            if (before.Text != input.Text) pastedAddress = null;
        }
        if (before.Text == input.Text && before.Paste == pastedAddress) return;
        RememberBrowserEdit(browserUndo, before);
        browserRedo.Clear();
        BrowserInputChanged();
    }

    private void BrowserInputChanged()
    {
        Notice("");
        if (field is "find" or "history")
        {
            Page.Query = input.Text;
            if (field == "history") { historyChecks.Clear(); Page.Cursor = 0; }
            else if (Page.Query.Length > 0) Find(0);
            else
            {
                Page.WebMatch = Page.WebLink = -1;
                Page.WebSelection = null;
                ClearBrowserFind();
            }
        }
        if (field == "tabs") Host(Page).TabSearchIndex = 0;
    }

    private void SaveBrowserAddress()
    {
        if (field != "address" || !IsSite || input.Text == PageAddressText && pastedAddress == null) return;
        addressDrafts[Page] = input.Text.Length > 0 ? BrowserInputBefore() :
            new(PageAddressText, 0, PageAddressText.Length, null);
    }

    private void RestoreBrowserAddress()
    {
        if (!addressDrafts.Remove(Page, out var saved)) return;
        BeginInput("address");
        RestoreBrowserEdit(saved);
    }

    private void FocusBrowserAddress()
    {
        if (field == "address") input.Select(0, input.Text.Length);
        else BeginInput("address", PageAddressText);
    }

    private void EscapeBrowserAddress()
    {
        if (input.Text == PageAddressText && pastedAddress == null) EndInput();
        else BeginInput("address", PageAddressText);
    }
}
