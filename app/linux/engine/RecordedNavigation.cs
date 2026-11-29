using System;
using System.Linq;

namespace TouchTypingStudio;

internal static partial class LiveCourse
{
    internal const string RecordedNavigation = "code-recording-navigation";
    internal const string RecordedNavigationTitle = "VS Code: рабочий цикл проекта";

    internal static readonly LabTask RecordedSidebar = new("recorded-secondary-sidebar", "Переключите дополнительную боковую панель",
        "Ctrl+Alt+B", "Справа от редактора находится дополнительная боковая панель.", Action: "secondary-sidebar");

    internal static LiveMission RecordedNavigationMission() => new("code", 0, RecordedNavigation,
        "VS Code: вкладки, определение и палитра", [
            new("Откройте учебный проект из списка недавних", "circle-recent circle-project-open"),
            new("Создайте пустую вкладку, переключитесь и закройте её", "new-file next-tab next-tab close-tab"),
            new("Посмотрите реализацию функции и вернитесь к месту вызова", "code-definition code-back"),
            new("Покажите и скройте правую панель", "recorded-secondary-sidebar recorded-secondary-sidebar"),
            new("Откройте терминал из палитры и переключите нижнюю панель", "palette recorded-command-open panel panel"),
            new("Разверните панель терминала на область редактора", "palette recorded-command-maximize"),
            new("Завершите все учебные терминалы и вернитесь к коду", "palette recorded-command-kill")
        ], FinishAfterRoute: true, Curated: true, Prepare: s => s.PrepareRecordedNavigation());

    internal static LiveMission RecordedNavigationLoop(Random random)
    {
        var original = RecordedNavigationMission();
        LivePhase[][] blocks =
        [
            [original.Phases[2]],
            [original.Phases[3]],
            [new("Запустите main.py и проверьте вывод в терминале", "circle-run terminal-toggle")],
            [new("Скройте проводник, верните его и создайте файл в подпапке", CircleFileBlock)],
            original.Phases[4..]
        ];
        random.Shuffle(blocks.AsSpan());
        var close = new LivePhase("Закройте папку и вернитесь на стартовый экран", "circle-folder-close");
        LivePhase[] ending = random.Next(3) == 0 ? [close,
            new("Откройте закрытый проект из списка недавних", "circle-recent circle-project-open"), close] : [close];
        return original with {
            Title = RecordedNavigationTitle,
            Phases = [new("Откройте папку проекта со стартового экрана", "circle-folder-picker circle-folder-open"),
                original.Phases[1], .. blocks.SelectMany(block => block), .. ending],
            Prepare = scene => scene.PrepareRecordedNavigation(expanded: true)
        };
    }
}

internal sealed partial class LabScene
{
    internal bool RecordedNavigation { get; private set; }
    internal void PrepareRecordedNavigation(bool expanded = false)
    {
        RecordedNavigation = true;
        UseWindowsBindings = false;
        expandedCircleProject = expanded;
        circleProjectLesson = true; SeedRecentProjects();
        if (expanded)
        {
            PrepareSymbolCase("code-go-definition");
            SeedCircleSubfolders();
            string second = browserCaseVariant switch { 1 => "36", 2 => "60", _ => "24" };
            string program = Terminal.ReadFile(SymbolMain).Replace("second = normalize(24)", "second = normalize(" + second + ")") +
                "\nprint(first + second)\n";
            Terminal.StoreFile(SymbolMain, program);
            originalFiles[SymbolMain] = program;
            ShowCircleWelcome(Active);
            return;
        }
        Active.Tabs.Clear();
        Active.Tabs.Add(new LabTab("Начало", "welcome", "Откройте учебный проект symbol-lab из списка недавних."));
        Active.ActiveTab = 0;
    }

    internal LabTask RecordedCommandTask(LabTask choose, string token)
    {
        string action = token switch
        {
            "recorded-command-open" => "terminal-toggle",
            "recorded-command-maximize" => "recorded-maximize-panel",
            "recorded-command-kill" => "recorded-kill-terminals",
            _ => throw new ArgumentException("Неизвестная команда палитры.")
        };
        string label = WorkbenchCommands.Single(c => c.Path == action).Title;
        return choose with { Title = "Выполните команду «" + label + "»", Text = label,
            Hint = "Введите часть названия в палитре и подтвердите выбранную команду." };
    }

    internal LabTask DescribeRecordedTask(LabTask task)
    {
        if (!RecordedNavigation) return task;
        return task.Action switch
        {
            "circle-project-open" => task with { Title = "Откройте проект symbol-lab из списка недавних",
                Hint = "Подтвердите выбранную папку. В ней откроется main.py." },
            "new-tab" => task with { Title = "Откройте новую пустую вкладку редактора" },
            "next-tab" or "prev-tab" => task with { Title = RecordedTabSwitchTitle(task.Action == "next-tab") },
            "close-tab" => task with { Title = "Закройте пустую вкладку и вернитесь в main.py" },
            "secondary-sidebar" => task with { Title = Active.SecondarySidebar ? "Скройте дополнительную боковую панель справа" :
                "Покажите дополнительную боковую панель справа" },
            "split" => task with { Title = "Разделите редактор на две группы" },
            "panel" => task with { Title = Active.Panel ? "Скройте нижнюю панель" : "Снова покажите нижнюю панель терминала" },
            _ => task
        };
    }

    private string RecordedTabSwitchTitle(bool next)
    {
        int count = Active.Tabs.Count;
        if (count < 2) return "Переключите вкладку";
        var destination = Active.Tabs[(Active.ActiveTab + (next ? 1 : count - 1)) % count];
        return "Переключитесь на вкладку «" + destination.Title + "»";
    }
}
