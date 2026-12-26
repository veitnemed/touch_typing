using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// Uses the same document, cursor, selection, and scoring pipeline as Live.
// Goals are states, not ordered key sequences. Enter submits edits.
internal sealed class NavigationTextProject : EditorProject
{
    internal const string LessonId = "navigation-text";
    private enum GoalKind { Cursor, Selection, Text }
    private sealed record Goal(string Text, int Initial, int Start, int End, GoalKind Kind,
        string Task, string Hint, string Result = null, bool Python = false);
    private readonly Goal[] goals;
    private readonly NavigationBinding[] bindings;
    private readonly bool exam;
    private Goal GoalNow => goals[Math.Min(Solved, goals.Length - 1)];
    internal int NavigationActions, MovementErrors, SelectionErrors, EditingErrors, EditSubmissions, CorrectEdits;
    internal bool Exam => exam;
    internal bool Guided => !exam && GoalNow.Hint.Length != 0;
    internal object TargetView => new { kind = GoalNow.Kind.ToString().ToLowerInvariant(), start = GoalNow.Start, end = GoalNow.End, exam };
    internal override bool AllowRepeat => true;
    internal override string Output => Complete ? "Все четыре задания выполнены" : "";
    internal override string Task => Complete ? Output : GoalNow.Task;
    internal override string Guidance() => !Guided ? "" : NavigationBindings.FormatHint(GoalNow.Hint, bindings);
    internal override string FileName => Current.Name;

    internal NavigationTextProject(int phase, Random random, NavigationBinding[] settings)
        : base(new[] { "Символы и строки", "Слова и границы строк", "Выделение", "Комбинирование и правки", "Экзамен" }[phase],
              "Достигните цели любым корректным маршрутом. Для правок нажмите Enter, чтобы проверить результат.")
    {
        exam = phase == 4;
        bindings = settings;
        string[] words = ["alpha", "buffer", "data", "omega", "cache", "gamma", "signal", "state"];
        random.Shuffle(words);
        string line = string.Join(" ", words[..3]);
        string line2 = string.Join(" ", words[3..6]);
        string multi = line + "\n" + line2 + "\n" + words[6];
        int second = line.IndexOf(' ') + 1, third = line.LastIndexOf(' ') + 1;
        Goal Cursor(string text, int start, int at, string task, string hint) =>
            new(text, start, at, at, GoalKind.Cursor, task, hint);
        Goal Select(string text, int start, int a, int b, string task, string hint) =>
            new(text, start, a, b, GoalKind.Selection, task, hint);
        Goal Edit(string text, string from, string to, int start, string task, string hint, bool python = true)
        {
            int a = text.IndexOf(from, StringComparison.Ordinal);
            return new(text, start, a, a + from.Length, GoalKind.Text, task, hint,
                text[..a] + to + text[(a + from.Length)..], python);
        }
        var practiceArguments = new[] { ("print(value, debug)", ", debug"), ("print(data, trace)", ", trace"), ("print(result, extra)", ", extra") };
        var examArguments = new[] { ("result = max(data, extra)", ", extra"), ("total = sum(values, spare)", ", spare"),
            ("answer = min(items, debug)", ", debug") };
        var argument = practiceArguments[random.Next(practiceArguments.Length)];
        var examArgument = examArguments[random.Next(examArguments.Length)];
        // Every stage reuses previously learned motions; the last stage has
        // new text, no key hints, and requires exact final-state verification.
        goals = phase switch
        {
            0 => [
                Cursor(line, 0, 3, "Поставьте курсор перед отмеченным символом.", "right"),
                Cursor(line, 5, 1, "Вернитесь к отмеченному символу.", "left"),
                Cursor(multi, 2, line.Length + 3, "Перейдите на вторую строку к отметке.", "down"),
                Cursor(multi, line.Length + 3, 2, "Вернитесь на первую строку к отметке.", "up")],
            1 => [
                Cursor(line, line.Length, second, "Перейдите к началу второго слова.", "word-left"),
                Cursor(line, 0, third, "Перейдите к началу последнего слова.", "word-right,word-right,right"),
                Cursor(multi, 3, 0, "Перейдите в начало первой строки.", "home"),
                Cursor(multi, line.Length + 3, line.Length + 1 + line2.Length, "Перейдите в конец второй строки.", "end")],
            2 => [
                Select(line, 0, 0, 2, "Выделите только отмеченные два символа.", "select-char-right"),
                Select(line, 5, 3, 5, "Выделите отмеченные символы слева.", "select-char-left"),
                Select(line, second, second, third - 1, "Выделите целиком второе слово.", "select-right"),
                Select(line, line.Length, third, line.Length, "Выделите целиком последнее слово.", "select-left")],
            3 => [
                Cursor(multi, 0, line.Length + 1 + line2.IndexOf(' ') + 1, "Перейдите к отмеченному слову во второй строке.", "down,word-right,right"),
                Edit("return " + words[0] + " + " + words[1], words[0], "total", 0,
                    "Замените отмеченное имя переменной на total. Enter — проверить.", "word-right,right,select-right"),
                Edit(argument.Item1, argument.Item2, "", 0,
                    "Удалите лишний аргумент вместе с запятой. Enter — проверить.", ""),
                Edit(new[] {"The qucik fox", "A qucik note", "One qucik test"}[random.Next(3)], "qucik", "quick", 0,
                    "Исправьте опечатку: quick. Enter — проверить.", "", false)],
            _ => [
                Cursor(multi, multi.Length, second, "Перейдите к отмеченной позиции.", ""),
                Select(line, 0, third, line.Length, "Выделите только последнее слово.", ""),
                Edit(examArgument.Item1, examArgument.Item2, "", 0,
                    "Удалите лишний аргумент вместе с запятой. Enter — проверить.", ""),
                Edit(new[] {"def calc(n):\n    reutrn n + 1", "def twice(x):\n    reutrn x * 2",
                    "def identity(value):\n    reutrn value"}[random.Next(3)], "reutrn", "return", 0,
                    "Исправьте опечатку в ключевом слове. Enter — проверить.", "")]
        };
        Load();
    }

    private void Load()
    {
        var g = GoalNow;
        Files = [new AssemblyDocument(g.Python ? "navigation.py" : "navigation.txt", g.Text)];
        Current.Place(g.Initial);
        // For a cursor at EOL, highlight the last visible character; the
        // task explicitly requires EOL, not the character before it.
        int a = g.Start, b = g.End;
        if (a == b)
        {
            if (a < g.Text.Length && g.Text[a] != '\n') b++;
            else if (a > 0) a--;
        }
        Current.Mark(a, b);
    }

    private bool Exact => GoalNow.Kind switch
    {
        GoalKind.Cursor => Current.Anchor == GoalNow.Start && Current.Caret == GoalNow.Start,
        GoalKind.Selection => Math.Min(Current.Anchor, Current.Caret) == GoalNow.Start &&
                              Math.Max(Current.Anchor, Current.Caret) == GoalNow.End,
        _ => Current.Text == GoalNow.Result
    };

    private EditorAction Finish(EditorKey key)
    {
        if (GoalNow.Kind == GoalKind.Text) CorrectEdits++;
        var result = Credit(key.Label, "Цель достигнута", "Задание выполнено");
        if (!Complete) Load();
        return result;
    }

    internal EditorKey ResolveStroke(EditorKey raw) => NavigationBindings.Resolve(raw, bindings);

    internal override EditorAction Press(EditorKey raw)
    {
        if (Complete) return default;
        var key = ResolveStroke(raw);
        bool edit = GoalNow.Kind == GoalKind.Text;
        if (key.Motion && !key.Alt)
        {
            // Moving away can be a valid alternative route. Only an action
            // that cannot move at all is counted as a navigation error.
            var before = (Current.Anchor, Current.Caret);
            NavigationActions++;
            Current.Move(key.Key, key.Ctrl, key.Shift);
            if (before == (Current.Anchor, Current.Caret))
            {
                if (key.Shift) SelectionErrors++; else MovementErrors++;
                return Miss(raw.Label, key.Shift ? "Выделение" : "Навигация", "Граница текста или строки.", advice: "Граница текста или строки.");
            }
            ClearFeedback();
            return !edit && Exact ? Finish(raw) : new(raw.Label, key.Shift ? "Выделение" : "Навигация");
        }
        if (key.Enter && !key.Ctrl && !key.Alt)
        {
            if (edit) EditSubmissions++;
            if (Exact) return Finish(raw);
            if (edit) { EditingErrors++; return Miss("Enter", "Проверка правки", "Проверьте итоговый текст.", advice: "Проверьте итоговый текст."); }
            if (GoalNow.Kind == GoalKind.Selection) SelectionErrors++; else MovementErrors++;
            return Miss("Enter", "Проверка позиции", "Целевая позиция или границы выделения ещё не совпадают.", advice: "Целевая позиция или границы выделения ещё не совпадают.");
        }
        if (edit && !key.Ctrl && !key.Alt)
        {
            bool changed = key.Key is "Backspace" or "Delete" ? Current.Erase(key.Key == "Backspace") :
                key.Printable is char c && Current.ReplaceSelection(c.ToString());
            if (changed) { Current.Mark(-1, -1); ClearFeedback(); return new(raw.Label, "Редактирование"); }
            if (key.Key is "Backspace" or "Delete")
            {
                EditingErrors++;
                return Miss(raw.Label, "Редактирование", "На этой границе нечего удалить.", advice: "На этой границе нечего удалить.");
            }
        }
        return default;
    }

    internal int EditTaskCount => goals.Count(g => g.Kind == GoalKind.Text);
}
