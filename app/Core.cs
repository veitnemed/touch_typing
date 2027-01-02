using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Xml.Serialization;

namespace TouchTypingStudio
{
    public sealed class SelectionRecord
    {
        public int Correct, Errors;
        public double Seconds;
        public NavigationRecord Navigation;
    }

    public sealed class NavigationRecord
    {
        public int Actions, MovementErrors, SelectionErrors, EditingErrors, Edits, Submitted;
        public int TypedCharacters, TypingErrors, Switches, SwitchSamples;
        public long SwitchLatencyMs;
    }

    public sealed class EditorLessonRecord
    {
        public string Lesson;
        public SelectionRecord Best;
    }

    // Shared by the desktop and packaged engine so an unrelated settings
    // save preserves Live learning history. No typed text or clipboard data.
    public sealed class LiveSkillRecord
    {
        [XmlAttribute] public string Key;
        [XmlAttribute] public string LastRun;
        [XmlAttribute] public string LastCase;
        [XmlAttribute] public int Solved;
        [XmlAttribute] public int Errors;
        [XmlAttribute] public int Assisted;
        [XmlAttribute] public int Independent;
        [XmlAttribute] public int Transfers;
        [XmlAttribute] public int Returns;
        [XmlAttribute] public int Streak;
        [XmlElement("Time")] public List<int> Times = new List<int>();
    }

    // The local story needs only a material number and its last completed
    // chapter. No editor contents, messages or clipboard data are stored.
    public sealed class BroadcastFile
    {
        [XmlAttribute] public int Slot;
        [XmlAttribute] public int Ticket;
        [XmlAttribute] public int Chapter;
    }

    public sealed class LiveAdaptiveFocus
    {
        [XmlAttribute] public string Key;
        [XmlAttribute] public string Condition;
        [XmlAttribute] public int Material;
        [XmlAttribute] public int Priority;
    }

    // Stable catalog IDs only. Display labels are always resolved from the
    // installed course, never from profile data or the contents of a file.
    public sealed class LiveReviewRecord
    {
        [XmlAttribute] public string Key;
        [XmlAttribute] public string Source;
        [XmlAttribute] public string Ability;
    }

    public sealed class TrainingPin
    {
        public string Key { get; set; }
        public string Kind { get; set; }
        public string Mode { get; set; }
        public string Title { get; set; }
        public string Layout { get; set; }
        public string CodeLibrary { get; set; }
        public int Level { get; set; }
        public int Volume { get; set; }
        public int Seconds { get; set; }
        public bool Exam { get; set; }
        public bool TrueType { get; set; }
    }

    public sealed class NavigationBinding
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Label { get; set; }
        public string Event { get; set; }
    }

    public sealed class PythonUserSnippet
    {
        public string Title;
        public string CodeText;
    }

    public class StudioProfile
    {
        internal const int DefaultTypingErrorPauseSeconds = 3;
        internal const int MaxTypingErrorPauseSeconds = 10;

        public SelectionRecord SelectionBest;
        public SelectionRecord AssemblyBest;
        public List<NavigationBinding> NavigationBindings = new List<NavigationBinding>();
        public bool ShouldSerializeNavigationBindings() { return NavigationBindings != null && NavigationBindings.Count > 0; }
        public List<EditorLessonRecord> EditorLessonBests = new List<EditorLessonRecord>();
        public bool ShouldSerializeEditorLessonBests() { return EditorLessonBests.Count > 0; }
        public List<LiveSkillRecord> LiveSkills = new List<LiveSkillRecord>();
        public bool ShouldSerializeLiveSkills() { return LiveSkills != null && LiveSkills.Count > 0; }
        public List<BroadcastFile> NightFiles = new List<BroadcastFile>();
        public bool ShouldSerializeNightFiles() { return NightFiles != null && NightFiles.Count > 0; }
        public string LabDesktopEnvironment;
        public int CircleWindowsLevel, CircleChromeLevel, CircleCodeLevel;
        public int CircleWindowsCompleted, CircleChromeCompleted, CircleCodeCompleted;
        public bool Configured;
        public bool F2Seen;
        public bool ShowKeys = Environment.OSVersion.Platform == PlatformID.Win32NT;
        public bool ShowHands = Environment.OSVersion.Platform == PlatformID.Win32NT;
        public bool LightTheme;
        public bool MonochromeKeyboard;
        public bool RestrictMouseMinimize, RestrictMouseMaximize, RestrictMouseClose, RestrictMouseHome;
        public bool LiveShowKeys;
        public bool LiveShowHands;
        public bool ShowMistakeKey = true;
        public bool TypingVisualEffects = true;
        public bool TypingSideAnimation = true;
        public bool TypingSounds;
        public bool TypingPaint;
        public bool TypingCodeSplash = true;
        public string TypingPracticeLayout;
        public string TypingCodeLibrary;
        public List<PythonUserSnippet> PythonSnippets = new List<PythonUserSnippet>();
        public bool ShouldSerializePythonSnippets() { return PythonSnippets != null && PythonSnippets.Count > 0; }
        public int TypingErrorPauseSeconds = DefaultTypingErrorPauseSeconds;
        public int TypingGreenThreshold = 95;
        public string KeyboardProfile = TypingKeyboard.DefaultProfile;
        public string FnMode = "hotkeys";
        public bool RightHandChord = true;
        public string WindowsLayoutForward, WindowsLayoutBackward;
        public string CustomText;
        public string CustomName;
        public string SelectedLesson = "home-motion";
        public string PythonLesson;
        public int AdaptivePythonLevel;
        public List<PracticeSet> PracticeSets = new List<PracticeSet>();
        public string TypingDictionaryRussian, TypingDictionaryEnglish;
        public List<PracticeRecord> PracticeRecords = new List<PracticeRecord>();
        public List<TypingModeBest> TypingModeBests = new List<TypingModeBest>();
        public List<TypingExamProgress> TypingExamResults = new List<TypingExamProgress>();
        public List<SavedShortcut> Shortcuts = new List<SavedShortcut>();
        public List<SavedShortcutPreset> ShortcutPresets = new List<SavedShortcutPreset>();
        public int ShortcutPresetSessionLength;
        public List<ShortcutPresetBest> ShortcutPresetBests = new List<ShortcutPresetBest>();
        public List<ShortcutAttempt> ShortcutHistory = new List<ShortcutAttempt>();
        public List<ShortcutReplayRecord> ShortcutReplays = new List<ShortcutReplayRecord>();
        public DateTime CircleLastPlayed;
        public List<string> LiveMasteredSkills = new List<string>();
        public List<LiveDraft> LiveDrafts = new List<LiveDraft>();
        public List<LabSessionRecord> LabSessions = new List<LabSessionRecord>();
        public List<LabSessionRecord> LabRecords = new List<LabSessionRecord>();
        public LearningJourneyProgress Journey;
        public List<TrainingPin> TrainingPlan = new List<TrainingPin>();
        public List<PracticeModeOptions> ModeOptions = new List<PracticeModeOptions>();
        // Versioned payloads owned by the packaged practice engine; older XML profiles simply lack them.
        public string ClassicTypingDraft;
        public string NavigationFlowHistory;
        public string NavigationSelectionHistory;
        public int TypingCourse;
        public double CardX = double.NaN;
        public double CardY = double.NaN;
        public TypingDraft Draft;
        public List<TypingDraft> Drafts = new List<TypingDraft>();
        public List<string> GoodPasses = new List<string>();
        public List<string> CompletedRoutes = new List<string>();
        public List<TypingReviewTicket> TypingReviews = new List<TypingReviewTicket>();
        public List<TypingResult> Results = new List<TypingResult>();
        public List<KeyMistakes> KeyHistory = new List<KeyMistakes>();
        // Legacy migration input. Modern engine updates write only the separate accuracy file.
        public List<TypingKeyAccuracy> TypingKeyAccuracies = new List<TypingKeyAccuracy>();
        public List<DayNote> Notes = new List<DayNote>();
        public List<RecallDate> RecallDates = new List<RecallDate>();
        public List<RouteResult> RouteResults = new List<RouteResult>();
        public TrainingOptions Training = new TrainingOptions();
        public List<MotorSample> Motor = new List<MotorSample>();
        public List<BestRun> Records = new List<BestRun>();
        public List<Medal> Awards = new List<Medal>();
        public List<string> StableKeys = new List<string>();
        public List<string> Exams = new List<string>();
        public int ProgressionVersion;
        public string Theme;
        public DateTime ChallengeStart;
        public int ChallengeMinutes = 45;
        public List<ChallengeTask> ChallengePlan = new List<ChallengeTask>();
        public List<ChallengeNote> ChallengeNotes = new List<ChallengeNote>();

        public bool ShouldSerializeShortcutReplays() { return ShortcutReplays.Count > 0; }
        public bool ShouldSerializeTypingKeyAccuracies() { return TypingKeyAccuracies.Count > 0; }
        public bool ShouldSerializeShortcutPresetBests() { return ShortcutPresetBests.Count > 0; }
        public bool ShouldSerializeShortcutPresetSessionLength() { return ShortcutPresetSessionLength != 0; }
        public bool ShouldSerializeCircleLastPlayed() { return CircleLastPlayed != default(DateTime); }

        public TypingDraft FindDraft(string id)
        {
            return Drafts.Find(d => d.Lesson == id) ?? (Draft != null && Draft.Lesson == id ? Draft : null);
        }

        public void SaveDraft(string id, TypingDraft draft)
        {
            if (Draft != null && Draft.Lesson == id) Draft = null;
            Drafts.RemoveAll(d => d.Lesson == id);
            if (draft != null) Drafts.Add(draft);
        }

        public List<LiveReviewRecord> LiveReviews = new List<LiveReviewRecord>();
        public bool ShouldSerializeLiveReviews() { return LiveReviews != null && LiveReviews.Count > 0; }

        public List<LiveAdaptiveFocus> LiveAdaptive = new List<LiveAdaptiveFocus>();
        public bool ShouldSerializeLiveAdaptive() { return LiveAdaptive != null && LiveAdaptive.Count > 0; }
    }

    public class PracticeModeOptions
    {
        public string Scope, Mode, Mission;
        public int Level, Length, Timer, Variant;
    }

    public class LearningJourneyProgress
    {
        public string Goal, Layout;
        public long TypingSessions, LiveSessions, ShortcutActions;
        public List<string> CompletedLiveApps = new List<string>();
    }

    public class RecallDate
    {
        public string Lesson;
        public DateTime Due;
        public int Checks;
    }

    public class RouteResult
    {
        public string Route;
        public int Stage;
        public double Seconds;
        public bool Assisted;
        public DateTime Date;
        public string Context;
    }

    public class DayNote
    {
        public int Day;
        public string Text;
    }

    public class KeyMistakes
    {
        public string Layout;
        public int Symbol;
        public int Attempts;
        public int Errors;
        public DateTime LastMistake;
    }

    public class TypingKeyAccuracy
    {
        public string Layout, Key;
        public long Correct, Attempts;
    }

    // One small ticket per eligible source session. Runtime-only input objects are
    // deliberately not serialized by the desktop client (.NET Framework 4.8).
    public class TypingReviewTicket
    {
        public string SourceId, Title, SourceMode;
        public string Weights, Plan, Mistakes, TimingEvidence, ReviewTimingEvidence;
        public string ConfusionEvidence, ReviewConfusionEvidence;
        public ExamReviewBaseline ExamBaseline;
        public bool SystemCapture;
        public int Position, Errors, Revision;
        public int FocusLength;
        public bool ShouldSerializeFocusLength() { return FocusLength > 0; }
        public double Seconds;
        public bool Completed;
        public long ErrorPauseUntil;
        public bool ShouldSerializeErrorPauseUntil() { return ErrorPauseUntil != 0; }
    }

    public class ExamReviewBaseline
    {
        [XmlAttribute] public string Keys; // Preserve a space-only focus across XML reads.
        public string Examples;
        public int Hits, Misses, Cpm;
    }

    public class ExamAttemptSummary
    {
        public int Done, Total, Errors, Cpm;
        public string Reason;
        public bool Passed;
    }

    public class TypingExamProgress
    {
        public string Mode;
        public int Attempts;
        public bool Passed;
        public int BestCpm;
        public ExamAttemptSummary Last;
        public string RecentPhrases, PreviousPhrases;
        public bool ShouldSerializeBestCpm() { return BestCpm > 0; }
    }

    public class TypingResult
    {
        public string Lesson;
        public string PracticeAttemptId, ReviewOf, ErrorEvidence, TimingEvidence;
        public string ConfusionEvidence;
        public string Language;
        public DateTime Date;
        public int Count;
        public int Errors;
        public int? TypedTextCount;
        public bool ShouldSerializeTypedTextCount() { return TypedTextCount.HasValue; }
        public double Seconds;
        public string Weak;
        public string Activity;
        public string Task;
        public string Region;
        public bool Independent;
        public bool Completed = true;
        public bool Qualified;
        public bool IsExam, ExamFailed;
        public int ExamHintsUsed;
        public int ExamRequiredAccuracy;
        public bool ShouldSerializeExamRequiredAccuracy() { return ExamRequiredAccuracy > 0; }
        public int ExamMinimumCpm, ExamErrorLimit, ExamTargetLength;
        public string ExamFailureReason;
        public bool ShouldSerializeIsExam() { return IsExam; }
        public bool ShouldSerializeExamFailed() { return ExamFailed; }
        public bool ShouldSerializeExamHintsUsed() { return ExamHintsUsed > 0; }
        public bool ShouldSerializeExamMinimumCpm() { return ExamMinimumCpm > 0; }
        public bool ShouldSerializeExamErrorLimit() { return ExamMinimumCpm > 0; }
        public bool ShouldSerializeExamTargetLength() { return ExamTargetLength > 0; }
        public int FirstMs;
        public string Context;
        public TypingRecordConditions TypingConditions;
        [XmlIgnore] public double Accuracy { get { return Count + Errors == 0 ? 0 : (100.0 * Count) / (Count + Errors); } }
        [XmlIgnore] public int Speed { get { return Seconds <= 0 ? 0 : (int)Math.Round(60 * Count / Seconds); } }
    }

    public class TypingDraft
    {
        public string Lesson;
        public string Target;
        public int Variant;
        public int Position;
        public int Errors;
        public double Seconds;
        public List<Mistake> Mistakes = new List<Mistake>();
        public List<Stroke> Strokes = new List<Stroke>();
        public bool HintsUsed;
        public int FirstMs;
    }

    public class Mistake
    {
        public int Position;
        public int Count;
    }

    internal sealed class ProfileStore
    {
        private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(StudioProfile));
        private readonly string path;
        private readonly Mutex gate;
        internal readonly string GateName;
        public readonly string Root;
        public string Error { get; private set; }

        internal void ClearError() { Error = null; }

        public ProfileStore(bool verification, string dataRoot = null)
        {
            string devRoot = verification ? null : Environment.GetEnvironmentVariable("NABIRASHKA_DEV_PROFILE");
            if (!string.IsNullOrEmpty(devRoot))
            {
                if (!Path.IsPathRooted(devRoot)) throw new ArgumentException("Папка профиля разработки должна иметь абсолютный путь.");
                dataRoot = Path.GetFullPath(devRoot);
            }
            string qaRoot = verification ? Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_DATA_ROOT") : null;
            if (!string.IsNullOrEmpty(qaRoot))
            {
                bool windowsAbsolute = qaRoot.StartsWith(@"\\", StringComparison.Ordinal) || qaRoot.StartsWith("//", StringComparison.Ordinal) ||
                    (qaRoot.Length >= 3 && qaRoot[1] == ':' && (qaRoot[2] == '\\' || qaRoot[2] == '/'));
                if (!Path.IsPathRooted(qaRoot) || (Path.DirectorySeparatorChar == '\\' && !windowsAbsolute))
                    throw new ArgumentException("Папка профиля проверки должна иметь абсолютный путь.");
                dataRoot = Path.GetFullPath(qaRoot);
            }
            Root = Path.Combine(dataRoot ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                verification ? "TouchTypingStudio-QA" : "TouchTypingStudio");
            path = Path.Combine(Root, "progress.xml");
            GateName = verification ? @"Local\TouchTypingStudio.QA.Profile" : @"Local\TouchTypingStudio.Profile";
            // Linux native QA uses separate disposable trees, some running in
            // parallel or killed on purpose. Only writers of the same tree may contend.
            // Keep the existing Windows lock name for its app/engine/UITest participants.
            if ((verification && Path.DirectorySeparatorChar == '/') || !string.IsNullOrEmpty(devRoot))
            {
                using (var hash = SHA256.Create())
                    GateName += "." + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(Root)))).Replace("-", "");
            }
            gate = new Mutex(false, GateName);
        }

        public StudioProfile Read()
        {
            try
            {
                Error = null;
                if (!File.Exists(path)) return new StudioProfile();
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var loaded = (StudioProfile)Serializer.Deserialize(stream);
                    if (loaded == null) throw new InvalidOperationException("В файле нет данных профиля.");
                    return loaded;
                }
            }
            catch (Exception e)
            {
                if (!IsStorageError(e)) throw;
                Error = "Не удалось прочитать профиль. " + e.Message;
            }
            return new StudioProfile();
        }

        // Also allows the two entry shortcuts to update the same profile independently.
        public StudioProfile Update(Action<StudioProfile> update)
        {
            bool locked = false;
            StudioProfile current = null;
            try
            {
                try { locked = gate.WaitOne(1000); }
                catch (AbandonedMutexException) { locked = true; }
                if (!locked) throw new IOException("Профиль занят. Повторите действие.");
                current = Read();
                if (Error != null)
                {
                    // Keep the original file for recovery instead of overwriting it.
                    return current;
                }
                update(current);
                Directory.CreateDirectory(Root);
                var temporary = path + ".writing";
                using (var stream = File.Create(temporary)) Serializer.Serialize(stream, current);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            catch (Exception e)
            {
                if (!IsStorageError(e)) throw;
                Error = "Не удалось сохранить прогресс. " + (e is UnauthorizedAccessException
                    ? "Нет доступа для записи в папку профиля. Проверьте права на папку и повторите сохранение."
                    : e.Message);
            }
            finally { if (locked) gate.ReleaseMutex(); }
            if (current != null) return current;
            // A fallback read must not turn a failed update into a successful acknowledgement.
            return ReadCommitted(new StudioProfile());
        }

        // Discard failed edits, but include commits made by a parallel window.
        // Never replace a known working profile with defaults on a read error.
        internal StudioProfile ReadCommitted(StudioProfile fallback)
        {
            if (!File.Exists(path)) return fallback;
            string updateError = Error;
            var committed = Read();
            if (Error != null) committed = fallback;
            if (updateError != null) Error = updateError;
            return committed;
        }

        private static bool IsStorageError(Exception e)
        {
            return e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException;
        }
    }

    internal enum Layout { Neutral, English, Russian, Other }

    internal sealed class LessonStage
    {
        public readonly int Start;
        public readonly string Caption;

        public LessonStage(int start, string caption) { Start = start; Caption = caption; }
    }

    internal sealed class Lesson
    {
        public const int CurrentCourse = 5;
        public readonly string Id, Title, Skill, Source, FocusKeys;
        public readonly Layout Language;
        public readonly string[] Rounds;
        public int Number, CourseSize;
        public int CheckRounds = 4;
        public bool WholeRounds; // Authored messages keep their complete ending in a finite cycle.
        public Func<Random, int, string> PracticeRound;
        public LessonStage[] Opening = new LessonStage[0];
        public int PreviousIntroRounds; // 4.x kept each introductory sequence in a separate round.

        public Lesson(string id, string title, string skill, string source, string focusKeys, Layout language, params string[] rounds)
        {
            Id = id;
            Title = title;
            Skill = skill;
            Source = source;
            FocusKeys = focusKeys;
            Language = language;
            Rounds = rounds;
        }

        public bool Recall(int variant) { return variant >= Rounds.Length - CheckRounds; }

        public string PracticeText(Random random, ref int variant, TypingDraft saved)
        {
            if (saved != null && saved.Lesson == Id && saved.Variant >= 0 && saved.Variant < Rounds.Length &&
                !string.IsNullOrEmpty(saved.Target) && saved.Position >= 0 && saved.Position < saved.Target.Length)
            {
                bool original = saved.Target == Rounds[saved.Variant];
                bool generated = PracticeRound != null && saved.Target.Length <= 4000 &&
                    saved.Target.All(c => c == CodeText.Erase || TypingKeyboard.Supports(c));
                if (original || generated)
                {
                    variant = saved.Variant;
                    return saved.Target;
                }
            }
            return PracticeRound == null ? Rounds[variant] : PracticeRound(random, variant);
        }
        public string OpeningPhase(int variant, int position)
        {
            if (variant != 0) return "";
            for (int i = Opening.Length - 1; i >= 0; i--)
                if (Opening[i].Start <= position) return Opening[i].Caption;
            return "";
        }

        public string Phase(int variant, int position)
        {
            if (Recall(variant)) return "Самостоятельный набор";
            string opening = OpeningPhase(variant, position);
            if (opening.Length > 0) return opening;
            return variant >= 14 ? "Смешанная практика" : "Набор фрагмента";
        }
        public string PassId(int variant) { return "course" + CurrentCourse + "/" + Id + "/" + variant; }
        public int NextRound(StudioProfile profile)
        {
            for (int i = 0; i < Rounds.Length; i++)
                if (!profile.GoodPasses.Contains(PassId(i))) return i;
            return 0;
        }

        public int GoodRounds(StudioProfile profile)
        {
            return Enumerable.Range(0, Rounds.Length).Count(i => profile.GoodPasses.Contains(PassId(i)));
        }
    }

    internal sealed class TypingAttempt
    {
        private static readonly Func<double> SystemSeconds = () => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        private readonly Func<double> monotonicSeconds;
        private readonly Dictionary<int, int> mistakes = new Dictionary<int, int>();
        private readonly Dictionary<int, Stroke> strokes = new Dictionary<int, Stroke>();
        private readonly StringBuilder editedText;
        private double previousSeconds;
        private double? started;
        private int lastMs = -1, startedAt;

        public readonly string Target;
        public int Position { get; private set; }
        internal int AutomaticUnits { get; private set; }
        public int Errors { get; private set; }
        public bool Running { get { return started.HasValue; } }
        public bool Finished { get { return Position == Target.Length; } }
        // Only the confirmed prefix contributes to progress. An uncorrected suffix
        // moves the caret without earning completion or committing a bad character.
        internal const int TrueTypeLookahead = 10;
        public string PendingInput { get; private set; }
        internal int MeasuredLength { get { return mistakes.Count == 0 ? Position : Math.Max(Position, mistakes.Keys.Max() + 1); } }
        public int Cursor { get { return Position + PendingInput.Length; } }
        public bool CorrectionRequired { get { return PendingInput.Length > 0 &&
            (PendingInput.Length > TrueTypeLookahead || Cursor == Target.Length || Target[Cursor] == CodeText.Erase); } }
        public char Expected { get { return Cursor == Target.Length ? '\0' : Target[Cursor]; } }
        public bool HasRepairs { get { return editedText != null; } }
        public string Written { get { return editedText == null ? Target.Substring(0, Position) : editedText.ToString(); } }
        public char LastWritten { get { return editedText == null || editedText.Length == 0 ? '\0' : editedText[editedText.Length - 1]; } }
        public double Seconds { get { return previousSeconds + (started.HasValue ? monotonicSeconds() - started.Value : 0); } }
        public double Accuracy { get { return Position + Errors == 0 ? 0 : (100.0 * Position) / (Position + Errors); } }
        public int FirstMs { get; private set; }
        public bool HintsUsed { get; private set; }

        public TypingAttempt(string target, TypingDraft draft, bool allowCompletedDraft = false, Func<double> monotonicSeconds = null)
        {
            this.monotonicSeconds = monotonicSeconds ?? SystemSeconds;
            Target = target;
            PendingInput = "";
            if (target.IndexOf(CodeText.Erase) >= 0) editedText = new StringBuilder();
            if (draft == null || draft.Target != target || draft.Position < 0 || draft.Position > target.Length ||
                (!allowCompletedDraft && draft.Position == target.Length)) return;
            Position = draft.Position;
            Errors = draft.Errors;
            previousSeconds = draft.Seconds;
            HintsUsed = draft.HintsUsed;
            FirstMs = draft.FirstMs;
            if (editedText != null) AppendThrough(0, Position);
            foreach (var error in draft.Mistakes)
                if (error.Position >= 0 && error.Position < Target.Length) mistakes[error.Position] = error.Count;
            foreach (var stroke in draft.Strokes)
                if (stroke.Position >= 0 && (stroke.Position <= Position || mistakes.ContainsKey(stroke.Position)))
                    strokes[stroke.Position] = stroke;
            AutomaticUnits = strokes.Values.Count(stroke => stroke.Automatic && stroke.Position < Position);
        }

        public void Start()
        {
            if (Finished || Running) return;
            lastMs = -1; // Ignore the pause in the next interval.
            startedAt = (int)(previousSeconds * 1000);
            started = monotonicSeconds();
        }
        public void Pause()
        {
            if (!Running) return;
            previousSeconds = Seconds;
            started = null;
        }
        public void ShowGuidance() { HintsUsed = true; }

        public bool Enter(char value, string locale = null, bool trueType = false, bool beforeStart = false)
        {
            if (!Running && !beforeStart || Finished) return false;
            if (value == CodeText.Erase) return false;
            if (trueType && value == '\b' && (PendingInput.Length > 0 || Expected != CodeText.Erase))
            {
                if (PendingInput.Length > 0) PendingInput = PendingInput.Substring(0, PendingInput.Length - 1);
                else if (Position > 0)
                {
                    Position--;
                    var removed = StrokeAt(Position);
                    if (removed != null && removed.Automatic) AutomaticUnits--;
                    strokes.Remove(Position);
                    if (editedText != null) { editedText.Clear(); AppendThrough(0, Position); }
                }
                return true;
            }
            if (CorrectionRequired) return false;
            int count = MatchingUnits(value);
            if (PendingInput.Length > 0 && count > 0)
            {
                if (PendingInput.Length + count > TrueTypeLookahead + 1) return false;
                PendingInput += Target.Substring(Cursor, count);
                return true;
            }
            int elapsed = (int)(Seconds * 1000);
            if (count > 0)
            {
                if (Position == 0) FirstMs = Math.Max(1, elapsed - startedAt);
                int interval = lastMs < 0 ? 0 : Math.Max(1, elapsed - lastMs);
                for (int offset = 0; offset < count; offset++)
                {
                    var prior = StrokeAt(Position + offset);
                    if (prior != null && prior.Automatic) AutomaticUnits--;
                    strokes[Position + offset] = new Stroke { Position = Position + offset, Locale = locale,
                        ElapsedMs = elapsed, IntervalMs = offset == 0 ? interval : 0 };
                }
                lastMs = elapsed;
                if (editedText != null) AppendThrough(Position, Position + count);
                Position += count;
                if (Finished) Pause();
                return true;
            }
            int at = Cursor;
            if (trueType) PendingInput += value;
            Errors++;
            if (!strokes.ContainsKey(at)) strokes[at] = new Stroke { Position = at, Locale = locale };
            int times;
            mistakes.TryGetValue(at, out times);
            mistakes[at] = times + 1;
            return false;
        }

        internal void ClearOpeningInput() { PendingInput = ""; }

        internal void MarkAutomatic(int start, int count)
        {
            for (int i = start; i < start + count; i++)
            {
                var stroke = StrokeAt(i);
                if (stroke == null) strokes[i] = stroke = new Stroke { Position = i };
                if (!stroke.Automatic)
                {
                    stroke.Automatic = true;
                    AutomaticUnits++;
                }
            }
        }

        internal void AcceptAutomatic(int count)
        {
            if (!Running || PendingInput.Length != 0 || count <= 0 || count > Target.Length - Position)
                throw new InvalidOperationException("Некорректное автодополнение.");
            MarkAutomatic(Position, count);
            Position += count;
            if (Finished) Pause();
        }

        internal bool RestorePendingInput(string pending)
        {
            if (string.IsNullOrEmpty(pending)) return true;
            if (pending.Length > TrueTypeLookahead + 1 || pending.Length > Target.Length - Position ||
                pending[0] == Target[Position] || pending.Any(c => c == CodeText.Erase || char.IsSurrogate(c) ||
                    char.IsControl(c) && c != '\n' && c != '\t')) return false;
            PendingInput = pending;
            return true;
        }

        public Stroke StrokeAt(int position)
        {
            Stroke stroke;
            return strokes.TryGetValue(position, out stroke) ? stroke : null;
        }

        internal bool Accepts(char value) { return MatchingUnits(value) != 0; }

        private int MatchingUnits(char value)
        {
            if (value == CodeText.Erase) return 0;
            if (value == '\b' && Expected == CodeText.Erase) return 1;
            return value == Expected ? 1 : value == '\t' && CanIndent() ? 4 : 0;
        }

        public int ErrorsAt(int position)
        {
            int count;
            return mistakes.TryGetValue(position, out count) ? count : 0;
        }

        public List<int> Trace()
        {
            return Enumerable.Range(0, Position).Where(strokes.ContainsKey).Select(i => strokes[i].ElapsedMs).ToList();
        }

        private void AppendThrough(int start, int stop)
        {
            for (int i = start; i < stop; i++)
            {
                if (Target[i] != CodeText.Erase) editedText.Append(Target[i]);
                else if (editedText.Length > 0) editedText.Length--;
            }
        }

        public bool CanIndent()
        {
            if (Cursor + 4 > Target.Length || string.CompareOrdinal(Target, Cursor, "    ", 0, 4) != 0)
                return false;
            for (int i = Cursor - 1; i >= 0 && Target[i] != '\n'; i--)
                if (Target[i] != ' ') return false;
            return true;
        }

        public string ReviewText()
        {
            var lines = new SortedSet<int>();
            foreach (int i in mistakes.Keys)
                lines.Add(i == 0 ? 0 : Target.LastIndexOf('\n', i - 1) + 1);
            var snippets = new List<string>();
            foreach (int start in lines.Take(8))
            {
                int end = Target.IndexOf('\n', start);
                string line = Target.Substring(start, (end >= 0 ? end : Target.Length) - start);
                snippets.Add(line.Length > 0 ? line : "\n");
            }
            return string.Join("\n", snippets);
        }

        public string WeakKeys()
        {
            return string.Join("   ", mistakes.GroupBy(e => Target[e.Key])
                .Select(g => new { Key = g.Key, Count = g.Sum(e => e.Value) }).OrderByDescending(g => g.Count)
                .Take(5).Select(x => CodeText.Display(x.Key) + " ×" + x.Count));
        }

        public string WeakPairs()
        {
            return string.Join("   ", mistakes.Where(e => e.Key > 0)
                .GroupBy(e => Target.Substring(e.Key - 1, 2))
                .Select(g => new { Pair = g.Key, Count = g.Sum(x => x.Value) }).OrderByDescending(g => g.Count)
                .Take(3).Select(x => CodeText.Display(x.Pair) + " ×" + x.Count));
        }

        public TypingDraft Draft(string lesson, int round)
        {
            return new TypingDraft
            {
                Lesson = lesson, Variant = round, Target = Target, Position = Position, Errors = Errors,
                Seconds = Seconds, Mistakes = mistakes.Select(x => new Mistake { Position = x.Key, Count = x.Value }).ToList(),
                Strokes = strokes.Values.ToList(), HintsUsed = HintsUsed, FirstMs = FirstMs
            };
        }
    }

    internal static class CodeText
    {
        public const char Erase = '\u232B';
        public static string VisibleScript(string target) { return target.Replace(Erase.ToString(), " ⌫ "); }
        public static string Normalize(string text)
        {
            text = (text ?? "").TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n');
            if (!text.Contains("\t")) return text;
            var output = new StringBuilder();
            int column = 0;
            foreach (char c in text)
            {
                if (c == '\t')
                {
                    int spaces = 4 - column % 4;
                    output.Append(' ', spaces);
                    column += spaces;
                }
                else
                {
                    output.Append(c);
                    column = c == '\n' ? 0 : column + 1;
                }
            }
            return output.ToString();
        }

        public static Layout Language(char value)
        {
            if ((value >= 'a' && value <= 'z') || (value >= 'A' && value <= 'Z')) return Layout.English;
            if ((value >= 'а' && value <= 'я') || (value >= 'А' && value <= 'Я') || value == 'ё' || value == 'Ё' || value == '№')
                return Layout.Russian;
            return Layout.Neutral;
        }

        public static string LanguageName(Layout value)
        {
            return value == Layout.English ? "EN" : value == Layout.Russian ? "RU" : value == Layout.Neutral ? "EN / RU" : "Другая";
        }

        public static string LanguageOfText(string text)
        {
            bool en = text.Any(c => Language(c) == Layout.English);
            bool ru = text.Any(c => Language(c) == Layout.Russian);
            return ru ? (en ? "EN / RU" : "RU") : "EN";
        }

        public static string Display(char c)
        {
            switch (c)
            {
                case ' ': return "·";
                case '\n': return "↵";
                case '\t': return "⇥";
                case '\b': return "⌫";
                case '\0': return "";
                default: return c.ToString();
            }
        }

        public static string Display(string text) { return string.Concat(text.Select(Display)); }

        public static string ReadImport(string path)
        {
            var info = new FileInfo(path);
            if (info.Length > 262144) throw new IOException("Файл больше 256 КБ. Вставьте нужный фрагмент.");
            if (!new[] { ".py", ".txt" }.Contains(info.Extension, StringComparer.OrdinalIgnoreCase))
                throw new IOException("Выберите файл .py или .txt.");
            try
            {
                using (var reader = new StreamReader(path, new UTF8Encoding(false, true), true))
                    return reader.ReadToEnd();
            }
            catch (DecoderFallbackException) { return File.ReadAllText(path, Encoding.GetEncoding(1251)); }
        }
    }
}
