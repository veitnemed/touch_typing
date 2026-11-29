using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class LabRun
{
    internal bool IsExam => RouteKind == "exam";
    internal bool ExamMode { get; }
    private readonly ExamHintBudget examHints = new();
    private bool examRouteCompleted;
    private LiveExamQuestion[] examQuestions;
    private int ExamSubmitted => Solved;
    private string examTrigger;
    private readonly HashSet<string> examModifiers = [];
    private bool examChordBroken;
    internal string ExamContext => Scene.Terminal.IsPowerShell ? "PowerShell" : LabCatalog.Title(examQuestions[Math.Min(ExamSubmitted, LiveExam.Total - 1)].App);
    internal bool ExamFailed => ExamMode && examHints.Failed;
    internal bool ExamPassed => ExamMode && !ExamFailed && (IsExam ? ExamSubmitted == LiveExam.Total : examRouteCompleted);
    internal int ExamHintsUsed => examHints.HintsUsed;
    internal int ExamStepErrors => examHints.StepErrors;
    internal int ExamTotal => IsExam ? LiveExam.Total : circle == null ? missionLength : Solved + pending.Count;
    internal string ExamHintKeys => examHints.Revealed && !Finished && Gesture.TryParse(PromptTask.Keys, out var gesture)
        ? PracticeGesture(gesture).Label : "";
    internal string ExamHintText => examHints.Revealed && !Finished ? PromptTask.Text : "";
    internal string ExamHint => examHints.Revealed && !Finished ? PromptTask.Hint : "";
    internal LabTask ExamPrompt => PromptTask with
    {
        Id = "exam-question", Keys = "", Hint = "", Text = "",
        Title = PromptTask.Title.Replace("нажмите Enter", "подтвердите", StringComparison.OrdinalIgnoreCase)
    };
    internal string ExamStatus => ExamFailed ? "Экзамен не сдан. Начните заново." :
        examHints.Revealed ? "Подсказка открыта. Повторите действие." :
        Feedback == "layout" ? "Переключите раскладку на EN." :
        Feedback == "error" ? "Ответ не засчитан." :
        Feedback == "good" ? "Действие выполнено." : "Выполните действие из задания.";

    private void RejectExamAnswer()
    {
        if (!examHints.Reject()) return;
        if (examHints.Failed)
        {
            Stop();
            Feedback = "exam-failed";
        }
    }

    private static bool ExamNavigation(string action) => action is
        "item-next" or "item-prev" or "quick-next" or "quick-prev" or "palette-next" or "palette-prev"
        or "symbol-next" or "symbol-prev" or "code-reference-next" or "code-reference-prev"
        or "browser-tabs-next" or "browser-tabs-prev" or "win-overlay-next" or "win-overlay-prev"
        or "file-search-to-results" or "file-search-to-field";

    private bool ExamNavigationAllowed(string action) => action == "overview" && Task.Action == "launch" ||
        ExamNavigation(action) && (ExamNavigation(Task.Action) ||
        Task.Action is "circle-project-open" or "circle-folder-open" or "palette-choose" or "quick-choose"
            or "symbol-open" or "code-reference-open" or "browser-tabs-choose" or "win-overlay-open"
            or "item-open" or "file-name-start" or "file-copy" or "file-cut" or "file-paste");

    private bool ExamAllowsTextInput() => Scene.Overview || Scene.Active?.Focus is
        "file-name" or "palette" or "quick-open" or "url" or "find" or "history" or "tab-search"
        or "source-review" or "scm-message" or "clone-url" or "goto-line" or "symbols" or "symbol-rename"
        or "file-search" or "project-search" or "replace-find" or "replace-with"
        || Task.Text.Length > 0 && Scene.CanRepeatText();

    private bool FinishExamRoute()
    {
        if (!ExamMode || mission == null || pending.Count != 0) return false;
        if (circle != null)
        {
            if (CircleCompleted + 1 < circle.EpisodeCount) return false;
            CircleCompleted++;
        }
        else if (IsRecordedLoop) RecordedLaps++;
        examRouteCompleted = true;
        Stop();
        return true;
    }

    private void NextExamQuestion()
    {
        var question = examQuestions[ExamSubmitted];
        string layout = Scene.Layout;
        Scene = new LabScene(question.App, layout, neutralProject)
        {
            UseWindowsBindings = windowsBindings,
            LayoutKey = layoutBinding,
            DesktopProfile = desktopProfile
        };
        if (dockProfile != null) Scene.Dock = dockProfile;
        Task = LiveExam.Prepare(question, Scene, EnvironmentProfile == "windows");
        sinceTask = clock();
        hadError = false;
    }

    private void ResetExamChord()
    {
        examTrigger = null;
        examModifiers.Clear();
        examChordBroken = false;
    }

    // One whole gesture, including the release of its last key, is one answer.
    // This also makes modifier-only shortcuts and held-key repeats unambiguous.
    private ShortcutAttempt ExamInput(string key, bool pressed)
    {
        if (key is "CapsLock" or "NumLock" or "ScrollLock" || key == "Esc" && held.Count == 0) return null;
        if (pressed)
        {
            if (!held.Add(key)) return null;
            if (KeyChord.IsModifier(key))
            {
                if (examTrigger != null || !examModifiers.Add(key)) examChordBroken = true;
            }
            else if (examTrigger == null)
            {
                examTrigger = key;
                if (!examModifiers.IsSubsetOf(held)) examChordBroken = true;
            }
            else examChordBroken = true;
            return null;
        }

        if (!held.Remove(key) || held.Count > 0) return null;
        var trigger = examTrigger;
        var modifiers = examModifiers.ToArray();
        bool correct = !examChordBroken && ApplyExamGesture(trigger, modifiers);
        ResetExamChord();
        attemptLayout = Scene.Layout;
        if (!correct) return Miss(trigger ?? key, "");
        var attempt = Record(true, trigger ?? key);
        Solved++;
        examHints.Advance();
        if (ExamPassed) Stop(); else NextExamQuestion();
        LastKey = "";
        Feedback = "good";
        Status = "Действие выполнено.";
        return attempt;
    }

    private KeyChord ResolveExamChord(string trigger, string[] modifiers)
    {
        var expected = Gesture.Parse(Task.Keys).Chords[0];
        if (expected.FitsModifiers(modifiers) &&
            (trigger == expected.Trigger || trigger != null && expected.AcceptsNavigationKeypad(trigger, modifiers)))
            return expected;
        if (trigger == null) return null;

        string alternative = null;
        if (Scene.Active?.App == "chrome" && !Scene.Overview && !Scene.Switcher && !Scene.Screenshot && !Scene.ShowDesktop)
        {
            // F6 cycles browser focus. It reaches the address bar in one
            // press from the page surface used in this question.
            alternative = Task.Action switch
            {
                "url" when Scene.Active.Focus == "body" => "F6",
                "find" when Scene.Active.Focus == "body" => "F3",
                "close-tab" => "Ctrl+F4",
                _ => null
            };
        }
        if (Task.Action is "terminal-home" or "terminal-end" or "word-left" or "word-right")
        {
            if (Scene.Terminal.IsPowerShell) return null;
            alternative = Task.Action switch
            {
                "terminal-home" => "Home", "terminal-end" => "End", "word-left" => "Ctrl+Left", _ => "Ctrl+Right"
            };
        }
        if (alternative != null)
        {
            var chord = Gesture.Parse(alternative).Chords[0];
            if (chord.Trigger == trigger && chord.FitsModifiers(modifiers)) return chord;
        }
        // Regular Live already interprets app-specific alternatives such as
        // Alt+D and Ctrl+PageDown in Chrome. Apply their physical hand rules.
        var actual = LabCatalog.Resolve(trigger, modifiers, Scene);
        return actual?.Id == Task.Id ? Gesture.Parse(actual.Keys).Chords[0] : null;
    }

    private bool ApplyExamGesture(string trigger, string[] modifiers)
    {
        var chord = ResolveExamChord(trigger, modifiers);
        if (chord == null) return false;
        if (PhysicalHands && !ShortcutCatalog.FitsPracticeModifiers(chord, modifiers, RightAltAvailable)) return false;
        if (!LabCatalog.Available(Task, Scene)) return false;
        var original = Scene.Clone();
        string before = LiveCourse.Evidence(Task, Scene);
        bool applied = Scene.Apply(Task.Action);
        if (Scene.Switcher) Scene.CommitSwitch();
        bool correct = applied && LiveCourse.Evidence(Task, Scene) != before &&
            (Task.Action != "terminal-submit" || Scene.Terminal.LastSuccess);
        if (!correct) Scene = original;
        return correct;
    }
}
