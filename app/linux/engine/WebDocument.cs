using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed record WebItem(string Id, int Index, string Code, string Name, string Value, string Note, string Text);
internal sealed record WebScroll(int Id, string Action);
internal sealed record WebLink(int Index, string Label, string Url, bool Copy = false);
internal sealed record WebMatch(string Node, int Start, int Length, int Row, int Link);

internal sealed class WebDocument
{
    internal readonly WebLink[] Links;
    private readonly WebPublication issue;
    private readonly WebItem[] items;
    private readonly record struct TextNode(string Id, string Text, int Row = -1, int Link = -1);
    private readonly TextNode[] nodes;
    private readonly string[] columns;
    private string lastQuery;
    private WebMatch[] matches = [];

    internal WebDocument(WebPublication issue, WebItem[] items, WebLink[] links, string[] columns)
    {
        this.issue = issue;
        this.items = items;
        Links = links;
        this.columns = columns;
        nodes = TextInReadingOrder().ToArray();
    }

    private IEnumerable<TextNode> TextInReadingOrder()
    {
        yield return new("brand", issue.Brand);
        yield return new("title", issue.Title);
        yield return new("intro", issue.Intro);
        bool ledger = issue.Family == "ledger" && Links.Length == 0;
        if (ledger && columns.Length == 3)
        {
            yield return new("c1", columns[1]);
            yield return new("c2", columns[2]);
            yield return new("c0", columns[0]);
        }
        foreach (var item in items)
        {
            string key = "i" + item.Index + ".";
            if (issue.Family == "travel" && Links.Length == 0) yield return new(key + "value", item.Value, item.Index);
            yield return new(key + "name", item.Name, item.Index);
            if (issue.Family != "travel" || Links.Length > 0) yield return new(key + "value", item.Value, item.Index);
            if (ledger) yield return new(key + "code", item.Code, item.Index);
            yield return new(key + "note", item.Note, item.Index);
            if (!ledger) yield return new(key + "code", item.Code, item.Index);
            if (item.Text.Length > 0) yield return new(key + "text", item.Text, item.Index);
        }
        foreach (var link in Links) yield return new("l" + link.Index, link.Label, Link: link.Index);
    }

    // Offsets are UTF-16 as in .NET and the browser. The UI converts to
    // grapheme offsets only at draw time. Never find hidden rows or alt text.
    internal WebMatch[] Find(string query)
    {
        if (query == lastQuery) return matches;
        lastQuery = query;
        if (string.IsNullOrEmpty(query)) return matches = [];
        var result = new List<WebMatch>();
        foreach (var node in nodes)
        {
            for (int i = 0; i < node.Text.Length;)
            {
                i = node.Text.IndexOf(query, i, StringComparison.OrdinalIgnoreCase);
                if (i < 0) break;
                result.Add(new(node.Id, i, query.Length, node.Row, node.Link));
                i += query.Length;
            }
        }
        return matches = result.ToArray();
    }

    internal string SelectedText(WebMatch selection)
    {
        if (selection == null) return "";
        var node = nodes.FirstOrDefault(n => n.Id == selection.Node);
        return node.Text == null || selection.Start < 0 || selection.Start + selection.Length > node.Text.Length
            ? "" : node.Text.Substring(selection.Start, selection.Length);
    }

    internal object Snapshot(FieldPage view, bool find, bool body)
    {
        var results = find ? Find(view.Query) : [];
        int current = results.Length == 0 ? -1 : Math.Clamp(view.WebMatch, 0, results.Length - 1);
        return new
        {
            issue.Site, issue.Family, issue.Brand, issue.Title, issue.Intro, issue.Cover, issue.Alt, items, links = Links,
            link = body ? view.WebLink : -1, scroll = view.Scroll,
            count = results.Length, current = current + 1, match = current >= 0 ? results[current] : body ? view.WebSelection : null,
            selection = body && view.WebSelection != null
        };
    }
}
