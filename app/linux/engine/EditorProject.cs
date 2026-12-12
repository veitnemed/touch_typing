using System;

namespace TouchTypingStudio;

// A project owns the visible exercise, never the keyboard clock, profile or UI.
// EditorAction counts a submitted decision, not a physical modifier or key-up.
internal readonly record struct EditorAction(string Shortcut, string Title, string Advice = "")
{
    internal bool Failed => !string.IsNullOrEmpty(Advice);
}

internal readonly record struct EditorKey(string Key, bool Ctrl, bool Shift, bool Alt)
{
    internal bool Bare => !(Ctrl || Shift || Alt);
    internal bool Control => Ctrl && !Shift && !Alt;
    internal bool Motion => Key is "Left" or "Right" or "Up" or "Down" or "Home" or "End";
    internal bool Enter => Key is "Enter" or "NumEnter";
    internal string Label => (Ctrl ? "Ctrl + " : "") + (Alt ? "Alt + " : "") + (Shift ? "Shift + " : "") +
        (Enter ? "Enter" : Key);
}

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
    internal virtual string Code => Current.Text;
    internal virtual string FileName => Current.Name;
    internal abstract string Output { get; }
    internal abstract string Task { get; }
    internal abstract string Guidance();
    internal abstract EditorAction Press(EditorKey key);
    internal virtual EditorAction ReleaseControl() => default;
    internal virtual void CancelSwitch() { }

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

    // Only the two free-selection exercises allow general navigation.
    protected EditorAction Move(EditorKey key)
    {
        if (key.Alt || key.Ctrl && key.Key is ("Up" or "Down")) return default;
        ClearFeedback();
        if (key.Control && key.Key == "L")
        {
            Current.SelectLine();
            return new("Ctrl + L", "Выделить строку");
        }
        Current.Move(key.Key, key.Ctrl, key.Shift);
        return new(key.Label, key.Shift ? "Выделение" : "Навигация");
    }
}
