using System;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class LabScene
{
    internal bool GnomeDockUsed { get; private set; }
    private bool IsGnomeDockTarget(string id) => Dock.Contains(id) && LauncherApps.Any(app => app.Id == id);

    private bool GnomeDesktopPointer(string action, string id)
    {
        if (WindowsDesktop || Switcher || Screenshot || DesktopOverlay.Length != 0 || EditorClosePromptActive) return false;
        if (action == "gnome-overview") return Apply("overview");
        if (action == "gnome-dock")
        {
            if (!IsGnomeDockTarget(id)) return false;
            var running = Windows.Where(window => window.App == id && window.Workspace == Workspace).MaxBy(window => window.Activation)
                ?? Windows.Where(window => window.App == id).MaxBy(window => window.Activation);
            if (running == null) { GnomeDockUsed = true; Open(id); return true; }
            if (running.Id == ActiveWindow && !ShowDesktop && !Overview && running.State != "minimized") return false;
            Activate(running);
            GnomeDockUsed = true;
            Search = "";
            Version++;
            return true;
        }
        if (action == "gnome-result")
        {
            if (!Overview || Search.Length == 0) return false;
            int index = Array.FindIndex(OverviewApps(), entry => entry.Path == id);
            if (index < 0) return false;
            OverviewIndex = index;
            return Text("Enter", "");
        }
        if (action == "gnome-workspace")
        {
            if (!Overview || !int.TryParse(id, out var target) || target < 0 || target >= WorkspaceCount || target == Workspace)
                return false;
            if (!GoGnomeWorkspace(target - Workspace)) return false;
            Search = "";
            OverviewIndex = 0;
            Overview = true;
            return true;
        }
        if (ShowDesktop && !Overview) return false;
        var window = Windows.Find(candidate => candidate.Id == id && candidate.Workspace == Workspace);
        if (window == null) return false;
        if (action == "gnome-preview")
        {
            if (!Overview || Search.Length > 0) return false;
            Activate(window);
            Version++;
            return true;
        }
        if (Overview || window.State == "minimized" || action is not ("gnome-focus" or "gnome-close" or "gnome-minimize" or "gnome-maximize"))
            return false;
        if (action == "gnome-focus" && window.Id == ActiveWindow) return false;
        Activate(window);
        switch (action)
        {
            case "gnome-close":
                if (window.App != "code" || !window.Tabs.Any(tab => tab.Body != tab.SavedBody)) return Apply("close-window");
                window.Status = "В редакторе есть несохранённые изменения. Сохраните файл и повторите закрытие.";
                break;
            case "gnome-minimize":
                window.MinimizedFrom = window.State;
                return Apply("minimize");
            case "gnome-maximize": return Apply(window.State == "maximized" ? "restore" : "maximize");
        }
        Version++;
        return true;
    }
}
