namespace TouchTypingStudio;

internal sealed class ExamHintBudget
{
    internal const int AttemptsPerHint = 3;
    internal const int HintLimit = 3;

    internal int StepErrors { get; private set; }
    internal int HintsUsed { get; private set; }
    internal bool Failed => HintsUsed == HintLimit;
    internal bool Revealed => StepErrors >= AttemptsPerHint && !Failed;

    internal bool Reject()
    {
        if (Failed || Revealed) return false;
        if (++StepErrors != AttemptsPerHint) return false;
        HintsUsed++;
        return true;
    }

    internal void Advance() => StepErrors = 0;
}
