using System;
using System.Linq;

namespace TouchTypingStudio;

// A phase describes a meaningful change in the deliverable. It is not a
// percentage of the input count. The target follows the actual clipboard.
internal sealed record LiveCue(string Icon, int Phase, int Phases, string Label, string Focus, string Skill)
{
    internal static LiveCue For(string id, int phase, int phases, string label, string focus, string skill) =>
        new(LiveBadges.For(id), phase, phases, label, focus, skill);

    internal static string EditorSkill(string id) => id switch
    {
        EditorLesson.Assembly => "Выделение и перенос строк",
        EditorLesson.Cells => "Вкладки и запуск ячеек",
        EditorLesson.Definitions => "К определению и обратно",
        EditorLesson.Comments => "Блочные комментарии",
        EditorLesson.Diagnostics => "Переход между ошибками",
        EditorLesson.Search => "Открытие файла по имени",
        NightExpressSession.Id => "Поиск и перенос диапазонов",
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };
}

internal sealed partial class SelectionTraining
{
    private LiveCue Cue()
    {
        string focus = Project.Complete ? "" : Project switch
        {
            SelectionEditor => Project.ClipboardReady ? "main.py" : "source.py",
            CellProject cell => cell.Files[cell.Target].Name,
            EditorNavigationProject source => source.TargetFile,
            FileSearchProject search => search.Target,
            DiagnosticProject diagnostic => diagnostic.TargetName,
            _ => Project.Files[Project.Active].Name
        };
        return LiveCue.For(lesson.Id, index + 1, projectsDeck.Length, Project.Title, focus, LiveCue.EditorSkill(lesson.Id));
    }
}

internal sealed partial class FieldBoard
{
    protected override LiveCue Cue()
    {
        var g = Goal;
        var (phase, label) = plan.StageAt(Solved);
        string focus = "";
        if (g != null)
        {
            FieldPage target = g.Action switch
            {
                FieldOp.VerifyLink when !CopiedFromDraft => Desk,
                FieldOp.Copy or FieldOp.Move or FieldOp.Link or FieldOp.ReviseLink when Correct(clip) || pending != null && At(Desk) => Desk,
                FieldOp.Restore when !Page.Browser => Visible.FirstOrDefault(p => p.Browser) ?? g.Page,
                FieldOp.Back when origin.HasValue => origin.Value.Page,
                _ => g.Page
            };
            focus = target.Title;
        }
        return BuildCue(phase, plan.StageCount, label, focus);
    }
}
