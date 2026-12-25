using System;
using System.Collections.Generic;
using System.Text.Json;

namespace TouchTypingStudio;

internal static class LiveBadges
{
    private static readonly Dictionary<string, string> Icons = Read();

    private static Dictionary<string, string> Read()
    {
        using var stream = typeof(LiveBadges).Assembly.GetManifestResourceStream("live-badges.json");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
    }

    internal static string For(string id) => Icons.GetValueOrDefault(id == NavigationTextProject.LessonId ? EditorLesson.Assembly : id, "");
}

// A preview plays real input against a new copy of the deal. It never uses the
// live player's pointer, clock, files or clipboard. Freeze every frame as it is
// generated: some of the desktop views are lazy projections of mutable data.
internal sealed class LivePreview(EditorSession copy, bool windowFallback)
{
    private sealed record Step(string Keys, string Action, JsonElement State, int Ms);
    private readonly List<Step> frames = [];
    private string objective;
    internal bool Recording => objective != null;
    internal int Count => frames.Count;

    internal bool WindowFallback => windowFallback;

    internal static object Play(Func<EditorSession> create, EditorSession live, bool windowFallback)
    {
        EditorSession shadow = create();
        if (shadow is FieldConsole console && live is FieldConsole original)
            console.CopyWorkspaceFrom(original);
        if (shadow is SelectionTraining editor && live is SelectionTraining originalEditor)
            editor.MatchWorkspacePreview(originalEditor);
        if (shadow is FieldBoard board && live is FieldBoard originalBoard)
            board.MatchDraftPreview(originalBoard);
        var demo = new LivePreview(shadow, windowFallback);
        shadow.Demonstrate(demo, live.PreviewIndex);
        if (demo.frames.Count == 0) return null;
        // Longer routes include opening files, jumping to rows and switching
        // tabs. Keep the introduction short without dropping the final step.
        const int budget = 15500;
        int duration = 0;
        foreach (var frame in demo.frames) duration += frame.Ms;
        if (duration > budget)
            for (int i = 0; i < demo.frames.Count; i++)
            {
                var frame = demo.frames[i];
                demo.frames[i] = frame with { Ms = Math.Max(800, frame.Ms * budget / duration) };
            }
        var first = demo.frames[0].State;
        string id = first.GetProperty("lessonId").GetString();
        return new
        {
            title = (first.TryGetProperty("lessonTitle", out var name) ? name : first.GetProperty("title")).GetString(),
            demo.objective, icon = LiveBadges.For(id), steps = demo.frames
        };
    }

    internal void Start(string objective, string focus)
    {
        this.objective = objective;
        Frame("", focus, 2000);
    }

    internal void Frame(string keys, string action, int ms = 1700)
    {
        if (!Recording) return;
        var state = copy is FieldSession board
            ? JsonSerializer.SerializeToElement(board.WorkspaceFrame(0, true), Program.Json)
            : copy is NightExpressSession express
                ? JsonSerializer.SerializeToElement(express.NotebookFrame(0, true), Program.Json)
            : copy is SelectionTraining editor && editor.WorkspacePreviewFrame() is { } workspace
                ? JsonSerializer.SerializeToElement(workspace, Program.Json)
            : copy.Finished && frames.Count > 0 ? frames[^1].State
            : JsonSerializer.SerializeToElement(copy.State(0), Program.Json);
        frames.Add(new(keys, action, state, ms));
    }

    private void Press(string key, bool down, string value = null) =>
        copy.Key(key, down, false, 0, value);

    internal void Tap(string chord, string action = "", int repeat = 1, int ms = 1700)
    {
        string[] parts = chord.Split('+');
        int last = parts.Length - 1;
        string Modifier(int i) => "L" + parts[i];
        for (int i = 0; i < last; i++) Press(Modifier(i), true);
        for (int n = 0; n < repeat; n++)
        {
            Press(parts[last], true);
            Press(parts[last], false);
        }
        for (int i = last - 1; i >= 0; i--) Press(Modifier(i), false);
        if (action.Length == 0) return;
        string label = string.Join(" + ", Array.ConvertAll(parts, part => part switch
        {
            "Left" => "←", "Right" => "→", "Down" => "↓", "Up" => "↑", _ => part
        }));
        Frame(repeat > 1 ? $"{label} × {repeat}" : label, action, ms);
    }

    internal void Text(string text, string action = "", int ms = 1650)
    {
        foreach (char c in text)
        {
            string key = c == ' ' ? "Space" : char.ToUpperInvariant(c).ToString();
            Press(key, true, c.ToString());
            Press(key, false);
        }
        if (action.Length > 0) Frame(text, action, ms);
    }
}
