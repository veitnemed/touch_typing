using System;
using System.Collections.Generic;

namespace TouchTypingStudio;

// A lesson is an ordered workflow. Its card and the actual session are derived
// from the same steps, including the final practice without an example.
internal sealed partial class TerminalCourse
{
    internal const int Variants = 6;
    private const int Count = 10;
    internal enum ExampleKind { Command, CompletePath, ChoosePath, ReviseCount }
    private sealed record Step(string Task, string Sample, string Why, string Help, string Result, string Focus,
        bool Recall = false, ExampleKind Example = ExampleKind.Command, LessonSearch Search = null);
    internal ExampleKind Example => Current?.Example ?? ExampleKind.Command;
    private sealed record Lesson(string Title, string Description, string Keys, string Summary,
        Dictionary<string, string> Files, Step[] Steps, string ModelPhase, string PracticePhase, int PracticeAt,
        string StartFolder = null);

    private readonly Lesson lesson;
    private readonly VirtualTerminal shell;
    private readonly int index;
    private bool retry;

    internal int Solved { get; private set; }
    internal bool RevealedRetryExample => retry;
    internal bool Finished => Solved == lesson.Steps.Length;
    internal int Phase => Solved < lesson.PracticeAt ? 1 : 2;
    internal int Phases => 2;
    internal string PhaseLabel => Phase == 1 ? lesson.ModelPhase : lesson.PracticePhase;
    internal string Focus => Current?.Focus ?? "";
    private Step Current => Finished ? null : lesson.Steps[Solved];
    internal string Sample => Current == null ? "" : SampleFor(Current);
    private string SampleFor(Step step) => step.Search == null ? step.Sample : shell.LessonSearchExample(step.Search);
    internal string Explanation => Current?.Why ?? "";
    internal string Task => Current?.Task ?? (index + 1 == Count ? "Комплект для выдачи готов" : "Урок завершён");
    internal string Feedback { get; private set; } = "";

    private static string Id(int index) => $"field-basics-{index + 1:00}";

    internal static IEnumerable<(int Index, EditorLesson Card)> Catalog(bool windows)
    {
        for (int i = 0; i < Count; ++i)
        {
            var plan = Plan(i, windows, 0);
            yield return (i, new(Id(i), plan.Title, plan.Description, plan.Keys, plan.Steps.Length));
        }
    }

    internal TerminalCourse(int index, int variant, VirtualTerminal shell)
    {
        this.index = index;
        this.shell = shell;
        lesson = Plan(index, shell.IsPowerShell, variant);
        shell.BeginLesson(lesson.Files, lesson.StartFolder);
    }

    internal void ResumeAt(int checkpoint) => Solved = Math.Clamp(checkpoint, 0, lesson.Steps.Length);

    internal string Hint(bool show) => show && !Finished ? Current.Help : "";

    private string EntryCue(string command)
    {
        if (command.Length == 0) return "";
        string action = Example switch
        {
            ExampleKind.CompletePath or ExampleKind.ChoosePath => $"Дополните путь клавишей Tab  ·  {command}  ·  Enter",
            _ when index == 0 && Solved == 0 => $"Наберите {command} и нажмите Enter",
            _ => $"{command}  ·  Enter"
        };
        return Solved == 0 ? action + "  ·  F1 — помощь  ·  F7 — показ" : action;
    }

    internal object Coach(bool show, bool forceRecall)
    {
        bool recall = !Finished && (Current.Recall || forceRecall);
        bool example = Guided(show, forceRecall);
        string command = example ? Sample : "";
        return new
        {
            number = index + 1, shell = shell.IsPowerShell ? "PowerShell" : "Bash",
            explanation = Current?.Why ?? "", command,
            entryCue = show || recall ? "" : EntryCue(command),
            help = Hint(show), recall, guided = example,
            nextId = index + 1 == Count ? "" : Id(index + 1),
            summary = Finished ? lesson.Summary : "", keys = Finished ? lesson.Keys : ""
        };
    }

    internal TerminalCommandResult Submit(string command)
    {
        Step step = Current;
        if (string.IsNullOrWhiteSpace(command)) return shell.ExecuteField(command);
        string line = command.Trim();
        var comparison = shell.IsPowerShell ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (line.Equals("help", comparison) || line.Equals("briefing", comparison) ||
            shell.IsPowerShell && line.Equals("Get-Help", comparison))
        {
            retry = true;
            Feedback = "Подсказка открыта. Наберите команду под заданием.";
            return shell.LessonHelp(command, step.Task, Sample, step.Help);
        }
        var result = shell.TryLessonCommand(command, Sample, step.Search, out bool advanced, out string tip);
        if (advanced)
        {
            Solved++;
            retry = false;
            Feedback = step.Result;
        }
        else
        {
            if (!result.Success) retry = true;
            Feedback = tip;
        }
        return result;
    }
}
