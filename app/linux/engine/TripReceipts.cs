namespace TouchTypingStudio;

// A trip uses three sites, each with its own local ID. The matching
// claim includes the price actually printed in the two source receipts.
internal static class TripReceipts
{
    internal static string Stay(int reference) => Format(Hotel(reference));
    internal static string Ride(int reference) => Format(Fare(reference));
    internal static string Total(int reference, bool paid = true) =>
        Format(Hotel(reference) + (paid ? Fare(reference) : 0));

    private static int Hotel(int reference) => 3100 + reference % 8 * 500;
    private static int Fare(int reference) => 420 + reference % 13 * 60;
    private static string Format(int rubles) => rubles >= 1000 ? $"{rubles / 1000} {rubles % 1000:000} ₽" : $"{rubles} ₽";
}
