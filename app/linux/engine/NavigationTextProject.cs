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
    private bool startedMixedTyping;
    internal int Transition { get; private set; }
    internal int TypedCharacters, TypingErrors, Switches, SwitchSamples;
    internal long SwitchLatencyMs;
    internal int MixedStage => mixedStage;
    private bool Typing => mixed && mixedStage != 1;
    private string TypingTarget => mixedStage == 0 ? GoalNow.Text :
        (GoalNow.Kind == GoalKind.Text ? GoalNow.Result : GoalNow.Text) + GoalNow.Tail;
    private string InsertText => mixedStage == 0 ? GoalNow.Text[GoalNow.Prefix.Length..] : GoalNow.Tail;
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
        (mixedStage == 0 ? "Наберите текст: «" : "Продолжите в конце документа: «") + InsertText + "»" : GoalNow.Task;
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

    // A single report preparation checklist persists across all twenty
    // mixed goals. A decision entered in each phase is revised in a later row.
    private static Goal[] MixedGoals(int phase, Random random, bool russian, string prefix)
    {
        string[][] en = [
            ["Prepare the project report", "Write the project report", " for the team.", " for the next meeting."],
            ["Choose a small volume", "Use a small volume", " for the draft.", " in the first draft.", "small", "large"],
            ["Collect the source notes", "Gather the source notes", " in one place.", " before the review."],
            ["Keep the original files", "Save the original files", " without changes.", " for comparison."],
            ["Plan the first review", "Schedule the initial review", " with the team.", " before publication."],
            ["Arrange the meeting for Monday", "Schedule the discussion for Monday", " after lunch.", " in the morning.", "Monday", "Tuesday"],
            ["Send the draft to colleagues", "Share the draft with colleagues", " for comments.", " before the meeting."],
            ["Record all questions", "Write down the questions", " in the notes.", " for discussion."],
            ["Organize the report materials", "Sort the report materials", " by topic.", " into folders."],
            ["Use the private archive", "Choose the private archive", " for the copies.", " for the report.", "private", "shared"],
            ["Check access to the files", "Verify access to the files", " before sending.", " with the team."],
            ["Save the updated notes", "Keep the revised notes", " beside the draft.", " with the sources."],
            ["Prepare the final section", "Write the final section", " of the report.", " after the review."],
            ["Add a brief overview", "Write a brief overview", " of the results.", " for the readers.", "brief", "detailed"],
            ["Include the main findings", "Describe the main findings", " in plain language.", " in the conclusion."],
            ["Compare the final version", "Check the final version", " against the notes.", " with the sources."],
            ["Prepare the report for delivery", "Get the report ready for delivery", " to the team.", " after approval."],
            ["Choose a temporary folder", "Use a temporary folder", " for the final copy.", " for the report.", "temporary", "permanent"],
            ["Copy the approved report", "Save the approved report", " with the attachments.", " in the chosen folder."],
            ["Send the finished report", "Deliver the finished report", " to the team.", " with a short note."]
        ];
        string[][] ru = [
            ["Подготовь отчёт о проекте", "Составь отчёт о проекте", " для команды.", " к следующей встрече."],
            ["Выбери малый объём", "Укажи малый объём", " для черновика.", " в первом черновике.", "малый", "большой"],
            ["Собери исходные заметки", "Подбери исходные заметки", " в одном месте.", " до проверки."],
            ["Сохрани исходные файлы", "Оставь исходные файлы", " без изменений.", " для сравнения."],
            ["Запланируй первую проверку", "Организуй первую проверку", " с командой.", " до публикации."],
            ["Назначь встречу на понедельник", "Запланируй обсуждение на понедельник", " после обеда.", " на утро.", "понедельник", "вторник"],
            ["Отправь черновик коллегам", "Покажи черновик коллегам", " для замечаний.", " перед встречей."],
            ["Запиши все вопросы", "Собери все вопросы", " в заметках.", " для обсуждения."],
            ["Упорядочи материалы отчёта", "Разложи материалы отчёта", " по темам.", " по папкам."],
            ["Выбери личный архив", "Используй личный архив", " для копий.", " для отчёта.", "личный", "общий"],
            ["Проверь доступ к файлам", "Уточни доступ к файлам", " перед отправкой.", " у команды."],
            ["Сохрани обновлённые заметки", "Оставь обновлённые заметки", " рядом с черновиком.", " вместе с источниками."],
            ["Подготовь итоговый раздел", "Напиши итоговый раздел", " отчёта.", " после проверки."],
            ["Добавь краткий обзор", "Напиши краткий обзор", " результатов.", " для читателей.", "краткий", "подробный"],
            ["Укажи главные выводы", "Опиши главные выводы", " простым языком.", " в заключении."],
            ["Сравни итоговый вариант", "Проверь итоговый вариант", " с заметками.", " с источниками."],
            ["Подготовь отчёт к отправке", "Собери отчёт для отправки", " команде.", " после согласования."],
            ["Выбери временную папку", "Укажи временную папку", " для итоговой копии.", " для отчёта.", "временную", "постоянную"],
            ["Скопируй утверждённый отчёт", "Сохрани утверждённый отчёт", " вместе с приложениями.", " в выбранной папке."],
            ["Отправь готовый отчёт", "Передай готовый отчёт", " команде.", " с короткой запиской."]
        ];
        var rows = russian ? ru : en;
        var deck = new List<Goal>();
        int cursorSlot = phase == 0 ? 0 : new[] { 0, 1, 3 }[random.Next(3)];
        for (int i = 0; i < EditorProject.Parts; i++)
        {
            int n = phase * EditorProject.Parts + i;
            var row = rows[n];
            int variant = random.Next(2);
            string opening = n == 0
                ? (russian ? (variant == 0 ? "План отчёта" : "Подготовка отчёта") : (variant == 0 ? "Project report" : "Report preparation"))
                : prefix;
            string text = opening + "\n" + row[variant];
            string tail = row[2 + variant];
            // The previous row is always the target. Navigation must leave
            // the current typing row and return, not merely move horizontally.
            int boundary = text.LastIndexOf('\n');
            int lineStart = boundary == 0 ? 0 : text.LastIndexOf('\n', boundary - 1) + 1;
            GoalKind kind = i == 2 ? GoalKind.Text : i == cursorSlot ? GoalKind.Cursor : GoalKind.Selection;
            string old = kind == GoalKind.Text ? rows[n - 1][4] : null;
            string replacement = kind == GoalKind.Text ? rows[n - 1][5] : null;
            if (old == null)
            {
                var candidates = text[lineStart..boundary].Split([' ', '.', ',', ':'], StringSplitOptions.RemoveEmptyEntries)
                    .Where(word => word.Length >= 3).ToArray();
                old = candidates[random.Next(candidates.Length)];
            }
            int a = text.IndexOf(old, lineStart, boundary - lineStart, StringComparison.Ordinal);
            if (a < 0) throw new InvalidOperationException("Не найдена цель в предыдущей строке.");
            int b = a + old.Length;
            string task = kind switch {
                GoalKind.Cursor => "Поставьте курсор перед выделенной целью.",
                GoalKind.Selection => "Выделите только отмеченное слово.",
                _ => "Замените отмеченное слово на «" + replacement + "». Enter — проверить."
            };
            string result = kind == GoalKind.Text ? text[..a] + replacement + text[b..] : null;
            string hint = phase < 2 ? kind == GoalKind.Cursor ? "up,home,word-right" : "up,home,select-right" : "";
            var goal = new Goal(text, prefix.Length, a, kind == GoalKind.Cursor ? a : b, kind, task, hint,
                result, false, tail, prefix);
            deck.Add(goal);
            prefix = EndDocument(goal);
        }
        return deck.ToArray();
    }

    // The next phase receives the completed document, not a reconstruction
    // of an unverified draft. Keep previous phase snapshots independent.
    internal void ContinueFrom(NavigationTextProject previous)
    {
        if (!mixed || !previous.mixed || previous.Code != Current.Text)
            throw new InvalidOperationException("Разрыв документа между этапами.");
        Files = [previous.Current.Snapshot()];
        Current.Place(Current.Text.Length);
        Current.Mark(-1, -1);
    }

    private void ShowMixedTarget()
    {
        mixedStage = 1; Transition++; Switches++;
        var g = GoalNow;
        Current.Mark(g.Start, g.Kind == GoalKind.Cursor ? g.Start + 1 : g.End);
        ClearFeedback();
    }

    private void Load()
    {
        var g = GoalNow;
        if (mixed)
        {
            mixedStage = 0;
            if (Files.Length == 0) Files = [new AssemblyDocument("navigation.txt", g.Prefix)];
            if (Current.Text != g.Prefix) throw new InvalidOperationException("Разрыв документа навигации.");
            Current.Place(Current.Text.Length);
            Current.Mark(-1, -1);
            return;
        }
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
            if (mixedStage == 0)
            {
                TypedCharacters += InsertText.Length;
                ShowMixedTarget();
                return new(key.Label, "Переключение");
            }
            if (mixedStage == 1)
            {
                if (GoalNow.Kind == GoalKind.Text) CorrectEdits++;
                mixedStage = 2; Transition++; Switches++;
                Current.Mark(-1, -1); ClearFeedback();
                return new(key.Label, "Переключение");
            }
            TypedCharacters += GoalNow.Tail.Length;
            Transition++;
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
        if (Typing && mixedStage == 0 && !startedMixedTyping)
        {
            // Like other typing modes, start only on the first correct symbol.
            char expected = InsertText[0];
            bool firstCorrect = expected == '\n' ? key.Enter && !key.Ctrl && !key.Alt : key.Printable == expected;
            if (!firstCorrect)
            {
                // A wrong first symbol must not make an empty editor look broken.
                // Feedback routes through editorNotice without a scored decision.
                Feedback = exam ? $"Проверьте раскладку {InputLayout} и регистр. Таймер ещё не запущен." :
                    $"Начните с «{(expected == '\n' ? "Enter" : expected.ToString())}» · {InputLayout}" +
                    (char.IsUpper(expected) ? " · Shift для заглавной" : "") + ". Таймер ещё не запущен.";
                return default;
            }
            startedMixedTyping = true;
        }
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
            int protectedLength = !Typing ? 0 : mixedStage == 0 ? GoalNow.Prefix.Length :
                (GoalNow.Kind == GoalKind.Text ? GoalNow.Result : GoalNow.Text).Length;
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
