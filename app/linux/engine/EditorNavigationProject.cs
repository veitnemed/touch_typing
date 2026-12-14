using System;

namespace TouchTypingStudio;

// The current file and its caret stay where the learner left them. Marking
// the next target is independent from changing the editor selection.
internal abstract class EditorNavigationProject(string title, string objective) : EditorProject(title, objective)
{
    internal abstract string TargetFile { get; }
    internal abstract void Demonstrate(LivePreview demo);

    protected static bool TabKey(EditorKey key) => key.Control && key.Key is "PageUp" or "PageDown";

    protected EditorAction SwitchTab(EditorKey key)
    {
        if (Files.Length <= 1) return default;
        int step = key.Key == "PageUp" ? -1 : 1;
        Active = (Active + step + Files.Length) % Files.Length;
        ClearFeedback();
        return new(key.Label, "Перейти к соседней вкладке");
    }

    protected void Mark(int file, int start, int end)
    {
        foreach (var document in Files) document.Mark(-1, -1);
        Files[file].Mark(start, end);
    }

    internal virtual void CopyWorkspace(EditorNavigationProject live)
    {
        Active = live.Active;
        Files = Array.ConvertAll(live.Files, original =>
        {
            var document = new AssemblyDocument(original.Name, original.Text);
            document.Place(original.Anchor);
            document.Place(original.Caret, true);
            document.Mark(original.FocusStart, original.FocusEnd);
            return document;
        });
        CopyConfirmedSteps(live);
    }

    protected static int Row(AssemblyDocument file, int offset) => file.Text.AsSpan(0, offset).Count('\n');

    protected void ShowFile(LivePreview demo, int file)
    {
        if (Active == file) return;
        int right = (file - Active + Files.Length) % Files.Length;
        int left = Files.Length - right;
        demo.Tap(right <= left ? "Ctrl+PageDown" : "Ctrl+PageUp",
            $"Перейдите на вкладку {Files[file].Name}.", Math.Min(right, left));
    }

    protected void ShowLine(LivePreview demo, int offset)
    {
        int target = Row(Current, offset), row = Row(Current, Current.Caret);
        int last = Row(Current, Current.Text.Length);
        int gap = Math.Abs(target - row);
        if (target + 1 < gap && target <= last - target)
        {
            demo.Tap("Ctrl+Home", "До отмеченного места ближе от начала файла.");
            row = 0;
        }
        else if (last - target + 1 < gap)
        {
            demo.Tap("Ctrl+End", "До отмеченного места ближе от конца файла.");
            row = last;
        }
        gap = target - row;
        if (gap != 0)
            demo.Tap(gap > 0 ? "Down" : "Up", "Переместите каретку к отмеченной строке.", Math.Abs(gap));
    }
}
