using System;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class FieldTerminal
{
    private static string[] DistinctTags(Random random, string prefix, int count)
    {
        int[] numbers = Enumerable.Range(100, 899).ToArray();
        if (count < 0 || count > numbers.Length) throw new ArgumentOutOfRangeException(nameof(count));
        var tags = new string[count];
        for (int i = 0; i < tags.Length; i++)
        {
            int drawn = random.Next(i, numbers.Length);
            (numbers[i], numbers[drawn]) = (numbers[drawn], numbers[i]);
            tags[i] = $"{prefix}-{numbers[i]}";
        }
        return tags;
    }

    private void UniqueRoster(Random r)
    {
        string[] names = ["BETTY", "DEAN", "ELLA", "JANE", "JON", "MAYA", "MEI", "SAM", "YUSUF"];
        r.Shuffle(names);
        int attendees = material + 3;
        string[] signed = names.Take(attendees).Select(name => $"ACTIVE {name}").Order(StringComparer.Ordinal).ToArray();
        string[] requests = [.. signed, signed[1], signed[^1], $"PENDING {names[attendees]}", $"CANCELLED {names[attendees + 1]}"];
        r.Shuffle(requests);
        File("registrations.log", Rows(requests));
        File("desk/conditions.txt", Rows("ACTIVE: INCLUDE IN ATTENDANCE", "PENDING AND CANCELLED: OMIT"));
        Folder("attendance");

        Stage("Отбор участников");
        Extract("registrations.log", "ACTIVE ", "attendance/active.txt",
            Rows(requests.Where(row => row.StartsWith("ACTIVE ", StringComparison.Ordinal)).ToArray()),
            "Сохраните в attendance/active.txt все исходные строки ACTIVE из registrations.log, включая повторы.",
            "Ожидающие и отменённые записи пропущены.",
            ("desk/conditions.txt", "Для раздачи нужны только люди из строк ACTIVE."),
            ("registrations.log", "Один участник мог попасть в журнал дважды."));
        const string active = "attendance/active.txt", roster = "attendance/roster.txt";
        shell.TrackFieldSources(active);
        string expected = Rows(signed);
        bool UsedRegister() => shell.FieldWroteFrom(roster, [(active, -1)], uniqueSort: true);
        int register = GoalAt(roster,
            "Отсортируйте attendance/active.txt по алфавиту и уберите повторы. Запишите итог в attendance/roster.txt.",
            "Каждый действующий участник записан один раз.",
            () => Matches(roster, expected) && UsedRegister(),
            invalid: () => Matches(roster, expected) && !UsedRegister(),
            correction: "Содержимое совпало. Отсортируйте строки из attendance/active.txt и удалите дубликаты командой.");
        Teach(register, "sort attendance/active.txt | uniq > attendance/roster.txt",
            "Get-Content attendance/active.txt | Sort-Object -Unique | Set-Content attendance/roster.txt",
            "Сортировка ставит одинаковые строки рядом. Уберите повторы перед записью.");

        Stage("Порядок списка");
        InOrder(material == 2,
            () => ExtractEdge("attendance/roster.txt", 1, false, "attendance/open.txt", Rows(signed[0]),
                "Сохраните первую запись из реестра в attendance/open.txt.",
                "Начало списка есть в контрольной выписке."),
            () => ExtractEdge("attendance/roster.txt", 1, true, "attendance/close.txt", Rows(signed[^1]),
                "Сохраните последнюю запись из реестра в attendance/close.txt.",
                "Конец списка есть в контрольной выписке."));
        Stage("Края списка");
        CountLines("attendance/roster.txt", "attendance/count.txt", signed.Length,
            "Посчитайте строки готового реестра и сохраните итог в attendance/count.txt.",
            "Количество участников подтверждено.");
        Assemble("attendance/open.txt", Rows(signed[0]), "attendance/close.txt", Rows(signed[^1]), "attendance/bounds.txt",
            "Соберите attendance/bounds.txt из attendance/open.txt и attendance/close.txt, по алфавиту.",
            "Границы списка готовы для сверки.");
        brief = "На встречу записались несколько человек. Часть записей продублирована, часть ещё не подтверждена.\n" +
            "Отберите подтверждённых участников, уберите повторы и посчитайте итог.";
        conclusion = $"В списке подтверждённых участников: {attendees}. Первое — {signed[0][7..]}, последнее — {signed[^1][7..]}.";
    }

    private void MatchRequests(Random r)
    {
        var numbers = DistinctTags(r, "REQ", 4);
        string id = numbers[0], lost = numbers[1], stray = numbers[2], rejected = numbers[3];
        string counter = Tag(r, "COUNTER");
        string Time(int earliest, int latest) => $"22:{r.Next(earliest, latest + 1):00}";
        string[] Stamp(string[] events, string[] times)
        {
            r.Shuffle(times);
            return events.Select((entry, i) => $"{times[i]} {entry}").ToArray();
        }
        string[] outgoing = Stamp(
            [$"SENT request={id} subject=PRINTOUT", $"SENT request={lost} subject=PRINTOUT", $"SENT request={rejected} subject=PRINTOUT"],
            [Time(6, 8), Time(9, 11), Time(12, 13)]);
        string[] incoming = Stamp(
            [$"ACK request={id} counter={counter}", $"ACK request={stray} counter={counter}", $"NACK request={rejected} counter={counter}"],
            [Time(14, 16), Time(17, 19), Time(20, 22)]);
        string sent = outgoing[0], accepted = incoming[0];
        File("west/send.log", Rows(outgoing.Order(StringComparer.Ordinal).ToArray()));
        File("east/receive.log", Rows(incoming.Order(StringComparer.Ordinal).ToArray()));
        File("desk/format.txt", Rows("Сверяйте номер после request= в обоих журналах.",
            "Оставляем отправленную заявку с тем же номером в строке ACK. NACK означает отказ."));
        Folder("proof");

        Stage("Сверка двух отделов");
        InOrder(material == 2,
            () => Extract("west/send.log", $"request={id}", "proof/sent.txt", Rows(sent),
                "Сверьте west/send.log и east/receive.log. Сохраните строку SENT заявки с ответом ACK в proof/sent.txt.",
                "Исходная заявка найдена.",
                ("west/send.log", "Соберите номера отправленных заявок после request=."),
                ("east/receive.log", "Среди ACK выберите номер, который есть в журнале отправки.")),
            () => Extract("east/receive.log", $" ACK request={id} ", "proof/ack.txt", Rows(accepted),
                "Найдите в east/receive.log ответ ACK на заявку из west/send.log. Сохраните строку ответа в proof/ack.txt.",
                "Стойка печати подтвердила приём.",
                ("east/receive.log", "Здесь есть подтверждение чужой заявки и отказ NACK."),
                ("west/send.log", "Из строк ACK подойдёт та, чей номер есть среди отправленных.")));
        Stage("Подтверждение приёма");
        InOrder(material == 0,
            () => Assemble("proof/sent.txt", Rows(sent), "proof/ack.txt", Rows(accepted), "proof/exchange.txt",
                "Соберите proof/exchange.txt из строк proof/sent.txt и proof/ack.txt. Вначале должна быть отправка.",
                "Оба события в одном документе."),
            () => Write("proof/request.txt", id, "Запишите в proof/request.txt только номер подтверждённой заявки с префиксом REQ-.",
                "Номер заявки вынесен на карточку."));
        Stage("Отправка сводки");
        Directory("handover", "Создайте папку handover для подтверждённой заявки.", "Папка для выдачи готова.");
        Deliver("proof/exchange.txt", "handover/confirmed.txt", Rows(sent, accepted),
            "Передайте коллеге копию proof/exchange.txt под именем handover/confirmed.txt.", "Ответ стойки печати приложен к заявке.");
        brief = "Отдел отправил несколько заявок на печать. Стойка печати подтвердила одну.\n" +
            "Сверьте журналы по номеру и сохраните подтверждение.";
        conclusion = $"Стойка печати подтвердила заявку {id}. Её можно выдать.";
    }

    private void Drafts(Random r)
    {
        string[] cancelled = [Tag(r, "LAYOUT"), Tag(r, "COPY"), Tag(r, "TEST")];
        string[] removed = cancelled.Take(material + 1).Select(name => $"queue/{name}.txt").ToArray();
        string issue = Tag(r, "ISSUE"), appendix = Tag(r, "ANNEX");
        string approved = $"{issue} PRINT", proof = $"{appendix} ATTACH";
        string body = Rows($"ISSUE {issue}", "OFFICE / FRONT DESK", "CHECK THE ADDRESS BEFORE PRINTING");
        string annex = Rows($"ANNEX {appendix}", "COUNTER COPY: KEEP WITH ISSUE");
        string[] plan = [.. cancelled.Take(removed.Length).Select(name => $"{name} VOID"), approved, proof];
        r.Shuffle(plan);
        File("print-plan.txt", Rows(["ID STATUS", .. plan]));
        foreach (string path in removed)
            File(path, Rows("Устаревший лист. Снять с очереди."), evidence: false);
        File($"queue/{issue}.txt", body);
        File($"queue/{appendix}.txt", annex);
        Folder("print");

        Stage("Очередь печати");
        Extract("print-plan.txt", " PRINT", "print/approved.txt", Rows(approved),
            "Из print-plan.txt сохраните строку PRINT в print/approved.txt. В ней указан основной лист.",
            "Основной лист определён.", ("print-plan.txt", "PRINT — основной лист, ATTACH — приложение, VOID — снять."));
        int sweep = GoalAt("queue", "Удалите из queue только файлы, отмеченные в print-plan.txt как VOID.",
            "Отозванные листы больше не попадут в тираж.",
            () => removed.All(path => !Has(path)), directory: null);
        foreach (string path in removed)
        {
            Teach(sweep, $"rm -r {path}", $"Remove-Item -Recurse {path}",
                "Освободите имя отозванного листа. Под ним ошибочно создана папка.",
                () => !IsFolder(path));
            Teach(sweep, $"rm {path}", $"Remove-Item {path}",
                "Снимите отозванный файл по его полному имени.", () => !Has(path));
        }
        Stage("Лист и приложение");
        InOrder(material == 2,
            () => Deliver($"queue/{issue}.txt", "print/lead.txt", body,
                "Скопируйте основной лист PRINT из queue в print/lead.txt.", "Основной лист готов."),
            () => Deliver($"queue/{appendix}.txt", "print/annex.txt", annex,
                "Скопируйте приложение ATTACH из queue в print/annex.txt.", "Приложение готово."));
        Assemble("print/lead.txt", body, "print/annex.txt", annex, "print/full.txt",
            "Соберите комплект print/full.txt. Вначале содержимое print/lead.txt, затем print/annex.txt.",
            "Основной лист и приложение собраны.");
        Stage("Контроль тиража");
        CountLines("print/full.txt", "print/count.txt", 5,
            "Сохраните число строк готового комплекта print/full.txt в print/count.txt.",
            "Дежурный может сверить комплектность по числу строк.");
        brief = "Коллеги прислали записки на печать. Вместе с ними в очереди остались отозванные страницы.\n" +
            "Очистите очередь по ведомости и соберите согласованный комплект.";
        conclusion = $"Лист {issue} с приложением {appendix} готов. В печать идут основной лист и приложение.";
    }

    private void Depot(Random r)
    {
        string depot = Tag(r, "DEPOT"), source = $"desk/{Tag(r, "STUB")}.txt";
        string starter = Rows($"DEPOT {depot}", "FRONT DESK COPIES");
        string[] items = [.. Enumerable.Range(0, material + 1).Select(_ => $"ITEM {Tag(r, "DOC")}"), "CHECK ITEMS AT RECEIPT"];
        string cargo = Rows(items);
        string code = Tag(r, "STAMP"), stamped = Rows($"COUNTER {depot}", $"STAMP {code}");
        File("desk/instructions.txt", Rows($"DESTINATION {depot}", $"RECEIPT {source}"));
        File("parts/header.txt", starter);
        File("parts/cargo.txt", cargo);
        File(source, stamped, evidence: false);
        File("vault/stub.txt", stamped);
        Folder("desk");

        Stage("Подготовка выдачи");
        int folder = GoalAt(depot, "Узнайте имя папки из строки DESTINATION в desk/instructions.txt и создайте её.",
            "Папка выдачи создана.", () => IsFolder(depot), directory: true);
        ReadStep(folder, "desk/instructions.txt", "После DESTINATION стоит имя папки, после RECEIPT — путь к квитанции.");
        Teach(folder, $"mkdir {depot}", $"New-Item -ItemType Directory -Path {depot}",
            "Создайте папку выдачи с точным именем из документа.");
        Assemble("parts/header.txt", starter, "parts/cargo.txt", cargo, $"{depot}/manifest.txt",
            "Соберите manifest.txt в папке выдачи. Сначала parts/header.txt, потом parts/cargo.txt.",
            "В описи есть заголовок и все вложения.");
        CountLines($"{depot}/manifest.txt", $"{depot}/count.txt", items.Length + 2,
            "Сохраните число строк манифеста в count.txt рядом с ним.", "Комплектность манифеста проверена.");
        Stage("Подтверждение передачи");
        InOrder(material == 2,
            () => MoveRecoverable(source, "vault/stub.txt", $"{depot}/receipt.txt", stamped,
                "Перенесите указанную в desk/instructions.txt квитанцию в папку выдачи под именем receipt.txt.",
                "Карточка передачи приложена к описи."),
            () => Extract("vault/stub.txt", "STAMP ", $"{depot}/stamp.txt", Rows($"STAMP {code}"),
                "Сохраните полную строку STAMP из резервной квитанции vault/stub.txt в stamp.txt в папке выдачи.",
                "Номер карточки выделен для сверки."));
        Stage("Карточка коробки");
        Assemble($"{depot}/manifest.txt", starter + cargo, $"{depot}/receipt.txt", stamped, $"{depot}/handoff.txt",
            "Соберите handoff.txt в папке выдачи. Вначале манифест, следом квитанция.",
            "Передача записана единым документом.");
        brief = "В описи нет второй страницы. Список вложений прислали отдельно.\n" +
            "Соедините страницы и приложите квитанцию.";
        conclusion = $"Комплект принят со штампом {code}. Карточка передачи и манифест в комплекте {depot}.";
    }

    private void LocateParcel(Random r)
    {
        var tickets = DistinctTags(r, "TRK", 2);
        var shelves = DistinctTags(r, "SHELF", 2);
        var vans = DistinctTags(r, "VAN", 2);
        string tracking = tickets[0], other = tickets[1], shelf = shelves[0];
        (string Selected, string Journal) ParcelLeg(string early, string late, string actual, string neighbor, string closing)
        {
            bool selectedFirst = r.Next(2) == 0;
            string chosen = $"{(selectedFirst ? early : late)} track={tracking} {actual}";
            string adjacent = $"{(selectedFirst ? late : early)} track={other} {neighbor}";
            return (chosen, selectedFirst ? Rows(chosen, adjacent, closing) : Rows(adjacent, chosen, closing));
        }
        var (picked, archive) = ParcelLeg("21:14", "21:37", "TAKEN ARCHIVE", "TAKEN ARCHIVE", "21:47 REGISTER CLOSED");
        var (loaded, transit) = ParcelLeg("22:16", "22:18", $"LOADED {vans[0]}", $"LOADED {vans[1]}", "22:30 VAN PARKED");
        var (arrived, warehouse) = ParcelLeg("22:49", "22:50", $"STORED {shelf}", $"STORED {shelves[1]}", "23:00 DOOR CLOSED");
        string referral = Rows($"TRACK {tracking}", "Получатель — ночная смена. Оригиналы ведомостей, одно место.");
        File("origin.txt", referral);
        File("legs/archive.log", archive);
        File("legs/transit.log", transit);
        File("legs/warehouse.log", warehouse);
        string ShelfCard(string place, string box) => Rows($"SHELF {place}", $"TRACK {box}", "WORKING BOX");
        File($"inventory/{shelf}.txt", ShelfCard(shelf, tracking));
        File($"inventory/{shelves[1]}.txt", ShelfCard(shelves[1], other));
        Folder("trace");

        Stage("Сбор цепочки");
        void ArchiveEvent() => Extract("legs/archive.log", $"track={tracking}", "trace/archive.txt", Rows(picked),
            "По номеру из origin.txt сохраните строку из legs/archive.log в trace/archive.txt.",
            "Выдача из архива подтверждена.", ("origin.txt", "Во всех журналах ищите этот номер после track=."));
        void TransitEvent() => Extract("legs/transit.log", $"track={tracking}", "trace/transit.txt", Rows(loaded),
            "По номеру из origin.txt сохраните строку из legs/transit.log в trace/transit.txt.",
            "Транспорт указан.", ("origin.txt", "Во всех журналах ищите этот номер после track=."));
        void WarehouseEvent() => Extract("legs/warehouse.log", $"track={tracking}", "trace/warehouse.txt", Rows(arrived),
            "По номеру из origin.txt сохраните строку из legs/warehouse.log в trace/warehouse.txt.",
            "Указана полка для хранения.", ("origin.txt", "Во всех журналах ищите этот номер после track=."));
        if (material == 2) WarehouseEvent();
        InOrder(material == 0, ArchiveEvent, TransitEvent);
        if (material != 2) WarehouseEvent();
        Stage("Сверка места хранения");
        Deliver($"inventory/{shelf}.txt", "trace/shelf.txt", ShelfCard(shelf, tracking),
            "По строке STORED найдите карточку полки в inventory и скопируйте её в trace/shelf.txt.", "Карточка совпадает с номером коробки.",
            ("trace/warehouse.txt", "После STORED указан номер полки."));
        Write("trace/locator.txt", shelf, "Запишите в trace/locator.txt только номер полки с префиксом SHELF-.",
            "Место хранения готово к передаче курьеру.");
        Stage("Список перемещений");
        Assemble("trace/archive.txt", Rows(picked), "trace/transit.txt", Rows(loaded), "trace/moves.txt",
            "Соберите trace/moves.txt из trace/archive.txt и trace/transit.txt, в порядке событий.",
            "Выдача и перевозка соединены.");
        Assemble("trace/moves.txt", Rows(picked, loaded), "trace/warehouse.txt", Rows(arrived), "trace/full.txt",
            "Соберите trace/full.txt из trace/moves.txt и trace/warehouse.txt, в порядке событий.",
            "Вся цепочка записана в trace/full.txt.");
        brief = "Курьер уже у ворот. В накладной есть номер отправления, но нет полки.\n" +
            "Восстановите маршрут от архива до склада.";
        conclusion = $"Отправление {tracking} ждёт курьера на полке {shelf}.";
    }

    private void FindLabeledKit(Random r)
    {
        string seal = Tag(r, "SEAL");
        string[] lockers = ["north", "loading", "sublevel", "tower", "west", "vault"];
        r.Shuffle(lockers);
        string source = $"store/{lockers[0]}/kit", marker = $"seal-{seal}.txt";
        string certificate = Rows($"SEAL {seal}", "STATE INTACT");
        string header = $"ARCHIVE COPY {Tag(r, "BATCH")} / FRONT DESK";
        const string cue = "BOX READY / PLACE ON SHELF";
        bool footer = material == 0;
        string timeline = footer
            ? Rows("FILE WITH LABEL", "SIGNATURE RECEIVED", cue, header)
            : Rows(header, "SIGNATURE RECEIVED", cue, "FILE WITH LABEL");
        string script = Rows("Keep the original at the desk.", "Put the working copy in the blue envelope.");
        File("dispatch.txt", Rows($"SEAL {seal}", "OFFICE / FRONT DESK", "KEEP ORIGINAL"));
        File($"{source}/{marker}", certificate);
        File($"{source}/index.txt", timeline);
        File($"{source}/desk/pickup.txt", script);
        File($"store/{lockers[1]}/kit/seal-{seal}X.txt", Rows($"SEAL {seal}X", "STATE BROKEN"));
        File($"store/{lockers[1]}/kit/index.txt", Rows("TEST COPY"));
        File($"store/{lockers[2]}/kit/index.txt", Rows("OLD ORDER"));
        Folder("rescue");
        var expectedKit = shell.CaptureFieldTree(source);

        Stage("Поиск точного ярлыка");
        int rescue = GoalAt("rescue/kit",
            "Найдите в store точную пломбу из dispatch.txt. Скопируйте всю папку kit с этой пломбой в rescue.",
            "Вся папка вместе с вложенной памяткой скопирована.",
            () => shell.FieldTransferred(source, "rescue/kit", move: false) && shell.SameFieldTree(expectedKit, "rescue/kit"),
            directory: true, invalid: () => shell.ExtraFieldEntries(expectedKit, "rescue/kit"),
            correction: "В комплект попали посторонние файлы. Сверьте пломбу и очистите рабочую копию.");
        ReadStep(rescue, "dispatch.txt", "Запомните полную метку после SEAL.");
        Observe(rescue, $"find store -name '{marker}'", $"Get-ChildItem -Path store -Recurse -Filter {marker} -Name",
            "Найдите точное имя пломбы во всех подпапках. В ответе будет её папка kit.");
        Teach(rescue, "rm rescue/kit/desk", "Remove-Item rescue/kit/desk",
            "Освободите место для вложенной папки desk. Сейчас этот путь занят файлом.",
            () => !Has("rescue/kit/desk") || IsFolder("rescue/kit/desk"));
        foreach (string output in new[] { $"rescue/kit/{marker}", "rescue/kit/index.txt", "rescue/kit/desk/pickup.txt" })
            Teach(rescue, $"rm -r {output}", $"Remove-Item -Recurse {output}",
                "Освободите путь копируемого файла. Сейчас под этим именем находится папка.",
                () => !IsFolder(output));
        string wrongSeal = $"rescue/kit/seal-{seal}X.txt";
        Teach(rescue, $"rm {wrongSeal}", $"Remove-Item {wrongSeal}",
            "Уберите из рабочей копии наклейку от другого комплекта.",
            () => !Has(wrongSeal) || IsFolder(wrongSeal));
        Teach(rescue, "rm -r rescue/kit", "Remove-Item -Recurse rescue/kit",
            "В рабочей копии есть лишние файлы. Уберите смешанный комплект из rescue и скопируйте верную папку заново.",
            () => !shell.ExtraFieldEntries(expectedKit, "rescue/kit"));
        Teach(rescue, $"cp -r {source} rescue", $"Copy-Item -Recurse {source} rescue",
            "Скопируйте папку kit целиком. В rescue сохранится вложенная структура.");
        Write("rescue/source.txt", source, "Запишите в rescue/source.txt путь к найденной папке kit от store, через /, без начального ./.",
            "Исходное место комплекта записано.");
        Stage("Проверка копии");
        InOrder(material == 2,
            () => ExtractEdge("rescue/kit/index.txt", 1, footer, "rescue/label.txt", Rows(header),
                $"Сохраните {(footer ? "последнюю" : "первую")} строку rescue/kit/index.txt в rescue/label.txt. Она указывает назначение комплекта.",
                "Назначение комплекта проверено по копии."),
            () => Extract("rescue/kit/index.txt", "BOX READY", "rescue/ready.txt", Rows(cue),
                "Сохраните полную строку с BOX READY из index.txt в rescue/ready.txt.",
                "Отметка о выдаче записана."));
        Stage("Записка для выдачи");
        Deliver("rescue/kit/desk/pickup.txt", "rescue/pickup.txt", script,
            "Скопируйте памятку о выдаче из rescue/kit/desk/pickup.txt в rescue/pickup.txt.", "Памятку можно передать дежурному.");
        Assemble("rescue/label.txt", Rows(header), "rescue/pickup.txt", script, "rescue/handoff.txt",
            "Соберите rescue/handoff.txt из rescue/label.txt и rescue/pickup.txt в этом порядке.",
            "Заголовок и инструкция по выдаче собраны вместе.");
        brief = "Для передачи ждут комплект с точной наклейкой.\n" +
            "По номеру найдите папку, скопируйте её целиком и проверьте записку о выдаче.";
        conclusion = $"Набор {seal} принят. Дежурный получит копию с верным ярлыком и памяткой.";
    }
}
