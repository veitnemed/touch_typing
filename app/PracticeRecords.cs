using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio
{
    public class PracticeRecord
    {
        public string Id;
        public double Speed, Accuracy;
    }

    // XML types understood by both the shared engine and the Windows shell.
    // An old TypingResult has no TypingConditions: never silently give it a modern cohort.
    public class TypingRecordConditions
    {
        public int Level, Cycles, TimerSeconds, Round = -1;
        public string Layout, Material;
        public bool Eligible, TrueType;
        public bool ShouldSerializeTrueType() { return TrueType; }
    }

    public class TypingModeBest
    {
        public string Mode;
        public TypingRecordConditions Conditions;
        public int Count, Errors;
        public double ActiveSeconds;
    }

    // Counters are part of the same atomic profile update as the earned result.
    // The older Windows typing window and the modern practice engine share this ledger.
    internal static class JourneyRecords
    {
        internal const int OpenPracticeUnits = 60;

        internal static LearningJourneyProgress Progress(StudioProfile p)
        {
            if (p.Journey != null) return p.Journey;
            var ledger = new LearningJourneyProgress();
            // Open typing in the engine historically also wrote a segment-level summary at
            // the exact same timestamp. Only the main session can earn points.
            var sessionTimes = new HashSet<DateTime>(p.Results.Where(r =>
                r.Activity == "TypingPractice" || r.Activity == "LinuxTyping").Select(r => r.Date));
            ledger.TypingSessions = p.Results.LongCount(r => EarnedTyping(r) &&
                !(IsContinuous(r) && sessionTimes.Contains(r.Date)));
            ledger.ShortcutActions = p.ShortcutHistory.LongCount(EarnedShortcut);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var session in p.LabSessions.AsEnumerable().Reverse().Concat(p.LabRecords))
                if (!string.IsNullOrEmpty(session.Session) && seen.Add(session.Session) && EarnedLive(session))
                    AddLive(ledger, session);
            return p.Journey = ledger;
        }

        private static bool IsContinuous(TypingResult r)
        {
            return r.Activity != null && r.Activity.StartsWith("Continuous", StringComparison.Ordinal);
        }

        private static bool EarnedTyping(TypingResult r)
        {
            if (r.Count <= 0 || r.Errors < 0) return false;
            if (IsContinuous(r)) return r.Count >= OpenPracticeUnits;
            if (r.Activity == "TypingMistakeReview") return r.Completed && !string.IsNullOrEmpty(r.ReviewOf);
            if (r.Activity != "TypingPractice" && r.Activity != "LinuxTyping")
                return r.Completed && r.Activity != null && (Enum.IsDefined(typeof(ExerciseKind), r.Activity) ||
                    r.Activity == "Correction" || r.Activity == "Transfer");
            if (r.Completed) return r.TypingConditions == null || r.TypingConditions.Eligible;
            var c = r.TypingConditions;
            return c != null && c.Cycles == 0 && c.TimerSeconds == 0 && r.Count >= OpenPracticeUnits;
        }

        internal static void RecordTyping(StudioProfile p, TypingResult result)
        {
            var ledger = Progress(p); // capture history before this save can rotate a row out
            if (EarnedTyping(result)) ledger.TypingSessions++;
        }

        private static bool EarnedShortcut(ShortcutAttempt a)
        {
            return a.Correct && !a.IsSubstitute && string.IsNullOrEmpty(a.Mission) &&
                !string.IsNullOrEmpty(a.Skill) && !a.Skill.StartsWith("lab/", StringComparison.Ordinal);
        }

        internal static void RecordShortcut(StudioProfile p, ShortcutAttempt attempt)
        {
            if (EarnedShortcut(attempt)) Progress(p).ShortcutActions++;
        }

        private static bool EarnedLive(LabSessionRecord r)
        {
            return r.Completed && r.Solved > 0 && !string.IsNullOrEmpty(r.App);
        }

        internal static void RecordLive(StudioProfile p, LabSessionRecord session)
        {
            if (!EarnedLive(session) || p.LabSessions.Any(old => old.Session == session.Session && EarnedLive(old))) return;
            AddLive(Progress(p), session);
        }

        internal static string LiveKey(string app, string environment)
        {
            return app == "terminal" || app == "workday"
                ? app + "/" + (environment == "windows" ? "windows" : "ubuntu") : app;
        }

        private static void AddLive(LearningJourneyProgress ledger, LabSessionRecord session)
        {
            ledger.LiveSessions++;
            string key = LiveKey(session.App, session.DesktopEnvironment);
            if (!ledger.CompletedLiveApps.Contains(key)) ledger.CompletedLiveApps.Add(key);
        }
    }

    internal static class PracticeRecords
    {
        public const int MinimumCharacters = 180;

        public static bool CanRecordTyping(ContinuousTypingSnapshot result)
        {
            return result.Count >= MinimumCharacters;
        }

        public static void Record(StudioProfile profile, string id, double speed, double accuracy)
        {
            var item = profile.PracticeRecords.Find(record => record.Id == id);
            if (item == null)
            {
                item = new PracticeRecord { Id = id };
                profile.PracticeRecords.Add(item);
            }
            item.Speed = Math.Max(item.Speed, speed);
            item.Accuracy = Math.Max(item.Accuracy, accuracy);
        }
    }
}
