using System.Linq;

namespace TouchTypingStudio;

internal readonly record struct TypingInput(string Text, string Layout, string PhysicalKey)
{
    internal static string NormalizeKey(string key) =>
        key is { Length: > 0 and <= 64 } && !key.Any(char.IsControl) ? key : null;
}

internal enum TypingInputKind { Skip, Correct, Miss, AutoInsert }

internal readonly record struct TypingInputOutcome(
    TypingInputKind Kind,
    string PhysicalKey = null,
    string ExpectedKey = null,
    int AutomaticUnits = 0,
    bool ErrorPauseStarted = false,
    KeyHint ScoreKey = null)
{
    // The effect travels only with its input response. Polls must not replay it.
    // ScoreKey is deliberately excluded: it may refer to a blind exam target.
    internal object Wire => new
    {
        kind = Kind switch
        {
            TypingInputKind.Correct => "correct",
            TypingInputKind.Miss => "miss",
            TypingInputKind.AutoInsert => "auto-insert",
            _ => "skip"
        },
        PhysicalKey, ExpectedKey, AutomaticUnits, ErrorPauseStarted
    };
}
