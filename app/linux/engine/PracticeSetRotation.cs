using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// Keep a small, process-local memory of the last two launches per exercise.
// No attempt position is stored. QA seeds still reproduce their exact routes.
internal static class PracticeSetRotation
{
    private const int Capacity = 128;
    private static readonly Dictionary<string, string[]> Recent = new(StringComparer.Ordinal);

    internal static T[] PreferFresh<T>(string exercise, T[] choices, Func<T, string> id)
    {
        lock (Recent) return PreferFresh(choices, id, Recent.GetValueOrDefault(exercise));
    }

    internal static void Remember(string exercise, string choice)
    {
        lock (Recent) RememberCore(exercise, choice);
    }

    internal static int Next(string exercise, int count, Random random, int previousLaunch = -1, bool wholeRotation = false)
    {
        var choices = Enumerable.Range(0, count).ToArray();
        lock (Recent)
        {
            var recent = Recent.GetValueOrDefault(exercise);
            if (recent == null && previousLaunch >= 0) recent = [IndexId(previousLaunch)];
            if (wholeRotation && recent?.Length >= count)
            {
                // Begin a new deck without replaying the last exercise at the seam.
                Recent.Remove(exercise);
                recent = [recent[0]];
            }
            var fresh = PreferFresh(choices, IndexId, recent);
            int choice = fresh[random.Next(fresh.Length)];
            RememberCore(exercise, IndexId(choice), wholeRotation ? count : 2);
            return choice;
        }
    }

    private static string IndexId(int index) => index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static T[] PreferFresh<T>(T[] choices, Func<T, string> id, string[] recent)
    {
        if (recent == null || choices.Length <= 1) return choices;
        var unused = choices.Where(choice => !recent.Contains(id(choice), StringComparer.Ordinal)).ToArray();
        if (unused.Length != 0) return unused;
        var different = choices.Where(choice => id(choice) != recent[0]).ToArray();
        return different.Length != 0 ? different : choices;
    }

    private static void RememberCore(string exercise, string choice, int limit = 2)
    {
        var previous = Recent.GetValueOrDefault(exercise);
        if (previous == null && Recent.Count == Capacity)
            Recent.Remove(Recent.Keys.First());
        Recent[exercise] = previous == null ? [choice] : [choice, .. previous.Where(id => id != choice).Take(limit - 1)];
    }
}
