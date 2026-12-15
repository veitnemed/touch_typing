using System.Collections.Generic;

namespace TouchTypingStudio;

internal sealed partial class TerminalCourse
{
    private sealed record SearchStory(string Subject, string Index, string Log, string Receipt, string StartFolder,
        string Ready, string Deferred, string Open, string Opposite, string OtherPhrase, string Stamp, string Desk);

    private static readonly SearchStory[] SearchStories =
    [
        new("Выдача коробок", "Downloads/slots.txt", "Documents/counter logs/pickup.log", "Documents/pickup-receipts.txt",
            "Downloads", "FREE", "RESERVED", "CHECK IN", "CHECK OUT", "SHIFT IN PROGRESS", "PASS [OK]", "Склад"),
        new("Гостевые пропуска", "Documents/guest-list.txt", "Downloads/front-desk.log", "Documents/visitor cards/issued.txt",
            "Documents", "STAFF", "PENDING", "GUIDE ARRIVES", "GUIDE LEAVES", "COURIER ARRIVES", "MAP [B]", "Вход"),
        new("Приём ремонта", "Documents/service intake.txt", "Downloads/repair/shift.log", "Documents/repair-counter.txt",
            "Documents", "SPARE", "WAITING", "FIX START", "FIX DONE", "LOG START", "POWER [OK]", "Мастерская"),
        new("Отправка накладных", "Downloads/receipts.txt", "Documents/audit/dispatch.log", "Documents/day end.txt",
            "Downloads", "SENT", "REVIEW", "CLERK READY", "CLERK LEFT", "DRAWER READY", "CLOSE [2]", "Экспедиция"),
        new("Выдача книг", "Documents/library register.txt", "Downloads/library shift.log", "Documents/returns.txt",
            "Documents", "RETURNED", "LOAN", "BOX OPEN", "BOX CLOSED", "WINDOW OPEN", "DROP [5]", "Библиотека"),
        new("Перевозка оборудования", "Downloads/night route.txt", "Documents/relay.log", "Downloads/counter checks/relay-receipts.txt",
            "Downloads", "STORED", "ACCEPTED", "SIGN OFF", "SIGN ON", "POWER OFF", "HANDOVER [E]", "Рампа"),
    ];

    private static Lesson SearchLesson(bool windows, int variant, string time, string number)
    {
        var item = SearchStories[variant];
        bool eventBeforeSecondWord = variant is 2 or 5;
        bool mixedCase = variant is 1 or 3;
        string Address(string path) => windows ? path.Replace('/', '\\') : path;
        string Mention(string path) => "«" + Address(path) + "»";
        string ReadyStatus(string token) => mixedCase ? token.ToLowerInvariant() : token;
        string Rows(params string[] values) => string.Join('\n', values) + "\n";
        string index = item.Index, log = item.Log, receipt = item.Receipt;
        string receiptMark = $"отметка: «{item.Stamp}»; квитанция: {Mention(receipt)}";
        string logMark = $"журнал: {Mention(log)}";
        string entry = $"{number} {ReadyStatus(item.Ready)} · {item.Subject} · {item.Desk}";
        string first = eventBeforeSecondWord ? $"{entry} · {logMark}" : entry;
        string pending = $"{item.Deferred} · №{number} · проверка у дежурного";
        string another = $"{item.Deferred} · дополнительная заявка · {logMark}";
        string accepted = $"{time} {item.Open} · {item.Desk} · {receiptMark}";
        string confirmed = $"{item.Stamp} · №{number} · принял {item.Desk}";
        int stampSuffix = item.Stamp.IndexOf('[');
        string samePrefix = item.Stamp[..stampSuffix] + item.Stamp[stampSuffix + 1];
        string sameSuffix = "DRAFT " + item.Stamp[stampSuffix..];
        var files = new Dictionary<string, string>
        {
            [index] = Rows("07:00 журнал открыт", first, "08:05 запись аннулирована", pending, another),
            [log] = Rows($"07:20 {item.Opposite}", accepted, $"16:10 {item.OtherPhrase}", "18:15 смена закрыта"),
            [receipt] = Rows(samePrefix + " · черновик", confirmed, sameSuffix + " · пробная квитанция"),
        };
        if (mixedCase) files[index] += $"{item.Ready} · контрольный экземпляр · {item.Desk}\n";
        if (eventBeforeSecondWord) files[receipt] += Rows(pending, $"{item.Deferred} · копия на сверке");
        files["Pictures/archive/" + index[(index.LastIndexOf('/') + 1)..]] = files[index];

        string word = windows ? "Select-String -Path файл -Pattern слово" : "grep слово файл";
        string literal = windows ? "Select-String -Path файл -Pattern 'фраза' -SimpleMatch" : "grep -F 'фраза' файл";
        string caseTip = windows ? "В PowerShell регистр букв по умолчанию неважен." : "Ключ -i позволяет искать без учёта регистра.";
        const string history = "Стрелка ↑ возвращает предыдущую команду. Замените поисковый текст или путь там, где он изменился.";
        Step Find(string task, string source, string pattern, string why, string hint, string result, string focus,
            bool recall = false, LessonSearchSyntax syntax = LessonSearchSyntax.Word) =>
            new(task, "", why, hint, result, focus, Recall: recall, Search: new(source, pattern, syntax));

        var locate = Find($"Найдите в {Mention(index)} строки со словом {item.Ready}", index, item.Ready,
            $"Сначала выберите слово и файл, затем проверьте найденную строку. Схема поиска — {word}.",
            mixedCase ? caseTip : $"Используйте {word}. Путь с пробелами заключите в кавычки.",
            eventBeforeSecondWord ? "В найденной строке указан путь к журналу." : "Текущая заявка найдена.", index,
            syntax: mixedCase ? LessonSearchSyntax.IgnoreCase : LessonSearchSyntax.Word);
        var related = Find(eventBeforeSecondWord
                ? $"По пути после «квитанция» найдите все строки со словом {item.Deferred}"
                : $"Найдите все строки со словом {item.Deferred} в том же списке {Mention(index)}",
            eventBeforeSecondWord ? receipt : index, item.Deferred,
            eventBeforeSecondWord ? "Сохраните схему поиска, замените текст и путь. Для сверки нужны все совпадения." :
                "В этом же файле меняется только искомое слово. Для сверки нужны все совпадения.", history,
            eventBeforeSecondWord ? "В квитанции найдены обе строки для сверки." : "В последней строке указан рабочий журнал.",
            eventBeforeSecondWord ? "Квитанция из журнала" : index, recall: true);
        var opened = Find($"Найдите фразу «{item.Open}» в файле, указанном после «журнал» в выводе", log, item.Open,
            $"Путь указан в выводе. Фраза в кавычках передаётся одним аргументом, как и слово. Схема буквального поиска — {literal}.",
            windows ? "-SimpleMatch ищет фразу без правил регулярного выражения." : "-F ищет фразу без правил регулярного выражения.",
            "В строке события есть подтверждающая отметка и путь к квитанции.", "Журнал из вывода", syntax: LessonSearchSyntax.Literal);
        var check = Find("Найдите в указанной квитанции точную фразу из поля «отметка» в журнале",
            receipt, item.Stamp,
            $"Сверьте найденную в журнале отметку с квитанцией. Скобки здесь часть текста. Используйте {literal}.",
            history + " Введите полную отметку со скобками как обычный текст.", $"Пункт «{item.Desk}» подтвердил получение.",
            "Квитанция из журнала", recall: true, syntax: LessonSearchSyntax.Literal);
        return new("Искать слово и фразу",
            "Найдите рабочую запись и по её выводу выберите журнал и квитанцию. Выполните поиск по слову и по точной фразе.",
            windows ? "Select-String · кавычки · -SimpleMatch · ↑" : "grep · кавычки · -F · ↑",
            $"{item.Subject}. Запись №{number} открыта в {time}; подтверждение у стойки «{item.Desk}» сверено.",
            files, eventBeforeSecondWord ? [locate, opened, related, check] : [locate, related, opened, check],
            "Найти запись", "Сверить по источнику", 2, item.StartFolder);
    }
}
