using System;

namespace TouchTypingStudio;

// A project owns the visible exercise, never the keyboard clock, profile or UI.
// EditorAction counts a submitted decision, not a physical modifier or key-up.
internal readonly record struct EditorAction(string Shortcut, string Title, string Advice = "")
{
    internal bool Failed => !string.IsNullOrEmpty(Advice);
}

internal readonly record struct EditorKey(string Key, bool Ctrl, bool Shift, bool Alt, string Character = null)
{
    // Shortcuts use physical positions. Only text fields and a diagnostic fix
    // use actual input. An explicitly empty value (e.g. dead key) is not a US key.
    internal char? Printable
    {
        get
        {
            if (Ctrl || Alt) return null;
            if (Character != null)
                return Character.Length == 1 && (char.IsLetterOrDigit(Character[0]) ||
                    char.IsPunctuation(Character[0]) || char.IsSymbol(Character[0]) || Character[0] == ' ')
                    ? Character[0] : null;
            // Earlier protocol clients did not supply text. Resolve their keys
            // against the same keyboard as typing practice, including Shift.
            if (Key == "Space") return ' ';
            if (Key.Length != 1) return null;
            var cap = TypingKeyboard.Hint(char.ToLowerInvariant(Key[0]), Layout.English)?.Cap;
            var value = Shift ? cap?.Shifted(Layout.English) : cap?.Base(Layout.English);
            return value?.Length == 1 ? value[0] : null;
        }
    }

    internal bool Bare => !(Ctrl || Shift || Alt);
    internal bool Control => Ctrl && !Shift && !Alt;
    internal static bool IsMotion(string key) => key is "Left" or "Right" or "Up" or "Down" or "Home" or "End";
    internal bool Motion => IsMotion(Key);
    internal bool Enter => Key is "Enter" or "NumEnter";
    internal string Label => (Ctrl ? "Ctrl + " : "") + (Alt ? "Alt + " : "") + (Shift ? "Shift + " : "") +
        (Enter ? "Enter" : Key);
}

// Only confirmed operations advance the artifact. It is captured as plain
// data in the result so earlier projects cannot change as the learner moves on.
internal sealed record ProjectArtifact(string Kind, string Caption, string Title, int Step, string Detail);

internal abstract class EditorProject(string title, string objective)
{
    internal const int Count = 5, Parts = 4, Total = Count * Parts;
    internal string Title => title;
    internal string Objective => objective;
    internal int Active { get; set; }
    internal AssemblyDocument[] Files { get; set; } = [];
    protected AssemblyDocument Current => Files[Active];
    internal int Solved { get; private set; }
    internal bool Complete => Solved == Parts;
    internal int Attempts { get; private set; }
    internal bool Wrong { get; private set; }
    internal string Feedback { get; private protected set; } = "";
    internal string Milestone { get; private protected set; } = "";
    internal virtual string Clipboard => "";
    internal virtual bool ClipboardReady => false;
    internal virtual object Switcher => null;
    internal virtual object Picker => null;
    internal virtual bool AllowRepeat => false;
    internal virtual int[] Chart => [];
    internal virtual ProjectArtifact Artifact => null;
    protected ProjectArtifact Preview(string kind, string caption, string start, string first, string second, string third) =>
        new(kind, caption, Title, Solved, Solved switch
        {
            0 => start, 1 => first, 2 => second, 3 => third, _ => Output
        });
    internal virtual string Code => Current.Text;
    internal virtual string FileName => Current.Name;
    internal abstract string Output { get; }
    internal abstract string Task { get; }
    internal abstract string Guidance();
    internal abstract EditorAction Press(EditorKey key);
    internal virtual EditorAction ReleaseControl() => default;
    internal virtual void CancelSwitch() { }

    protected void CopyConfirmedSteps(EditorProject source)
    {
        Solved = source.Solved;
        Milestone = source.Milestone;
    }

    protected void ClearFeedback()
    {
        Feedback = "";
        Wrong = false;
    }

    protected EditorAction Explain(string message)
    {
        Feedback = message;
        Wrong = false;
        Attempts++;
        return default;
    }

    protected EditorAction Miss(string shortcut, string title, string message, string advice = null)
    {
        Explain(message);
        Wrong = true;
        return new(shortcut, title, advice ?? Guidance());
    }

    protected EditorAction Credit(string shortcut, string title, string milestone)
    {
        ClearFeedback();
        Milestone = milestone;
        Attempts = 0;
        Solved++;
        if (Complete)
            foreach (var doc in Files) doc.Mark(-1, -1);
        return new(shortcut, title);
    }

    // Free navigation is shared by the editor exercises that expose a caret.
    protected EditorAction Move(EditorKey key)
    {
        if (key.Alt || key.Ctrl && key.Key is ("Up" or "Down")) return default;
        ClearFeedback();
        var previous = (Current.Anchor, Current.Caret);
        if (key.Control && key.Key == "L")
        {
            Current.SelectLine();
            return previous == (Current.Anchor, Current.Caret) ? default : new("Ctrl + L", "Выделить строку");
        }
        Current.Move(key.Key, key.Ctrl, key.Shift);
        if (previous == (Current.Anchor, Current.Caret)) return default;
        return new(key.Label, key.Shift ? "Выделение" : "Навигация");
    }
}
