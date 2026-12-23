using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace TouchTypingStudio;

internal static class GitTypingMaterial
{
    internal const string BasicsMode = "GitBasics", BasicsTitle = "Git · основы";
    internal const string AdvancedMode = "GitAdvanced", AdvancedTitle = "Git · продвинутый";

    private sealed record Work(string Name, string Path, string Message);
    private static readonly Work[] Tasks =
    [
        new("schedule", "src/schedule.py", "Update the schedule"),
        new("reports", "src/reports.py", "Simplify report export"),
        new("inventory", "tests/test_inventory.py", "Cover inventory changes"),
        new("guide", "docs/guide.md", "Clarify setup steps"),
        new("routes", "src/routes.py", "Validate route names"),
        new("catalog", "tests/test_catalog.py", "Test catalog filtering")
    ];

    internal static bool IsMode(string mode) => mode is BasicsMode or AdvancedMode;

    private static Work Pick(Random random) => Tasks[random.Next(Tasks.Length)];
    private static int Depth(Random random) => random.Next(3, 10);
    private static string Script(params string[] commands) => string.Join('\n', commands) + '\n';

    private static string ReadHistory(Random random)
    {
        var task = Pick(random);
        return Script($"git log --oneline -{Depth(random)}", "git show --stat HEAD", $"git log -p -2 -- {task.Path}",
            "git branch --show-current", "git remote -v");
    }

    private static string PrepareCommit(Random random)
    {
        var task = Pick(random);
        return Script("git status --short --branch", $"git diff -- {task.Path}", $"git add -- {task.Path}",
            $"git diff --cached -- {task.Path}", $"git commit -m \"{task.Message}\"", "git show --stat HEAD");
    }

    private static string NewBranch(Random random)
    {
        var task = Pick(random);
        return Script($"git switch -c feature/{task.Name}", "git branch --show-current", "git status --short",
            $"git log --oneline -{Depth(random)}", "git switch main", "git branch -vv");
    }

    private static string InspectRemote(Random random) => Script("git fetch --prune origin", "git branch --remotes",
        $"git log --oneline -{Depth(random)} origin/main", "git diff --stat main..origin/main", "git remote show origin");

    private static string Unstage(Random random)
    {
        var task = Pick(random);
        return Script("git diff --stat", $"git add -- {task.Path}", "git diff --cached --stat",
            $"git restore --staged -- {task.Path}", $"git diff -- {task.Path}", "git status --short");
    }

    private static string RevisitBranch(Random random) => Script("git branch --list", "git switch main",
        $"git log --oneline -{Depth(random)}", "git switch -", "git status --short --branch");

    private static string CloneProject(Random random)
    {
        string name = Pick(random).Name;
        return Script($"git clone https://example.test/team/{name}.git", $"git -C {name} status --short",
            $"git -C {name} remote -v", $"git -C {name} log --oneline -{Depth(random)}");
    }

    private static string PublishBranch(Random random)
    {
        string name = Pick(random).Name;
        return Script("git pull --ff-only origin main", $"git switch feature/{name}", "git status --short --branch",
            $"git push -u origin feature/{name}", "git branch -vv");
    }

    private static string CompareBranches(Random random)
    {
        var task = Pick(random);
        return Script($"git log --oneline --graph --decorate --all -{Depth(random)}", "git merge-base HEAD origin/main",
            "git log --oneline --left-right --cherry-pick origin/main...HEAD", "git diff --stat origin/main...HEAD",
            $"git diff origin/main...HEAD -- {task.Path}");
    }

    private static string ShelveWork(Random random)
    {
        var task = Pick(random);
        return Script($"git stash push -m \"{task.Message}\" -- {task.Path}", "git stash list", "git stash show -p \"stash@{0}\"",
            "git stash apply \"stash@{0}\"", $"git diff -- {task.Path}");
    }

    private static string RebaseBranch(Random random)
    {
        var task = Pick(random);
        return Script($"git switch feature/{task.Name}", "git fetch origin", "git log --oneline origin/main..HEAD",
            "git rebase origin/main", "git range-diff origin/main..ORIG_HEAD origin/main..HEAD", "git status --short");
    }

    private static string RecoverBranch(Random random)
    {
        var task = Pick(random);
        return Script($"git reflog --date=iso -n {Depth(random)}", "git show --stat \"HEAD@{1}\"",
            $"git branch recovery/{task.Name} \"HEAD@{{1}}\"", $"git log --oneline -3 recovery/{task.Name}");
    }

    private static string ReviewWorktree(Random random)
    {
        string name = Pick(random).Name;
        return Script("git worktree list", $"git worktree add -b review/{name} ../review-{name} origin/main",
            $"git -C ../review-{name} status --short", $"git -C ../review-{name} log --oneline -{Depth(random)}",
            $"git worktree remove ../review-{name}");
    }

    private static string StartBisect(Random random) => Script("git bisect start", "git bisect bad HEAD",
        $"git bisect good v1.{random.Next(1, 6)}.{random.Next(5)}", "git bisect log", "git bisect reset");

    private static readonly Func<Random, string>[][] Basics =
    [
        [ReadHistory, PrepareCommit, NewBranch, RevisitBranch, CloneProject, PublishBranch],
        [InspectRemote, PrepareCommit, NewBranch, Unstage, ReadHistory, PublishBranch],
        [Unstage, PrepareCommit, InspectRemote, ReadHistory, RevisitBranch, NewBranch, PublishBranch]
    ];
    private static readonly Func<Random, string>[][] Advanced =
    [
        [CompareBranches, ShelveWork, RecoverBranch, ReviewWorktree, RebaseBranch],
        [RebaseBranch, ReviewWorktree, CompareBranches, RecoverBranch, ShelveWork],
        [StartBisect, RebaseBranch, ReviewWorktree, CompareBranches, RecoverBranch, ShelveWork]
    ];

    internal static Func<Random, string>[] Blocks(string mode, int level) =>
        (mode == BasicsMode ? Basics : Advanced)[Math.Clamp(level, 0, 2)];

    internal static string[] Names(string mode, int level, Random random)
    {
        var names = new List<string>();
        foreach (var block in Blocks(mode, level))
        foreach (var line in block(random).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var words = Tokens.Matches(line);
            int index = CommandIndex(words);
            string command = words[index].Value;
            if (command is "stash" or "worktree" or "bisect" && words.Count > index + 1)
                command += " " + words[index + 1].Value;
            if (!names.Contains("git " + command)) names.Add("git " + command);
        }
        return names.ToArray();
    }

    private static readonly Regex Tokens = new("\"[^\"]*\"|[^ ]+", RegexOptions.CultureInvariant);

    internal static PythonHighlight.Span[] Highlight(string row)
    {
        var words = Tokens.Matches(row);
        int command = CommandIndex(words);
        var spans = new List<PythonHighlight.Span>();
        for (int i = 0; i < words.Count; i++)
        {
            var token = words[i];
            string kind = i == 0 || i == command ? "keyword" : token.Value[0] switch {
                '"' => "string", '-' => "operator", _ => null
            };
            if (kind != null) spans.Add(new(token.Index, token.Index + token.Length, kind));
        }
        return spans.ToArray();
    }

    private static int CommandIndex(MatchCollection words) => words.Count > 1 && words[1].Value == "-C" ? 3 : 1;

    internal static string Help(string row)
    {
        var words = Tokens.Matches(row);
        int command = CommandIndex(words);
        if (words.Count <= command) return "";
        return words[command].Value switch {
            "status" => "Показывает состояние рабочей папки и подготовленных изменений.",
            "diff" => "Сравнивает изменения в файлах или между указанными версиями.",
            "log" => "Показывает историю коммитов.",
            "show" => "Открывает сведения о выбранном коммите.",
            "switch" => "Переключает ветку. С флагом -c сначала создаёт её.",
            "branch" => "Показывает или создаёт ветки.",
            "remote" => "Показывает настройки удалённых репозиториев.",
            "fetch" => "Обновляет данные об удалённых ветках.",
            "clone" => "Создаёт локальную копию репозитория в новой папке.",
            "pull" => "Получает изменения и обновляет текущую ветку.",
            "push" => "Отправляет локальную ветку в удалённый репозиторий.",
            "add" => "Подготавливает изменения выбранного файла к коммиту.",
            "commit" => "Создаёт коммит с подготовленными изменениями.",
            "restore" => "Снимает подготовку изменений в индексе с флагом --staged.",
            "merge-base" => "Находит общий коммит, от которого расходятся ветки.",
            "range-diff" => "Сравнивает две серии коммитов.",
            "stash" => "Сохраняет, показывает или возвращает отложенные изменения.",
            "rebase" => "Переносит коммиты ветки на новую базу.",
            "reflog" => "Показывает предыдущие положения ссылок в локальном репозитории.",
            "worktree" => "Управляет отдельными рабочими папками одного репозитория.",
            "bisect" => "Помогает найти коммит с регрессией между хорошей и плохой версиями.",
            _ => ""
        };
    }
}
