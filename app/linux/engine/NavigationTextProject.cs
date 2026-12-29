using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// Uses the same document, cursor, selection, and scoring pipeline as Live.
// Goals are states, not ordered key sequences. Enter submits edits.
internal sealed class NavigationTextProject : EditorProject
{
    internal const string LessonId = "navigation-text";
    internal const string SwitchLessonId = "navigation-switch";
    internal static bool Owns(string id) => id is LessonId or SwitchLessonId;
    private enum GoalKind { Cursor, Selection, Text }
    private sealed record Goal(string Text, int Initial, int Start, int End, GoalKind Kind,
        string Task, string Hint, string Result = null, bool Python = false, string Tail = null, string Prefix = null);
    private readonly Goal[] goals;
    private readonly NavigationBinding[] bindings;
    private readonly bool exam, mixed;
    internal string SessionLayout { get; }
    internal static string LayoutOrEnglish(string layout) => layout is "EN" or "RU" ? layout : "EN";
    private int mixedStage;
    internal int Transition { get; private set; }
    internal int TypedCharacters, TypingErrors, Switches, SwitchSamples;
    internal long SwitchLatencyMs;
    internal int MixedStage => mixedStage;
    private bool Typing => mixed && mixedStage == 2;
    private string TypingTarget => EndDocument(GoalNow);
    private string InsertText => GoalNow.Tail;
    private static string EndDocument(Goal g) => (g.Kind == GoalKind.Text ? g.Result : g.Text) + g.Tail;
    internal string FinalDocument => EndDocument(goals[^1]);
    private string InputLayout => SessionLayout;
    private string ReplacementText => GoalNow.Kind != GoalKind.Text ? "" :
        GoalNow.Result.Substring(GoalNow.Start, GoalNow.Result.Length - (GoalNow.Text.Length - (GoalNow.End - GoalNow.Start)));
    internal bool Mixed => mixed;
    private Goal GoalNow => goals[Math.Min(Solved, goals.Length - 1)];
    internal int NavigationActions, MovementErrors, SelectionErrors, EditingErrors, EditSubmissions, CorrectEdits;
    internal bool Exam => exam;
    internal bool Guided => !exam && !Typing && GoalNow.Hint.Length != 0;
    internal object TargetView => new { kind = Typing ? "typing" : GoalNow.Kind.ToString().ToLowerInvariant(),
        start = Typing ? -1 : GoalNow.Start, end = Typing ? -1 : GoalNow.End, exam, mixed, stage = mixedStage,
        sessionLayout = SessionLayout, replacementText = !Complete && !Typing ? ReplacementText : "",
        targetText = !Complete && !Typing && GoalNow.Kind != GoalKind.Cursor ? GoalNow.Text[GoalNow.Start..GoalNow.End] : "",
        inputLayout = !Complete && (Typing || GoalNow.Kind == GoalKind.Text) ? InputLayout : "",
        typingText = !Complete && Typing ? InsertText : "",
        typingDocument = !Complete && Typing ? TypingTarget : "",
        typingRemaining = !Complete && Typing && TypingTarget.StartsWith(Current.Text, StringComparison.Ordinal) ?
            TypingTarget[Current.Text.Length..] : "" };
    internal override bool AllowRepeat => true;
    internal override string Output => Complete ? "Все четыре задания выполнены" : "";
    internal override string Task => Complete ? Output : Typing ?
        "Продолжите в конце документа: «" + InsertText + "»" : GoalNow.Task;
    internal override string Guidance() => !Guided ? "" : NavigationBindings.FormatHint(GoalNow.Hint, bindings);
    internal override string FileName => Current.Name;

    internal NavigationTextProject(int phase, Random random, NavigationBinding[] settings, bool switching = false, string layout = "EN", string prefix = "")
        : base(switching ? new[] { "Вход в ритм", "Смена действий", "Смешанная практика", "Смена задачи", "Экзамен" }[phase] : new[] { "Символы и строки", "Слова и границы строк", "Выделение", "Комбинирование и правки", "Экзамен" }[phase],
              "Достигните цели любым корректным маршрутом. Для правок нажмите Enter, чтобы проверить результат.")
    {
        exam = phase == 4;
        mixed = switching;
        bindings = settings;
        SessionLayout = LayoutOrEnglish(layout);
        bool russian = SessionLayout == "RU";
        if (mixed) { goals = MixedGoals(phase, random, russian, prefix); Load(); return; }
        string[] words = russian ? ["альфа", "буфер", "данные", "омега", "запас", "гамма", "сигнал", "схема"] :
            ["alpha", "buffer", "data", "omega", "cache", "gamma", "signal", "state"];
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
        var practiceArguments = russian ? new[] { ("ручка, карандаш, ластик", ", карандаш"), ("яблоко, слива, персик", ", слива"),
            ("книга, тетрадь, альбом", ", тетрадь") } : new[] { ("print(value, debug)", ", debug"), ("print(data, trace)", ", trace"), ("print(result, extra)", ", extra") };
        var examArguments = russian ? new[] { ("красный, зелёный, синий", ", зелёный"), ("зима, весна, лето", ", весна"),
            ("утро, вечер, ночь", ", вечер") } : new[] { ("result = max(data, extra)", ", extra"), ("total = sum(values, spare)", ", spare"),
            ("answer = min(items, debug)", ", debug") };
        var argument = practiceArguments[random.Next(practiceArguments.Length)];
        var examArgument = examArguments[random.Next(examArguments.Length)];
        // Every stage reuses previously learned motions; the last stage has
        // new text, no key hints, and requires exact final-state verification.
        goals = phase switch
        {
            0 => [
                Cursor(line, 0, 3, "Перейдите вправо на три символа до отметки.", "right"),
                Cursor(line, 5, 1, "Перейдите влево на четыре символа до отметки.", "left"),
                Cursor(multi, 2, line.Length + 3, "Перейдите на вторую строку к отметке.", "down"),
                Cursor(multi, line.Length + 3, 2, "Вернитесь на первую строку к отметке.", "up")],
            1 => [
                Cursor(line, line.Length, second, "Перейдите к началу второго слова.", "word-left"),
                Cursor(line, 0, third, "Перейдите к началу последнего слова.", "word-right,word-right,right"),
                Cursor(multi, 3, 0, "Перейдите влево до начала первой строки.", "home"),
                Cursor(multi, line.Length + 3, line.Length + 1 + line2.Length, "Перейдите вправо до конца второй строки.", "end")],
            2 => [
                Select(line, 0, 0, 2, "Выделите только отмеченные два символа.", "select-char-right"),
                Select(line, 5, 3, 5, "Выделите отмеченные символы слева.", "select-char-left"),
                Select(line, second, second, third - 1, "Выделите целиком второе слово.", "select-right"),
                Select(line, line.Length, third, line.Length, "Выделите целиком последнее слово.", "select-left")],
            3 => [
                Cursor(multi, 0, line.Length + 1 + line2.IndexOf(' ') + 1, "Перейдите к отмеченному слову во второй строке.", "down,word-right,right"),
                Edit((russian ? "сумма " : "return ") + words[0] + " + " + words[1], words[0], russian ? "итог" : "total", 0,
                    russian ? "Замените отмеченное слово на итог. Enter — проверить." : "Замените отмеченное имя переменной на total. Enter — проверить.", "word-right,right,select-right", !russian),
                Edit(argument.Item1, argument.Item2, "", 0,
                    russian ? "Удалите лишнее слово вместе с запятой. Enter — проверить." : "Удалите лишний аргумент вместе с запятой. Enter — проверить.", "", !russian),
                Edit((russian ? new[] {"Очень бсытрый ответ", "Вот бсытрый итог", "Один бсытрый шаг"} : new[] {"The qucik fox", "A qucik note", "One qucik test"})[random.Next(3)],
                    russian ? "бсытрый" : "qucik", russian ? "быстрый" : "quick", 0,
                    russian ? "Исправьте опечатку: быстрый. Enter — проверить." : "Исправьте опечатку: quick. Enter — проверить.", "", false)],
            _ => [
                Cursor(multi, multi.Length, second, "Перейдите к отмеченной позиции.", ""),
                Select(line, 0, third, line.Length, "Выделите только последнее слово.", ""),
                Edit(examArgument.Item1, examArgument.Item2, "", 0,
                    russian ? "Удалите лишнее слово вместе с запятой. Enter — проверить." : "Удалите лишний аргумент вместе с запятой. Enter — проверить.", "", !russian),
                Edit((russian ? new[] {"план работы\n    бсытрый итог", "сверка данных\n    бсытрый ответ", "проверка текста\n    бсытрый шаг"} :
                    new[] {"def calc(n):\n    reutrn n + 1", "def twice(x):\n    reutrn x * 2", "def identity(value):\n    reutrn value"})[random.Next(3)],
                    russian ? "бсытрый" : "reutrn", russian ? "быстрый" : "return", 0,
                    russian ? "Исправьте опечатку: быстрый. Enter — проверить." : "Исправьте опечатку в ключевом слове. Enter — проверить.", "", !russian)]
        };
        Load();
    }

    // The trainee starts with one ready document. Four short additions
    // interrupt a sequence of fourteen semantic edits and six motion/selection
    // targets. All offsets are derived from the exact cumulatively edited text.
    private static Goal[] MixedGoals(int phase, Random random, bool russian, string prefix)
    {
        if (phase == 0)
        {
            string[][] en = [
                ["Project report plan", "Report preparation plan"],
                ["Gather the source materials for the team.", "Collect the source materials for the team."],
                ["Check the notes before the next meeting.", "Review the notes before the next meeting."],
                ["Sort the source files by topic.", "Arrange the source files by topic."],
                ["Send a draft version to the local group.", "Share a draft version with the local group."],
                ["Keep the old template and the short notes.", "Use the old template and keep the short notes."],
                ["Check the first page and the preliminary figures.", "Review the first page and the preliminary figures."],
                ["Prepare an internal summary and a paper copy.", "Write an internal summary and prepare a paper copy."],
                ["Choose a small volume and a brief overview.", "Use a small volume and a brief overview."]
            ];
            string[][] ru = [
                ["План отчёта о проекте", "План подготовки отчёта"],
                ["Собери исходные материалы для команды.", "Подбери исходные материалы для команды."],
                ["Проверь заметки до следующей встречи.", "Просмотри заметки до следующей встречи."],
                ["Разложи исходные файлы по темам.", "Упорядочи исходные файлы по темам."],
                ["Отправь черновой вариант местной группе.", "Передай черновой вариант местной группе."],
                ["Сохрани старый шаблон и короткие заметки.", "Используй старый шаблон и сохрани короткие заметки."],
                ["Проверь первую страницу и предварительные данные.", "Просмотри первую страницу и предварительные данные."],
                ["Подготовь внутренний обзор и бумажную копию.", "Составь внутренний обзор и подготовь бумажную копию."],
                ["Выбери малый объём и краткий итог.", "Укажи малый объём и краткий итог."]
            ];
            prefix = string.Join("\n", (russian ? ru : en).Select(row => row[random.Next(row.Length)]));
        }

        // The two guided cursor tasks stay on the current line: first move
        // to its start, then to its end after replacing a word. Other targets
        // exercise Up/Down, and appending returns to the end of the file.
        // Later tasks can edit words from the actual earlier additions.
        (int Row, GoalKind Kind, string Old, string New, string Tail)[] enPlan = [
            (8, GoalKind.Cursor, null, null, "\nStatus: draft."),
            (8, GoalKind.Text, "small", "large", ""),
            (7, GoalKind.Selection, null, null, ""),
            (6, GoalKind.Text, "first", "last", ""),
            (5, GoalKind.Text, "old", "new", ""),
            (6, GoalKind.Text, "preliminary", "final", ""),
            (6, GoalKind.Cursor, null, null, "\nCopy: local."),
            (8, GoalKind.Text, "brief", "detailed", ""),
            (7, GoalKind.Text, "internal", "public", ""),
            (8, GoalKind.Selection, null, null, "\nReview: pending."),
            (9, GoalKind.Text, "draft", "final", ""),
            (7, GoalKind.Text, "paper", "digital", ""),
            (5, GoalKind.Text, "short", "detailed", ""),
            (4, GoalKind.Text, "draft", "final", ""),
            (8, GoalKind.Selection, null, null, "\nSend Friday morning."),
            (12, GoalKind.Text, "Friday", "Monday", ""),
            (11, GoalKind.Text, "pending", "complete", ""),
            (10, GoalKind.Cursor, null, null, ""),
            (10, GoalKind.Text, "local", "shared", ""),
            (12, GoalKind.Text, "morning", "evening", "")
        ];
        (int Row, GoalKind Kind, string Old, string New, string Tail)[] ruPlan = [
            (8, GoalKind.Cursor, null, null, "\nСтатус: черновик."),
            (8, GoalKind.Text, "малый", "большой", ""),
            (7, GoalKind.Selection, null, null, ""),
            (6, GoalKind.Text, "первую", "последнюю", ""),
            (5, GoalKind.Text, "старый", "новый", ""),
            (6, GoalKind.Text, "предварительные", "итоговые", ""),
            (6, GoalKind.Cursor, null, null, "\nКопия: личная."),
            (8, GoalKind.Text, "краткий", "подробный", ""),
            (7, GoalKind.Text, "внутренний", "публичный", ""),
            (8, GoalKind.Selection, null, null, "\nПроверка: начата."),
            (9, GoalKind.Text, "черновик", "финал", ""),
            (7, GoalKind.Text, "бумажную", "цифровую", ""),
            (5, GoalKind.Text, "короткие", "подробные", ""),
            (4, GoalKind.Text, "черновой", "итоговый", ""),
            (8, GoalKind.Selection, null, null, "\nОтправить утром пятницы."),
            (12, GoalKind.Text, "пятницы", "понедельника", ""),
            (11, GoalKind.Text, "начата", "завершена", ""),
            (10, GoalKind.Cursor, null, null, ""),
            (10, GoalKind.Text, "личная", "общая", ""),
            (12, GoalKind.Text, "утром", "вечером", "")
        ];
        var plan = russian ? ruPlan : enPlan;
        var deck = new List<Goal>();
        for (int i = 0; i < EditorProject.Parts; i++)
        {
            var item = plan[phase * EditorProject.Parts + i];
            string text = prefix;
            var rows = text.Split('\n');
            string row = rows[item.Row];
            int rowStart = rows.Take(item.Row).Sum(value => value.Length + 1);
            if (item.Kind == GoalKind.Cursor && phase < 2)
            {
                string motion = phase == 0 ? "Home" : "End";
                int target = motion == "Home" ? rowStart : rowStart + row.Length;
                var boundary = new Goal(text, text.Length, target, target, GoalKind.Cursor,
                    NavigationPractice.Instruction(motion) + ".", motion.ToLowerInvariant(),
                    Tail: item.Tail, Prefix: text);
                deck.Add(boundary);
                prefix = EndDocument(boundary);
                continue;
            }
            string old = item.Old;
            if (old == null)
            {
                var words = row.Split([' ', '.', ',', ':'], StringSplitOptions.RemoveEmptyEntries)
                    .Where(word => word.Length >= 3).ToArray();
                old = words[random.Next(words.Length)];
            }
            int offset = row.IndexOf(old, StringComparison.Ordinal);
            if (offset < 0) throw new InvalidOperationException("Не найдена цель в документе.");
            int a = rowStart + offset, b = a + old.Length;
            string task = item.Kind switch {
                GoalKind.Cursor => "Поставьте курсор перед выделенной целью.",
                GoalKind.Selection => "Выделите только отмеченное слово.",
                _ => "Замените отмеченное слово на «" + item.New + "». Enter — проверить."
            };
            string result = item.Kind == GoalKind.Text ? text[..a] + item.New + text[b..] : null;
            string hint = phase < 2 ? "up,down,select-right" : "";
            var goal = new Goal(text, text.Length, a, item.Kind == GoalKind.Cursor ? a : b,
                item.Kind, task, hint, result, false, item.Tail, text);
            deck.Add(goal);
            prefix = EndDocument(goal);
        }
        return deck.ToArray();
    }

    private void MarkMixedTarget()
    {
        mixedStage = 1;
        MarkTarget();
        ClearFeedback();
    }

    // Logical continuity across phases: copy the completed actual document,
    // including the caret and selection; restore the new target afterwards.
    internal void ContinueFrom(NavigationTextProject previous)
    {
        if (!mixed || !previous.mixed || previous.Code != Current.Text)
            throw new InvalidOperationException("Разрыв документа между этапами.");
        Files = [previous.Current.Snapshot()];
        MarkMixedTarget();
    }

    private void Load()
    {
        var g = GoalNow;
        if (mixed)
        {
            if (Files.Length == 0)
            {
                Files = [new AssemblyDocument("navigation.txt", g.Prefix)];
                Current.Place(g.Initial);
            }
            if (Current.Text != g.Prefix) throw new InvalidOperationException("Разрыв документа навигации.");
            MarkMixedTarget();
            return;
        }
        Files = [new AssemblyDocument(g.Python ? "navigation.py" : "navigation.txt", g.Text)];
        Current.Place(g.Initial);
        MarkTarget();
    }

    private void MarkTarget()
    {
        var g = GoalNow;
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

    private bool Exact => Typing ? Current.Text == TypingTarget : GoalNow.Kind switch
    {
        GoalKind.Cursor => Current.Anchor == GoalNow.Start && Current.Caret == GoalNow.Start,
        GoalKind.Selection => Math.Min(Current.Anchor, Current.Caret) == GoalNow.Start &&
                              Math.Max(Current.Anchor, Current.Caret) == GoalNow.End,
        _ => Current.Text == GoalNow.Result
    };

    private EditorAction Finish(EditorKey key)
    {
        if (mixed)
        {
            if (mixedStage == 1)
            {
                if (GoalNow.Kind == GoalKind.Text)
                {
                    CorrectEdits++;
                    // Count confirmed replacement characters, not the prefilled
                    // document or an assumed physical keystroke sequence.
                    TypedCharacters += ReplacementText.Length;
                }
                if (!string.IsNullOrEmpty(GoalNow.Tail))
                {
                    mixedStage = 2; Transition++; Switches++;
                    Current.Mark(-1, -1); ClearFeedback();
                    return new(key.Label, "Переключение");
                }
            }
            else
            {
                TypedCharacters += GoalNow.Tail.Length;
                Transition++; Switches++;
            }
        }
        else if (GoalNow.Kind == GoalKind.Text) CorrectEdits++;
        var result = Credit(key.Label, "Цель достигнута", "Задание выполнено");
        if (!Complete) Load();
        return result;
    }

    internal EditorKey ResolveStroke(EditorKey raw) => NavigationBindings.Resolve(raw, bindings);

    internal override EditorAction Press(EditorKey raw)
    {
        if (Complete) return default;
        var key = ResolveStroke(raw);
        bool edit = Typing || GoalNow.Kind == GoalKind.Text;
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
            if (Typing)
            {
                if (Exact) return Finish(raw);
                // Enter inserts a required newline only in a typing step.
                if (Current.Anchor == Current.Caret && Current.Caret == Current.Text.Length &&
                    Current.Text.Length < TypingTarget.Length &&
                    TypingTarget.StartsWith(Current.Text, StringComparison.Ordinal) &&
                    TypingTarget[Current.Text.Length] == '\n')
                {
                    Current.ReplaceSelection("\n"); ClearFeedback();
                    return Exact ? Finish(raw) : new(raw.Label, "Набор текста");
                }
                TypingErrors++;
                return Miss("Enter", "Набор текста", "Сверьте текст и регистр.", advice: "Сверьте текст и регистр.");
            }
            if (edit) EditSubmissions++;
            if (Exact) return Finish(raw);
            if (edit) { EditingErrors++; return Miss("Enter", "Проверка правки", "Проверьте итоговый текст.", advice: "Проверьте итоговый текст."); }
            if (GoalNow.Kind == GoalKind.Selection) SelectionErrors++; else MovementErrors++;
            return Miss("Enter", "Проверка позиции", "Целевая позиция или границы выделения ещё не совпадают.", advice: "Целевая позиция или границы выделения ещё не совпадают.");
        }
        if (edit && !key.Ctrl && !key.Alt)
        {
            int insertion = Math.Min(Current.Anchor, Current.Caret);
            int protectedLength = !Typing ? 0 : (GoalNow.Kind == GoalKind.Text ? GoalNow.Result : GoalNow.Text).Length;
            if (Typing && key.Printable is char typed)
            {
                string proposed = Current.Text[..insertion] + typed + Current.Text[Math.Max(Current.Anchor, Current.Caret)..];
                if (insertion < protectedLength || !TypingTarget.StartsWith(proposed, StringComparison.Ordinal))
                {
                    TypingErrors++;
                    return Miss(raw.Label, "Набор текста",  $"Сверьте следующий символ, регистр, позицию и раскладку {InputLayout}.", advice: "Сверьте текст и регистр.");
                }
            }
            // The approved prefix belongs to the same ongoing document.
            // In typing stages, Backspace may repair the just-entered suffix
            // but must not silently erase previously approved material.
            if (Typing && key.Key is ("Backspace" or "Delete"))
            {
                int left = insertion, right = Math.Max(Current.Anchor, Current.Caret);
                if (left == right)
                {
                    if (key.Key == "Backspace" && left > 0) left--;
                    else if (key.Key == "Delete" && right < Current.Text.Length) right++;
                }
                string proposed = Current.Text[..left] + Current.Text[right..];
                if (left < protectedLength || !TypingTarget.StartsWith(proposed, StringComparison.Ordinal))
                {
                    TypingErrors++;
                    return Miss(raw.Label, "Набор текста", "Не удаляйте уже подтверждённый текст.", advice: "Не удаляйте уже подтверждённый текст.");
                }
            }
            bool changed = key.Key is "Backspace" or "Delete" ? Current.Erase(key.Key == "Backspace") :
                key.Printable is char c && Current.ReplaceSelection(c.ToString());
            if (changed)
            {
                Current.Mark(-1, -1); ClearFeedback();
                if (Typing)
                {
                    if (Exact) return Finish(raw);
                    return new(raw.Label, "Набор текста");
                }
                return new(raw.Label, "Редактирование");
            }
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
