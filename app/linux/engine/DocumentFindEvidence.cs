using System;

namespace TouchTypingStudio;

// A match can justify a transfer only while its selection is still in use.
// A line selection may widen it. An unrelated jump or a replacement query
// gives the clipboard a different origin, even if it ends up on the same row.
internal sealed class DocumentFindEvidence
{
    private AssemblyDocument source;
    private int startingLine;
    private Match? match;
    private readonly record struct Match(int Start, int End, int Anchor, int Caret);

    private static int Line(AssemblyDocument document, int position) => document.Text.AsSpan(0, position).Count('\n');

    internal void Begin(AssemblyDocument document)
    {
        if (!Follows(document)) match = null;
        source = document;
        startingLine = Line(document, Math.Min(document.Anchor, document.Caret));
    }

    internal void Selected(AssemblyDocument document, int start, int end, int hits, int? previousOccurrence)
    {
        if (source != document) Begin(document);
        int matchedLine = Line(document, start);
        bool movedToMatch = previousOccurrence is int previousOffset && Line(document, previousOffset) != matchedLine;
        bool sameMatch = match is { } previous && previous.Start == start && previous.End == end;
        match = hits == 1 || movedToMatch || matchedLine != startingLine || sameMatch
            ? new(start, end, document.Anchor, document.Caret) : null;
    }

    internal bool Follows(AssemblyDocument document) => source == document && match is { } current &&
        current.Anchor == document.Anchor && current.Caret == document.Caret;

    internal void SelectionChanged(AssemblyDocument document, bool followsMatch, bool adjustingLine = false)
    {
        if (followsMatch && match is { } current &&
            (Math.Min(document.Anchor, document.Caret) <= current.Start &&
             Math.Max(document.Anchor, document.Caret) >= current.End ||
             adjustingLine && document.Anchor == document.Caret && Line(document, document.Caret) == Line(document, current.Start)))
            match = current with { Anchor = document.Anchor, Caret = document.Caret };
        else match = null;
    }

    internal bool Copied(AssemblyDocument document, int start, int end) => Follows(document) &&
        match is { } current && start <= current.Start && current.End <= end;

    internal void Invalidate() => match = null;

    internal void Reset()
    {
        source = null;
        match = null;
    }
}
