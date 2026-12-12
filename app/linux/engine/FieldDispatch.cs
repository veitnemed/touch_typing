using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class FieldTerminal
{
    private static string Rows(params string[] rows) => string.Join("\n", rows) + "\n";
    private static string Pick(Random random, params string[] values) =>
        values[random.Next(values.Length)];
    private static string Tag(Random random, string prefix) => $"{prefix}-{random.Next(100, 999)}";
    private void File(string path, string content) => shell.StoreFile(
        VirtualTerminal.FieldRoot + "/" + path, content);
    private void Folder(params string[] paths)
    {
        foreach (string path in paths) shell.CreateFolder(VirtualTerminal.FieldRoot + "/" + path);
    }
    private string Read(string path) => shell.ReadFile(VirtualTerminal.FieldRoot + "/" + path);
    private bool Has(string path) => shell.Exists(VirtualTerminal.FieldRoot + "/" + path);
    private bool Matches(string path, string body) => Read(path) == body;
    private bool IsFolder(string path) => shell.DirectoryExists(VirtualTerminal.FieldRoot + "/" + path);
    private void GoalAt(string task, string bash, string ps, string result, Func<bool> check) =>
        goals.Add(new(task, bash, ps, result, check));

    private void Dispatch(Random r)
    {
        string order = Tag(r, "Z");
        string[] towns = ["KAZAN", "PERM", "TVER", "OMSK"];
        string town = Pick(r, towns);
        string other = towns.First(value => value != town);
        int crates = r.Next(12, 38), free = crates + r.Next(2, 8);
        string[] codes = Enumerable.Range(0, 4).Select(i => "N" + (r.Next(2, 8) * 10 + i)).ToArray();
        // The first suitable departure may be anywhere, including before
        // the two distractors. Its identifier must not encode its position.
        r.Shuffle(codes);
        string parcel = Rows($"ORDER {order}", $"CITY {town}", $"CRATES {crates}");
        Folder("orders", "outbox", "desk");
        File($"orders/{order}.txt", parcel);
        (string Train, string City, int Seats)[] routes =
        [
            (codes[0], other, free + 3), (codes[1], town, crates - 2),
            (codes[2], town, free), (codes[3], town, free + 4)
        ];
        r.Shuffle(routes);
        string train = routes.First(route => route.City == town && route.Seats >= crates).Train;
        File("timetable.tsv", Rows(["TRAIN\tCITY\tFREE",
            .. routes.Select(route => $"{route.Train}\t{route.City}\t{route.Seats}")]));
        ReadStep(0, $"orders/{order}.txt", "CITY — город, CRATES — число ящиков. Сверьте оба значения.");
        ReadStep(0, "timetable.tsv", "Первый рейс с нужным городом и достаточным числом мест подходит.");
        Teach(0, $"cp orders/{order}.txt outbox/{train}.txt", $"copy orders/{order}.txt outbox/{train}.txt",
            "Скопируйте накладную под номером подходящего рейса.");
        Teach(1, $"echo {train} > desk/slot.txt", $"Set-Content desk/slot.txt {train}", "Запишите в файл только номер рейса.");
        brief = $"Накладная {order} прикрывает последние плёнки закрытого кинотеатра. Сверьте orders и timetable.tsv.\n" +
            "Выберите первый по таблице поезд до нужной станции, на который влезет груз.\n" +
            "В outbox оставьте одну неизменённую накладную, под именем <поезд>.txt.\n" +
            "В desk/slot.txt запишите только номер выбранного поезда.";
        conclusion = $"Поезд {train} ушёл в {town}. У закрытого кинотеатра теперь будет новый адрес.";
        GoalAt("Оставьте в outbox только накладную для выбранного поезда.",
            "Посмотрите файлы через cat. Для накладной используйте cp источник назначение.",
            "Посмотрите файлы через Get-Content. Для накладной используйте Copy-Item.",
            $"Накладная {order} передана бригаде {train}.",
            () => Matches($"outbox/{train}.txt", parcel) && Matches($"orders/{order}.txt", parcel) &&
                shell.Entries(VirtualTerminal.FieldRoot + "/outbox").Length == 1);
        GoalAt("Подтвердите номер поезда в desk/slot.txt.",
            "Перенаправьте echo в desk/slot.txt через >.",
            "Set-Content -Path desk/slot.txt -Value <номер>.",
            $"Плёнки закреплены за рейсом {train}.", () => Matches("desk/slot.txt", Rows(train)));
    }

    private void Alarms(Random r)
    {
        string sector = Tag(r, "S");
        string neighbor = Tag(r, "R");
        string first = $"22:14 ALARM sector={sector} sensor={Tag(r, "A")}";
        string second = $"22:31 ALARM sector={sector} sensor={Tag(r, "B")}";
        string third = $"22:49 ALARM sector={sector} sensor={Tag(r, "C")}";
        string log = Rows("22:01 INFO shift opened", $"22:03 INFO sector={sector} ready",
            $"22:09 ALARM sector={neighbor} sensor=G11", first,
            $"22:19 WARN sector={sector} crossing slow", second,
            $"22:32 ALARM sector={neighbor} sensor=G09", third, "22:51 INFO monitoring active");
        Folder("reports");
        File("track.log", log);
        File("work-order.txt", Rows("REPAIR ORDER " + Tag(r, "W"), "SECTOR " + sector));
        ReadStep(0, "work-order.txt", "Запомните метку после SECTOR.");
        ReadStep(0, "track.log", "Ищите строки с ALARM и нужным сектором.");
        Teach(0, $"grep -F 'ALARM sector={sector}' track.log > reports/alarms.txt",
            $"type track.log | Select-String -SimpleMatch 'ALARM sector={sector}' | Set-Content reports/alarms.txt",
            "Оставьте только совпадения и запишите их в сводку.");
        Teach(1, "tail -n 1 reports/alarms.txt > reports/latest.txt",
            "Get-Content reports/alarms.txt -Tail 1 | Set-Content reports/latest.txt",
            "Число 1 оставит последнюю строку сводки.");
        brief = "Киномеханик оставил три сигнала в журнале тоннеля. Сектор указан в work-order.txt.\n" +
            "Перенесите исходные строки ALARM нужного сектора из track.log в reports/alarms.txt.\n" +
            "Сохраните последнюю строку сводки в reports/latest.txt.";
        conclusion = $"Третий сигнал прошёл. В тоннеле {sector} зажёгся проектор.";
        GoalAt("Соберите исходные строки тревог в reports/alarms.txt.",
            "grep -F ищет буквальную фразу. Направьте результат в файл через >.",
            "Get-Content | Select-String -SimpleMatch <фраза> | Set-Content <файл>.",
            "Все три импульса на месте.",
            () => Matches("reports/alarms.txt", Rows(first, second, third)) &&
                Matches("track.log", log));
        GoalAt("Запишите самую позднюю тревогу сектора в reports/latest.txt.",
            "tail -n 1 берёт последнюю строку сводки. Сохраните её через >.",
            "Прочитайте сводку с Get-Content -Tail 1 и передайте строку в Set-Content.",
            "Последний импульс сохранён.",
            () => Matches("reports/latest.txt", Rows(third)));
    }

    private void Quarantine(Random r)
    {
        string parcel = Tag(r, "P");
        string batch = Tag(r, "B");
        string ticket = Tag(r, "R");
        string badFile = parcel + ".txt";
        string body = Rows($"PARCEL {parcel}", $"BATCH {batch}", "SEAL BROKEN");
        Folder("sorting", "hold");
        var good = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["X" + parcel + ".txt"] = Rows($"PARCEL X{parcel}", $"BATCH {batch}", "SEAL GOOD"),
            [batch + ".txt"] = Rows($"PARCEL {batch}", "SEAL GOOD")
        };
        foreach (var item in good) File("sorting/" + item.Key, item.Value);
        File("sorting/" + badFile, body);
        File("scanner.log", Rows($"{batch} START", $"{parcel} SEAL BROKEN RECHECK {ticket}",
            $"X{parcel} OK", $"{batch} END"));
        ReadStep(0, "scanner.log", "В строке SEAL BROKEN есть номер посылки и номер после RECHECK.");
        Teach(0, $"mv sorting/{badFile} hold", $"move sorting/{badFile} hold",
            "Переместите только найденную метку в папку hold.");
        Teach(1, $"echo {ticket} > hold/recheck.txt", $"Set-Content hold/recheck.txt {ticket}",
            "Сохраните номер после RECHECK.");
        brief = "Кассету с последним выпуском задержали на сортировке. В журнале отметили повреждённую пломбу.\n" +
            "По scanner.log найдите посылку и переместите её без переименования в hold.\n" +
            "В hold/recheck.txt запишите только номер повторной проверки из журнала.";
        conclusion = $"Кассету {parcel} забрали по заявке {ticket}. Один голос из последнего выпуска уцелел.";
        GoalAt("Перенесите задержанную кассету из sorting в hold.",
            "Прочитайте scanner.log и переместите файл командой mv.",
            "Прочитайте scanner.log и переместите файл командой Move-Item.",
            $"Посылка {parcel} снята с ленты.", () => !Has("sorting/" + badFile) &&
                Matches("hold/" + badFile, body) &&
                good.All(item => Matches("sorting/" + item.Key, item.Value)));
        GoalAt("Занесите номер повторной проверки в hold/recheck.txt.",
            "Номер указан после RECHECK. Запишите его через echo и >.",
            "Номер указан после RECHECK. Запишите его командой Set-Content.",
            $"Создана заявка {ticket}.", () => Matches("hold/recheck.txt", Rows(ticket)));
    }

    private void Restore(Random r)
    {
        string[] ids = Enumerable.Range(0, 4).Select(i => $"v{r.Next(10, 99)}{i}").ToArray();
        string old = Rows("profile=live", "switch=jammed", $"event={Tag(r, "F")}");
        string latest = Rows($"profile={ids[1]}", "switch=ready", $"event={Tag(r, "E")}");
        Folder("snapshots", "live", "rollback");
        File("live/routes.ini", old);
        File($"snapshots/{ids[0]}.ini", Rows($"profile={ids[0]}", "switch=ready"));
        File($"snapshots/{ids[1]}.ini", latest);
        File($"snapshots/{ids[2]}.ini", Rows($"profile={ids[2]}", "switch=test"));
        File($"snapshots/{ids[3]}.ini", Rows($"profile={ids[3]}", "switch=hold"));
        string[] snapshots = [$"20:15\t{ids[1]}\tAPPROVED", $"21:00\t{ids[2]}\tTEST",
            $"19:30\t{ids[0]}\tAPPROVED", $"22:10\t{ids[3]}\tREJECTED"];
        r.Shuffle(snapshots);
        File("catalog.tsv", Rows(["TIME\tVERSION\tSTATE", .. snapshots]));
        Teach(0, "cp live/routes.ini rollback", "copy live/routes.ini rollback", "Сохраните исходный файл в соседней папке.");
        ReadStep(1, "catalog.tsv", "Сравните время у строк APPROVED. Порядок в таблице меняется.");
        Teach(1, $"cp snapshots/{ids[1]}.ini live/routes.ini", $"copy snapshots/{ids[1]}.ini live/routes.ini",
            "В папке live замените учебный файл выбранной версией.");
        brief = "В архиве осталось несколько записей с разогнанной демонстрации. Монтажёр одобрил две.\n" +
            "Сохраните исходный live/routes.ini в rollback/routes.ini.\n" +
            "Замените live/routes.ini последней по времени версией APPROVED из catalog.tsv.";
        conclusion = $"Запись {ids[1]} вышла в эфир. Город услышал, как скандировали на площади.";
        GoalAt("Сделайте копию текущего live/routes.ini в rollback/routes.ini.",
            "cp сохраняет копию, не удаляя оригинал.",
            "Copy-Item создаёт отдельную копию файла.",
            "Исходная версия сохранена для возврата после эфира.",
            () => Matches("rollback/routes.ini", old));
        GoalAt("Установите последний утверждённый архив в live/routes.ini.",
            "Найдите нужную версию в catalog.tsv и скопируйте её из snapshots.",
            "Просмотрите catalog.tsv. Copy-Item заменит файл при явном пути назначения.",
            $"Запись {ids[1]} готова к эфиру.",
            () => Matches("live/routes.ini", latest) && Matches($"snapshots/{ids[1]}.ini", latest));
    }

    private void Radio(Random r)
    {
        string[] prefixes = ["D", "K", "M", "N", "P", "R", "S", "T", "V"];
        r.Shuffle(prefixes);
        string[] stations = prefixes.Take(5).Select(prefix => Tag(r, prefix)).ToArray();
        string[] sorted = stations.Order(StringComparer.Ordinal).ToArray();
        string feed = Rows(stations[1], stations[4], stations[0], stations[4],
            stations[3], stations[1], stations[2], stations[0], stations[3]);
        Folder("reports");
        File("radio.txt", feed);
        ReadStep(0, "radio.txt", "Некоторые метки встречаются несколько раз.");
        Teach(0, "sort radio.txt | uniq > reports/stations.txt",
            "type radio.txt | Sort-Object -Unique | Set-Content reports/stations.txt",
            "Черта | передаёт результат следующей команде. Уберите повторы после сортировки.");
        Teach(1, "head -n 1 reports/stations.txt > reports/fallback.txt",
            "Get-Content reports/stations.txt -TotalCount 1 | Set-Content reports/fallback.txt",
            "Возьмите только первую строку списка.");
        brief = "Легенду «Эхо-9» подхватили пять станций. Их позывные записаны в radio.txt.\n" +
            "В reports/stations.txt нужны позывные по алфавиту, по одному на строку.\n" +
            "Первая станция из списка дежурит на резервном канале.\n" +
            "Запишите только её позывной в reports/fallback.txt.";
        conclusion = $"На всех пяти станциях слышно «Эхо-9». На резерве дежурит {sorted[0]}.";
        GoalAt("Подготовьте отсортированный список уникальных позывных.",
            "sort упорядочивает строки, uniq убирает соседние повторы. Соедините через |.",
            "Сочетайте Get-Content, Sort-Object -Unique и Set-Content через |.",
            "Реестр позывных принят.", () => Matches("radio.txt", feed) &&
                Matches("reports/stations.txt", Rows(sorted)));
        GoalAt("Сохраните первый позывной из реестра в reports/fallback.txt.",
            "head -n 1 берёт первую строку реестра. Запишите её через >.",
            "Прочитайте реестр с Get-Content -TotalCount 1 и используйте Set-Content.",
            $"Резервный вызов закреплён за станцией {sorted[0]}.",
            () => Matches("reports/fallback.txt", Rows(sorted[0])));
    }

    private void Relay(Random r)
    {
        string id = Tag(r, "Q");
        string rejected = Tag(r, "D");
        string lost = Tag(r, "X");
        string stray = Tag(r, "M");
        string sent = $"23:11 SENT request={id} channel={r.Next(10, 40)}";
        string received = $"23:13 ACK request={id} operator={Tag(r, "OP")}";
        string sendLog = Rows($"23:06 SENT request={lost}", sent, $"23:12 SENT request={rejected}");
        string receiveLog = Rows($"23:08 ACK request={stray}", received,
            $"23:16 NACK request={rejected}");
        Folder("west", "east", "reports");
        File("west/send.log", sendLog);
        File("east/receive.log", receiveLog);
        ReadStep(0, "west/send.log", "Сравните метки отправки со вторым журналом.");
        ReadStep(0, "east/receive.log", "Нужна метка с SENT и ACK. NACK означает отказ.");
        Teach(0, $"grep {id} west/send.log > reports/receipt.txt",
            $"type west/send.log | Select-String {id} | Set-Content reports/receipt.txt",
            "Сохраните исходную строку отправки.", () => Matches("reports/receipt.txt", Rows(sent)));
        Teach(0, $"grep {id} east/receive.log >> reports/receipt.txt",
            $"type east/receive.log | Select-String {id} | Add-Content reports/receipt.txt",
            "Допишите подтверждение в конец. Сохраните первую строку.");
        Teach(1, $"echo {id} > reports/request.txt", $"Set-Content reports/request.txt {id}",
            "В отдельный файл запишите только номер.");
        brief = "В доме напротив ещё работает студия. Проверьте по west/send.log и east/receive.log, слышат ли нас.\n" +
            "Найдите единственную отправленную заявку с подтверждением ACK. NACK — отказ.\n" +
            "В reports/receipt.txt сохраните исходную строку отправки, затем строку ACK без изменений.\n" +
            "В reports/request.txt сохраните только номер этой заявки.";
        conclusion = $"Сигнал {id} дошёл через улицу. В окне напротив дважды мигнул свет.";
        GoalAt("Соберите строку отправки и строку ACK в reports/receipt.txt.",
            "Найдите номер. Сохраните строку из первого журнала через >, из второго — через >>.",
            "Соедините Get-Content, Select-String и Set-Content или Add-Content.",
            $"Получено подтверждение приёма {id}.",
            () => Matches("reports/receipt.txt", Rows(sent, received)) &&
                Matches("west/send.log", sendLog) && Matches("east/receive.log", receiveLog));
        GoalAt("Запишите номер подтверждённой заявки в reports/request.txt.",
            "Запишите только идентификатор через echo и >.",
            "Запишите только идентификатор через Set-Content.",
            $"Заявка {id} сверена.", () => Matches("reports/request.txt", Rows(id)));
    }

    private void Drafts(Random r)
    {
        string[] documents = [Tag(r, "P"), Tag(r, "R"), Tag(r, "L"), Tag(r, "S"), Tag(r, "O")];
        r.Shuffle(documents);
        string[] jobs = [$"{documents[0]} PRINT", $"{documents[1]} CANCELLED",
            $"{documents[2]} HOLD", $"{documents[3]} CANCELLED", $"{documents[4]} PRINT"];
        r.Shuffle(jobs);
        string manifest = Rows(["DOCUMENT STATE", .. jobs]);
        Folder("queue");
        File("print-plan.txt", manifest);
        var bodies = documents.ToDictionary(id => id, id => Rows("PRINT JOB " + id, $"PAGE {r.Next(1, 15)}"));
        foreach (var item in bodies) File($"queue/{item.Key}.txt", item.Value);
        ReadStep(0, "print-plan.txt", "В журнале две записи CANCELLED. Работайте только с ними.");
        foreach (var name in new[] { documents[1], documents[3] })
            Teach(0, $"rm queue/{name}.txt", $"Remove-Item queue/{name}.txt",
                "Это удаление без корзины. Проверьте имя учебного черновика.",
                () => !Has($"queue/{name}.txt"));
        brief = "До облавы нужно отпечатать листовки нулевого этажа. В очереди застряли два отменённых заказа.\n" +
            "В print-plan.txt найдите CANCELLED и удалите из queue только эти черновики.";
        conclusion = "Листовки уже разносят по подъездам. В типографии гасят свет.";
        GoalAt("Удалите только отмеченные CANCELLED файлы из queue.",
            "Найдите CANCELLED в print-plan.txt и передайте точные имена в rm.",
            "Найдите CANCELLED в print-plan.txt и передайте точные имена в Remove-Item.",
            "Два отменённых заказа убраны из очереди.",
            () => !Has($"queue/{documents[1]}.txt") && !Has($"queue/{documents[3]}.txt") &&
                new[] { 0, 2, 4 }.All(i => Matches($"queue/{documents[i]}.txt", bodies[documents[i]])));
    }

    private void Depot(Random r)
    {
        string code = Tag(r, "D");
        string archive = Tag(r, "F");
        string header = Rows($"DEPOT {code}", $"SHIFT {r.Next(1, 10)}");
        string cargo = Rows($"CRATE {Tag(r, "C")}", $"CRATE {Tag(r, "B")}");
        string receipt = Rows($"SIGNATURE {Tag(r, "S")}", $"ORDER {code}");
        Folder("parts", "inbox", "handoff");
        File("parts/header.txt", header);
        File("parts/cargo.txt", cargo);
        File($"inbox/{archive}.txt", receipt);
        File("inbox/example.txt", Rows("EXAMPLE — NOT SIGNED"));
        File("instructions.txt", Rows($"DEPOT {code}", $"RECEIPT inbox/{archive}.txt",
            $"DESTINATION handoff/{code}"));
        ReadStep(0, "instructions.txt", "В строке DESTINATION указан путь для пакета.");
        Teach(0, $"mkdir handoff/{code}", $"mkdir handoff/{code}", "Создайте папку для передачи.");
        Teach(1, $"cat parts/header.txt parts/cargo.txt > handoff/{code}/manifest.txt",
            $"type parts/header.txt | Set-Content handoff/{code}/manifest.txt",
            "В новом файле заголовок идёт первым.",
            windows ? () => Matches($"handoff/{code}/manifest.txt", header) : null);
        if (windows) Teach(1, "", $"type parts/cargo.txt | Add-Content handoff/{code}/manifest.txt",
            "Добавьте второй фрагмент после заголовка.");
        Teach(2, $"mv inbox/{archive}.txt handoff/{code}/receipt.txt",
            $"move inbox/{archive}.txt handoff/{code}/receipt.txt",
            "Второй путь задаёт одновременно папку и новое имя.");
        brief = "Вахтёр откроет боковую дверь в студию. Порядок передачи плёнок в instructions.txt.\n" +
            "Создайте указанный каталог для передачи.\n" +
            "Соедините header.txt и cargo.txt из parts в manifest.txt.\n" +
            "Переместите подписанную квитанцию из inbox в тот же каталог как receipt.txt.";
        conclusion = $"Вахтёр подписал квитанцию {code}. На студийном стекле зажглось «В эфире».";
        GoalAt("Создайте каталог выдачи, указанный в instructions.txt.",
            "Укажите полный относительный путь в mkdir.",
            "Используйте New-Item -ItemType Directory -Path <путь>.",
            $"Каталог выдачи {code} готов.", () => IsFolder($"handoff/{code}"));
        GoalAt("Соберите manifest.txt из двух частей в правильном порядке.",
            "cat принимает несколько файлов. Сначала заголовок, потом груз, затем > manifest.txt.",
            "Передайте заголовок в Set-Content, потом список груза в Add-Content.",
            "Накладная собрана.", () => Matches($"handoff/{code}/manifest.txt", header + cargo) &&
                Matches("parts/header.txt", header) && Matches("parts/cargo.txt", cargo));
        GoalAt("Поместите подписанную квитанцию в receipt.txt и уберите оригинал из inbox.",
            "mv умеет перемещать файл сразу с новым именем.",
            "Move-Item сразу принимает новое имя в параметре -Destination.",
            "Подписанная квитанция включена в пакет.",
            () => !Has($"inbox/{archive}.txt") && Matches($"handoff/{code}/receipt.txt", receipt));
    }

    private void Ledger(Random r)
    {
        string ticket = Tag(r, "T");
        string replacement = Tag(r, "V");
        string old = Rows($"21:14 ticket={Tag(r, "T")} car={Tag(r, "V")} SENT",
            $"21:34 ticket={ticket} car={Tag(r, "V")} CANCELLED",
            $"21:41 ticket={Tag(r, "X")} car={Tag(r, "V")} SENT");
        string entry = $"ticket={ticket} car={replacement} REASSIGNED";
        File("ledger.log", old);
        File("notice.txt", Rows($"REPLACE {ticket} USING {replacement}",
            "FORMAT ticket=<ticket> car=<car> REASSIGNED"));
        ReadStep(0, "notice.txt", "В первой строке два номера, во второй — шаблон для них.");
        Teach(0, $"echo '{entry}' >> ledger.log", $"Add-Content ledger.log '{entry}'",
            "Добавьте одну строку по шаблону. В кавычках — весь текст записи.");
        brief = "Вагон с пластинками сняли с поезда. Куда передали ящик, записали в notice.txt.\n" +
            "Добавьте запись по шаблону в конец ledger.log, сохранив предыдущие строки.";
        conclusion = $"Ящик едет в вагоне {replacement}. К рассвету на вертушке будет первая пластинка.";
        GoalAt("Добавьте ровно одну строку о переназначении вагона в ledger.log.",
            "echo 'текст' >> ledger.log добавляет строку в конец.",
            "Add-Content -Path ledger.log -Value 'текст' добавляет строку в конец.",
            "Новая запись принята. История движения сохранена.",
            () => Matches("ledger.log", old + Rows(entry)));
    }

    private void Beacon(Random r)
    {
        string tag = Tag(r, "B");
        string[] lockers = ["platform-a/east", "platform-b/west", "platform-c/east"];
        string locker = Pick(r, lockers);
        string marker = $"seal-{tag}.txt";
        string seal = Rows($"SEAL {tag}", $"CREW {Tag(r, "C")}");
        string map = Rows($"MAP {Tag(r, "M")}", $"SIGNAL {r.Next(10, 99)}");
        string channels = Rows($"CHANNEL {r.Next(50, 90)}");
        Folder(lockers.Select(path => "store/" + path + "/kit").Append("rescue").ToArray());
        foreach (string path in lockers)
        {
            File("store/" + path + "/kit/" + (path == locker ? marker : $"seal-{Tag(r, "X")}.txt"),
                path == locker ? seal : Rows("OUTDATED SEAL"));
            File("store/" + path + "/kit/map.txt", path == locker ? map : Rows("OUTDATED MAP"));
            File("store/" + path + "/kit/radio.txt", path == locker ? channels : Rows("OUTDATED CHANNEL"));
        }
        Teach(0, $"find store -name '{marker}'", $"Get-ChildItem store -Recurse -Filter '{marker}'",
            "Поиск внутри учебной папки покажет полный путь к метке.");
        Teach(0, $"cp -r store/{locker}/kit rescue", $"Copy-Item -Recurse store/{locker}/kit rescue",
            "Скопируйте папку вместе со всеми файлами внутри.");
        Teach(1, $"echo store/{locker}/kit > rescue/source.txt",
            $"Set-Content rescue/source.txt store/{locker}/kit", "Запишите путь к папке с меткой.");
        brief = $"Комплект последней свободной станции лежит в архиве КОНТУРа под пломбой {tag}.\n" +
            "Найдите пломбу в дереве store и скопируйте всю её папку kit в rescue.\n" +
            "В rescue/source.txt запишите путь к исходной папке kit от текущего каталога.";
        conclusion = $"Маяк {tag} ожил. С крыш соседних домов отвечают светом.";
        GoalAt("Найдите комплект по пломбе и скопируйте папку kit в rescue.",
            "find store -name 'seal-*.txt' ищет пломбы. Для копии папки используйте cp -r.",
            "Get-ChildItem store -Recurse -Filter 'seal-*.txt', затем Copy-Item -Recurse.",
            $"Комплект {tag} уже на крыше.",
            () => Matches("rescue/kit/" + marker, seal) && Matches("rescue/kit/map.txt", map) &&
                Matches("rescue/kit/radio.txt", channels) &&
                Matches("store/" + locker + "/kit/" + marker, seal) &&
                Matches("store/" + locker + "/kit/map.txt", map) &&
                Matches("store/" + locker + "/kit/radio.txt", channels));
        GoalAt("Укажите в rescue/source.txt относительный путь к исходному комплекту.",
            "Путь начинается с store и заканчивается kit. Запишите через echo и >.",
            "Путь начинается с store и заканчивается kit. Используйте Set-Content.",
            "Исходное место комплекта записано.", () =>
            {
                string path = Read("rescue/source.txt")?.Trim().Replace('\\', '/');
                if (path?.StartsWith("./", StringComparison.Ordinal) == true) path = path[2..];
                return string.Equals(path?.TrimEnd('/'), "store/" + locker + "/kit",
                    windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            });
    }
}
