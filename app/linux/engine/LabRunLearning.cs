using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// A review is an actual workspace with the original goal and its evidence checks.
// Keep the route at its earned frontier while the learner revisits short examples.
internal sealed partial class LabRun
{
    private sealed record LearningExample(string Skill, LiveGoal Goal, LabScene Before);
    private sealed record ReviewTurn(LearningExample Example, bool Confirm, int Retries = 0);
    private const int LearningGroupSize = 3;
    private readonly List<LearningExample> examples = [];
    private readonly Queue<ReviewTurn> reviewTurns = new();
    private readonly HashSet<string> missionSkills = new(StringComparer.Ordinal);
    private readonly HashSet<string> masteredSkills = new(StringComparer.Ordinal);
    internal readonly HashSet<string> NewlyMastered = new(StringComparer.Ordinal);
    internal readonly HashSet<string> ReopenedSkills = new(StringComparer.Ordinal);
    internal bool LearningChanged => NewlyMastered.Count > 0 || ReopenedSkills.Count > 0;
    internal void LearningSaved() { NewlyMastered.Clear(); ReopenedSkills.Clear(); }
    private readonly Dictionary<string, int> archivedErrors = [];
    // Ordinary endless cards write earned events in batches and retain recent
    // events for scheduling. Keep cumulative error counts for the final report.
    internal int LearningArchiveCount => LearningCycle && IsCourse && Attempts.Count >= 2000 ? 1000 : 0;
    internal void ArchiveLearning(int count)
    {
        foreach (var point in points.Take(count).Where(p => !p.Correct))
            archivedErrors[point.Task] = archivedErrors.GetValueOrDefault(point.Task) + 1;
        points.RemoveRange(0, count);
        Attempts.RemoveRange(0, count);
    }
    private string[] learningBaseline;
    private LabScene resumeScene;
    private List<LiveGoal> resumeGoals;
    private ReviewTurn currentReview;

    internal bool LearningCycle { get; }
    internal bool ReviewingExample => currentReview != null;
    internal string LearningCaption => !LearningCycle ? "" : coach.Blind && HintVisible ? "Повтор с подсказкой" : coach.Stage switch {
        LiveCoach.Recall => "Вспомните без подсказки · F1 — помощь",
        LiveCoach.Consolidate => "Закрепление",
        LiveCoach.Apply => "Самостоятельное применение",
        _ => "Разбор с подсказкой"
    };

    private string LearningSkill(LabTask task) =>
        task.LearningKey(EnvironmentProfile, CircleTrack ?? App);

    private string MissionSkill(string missionId) =>
        string.Join("/", "mission", EnvironmentProfile, CircleTrack ?? App, Level, missionId);

    private void RememberLearning(string key)
    {
        if (!masteredSkills.Add(key) || restoring) return;
        ReopenedSkills.Remove(key);
        NewlyMastered.Add(key);
    }

    private void ReopenLearning(string key)
    {
        if (!masteredSkills.Remove(key) || restoring) return;
        NewlyMastered.Remove(key);
        ReopenedSkills.Add(key);
    }

    private void ReopenAssistedSkill()
    {
        if (!LearningCycle || coach.Stage is not (LiveCoach.Apply or LiveCoach.Consolidate)) return;
        string skill = LearningSkill(Task);
        ReopenLearning(skill);
        ReopenLearning("recall/" + skill);
        ReopenLearning(MissionSkill(MissionId));
    }

    private ShortcutAttempt RejectReviewAction(string key) =>
        Miss(key, "Это другое действие. Исходное окно сохранено. " + Task.Title + ".");

    private bool KeepReviewWorkspace()
    {
        if (!ReviewingExample) return false;
        Status = "Сейчас вы повторяете действие с клавиатуры. " + Task.Title + ".";
        Feedback = "recovery";
        return true;
    }

    private static bool CanRehearse(LabTask task)
    {
        if (task.Action is "layout" or "win-layout") return false;
        string answer = task.Keys.Length > 0 ? task.Keys : task.Action == "command" ? task.Text : "";
        if (string.IsNullOrWhiteSpace(answer)) return false;
        return !task.Title.Replace(" ", "").Contains(answer.Replace(" ", ""), StringComparison.OrdinalIgnoreCase);
    }

    private LiveCoaching CycleCoaching()
    {
        if (currentReview != null)
            return currentReview.Confirm
                ? new(LiveCoach.Consolidate, "Повторите действие по памяти. Подсказка доступна по запросу.")
                : new(LiveCoach.Recall, "Выполните знакомое действие по памяти. Если забыли, откройте подсказку.");
        if (masteredSkills.Contains(LearningSkill(Task)) && CanRehearse(Task))
            return new(LiveCoach.Apply, "Этот навык уже закреплён. Примените его в поручении.");
        if (CanRehearse(Task) && masteredSkills.Contains("recall/" + LearningSkill(Task)))
            return new(LiveCoach.Consolidate, "Вы уже вспомнили это действие. Закрепите его в поручении без подсказки.");
        return new(LiveCoach.Practice, "Попробуйте действие в рабочем окне. Через несколько шагов вы повторите его самостоятельно.");
    }

    private bool AdvanceLearningCycle(LiveGoal goal, ShortcutAttempt attempt)
    {
        if (!LearningCycle || goal == null) return false;
        if (currentReview == null)
        {
            string skill = LearningSkill(Task);
            if (CanRehearse(Task))
            {
                missionSkills.Add(skill);
                if (coach.Stage == LiveCoach.Consolidate && attempt.FirstTry && !attempt.Assisted)
                    RememberLearning(skill);
                if (!masteredSkills.Contains(skill) && examples.All(item => item.Skill != skill))
                    examples.Add(new(skill, goal, stepStart));
            }
            if (examples.Count == 0 || examples.Count < LearningGroupSize && pending.Count > 0) return false;
            resumeScene = Scene;
            resumeGoals = pending;
            foreach (var example in examples) reviewTurns.Enqueue(new(example, false));
            examples.Clear();
        }
        else if (attempt != null)
        {
            bool independently = attempt.FirstTry && !attempt.Assisted;
            if (independently && currentReview.Confirm)
                RememberLearning(currentReview.Example.Skill);
            else if (independently)
            {
                RememberLearning("recall/" + currentReview.Example.Skill);
                // A lone remaining example waits for its next natural occurrence.
                // Repeating the same just-revealed workspace measures immediate imitation.
                if (reviewTurns.Count > 0) reviewTurns.Enqueue(currentReview with { Confirm = true, Retries = 0 });
            }
            else if (currentReview.Retries == 0)
                reviewTurns.Enqueue(currentReview with { Retries = 1 });
        }

        if (reviewTurns.TryDequeue(out currentReview))
        {
            var example = currentReview.Example;
            Scene = SwapLearningScene(example.Before.Clone());
            pending = [example.Goal];
            Task = example.Goal.Task;
            stepStart = Scene.Clone();
            HintVisible = hadError = false;
            sinceTask = clock();
            UpdateCoaching();
            return true;
        }

        Scene = SwapLearningScene(resumeScene);
        pending = resumeGoals;
        resumeScene = null;
        resumeGoals = null;
        return false;
    }

    private LabScene SwapLearningScene(LabScene target)
    {
        // The operating system's real layout carries through a simulated scene change.
        if (!Scene.LayoutIsVirtual) { target.Layout = Scene.Layout; target.LayoutIsVirtual = false; }
        target.Version = Scene.Version + 1;
        watching = null;
        commandChordIndex = 0;
        switchReleaseKey = switchEvidenceId = null;
        nextLogArrival = null;
        return target;
    }
}
