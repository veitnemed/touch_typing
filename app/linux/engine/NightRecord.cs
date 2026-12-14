namespace TouchTypingStudio;

// Received once, copied into the night folder and finally quoted in the letter.
// Only the stable reference is needed after a restart. No typed text is stored.
internal readonly record struct NightRecord(int Slot, int Number)
{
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
    internal string Quote => $"«{Source.Statement}»";
    internal string Incoming => $"{Source.Call}  {Tag}  CALL  {Source.Slug}  {Source.Subject}";
    // The intake book names the scan of the second page. The signed PDF
    // receives its local name only later, at the night desk.
    internal string Received => $"20:51  {Tag}  RECEIVED  {Scan(2)}";
    internal string Removed => $"{WithdrawalTime}  {Tag}  HOLD  remove from 21:00";
}
