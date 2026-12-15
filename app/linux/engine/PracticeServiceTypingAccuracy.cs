using System;

namespace TouchTypingStudio;

internal sealed partial class PracticeService
{
    private readonly TypingAccuracyBuffer typingAccuracy;
    internal string TypingAccuracyStorageError => typingAccuracy.Error;

    private TypingInputOutcome? RecordTypingInput(TypingInputOutcome? outcome)
    {
        if (outcome is { ScoreKey: { } key } result)
            typingAccuracy.Record(TrainingProgress.Locale(key.Layout), key.PhysicalName,
                key.IsShifted ? "symbols" : "base", result.Kind != TypingInputKind.Miss);
        return outcome;
    }

    private void FlushTypingKeyAccuracyAtBoundary(string command)
    {
        if (command is "typing-result" or "typing-stop" or "typing-pause" or "typing-suspend" or "typing-discard")
            typingAccuracy.Flush();
    }

    internal void CloseTypingKeyAccuracy()
    {
        typingAccuracy.Dispose();
        if (typingAccuracy.Error is { } error) Console.Error.WriteLine(error);
    }

    private object ReadTypingKeyAccuracy(string language, string layer)
    {
        if (language is not ("RU" or "EN")) throw new ArgumentException("Выберите раскладку RU или EN.");
        if (layer is not ("" or "base" or "symbols")) throw new ArgumentException("Выберите слой «Основа» или «Символы».");
        return typingAccuracy.Read(language, layer);
    }
}
