using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal static partial class LiveCourse
{
    internal const string CircleFileBlock = "split sidebar explorer pick:@circle-folder palette circle-file-new file-name-commit focus-editor focus-second close-tab";
    internal static readonly LabTask CircleFolderPickerTask = new("circle-folder-picker", "Откройте диалог выбора папки",
        "Ctrl+K → Ctrl+O", "Нажмите сочетания по очереди.", Action: "circle-folder-picker");

    internal static readonly LabTask[] CircleProjectActions = [
        new("circle-recent", "Откройте список недавних проектов", "Ctrl+R", "В VS Code это команда «Открыть недавнее».", Action: "circle-recent"),
        new("circle-project-open", "Откройте папку «daily-tools» из списка", "Enter", "В открытом проекте появится main.py.", Action: "circle-project-open"),
        CircleFolderPickerTask,
        new("circle-folder-open", "Откройте папку проекта", "Enter", "Выберите папку стрелками или наберите часть её имени.", Action: "circle-folder-open"),
        new("circle-folder-close", "Закройте папку проекта", "Ctrl+K → F", "После Ctrl+K отпустите Ctrl и нажмите F. Откроется стартовый экран.", Action: "circle-folder-close"),
        new("circle-run", "Запустите main.py без отладки", "Ctrl+F5", "Результат выполнения появится во встроенном терминале.", Action: "circle-run")
    ];
}

internal sealed partial class LabScene
{
    private bool circleProjectLesson, circleProjectOpened, expandedCircleProject;
    private string circleLastOutput = "";
    private string RecentProjectName => NameOf(RecentProjectPath);
    private string RecentProjectPath => RecordedNavigation ? SymbolProject : "/home/student/" +
        (browserCaseVariant switch { 1 => "notes-app", 2 => "week-planner", _ => "daily-tools" });
    private string CircleMain => RecordedNavigation ? SymbolMain : RecentProjectPath + "/main.py";
    private string CircleNewFolder => RecentProjectPath + (browserCaseVariant switch { 1 => "/tests", 2 => "/scripts", _ => "/src" });
    internal const string CircleNewFileCommandName = "File: New File...";
    internal const string CircleNewFileCommandAction = "circle-file-new";
    private bool CanCreateCircleFile => expandedCircleProject && circleProjectOpened;
    private bool CirclePicker => Active?.Focus == "quick-open" && Active.PickerMode is "recent-projects" or "open-folders";
    internal bool CircleFolderPicker => CirclePicker && Active.PickerMode == "open-folders";

    internal void CancelCircleFolderPicker()
    {
        Active.Input = "";
        Active.Focus = "body";
        Active.PickerMode = "";
        Version++;
    }

    internal bool RequestedRecentSelected => CirclePicker && Entries(Active).ElementAtOrDefault(Active.OptionIndex)?.Path == RecentProjectPath;

    private static readonly string[] OtherRecentRoots = ["/home/student/notes-app", "/home/student/report-tools", "/home/student/week-planner"];

    private LabEntry[] RecentProjectEntries(string query) => new[] { RecentProjectPath, Project }.Concat(OtherRecentRoots)
        .Distinct().Where(root => PickerMatches(query, NameOf(root), root))
        .Select(root => new LabEntry(NameOf(root), root, "folder")).ToArray();

    private LabEntry[] CircleFolderEntries(string query) => new[] { RecentProjectPath, Project }.Concat(OtherRecentRoots)
        .Distinct().Where(root => Terminal.DirectoryExists(root) && PickerMatches(query, NameOf(root), root))
        .OrderBy(NameOf, StringComparer.OrdinalIgnoreCase)
        .Select(root => new LabEntry(NameOf(root), root, "folder", root)).ToArray();

    private void SeedRecentProjects()
    {
        foreach (string root in OtherRecentRoots)
        {
            Terminal.CreateFolder(root);
            Terminal.StoreFile(root + "/README.md", "# " + NameOf(root) + "\n");
        }
    }

    private void SeedCircleSubfolders()
    {
        foreach (string folder in new[] { "src", "tests", "scripts" })
            Terminal.CreateFolder(RecentProjectPath + "/" + folder);
    }

    internal bool IsCircleNewFileCommand(LabTask task) =>
        CanCreateCircleFile && task.Action == "palette-choose" && task.Text == CircleNewFileCommandName;

    internal bool IsCircleFileFolderSelection(LabTask task) =>
        CanCreateCircleFile && task.Action == "item-next" && task.Text == NameOf(CircleNewFolder);

    private bool BeginCircleFileFromPalette(LabWindow window)
    {
        FileProblem = null;
        var selected = ProjectTree(EditorProjectRoot, window.ExpandedProjectFolders).ElementAtOrDefault(window.Item);
        if (!CanCreateCircleFile || window.PaletteFrom != "explorer" || !window.Sidebar || selected?.Path != CircleNewFolder || selected.Kind != "folder")
            return RejectFile(window, "Сначала выберите подпапку «" + NameOf(CircleNewFolder) + "» в проводнике.");
        string baseName = browserCaseVariant switch { 1 => "test_summary", 2 => "check_summary", _ => "summary" };
        string path = CircleNewFolder + "/" + baseName + ".py";
        for (int n = 2; Occupied(path); n++)
            path = CircleNewFolder + "/" + baseName + "_" + n + ".py";
        window.CircleNewFilePath = path;
        window.RenamePath = CircleNewFolder + "/";
        window.ExpandedProjectFolders.Add(CircleNewFolder);
        window.Focus = "file-name";
        window.Input = "";
        window.Cursor = 0;
        window.Status = "Новый файл в папке «" + NameOf(CircleNewFolder) + "».";
        Version++;
        return true;
    }

    private bool FinishCircleFileName(LabWindow window, bool cancel)
    {
        string path = window.CircleNewFilePath;
        if (cancel)
        {
            window.Select(0, window.Input.Length);
            window.Status = "Имя выделено. Введите новое имя файла.";
            return true;
        }
        if (window.Input != NameOf(path))
            return RejectFile(window, "Введите точное имя «" + NameOf(path) + "».");
        if (ParentOf(path) != CircleNewFolder || !Terminal.DirectoryExists(CircleNewFolder) || Occupied(path))
            return RejectFile(window, "Новый файл здесь недоступен. Проверьте папку и имя.");
        try { Terminal.StoreFile(path, ""); }
        catch (ArgumentException) { return RejectFile(window, "Не удалось создать файл в выбранной папке."); }
        string origin = window.Tab?.Id;
        window.CircleNewFilePath = null;
        window.RenamePath = "";
        window.Focus = "explorer";
        SelectPath(window, path);
        OpenDocument(path);
        window.Tab.Origin = origin;
        window.CircleComparisonTab = window.Tab.Id;
        window.Status = "Создан файл «" + EditorLessonRelativePath(path) + "».";
        return true;
    }

    internal LabTask CircleNewFileCommitTask(LabTask task)
    {
        string path = Active.CircleNewFilePath;
        string name = NameOf(path);
        return task with { Keys = "", Text = name, Title = "Создайте «" + EditorLessonRelativePath(path) + "»",
            Hint = "Введите имя файла с расширением и подтвердите его." };
    }

    internal LabTask DescribeCircleExplorerTask(LabTask task) => !CanCreateCircleFile ? task : task.Action switch
    {
        "sidebar" => task with { Title = "Скройте левый проводник" },
        "explorer" => task with { Title = "Откройте левый проводник" },
        "focus-editor" => task with { Title = "Переведите фокус в левую группу с исходником" },
        "focus-second" => task with { Title = "Переведите фокус в правую группу с новым файлом" },
        "close-tab" when Active.Tab.Id == Active.CircleComparisonTab =>
            task with { Title = "Закройте правую группу и вернитесь в main.py" },
        _ => task
    };

    internal object CircleFileEvidence(LabTask task)
    {
        if (!CanCreateCircleFile || Active is not { } window) return null;
        if (IsCircleNewFileCommand(task))
            return new { window.Focus, directory = window.CircleNewFilePath == null ? null : ParentOf(window.CircleNewFilePath) };
        if (task.Action == "file-name-commit")
        {
            string path = CircleNewFolder + "/" + task.Text;
            return new { window.Focus, window.Url, exists = Terminal.ReadFile(path) != null };
        }
        return null;
    }

    internal void PrepareCircleProject()
    {
        circleProjectLesson = expandedCircleProject = true;
        SeedRecentProjects();
        Terminal.CreateFolder(RecentProjectPath);
        SeedCircleSubfolders();
        string sample = browserCaseVariant switch { 1 => "7, 13, 9", 2 => "15, 12, 8", _ => "4, 8, 12" };
        Terminal.StoreFile(CircleMain, "items = [" + sample + "]\nprint(sum(items))\n");
        Terminal.StoreFile(RecentProjectPath + "/README.md", "# " + RecentProjectName + "\nЗапустите main.py, чтобы посчитать итог.\n");
        ShowCircleWelcome(Active);
    }

    internal bool CircleProjectAvailable(string action) => circleProjectLesson && Active?.App == "code" && action switch
    {
        "circle-recent" => Active.Focus == "body",
        "circle-project-open" => CirclePicker && !CircleFolderPicker && Entries(Active).Length > 0,
        "circle-folder-picker" => expandedCircleProject && Active.Focus == "body" && Active.Url == "welcome",
        "circle-folder-open" => CircleFolderPicker && Entries(Active).Length > 0,
        "circle-folder-close" => expandedCircleProject && circleProjectOpened && Active.Focus == "body",
        "circle-run" => circleProjectOpened && Active.Focus == "body" && Active.Url == CircleMain,
        _ => false
    };

    private bool ApplyCircleProject(string action)
    {
        if (!CircleProjectAvailable(action)) return false;
        switch (action)
        {
            case "circle-recent":
            case "circle-folder-picker":
                if (!ApplyCore("quick-open")) return false;
                Active.PickerMode = action == "circle-recent" ? "recent-projects" : "open-folders";
                Active.Status = action == "circle-recent" ? "Недавние проекты" : "Открыть папку";
                break;
            case "circle-project-open":
            case "circle-folder-open":
                var selected = Entries(Active).ElementAtOrDefault(Active.OptionIndex);
                if (selected == null) return false;
                if (selected.Path != RecentProjectPath)
                {
                    if (expandedCircleProject) return false;
                    SearchProjectRoot = selected.Path;
                    Active.Title = selected.Title + " · VS Code"; Active.Tabs.Clear(); Active.ActiveTab = 0;
                    OpenDocument(selected.Path + "/README.md"); Active.Status = "Открыт проект " + selected.Title;
                    Version++; return true;
                }
                circleProjectOpened = true;
                SearchProjectRoot = RecentProjectPath;
                Active.PickerMode = "";
                Active.Tabs.Clear(); Active.ClosedTabs.Clear(); Active.ActiveTab = 0;
                Active.Title = RecentProjectName + " · VS Code";
                Active.Sidebar = true;
                if (RecordedNavigation)
                {
                    PrepareSymbolCase("code-go-definition");
                    OpenDocument(SymbolMain);
                    Active.TerminalTabs.Clear(); Active.TerminalOrdinal = 0; Active.TerminalNotice = "";
                    var first = AddEditorTerminal(Active);
                    LoadEditorTerminal(Active, first); Terminal.Execute("pwd"); Terminal.Execute("ls src"); StoreEditorTerminal(Active);
                    LoadEditorTerminal(Active, AddEditorTerminal(Active)); Terminal.Execute("ls tests"); StoreEditorTerminal(Active);
                    LoadEditorTerminal(Active, Active.TerminalTabs[0]); Active.Focus = "body";
                    Active.Cursor = Active.Body.IndexOf("normalize(12)", StringComparison.Ordinal) + 2;
                }
                else OpenDocument(CircleMain);
                Active.Status = "Открыт проект " + RecentProjectName;
                break;
            case "circle-folder-close":
                if (Active.Tabs.Any(tab => tab.Body != tab.SavedBody)) return false;
                if (Active.TerminalTabs.Count > 0) EditorTerminalAction("kill-all", "");
                circleProjectOpened = false; circleLastOutput = ""; SearchProjectRoot = null;
                ShowCircleWelcome(Active);
                break;
            case "circle-run":
                var source = Active;
                string scriptFolder = ParentOf(CircleMain);
                var execution = new NotebookPythonKernel().Run(source.Body, path => Terminal.ReadFile(scriptFolder + "/" + path));
                circleLastOutput = (execution.Error == null ? execution.Stream : execution.Error.Message).TrimEnd();
                if (source.TerminalTabs.Count == 0) LoadEditorTerminal(source, AddEditorTerminal(source));
                Terminal.WriteCircleOutput(EditorLessonRelativePath(CircleMain), circleLastOutput);
                source.Panel = true; source.Focus = "terminal";
                StoreEditorTerminal(source);
                source.Status = "main.py · " + circleLastOutput;
                break;
        }
        Version++;
        return true;
    }

    private void ShowCircleWelcome(LabWindow window)
    {
        window.Title = "Visual Studio Code";
        window.Tabs.Clear(); window.ClosedTabs.Clear(); window.ActiveTab = 0;
        window.SymbolBack.Clear(); window.ExpandedProjectFolders.Clear();
        window.Split = window.Panel = window.PanelMaximized = window.SecondarySidebar = false;
        window.OtherTab = null; window.Group = 0; window.Item = -1;
        window.CircleComparisonTab = window.CircleNewFilePath = null;
        window.RenamePath = "";
        window.Focus = "body"; window.PickerMode = ""; window.View = "explorer";
        window.Tabs.Add(new LabTab("Начало", "welcome", "Откройте папку «" + RecentProjectName + "»."));
        window.Status = "Выберите папку проекта";
    }

    internal LabTask DescribeCircleProjectTask(LabTask task) => task.Action switch
    {
        "circle-folder-open" => task with { Title = "Откройте папку «" + RecentProjectName + "»", Text = RecentProjectName },
        "circle-project-open" => task with { Title = "Откройте «" + RecentProjectName + "» из списка недавних" },
        _ => task
    };

    internal bool DemonstrateCircleProjectSelection(LabTask task)
    {
        if (task.Action != "circle-folder-open") return true;
        Active.OptionIndex = Array.FindIndex(Entries(Active), row => row.Path == RecentProjectPath);
        return RequestedRecentSelected;
    }

    internal object CircleProjectEvidence() => new { Active?.Focus, Active?.Url, Active?.Split, Active?.Group, picker = Active?.PickerMode, circleProjectOpened,
        root = SearchProjectRoot, output = Terminal.History.LastOrDefault(), circleLastOutput };

    private object CircleProjectSnapshot() => !expandedCircleProject ? null : new
    { name = RecentProjectName, path = RecentProjectPath, file = CircleMain, opened = circleProjectOpened, lastOutput = circleLastOutput,
        targetDirectory = CircleNewFolder,
        recentProjects = RecentProjectEntries("") };
}

internal sealed partial class VirtualTerminal
{
    internal void WriteCircleOutput(string script, string output)
    {
        history.Add("$ python " + script);
        if (output.Length > 0) history.AddRange(output.Split('\n'));
    }
}
