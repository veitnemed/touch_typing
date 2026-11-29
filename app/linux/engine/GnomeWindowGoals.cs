using System.Text.Json;

namespace TouchTypingStudio;

internal sealed record GnomeWindowGoal(string WindowId, string Title, string Outcome);

internal static partial class LiveCourse
{
    internal static bool HasGnomeWindowGoals(string missionId) => missionId == "ubuntu-gnome-windows";

    internal static GnomeWindowGoal GnomeWindowTarget(LabTask task, LabScene before, LabScene after)
    {
        var window = task.Action is "minimize" or "close-window" ? before.Active : after.Active;
        if (window == null) return null;
        string evidence = GnomeWindowProof(task, after, window.Id);
        return evidence == null ? null : new(window.Id, window.Title, evidence);
    }

    internal static string GnomeWindowProof(LabTask task, LabScene scene, string windowId)
    {
        var window = scene.Windows.Find(candidate => candidate.Id == windowId);
        bool active = window != null && scene.ActiveWindow == window.Id;
        return task.Action switch
        {
            "minimize" => window?.State,
            "close-window" => window == null ? "closed" : "open",
            "open-code" or "launch" or "switch-next" => scene.ActiveWindow,
            "tile-left" or "tile-right" or "maximize" or "restore" => active ? window.State : null,
            "gnome-write" when active => JsonSerializer.Serialize(new { window.Url, window.Body, caret = window.Tab?.Position.Caret }),
            "save" when active => JsonSerializer.Serialize(new { window.Url, window.Body, saved = window.Tab?.SavedBody }),
            _ => null
        };
    }
}
