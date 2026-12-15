namespace TouchTypingStudio;

// Received once, copied into the night folder and finally quoted in the letter.
// Only the stable reference is needed after a restart. No typed text is stored.
internal readonly record struct NightRecord(int Slot, int Number)
{
    internal const string CourierIntakeTime = "20:51";

    internal NightSource Source => NightSource.For(Slot);
    internal string Tag => $"WP-{Number}";
    internal string WithdrawalTime => $"20:{53+Slot:00}";
    internal string ReadyTime => Broadcast.Chapters[3].Time(Slot);
    internal string SignedFile => $"signed-{Number}.pdf";
    internal string Scan(int page) => $"scan-{Number}-{page:00}.jpg";
    internal int ScanCount => Source.Slug is "milk" or "courier" ? 3 : 2;
    internal string ExtractFile => $"wp-{Number}.txt";
    internal string CaptionFile => $"voice-{Number}.txt";
    internal string Heading => $"Уэст-Пайк · {Source.Name}";
    internal string Quote => Source.Quote;
    internal string CueFile => $"cue-{Number}.py";

    // A local script for Nina's reading copy. Reopening the case shows
    // the same document the trainee saved, including the two edited lines.
    internal string[] Cue(bool prepared) => [
        "# Текст для Нины", "from pathlib import Path", "",
        $"caption = Path(__file__).with_name('{CaptionFile}')", "text = caption.read_text(encoding='utf-8')", "",
        (prepared ? "# " : "") + "print('Выпуск в записи')",
        (prepared ? "" : "# ") + "print('Прямая линия')",
        "print(text.strip())"
    ];
    internal string Incoming => $"{Source.Call}  {Tag}  CALL  {Source.Slug}  {Source.Subject}";
    // The intake book names the scan of the second page. The signed PDF
    // receives its local name only later, at the night desk.
    internal string Received => $"{CourierIntakeTime}  {Tag}  RECEIVED  {Scan(2)}";
    internal string Removed => $"{WithdrawalTime}  {Tag}  HOLD  remove from 21:00";
}
