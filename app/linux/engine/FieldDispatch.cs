using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class FieldTerminal
{
    private static string Rows(params string[] rows) => string.Join("\n", rows) + "\n";
    private static string Pick(Random random, params string[] values) => values[random.Next(values.Length)];
    private static string Tag(Random random, string prefix) => $"{prefix}-{random.Next(100, 999)}";
    private static string FullPath(string path) => VirtualTerminal.FieldRoot + "/" + path;
    private readonly List<string> preserved = [];

    private void File(string path, string content, bool evidence = true)
    {
        int slash = path.LastIndexOf('/');
        if (slash >= 0) shell.CreateFolder(FullPath(path[..slash]));
        shell.StoreFile(FullPath(path), content);
        if (evidence) preserved.Add(FullPath(path));
    }

    private void Folder(params string[] paths)
    {
        foreach (string path in paths)
        {
            shell.CreateFolder(FullPath(path));
            preserved.Add(FullPath(path));
        }
    }

    private bool Has(string path) => shell.Exists(shell.FieldWorkspacePath(path));
    private bool Matches(string path, string body) => shell.ReadFile(shell.FieldWorkspacePath(path)) == body;
    private bool IsFolder(string path) => shell.DirectoryExists(shell.FieldWorkspacePath(path));

    private void Stage(string label) => phases.Add(label);

    private static void InOrder(bool reverse, Action first, Action second)
    {
        if (reverse) { second(); first(); }
        else { first(); second(); }
    }

    private int GoalAt(string focus, string task, string result, Func<bool> check, bool? directory = false,
        Func<bool> invalid = null, string correction = "")
    {
        goals.Add(new(phases.Count, focus, task, result, check, directory, invalid, correction));
        return goals.Count - 1;
    }

    private void Directory(string path, string task, string result)
    {
        int goal = GoalAt(path, task, result, () => IsFolder(path), directory: true);
        Teach(goal, $"mkdir {path}", $"New-Item -ItemType Directory -Path {path}",
            "Создайте рабочую папку по указанному пути.");
    }

    private void Deliver(string source, string destination, string body, string task, string result,
        params (string File, string Purpose)[] read) => Deliver(source, destination, body, task, result, false, read);

    private void Deliver(string source, string destination, string body, string task, string result, bool requireFileCopy,
        params (string File, string Purpose)[] read)
    {
        // A text handoff may use a stream or a staged copy. An exercise in
        // preserving a particular file requires a transfer from that file.
        if (!requireFileCopy) shell.TrackFieldSources(source);
        bool CameFromSource() => shell.FieldTransferred(source, destination, move: false) ||
            !requireFileCopy && shell.FieldWroteFrom(destination, [(source, -1)]);
        int goal = GoalAt(destination, task, result, () => Matches(destination, body) && CameFromSource(),
            invalid: () => Matches(destination, body) && !CameFromSource(),
            correction: "Содержимое совпало. Скопируйте файл из указанной исходной папки.");
        foreach (var item in read) ReadStep(goal, item.File, item.Purpose);
        Teach(goal, $"cp {source} {destination}", $"Copy-Item {source} {destination}",
            "Первый путь — что копировать. Второй — имя готового файла.");
    }

    private int GoalWithRead(string destination, string body, string task, string result,
        params (string Source, int Rows)[] sections)
    {
        shell.TrackFieldSources(sections.Select(section => section.Source).ToArray());
        bool ReadFromSources() => shell.FieldWroteFrom(destination, sections);
        return GoalAt(destination, task, result,
            () => Matches(destination, body) && ReadFromSources(),
            invalid: () => Matches(destination, body) && !ReadFromSources(),
            correction: "Содержимое совпало. Получите строки из указанных файлов и сохраните вывод.");
    }

    private void Extract(string source, string pattern, string destination, string body, string task, string result,
        params (string File, string Purpose)[] read)
    {
        int goal = GoalWithRead(destination, body, task, result, (source, -1));
        foreach (var item in read) ReadStep(goal, item.File, item.Purpose);
        // Matching pipeline text keeps the original line. A file passed to
        // Select-String by path would also include a name and a line number.
        bool shortPattern = compactPowerShell && pattern.Length > 0 && char.IsLetterOrDigit(pattern[0]) &&
            pattern.All(c => char.IsLetterOrDigit(c) || c == '-');
        string filter = shortPattern
            ? $"gc {source} | sls {pattern}"
            : $"Get-Content {source} | Select-String -SimpleMatch '{pattern}'";
        Teach(goal, $"grep -F '{pattern}' {source} > {destination}", $"{filter} | Set-Content {destination}",
            shortPattern
                ? "gc читает журнал, sls оставляет строки с номером дела."
                : "Сохраните строки с точным совпадением.");
    }

    private void ExtractEdge(string source, int count, bool last, string destination, string body,
        string task, string result)
    {
        int goal = GoalWithRead(destination, body, task, result, (source, -1));
        Teach(goal, $"{(last ? "tail" : "head")} -n {count} {source} > {destination}",
            $"Get-Content {source} {(last ? "-Tail" : "-TotalCount")} {count} | Set-Content {destination}",
            last ? "Сохраните указанные строки с конца файла." : "Сохраните указанное число начальных строк.");
    }

    private void Write(string destination, string line, string task, string result,
        params (string File, string Purpose)[] read)
    {
        int goal = GoalAt(destination, task, result, () => Matches(destination, Rows(line)));
        foreach (var item in read) ReadStep(goal, item.File, item.Purpose);
        Teach(goal, $"echo '{line}' > {destination}", $"Set-Content {destination} '{line}'",
            "Запишите одну строку без заголовка и дополнительных полей.");
    }

    private void Assemble(string first, string firstBody, string second, string secondBody, string destination,
        string task, string result)
    {
        int goal = GoalWithRead(destination, firstBody + secondBody, task, result,
            (first, firstBody.Count(character => character == '\n')),
            (second, secondBody.Count(character => character == '\n')));
        goals[goal] = goals[goal] with { PreviewPath = destination };
        if (windows)
        {
            string read = compactPowerShell ? "gc" : "Get-Content";
            Teach(goal, "", $"{read} {first},{second} | Set-Content {destination}",
                "Перечислите файлы через запятую в порядке чтения.",
                () => Matches(destination, firstBody) && shell.FieldWroteFrom(destination, [(first, -1)]));
            Teach(goal, "", $"Get-Content {second} | Add-Content {destination}",
                "Добавьте второй фрагмент в конец. Первая часть останется на месте.");
        }
        else Teach(goal, $"cat {first} {second} > {destination}", "",
            "Перечислите файлы в нужном порядке и запишите их общий текст.");
    }

    private void MoveRecoverable(string source, string backup, string destination, string body,
        string task, string result, params (string File, string Purpose)[] read)
    {
        int goal = GoalAt(destination, task, result, () => !Has(source) && Matches(destination, body) &&
            shell.FieldTransferred(source, destination, move: true),
            invalid: () => !Has(source) && Matches(destination, body) && !shell.FieldTransferred(source, destination, move: true),
            correction: "В назначении оказалась другая копия. Восстановите рабочий файл и перенесите его из указанной папки.");
        foreach (var item in read) ReadStep(goal, item.File, item.Purpose);
        Teach(goal, $"rm -r {source}", $"Remove-Item -Recurse {source}",
            "Освободите имя рабочего экземпляра. Под ним ошибочно создана папка.",
            () => !IsFolder(source));
        Teach(goal, $"cp {backup} {source}", $"Copy-Item {backup} {source}",
            "Восстановите рабочий экземпляр из резервной копии.",
            () => Matches(source, body));
        Teach(goal, $"mv {source} {destination}", $"Move-Item -Force {source} {destination}",
            "Перенесите рабочий экземпляр. После переноса старый путь должен освободиться.");
    }

    private void CountLines(string source, string destination, int count, string task, string result)
    {
        shell.TrackFieldSources(source);
        bool HasCount() => shell.ReadFile(shell.FieldWorkspacePath(destination))?.Trim() == count.ToString();
        bool CountedSource() => shell.FieldWroteLineCount(destination, source);
        int goal = GoalAt(destination, task, result, () => HasCount() && CountedSource(),
            invalid: () => HasCount() && !CountedSource(),
            correction: "Число совпало. Посчитайте строки указанного файла и сохраните результат команды.");
        Teach(goal, $"wc -l < {source} > {destination}",
            compactPowerShell
                ? $"gc {source} | measure -Line | select -Expand Lines | Set-Content {destination}"
                : $"Get-Content {source} | Measure-Object -Line | Select-Object -ExpandProperty Lines | Set-Content {destination}",
            compactPowerShell ? "measure считает строки, select оставляет само число." : "Посчитайте строки файла и сохраните итог.");
    }

    private void ReceivedInventory(Random r)
    {
        string item = Tag(r, "R"), test = Tag(r, "S"), extra = Tag(r, "T"), later = Tag(r, "L");
        string accepted = $"{item}\t25\tDESK\tRECEIVED";
        string[] intake = [accepted, $"{test}\t25\tSTORE\tTEST", $"{extra}\t12\tDESK\tTEST", $"{later}\t40\tSTORE\tEXPECTED"];
        r.Shuffle(intake);
        string record = Rows($"RECEIVED {item}", "BY LOCAL DESK", "KEEP ORIGINAL");
        string format = Rows("DESK COPY", "ORIGINAL KEPT");
        File("intake.tsv", Rows(["BOX\tITEMS\tOWNER\tSTATE", .. intake]));
        File($"inventory/{item}.txt", record);
        File($"inventory/{test}.txt", Rows($"TEST {test}", "KEEP SEPARATE"));
        File("desk/format.txt", format);
        Folder("desk");

        Stage("Отбор принятой записи");
        Directory("review", "Создайте папку review для рабочего комплекта.", "Рабочая папка готова.");
        Extract("intake.tsv", "RECEIVED", "review/intake.txt", Rows(accepted),
            "Сохраните строку RECEIVED из intake.tsv в review/intake.txt.",
            "В выдержке осталась только принятая запись.",
            ("intake.tsv", "Нужна пометка RECEIVED. TEST отмечает пробные записи."));
        Stage("Рабочий комплект");
        InOrder(material == 2,
            () => Deliver($"inventory/{item}.txt", "review/first.txt", record,
                "По номеру из выдержки найдите файл в inventory и сохраните копию в review/first.txt.",
                "Паспорт нужной записи скопирован.", ("review/intake.txt", "Номер записи указан в первом столбце.")),
            () => Deliver("desk/format.txt", "review/format.txt", format,
                "Добавьте desk/format.txt в комплект как review/format.txt.", "Правило хранения приложено."));
        Stage("Заметка коллеге");
        Assemble("review/intake.txt", Rows(accepted), "review/format.txt", format, "review/bounds.txt",
            "Соберите review/bounds.txt: сначала выдержка из журнала, затем правило хранения.",
            "Короткую сводку можно передать коллеге.");
        brief = "В журнале поступлений смешаны пробные и принятые записи.\n" +
            "Выберите принятую запись по пометке RECEIVED и подготовьте её паспорт и сводку.";
        conclusion = $"Комплект для {item} собран в review. В сводке только нужная запись и правило хранения.";
    }

    private void Timing(Random r)
    {
        const string log = "dispatch.log";
        string id = Tag(r, "BOX"), old = Tag(r, "OLD"), guest = Tag(r, "OUT");
        string waiting = $"23:02 WAIT id={id} desk=front";
        string received = $"23:04 READY id={id} shelf={Tag(r, "SHELF")}";
        string[] next = [$"23:03 NOTE id={guest} waiting for labels", received];
        string[] initial = material == 0
            ? [$"22:57 READY id={old} shelf=RETURNS", "23:00 DESK OPEN", waiting, $"23:02 NOTE id={id} pickup at side door"]
            : [$"22:57 READY id={old} shelf=RETURNS", "23:00 DESK OPEN", waiting];
        string[] relevant = [.. initial.Where(line => line.Contains($"id={id}", StringComparison.Ordinal)), received];
        File(log, Rows(initial));
        shell.InstallLogFeed(FullPath(log), next, incidentIndex: 1);
        Folder("review");

        Stage("Запись в ожидании");
        Extract(log, "WAIT ", "review/pending.txt", Rows(waiting),
            "Сохраните строку WAIT из dispatch.log в review/pending.txt.", "Заявка на выдачу найдена.");
        Stage("Новые строки");
        int start = GoalAt(log, "Откройте dispatch.log в режиме слежения за новыми строками.",
            "Чтение журнала началось.", () => Following || shell.LogIncidentArrived && shell.LogInterrupted, directory: null);
        Teach(start, "tail -f dispatch.log", "Get-Content dispatch.log -Wait",
            "Команда оставит журнал открытым. Новые строки появятся сами.");
        GoalAt(log, "Дождитесь новой строки READY и остановите чтение Ctrl+C.",
            "Новая отметка получена. Приглашение вернулось.", () => !Following && shell.LogIncidentArrived && shell.LogInterrupted, directory: null);
        Stage("Выдержка для выдачи");
        Extract(log, $"id={id}", "review/delivery.txt", Rows(relevant),
            "Найдите ID в новой строке READY. Сохраните все строки с этим ID в review/delivery.txt.",
            "Заявка и новая отметка стоят рядом.", (log, "Ищите свежую строку READY и её номер после id=."));
        CountLines("review/delivery.txt", "review/count.txt", relevant.Length,
            "Запишите число строк выдержки в review/count.txt.", "Все события по заявке учтены.");
        brief = "Коллега обещал сообщить в журнале, когда коробку можно забрать.\n" +
            "Дождитесь новой отметки, остановите чтение и сохраните строки только по своему номеру.";
        conclusion = $"Заявка {id} готова к выдаче. В review/delivery.txt есть ожидание и свежая отметка READY.";
    }

    private void SelectInspection(Random r)
    {
        string item = Tag(r, "C"), bin = Tag(r, "BIN"), ticket = Tag(r, "QC");
        string candidate = $"sorting/{item}.txt", backup = $"vault/{item}.txt";
        string body = Rows($"ITEM {item}", $"BIN {bin}", "COVER SHEET", "SEAL OPEN");
        string incident = $"{item} SEAL OPEN RECHECK {ticket}";
        bool copyForReview = material == 0;
        File(candidate, body, evidence: copyForReview);
        File(backup, body);
        File($"sorting/X{item}.txt", Rows($"ITEM X{item}", $"BIN {bin}", "SEAL INTACT"));
        File("scanner.log", Rows($"{bin} START", incident, $"X{item} SEAL INTACT", $"{bin} END"));
        File("desk/protocol.txt", Rows("SEAL OPEN: CHECK WORKING FILE", "RECHECK: NOTE RECEIPT"));
        Folder("sorting", "hold");

        Stage("Отбор рабочей записи");
        Extract("scanner.log", "SEAL OPEN", "hold/selection.txt", Rows(incident),
            "Найдите коробку с открытой пломбой и сохраните целую строку из scanner.log в hold/selection.txt.",
            "Номер коробки найден.", ("scanner.log", "Номер коробки стоит перед SEAL OPEN."));
        var selection = ("hold/selection.txt", "Номер коробки стоит первым, номер проверки — после RECHECK.");
        if (copyForReview)
            Deliver(candidate, $"hold/{item}.txt", body,
                "Файл в sorting ещё нужен на стойке. По hold/selection.txt найдите его и положите копию с тем же именем в hold.",
                "У проверяющего есть отдельная копия.", true, selection);
        else
            MoveRecoverable(candidate, backup, $"hold/{item}.txt", body,
                "По hold/selection.txt найдите рабочий файл коробки. Перенесите его из sorting в hold под прежним именем.",
                "Рабочий файл отложен для проверки.", selection);
        Stage("Повторная проверка");
        InOrder(material == 2,
            () => Write("hold/recheck.txt", ticket,
                "Запишите в hold/recheck.txt только номер после RECHECK в hold/selection.txt.", "Номер проверки записан."),
            () => ExtractEdge($"hold/{item}.txt", 2, false, "hold/identity.txt",
                Rows($"ITEM {item}", $"BIN {bin}"), "Сохраните первые две строки файла коробки из hold в hold/identity.txt.",
                "Номер коробки и ячейки сверены."));
        Stage("Карточка для коллеги");
        Assemble("hold/identity.txt", Rows($"ITEM {item}", $"BIN {bin}"), "hold/selection.txt", Rows(incident), "hold/card.txt",
            "Соберите hold/card.txt из hold/identity.txt и hold/selection.txt, сначала номер коробки и ячейки.",
            "Карточка дополнена строкой проверки.");
        Deliver("desk/protocol.txt", "hold/protocol.txt", Rows("SEAL OPEN: CHECK WORKING FILE", "RECHECK: NOTE RECEIPT"),
            "Приложите для коллеги копию desk/protocol.txt как hold/protocol.txt.", "В комплекте есть инструкция проверки.");
        brief = "При выдаче коробок одну отложили из-за открытой пломбы.\n" +
            "Найдите её рабочий файл по журналу и соберите карточку для повторной проверки.";
        conclusion = $"Файл коробки {item} и карточка проверки {ticket} лежат в hold.";
    }

    private void Restore(Random r)
    {
        string selected = Tag(r, "R"), draft = Tag(r, "D"), preview = Tag(r, "P");
        string header = Rows("ВЫДАЧА ПОСЛЕ 16:10", "Ключи остаются у дежурного.");
        string final = Rows($"ВЕРСИЯ {selected}", "Гость забирает папку у входа.", "Один экземпляр остаётся в шкафу.");
        string old = header + Rows("Черновик. Время выдачи не подтверждено.");
        File("published.txt", old);
        File("working/current.txt", old, evidence: false);
        File("versions/open.txt", header);
        File($"versions/{selected}.txt", final);
        File($"versions/{draft}.txt", Rows("Черновик: забирают два экземпляра."));
        File($"versions/{preview}.txt", Rows("Пробная версия: выдача у окна."));
        string version = material == 0 ? "v2" : "v3";
        string approved = $"{selected}\t{version}\tVERIFIED";
        string[] listings = [approved, $"{draft}\tv2\tREJECTED", $"{preview}\tv4\tPREVIEW"];
        r.Shuffle(listings);
        File("versions.tsv", Rows(["ID\tVERSION\tSTATE", .. listings]));
        Folder("working", "review");

        void PreservePrevious() => Deliver("published.txt", "review/previous.txt", old,
            "Сохраните прежнюю записку published.txt в review/previous.txt.", "Прежняя версия сохранена.");
        void FindApproved() => Extract("versions.tsv", "VERIFIED", "review/provenance.txt", Rows(approved),
            "Сохраните строку VERIFIED из versions.tsv в review/provenance.txt.",
            "Номер утверждённой версии записан.", ("versions.tsv", "Ищите VERIFIED. PREVIEW — пробная версия."));
        Stage(material == 2 ? "Проверка по описи" : "Копия прежнего текста");
        if (material == 2) FindApproved();
        else PreservePrevious();
        Stage(material == 2 ? "Копия прежнего текста" : "Проверка по описи");
        if (material == 2) PreservePrevious();
        else FindApproved();
        Deliver($"versions/{selected}.txt", "review/approved.txt", final,
            "По номеру из review/provenance.txt найдите утверждённый текст в versions. Скопируйте его в review/approved.txt.",
            "Утверждённый текст готов.", ("review/provenance.txt", "Имя нужного файла указано в первом столбце."));
        Stage("Рабочая записка");
        Assemble("versions/open.txt", header, "review/approved.txt", final, "review/full.txt",
            "Соберите review/full.txt: сначала общий заголовок versions/open.txt, затем утверждённый текст review/approved.txt.",
            "В записке есть и заголовок, и актуальные условия выдачи.");
        Deliver("review/full.txt", "working/current.txt", header + final,
            "Обновите рабочую записку working/current.txt из review/full.txt.", "У дежурного проверенная версия.");
        brief = "Коллеги оставили три варианта записки о выдаче папки.\n" +
            "Выберите утверждённый вариант по описи и обновите общую записку, сохранив прежнюю.";
        conclusion = $"Утверждённая версия {selected} в working/current.txt, прежняя записка сохранена в review.";
    }
}
