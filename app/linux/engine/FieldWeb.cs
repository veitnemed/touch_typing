using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class FieldBoard
{
    // One immutable document per issued URL. The cursor, query and keyboard
    // target still belong to each tab. Closing a tab doesn't discard the site.
    private readonly Dictionary<(FieldPage Site, int Row), WebDocument> webDocuments = [];

    private WebDocument DocumentFor(FieldPage view)
    {
        FieldPage source = view.Source;
        if (!source.Browser || source == Desk || InternalPage(view) || source.StoredRows.Count == 0) return null;
        int detail = view.Detail && view.Current != null ? view.Cursor : -1;
        if (webDocuments.TryGetValue((source, detail), out var cached)) return cached;
        var publication = WebPublication.Open(source);
        WebItem[] items;
        WebLink[] links = [];
        if (detail < 0)
            items = source.StoredRows.Select((r, i) => publication.Describe(r, i, false)).ToArray();
        else
        {
            items = [publication.Describe(view.Current, detail, true)];
            links = RelatedPages(source, detail, publication.Site).ToArray();
            publication = publication with
            {
                Title = items[0].Name == publication.Title ? "" : publication.Title,
                Intro = "", Cover = "", Alt = ""
            };
        }
        return webDocuments[(source, detail)] = new(publication, items, links, source.Columns);
    }

    // Offer another time, issue or branch of the same record first. For
    // unrelated documents keep ordinary next/previous navigation within site.
    private static IEnumerable<WebLink> RelatedPages(FieldPage site, int at, string domain)
    {
        string back = domain switch
        {
            "airtime" => "К расписанию", "tickets" or "trip" => "Все билеты",
            "screens" or "halls" => "К списку площадок", "booking" => "Все поездки",
            "mail" => "Во входящие", "orders" => "К заказам", "stops" => "Все маршруты",
            "guide" or "guides" or "double" => "В справочник", "rooms" => "Все встречи",
            _ => "К списку"
        };
        yield return new(0, back, site.Path);
        var rows = site.StoredRows;
        int other = rows.FindIndex(r => r != rows[at] && r[1] == rows[at][1]);
        var choices = new [] { other, (at + 1) % rows.Count, (at + rows.Count - 1) % rows.Count };
        // A visible action of this site, distinct from Chrome's Ctrl+C.
        yield return new(1, "Скопировать запись", "", Copy: true);
        int n = 1;
        foreach (var i in choices.Distinct().Where(i => i >= 0 && i != at).Take(2))
        {
            var row = rows[i];
            yield return new(++n, row[1] + " · " + row[2], site.RowAddress(row));
        }
    }

    private bool OpenWebLink(int index)
    {
        if (!Page.Detail || DocumentFor(Page) is not { } doc || (uint)index >= (uint)doc.Links.Length) return false;
        Page.WebLink = index;
        if (!doc.Links[index].Copy) return FollowAddress(doc.Links[index].Url);
        EndInput();
        Page.WebSelection = null;
        Copy(false, false, siteAction: true);
        return true;
    }

    private int scrollSerial;

    private bool WebLinkKey(EditorKey key)
    {
        if (key.Alt || !Page.Source.Browser || At(Desk) || InternalPage(Page)) return false;
        if (Page.Detail && key.Bare && key.Key == "Space" && Page.WebLink >= 0 &&
            DocumentFor(Page)?.Links.ElementAtOrDefault(Page.WebLink)?.Copy == true)
            return OpenWebLink(Page.WebLink);
        string action = key switch
        {
            { Bare: true, Key: "PageUp" } => "page-up",
            { Bare: true, Key: "PageDown" } => "page-down",
            { Ctrl: false, Key: "Space" } => key.Shift ? "page-up" : "page-down",
            { Key: "Home", Shift: false } when key.Control || Page.Detail => "top",
            { Key: "End", Shift: false } when key.Control || Page.Detail => "bottom",
            { Bare: true, Key: "Up" } when Page.Detail => "up",
            { Bare: true, Key: "Down" } when Page.Detail => "down",
            _ => ""
        };
        if (action.Length > 0)
        {
            Page.Scroll = new(++scrollSerial, action);
            Notice("");
            return true;
        }
        if (!Page.Detail || key.Ctrl || DocumentFor(Page) is not { } doc) return false;
        if (key.Bare && key.Enter && Page.WebLink >= 0) return OpenWebLink(Page.WebLink);
        if (key.Key != "Tab" || doc.Links.Length == 0) return false;
        Page.WebSelection = null;
        int n = doc.Links.Length;
        Page.WebLink = Page.WebLink < 0 ? (key.Shift ? n - 1 : 0) : (Page.WebLink + (key.Shift ? -1 : 1) + n) % n;
        Notice("");
        return true;
    }

    private void FindInSite(WebDocument doc, int delta)
    {
        Page.Scroll = null;
        var results = doc.Find(Page.Query);
        if (results.Length == 0)
        {
            Page.WebMatch = Page.WebLink = -1;
            Page.WebSelection = null;
            ClearBrowserFind();
            Notice("Совпадений нет");
            return;
        }
        Page.WebMatch = delta == 0 || Page.WebMatch < 0 ? 0 :
            (Page.WebMatch + delta + results.Length) % results.Length;
        var result = results[Page.WebMatch];
        Page.WebLink = result.Link;
        if (result.Row >= 0 && !Page.Detail)
        {
            Page.Seek(result.Row);
            RememberBrowserFind();
        }
        else ClearBrowserFind();
        Page.WebSelection = result;
        Notice("");
    }
}
