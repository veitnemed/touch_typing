using System;
using System.Collections.Generic;

namespace TouchTypingStudio;

internal sealed partial class TerminalCourse
{
    private static Lesson Plan(int index, bool windows, int variant)
    {
        string Pick(params string[] values) => values[variant];
        string list = windows ? "dir" : "ls", read = windows ? "type" : "cat";
        string copy = windows ? "copy" : "cp", move = windows ? "move" : "mv";
        string rename = windows ? "ren" : "mv";
        string Path(string value) => windows ? value.Replace('/', '\\') : value;
        string time = Pick("08:50", "09:20", "10:15", "13:25", "14:40", "16:30");
        string followupFolder = Pick("Downloads", "Documents", "Pictures", "Downloads", "Documents", "Pictures");
        string followupFile = Pick("delivery.txt", "inventory.txt", "room-plan.txt", "checklist.txt", "minutes.txt", "entry-map.txt");
        string pickupTime = Pick("09:10", "10:35", "11:40", "14:25", "15:20", "17:15");
        bool shorterLog = variant % 2 == 0;
        int recentLines = shorterLog ? 2 : 3, expandedLines = shorterLog ? 4 : 5, noteLines = shorterLog ? 3 : 2;
        string number = Pick("24", "31", "42", "58", "63", "76");
        string notes = Pick("intake", "schedule", "arrival", "handover", "checkin", "notice") + ".txt";
        string item = $"pickup-{number}.txt";
        string directory = Pick("proof", "review", "staging", "release", "pickup", "delivery");
        string memo = $"Дежурный начал работу в {time}. Адрес выдачи уточнили в новой записке.";
        string pickupText = $"COPY {number}\nDESK FRONT\nSTATE READY\n";
        string listTip = windows
            ? "dir — короткое имя Get-ChildItem. В этом списке знак \\ отмечает папки."
            : "ls — маленькие латинские L и S. В этом списке / после имени отмечает папку.";
        string readTip = $"{read} выводит содержимое. После пробела укажите имя вместе с .txt.";
        string pathTip = windows
            ? "Папки обычно разделяют знаком \\. Начните вводить имя и нажмите Tab для дополнения."
            : "Папки разделяют знаком /. Начните вводить имя и нажмите Tab для дополнения.";
        string CdTip(string folder) => windows
            ? $"cd — короткое имя Set-Location. После пробела укажите {folder}."
            : $"cd меняет рабочую папку. Напишите {folder} так, как оно указано в задании.";
        string searchName = windows ? "Select-String" : "grep";
        string Search(string word, string file) => windows
            ? $"Select-String -Path {file} -Pattern {word}" : $"grep {word} {file}";
        string searchTip = windows ? "После -Path укажите имя файла, после -Pattern — искомый текст."
            : "Первым аргументом идёт искомый текст, вторым — имя файла. Важен регистр.";
        string Tail(string file, int count) => windows ? $"Get-Content {file} -Tail {count}" : $"tail -n {count} {file}";
        string tailTip = windows ? "-Tail задаёт количество последних строк файла."
            : "-n и число задают количество строк, которые tail возьмёт с конца.";
        string Save(string file, string text, bool append = false) => windows
            ? $"{(append ? "Add" : "Set")}-Content {file} {text}"
            : $"echo {text} {(append ? ">>" : ">")} {file}";
        const string historyTip = "Нажмите ↑, чтобы вернуть предыдущую команду. Стрелками ← и → перемещайте курсор.";

        string minuteFile = Pick("desk note", "archive note", "shift sheet", "draft receipt", "front desk", "delivery note") + ".txt";
        string minutePath = Path("Documents/" + minuteFile), timePath = Path("Documents/check time.txt");
        string copyPath = Path("Documents/desk-copy.txt"), sourcePath = Path("Downloads/" + item);
        string testimony = Pick("desk", "handover", "arrival", "notice", "delivery", "front") + ".txt";
        string statement = $"Записку для коллег оставили на стойке в {time}. Она касается следующей выдачи.";
        string archive = Pick("BIN04", "BIN11", "BIN18", "BIN29", "BIN42", "BIN57");
        string package = Path("Documents/" + directory);

        Lesson Handoff()
        {
            string file = Pick("copy-log", "ticket", "dispatch", "handoff", "room-check", "receipt") + ".txt";
            string first = Pick("COPY-READY", "PASS-ISSUED", "SHIPMENT-SENT", "PICKUP-CLOSED", "DOOR-LOCKED", "ORDER-PAID");
            string second = Pick("REVIEWED", "ID-CHECKED", "LABEL-SAVED", "ORIGINAL-SAVED", "LIGHTS-OFF", "RECEIPT-PRINTED");
            bool keep = variant is 1 or 2 or 4;
            string initial = keep ? $"OPEN-{number}" : "TEST";
            string appendHelp = windows ? "Add-Content добавляет строку в конец файла, сохраняя написанное выше."
                : "Два знака >> дописывают строку в конец. Один знак > заменил бы первую отметку.";
            string hint = windows ? "Используйте Add-Content с тем же файлом." : "Наберите два знака > вплотную друг к другу.";
            return new("Дополнить записку", "Отличите пробную строку от рабочей. Сохраните нужное и допишите две отметки.",
                windows ? "Set-Content — записать  ·  Add-Content — дописать"
                    : "echo текст > файл — записать  ·  >> — дописать",
                $"{file} проверен. В нём сохранились обе отметки.",
                new() { [file] = initial + "\n", ["protocol.txt"] = $"Запись №{number} открыта в {time}. Удалять можно только TEST.\n" },
                [
                    new($"Прочитайте {file} перед изменением", $"{read} {file}",
                        "Если первая строка рабочая, её нужно сохранить. Только TEST можно заменить.",
                        readTip, $"В файле одна строка — {initial}.", file),
                    keep
                        ? new($"Сохраните {initial} и допишите {first} в {file}", Save(file, first, append: true),
                            appendHelp, hint, "Исходная запись осталась на месте.", file)
                        : new($"Запишите {first} вместо пробной строки в {file}", Save(file, first),
                            windows ? "Set-Content записывает текст, заменяя содержимое файла."
                                : "echo выводит текст. Знак > направляет его в файл и заменяет прежнее содержимое.",
                            windows ? "После Set-Content укажите файл, затем текст." : "После > укажите файл назначения.",
                            $"Пробная строка заменена отметкой {first}.", file),
                    new($"Допишите {second} в конец {file}", Save(file, second, append: true),
                        appendHelp, hint, "Сохранены обе отметки.", file, Recall: keep),
                    new($"Прочитайте {file} и проверьте обе отметки", $"{read} {file}",
                        "Выведите запись на экран. Первая отметка должна сохраниться.",
                        readTip, $"{first} и {second} на месте.", file, Recall: true)
                ], keep ? "Оставить первую строку" : "Заменить строку", "Дополнить и проверить", 2);
        }

        Lesson ShiftLog()
        {
            string log = Pick("returns", "desks", "loans", "counter", "orders", "rentals") + ".log";
            string other = Pick("sorting", "badges", "library", "brief", "pickup", "keys") + ".log";
            string tag = Pick("R24", "C31", "B42", "P58", "K63", "L76");
            string opened = Pick("PARCEL ACCEPTED", "TEMP PASS ISSUED", "BOOK ON HOLD", "BOX ISSUED",
                "ORDER PICKED", "BIKE CHECKED OUT");
            string closed = Pick("SENT TO DEPOT", "PASS RETURNED", "BOOK COLLECTED", "BOX RETURNED",
                "ORDER COLLECTED", "BIKE CHECKED IN");
            string end = Pick("ALL BAGS SEALED", "DOORS LOCKED", "DESK EMPTY", "REGISTER CHECKED",
                "PICKUP LIST CLEARED", "KEYS RETURNED");
            string receipt = Pick("WEIGHED", "BADGE PRINTED", "SHELF LIST", "KEEP ORIGINAL",
                "RECEIPT READY", "LOCK CHECKED");
            string opening = Pick("Посылку приняли", "Пропуск выдали", "Книгу отложили", "Коробку выдали",
                "Заказ собрали", "Велосипед выдали");
            var files = new Dictionary<string, string>
            {
                [log] = $"07:30 OPEN\n07:40 SHIFT START\n08:05 REGISTER READY\n{time} {opened} {tag}\n" +
                    $"17:06 {closed} {tag}\n17:07 {end}\n17:08 CLOSED\n",
                [other] = $"08:03 SHIFT START\n11:33 MULTIPLE COPIES\n16:10 {receipt} {tag}\n16:53 CLOSED\n",
                ["yesterday.log"] = $"08:00 OPEN\n11:22 {opened} X{number}\n17:52 {closed} X{number}\n18:02 CLOSED\n"
            };
            var late = new Step($"Проверьте закрытие смены. Покажите {recentLines} последние строки {log}",
                Tail(log, recentLines), "В новых записях важен конец файла. Сколько строк показать, задаёт число.",
                tailTip, "Смена закрыта в 17:08.", log);
            var earlier = new Step($"Найдите начало записи {tag}. Расширьте просмотр {log} до {expandedLines} последних строк",
                Tail(log, expandedLines), "В команде меняется только число. Верните предыдущую строку клавишей ↑.",
                windows ? "Нажмите ↑, сотрите последнюю цифру и введите новую." :
                "Нажмите ↑. Alt+B переходит к началу предыдущего слова. Остановитесь перед числом и замените его.",
                $"{opening} в {time}.", log, Recall: true, Example: ExampleKind.ReviseCount);
            var paired = new Step($"Во втором журнале {other} проверьте {noteLines} последние строки",
                Tail(other, noteLines), "Здесь хранится отметка второй смены. Измените имя журнала и число строк.",
                tailTip, $"Вторую отметку для {tag} оставили в 16:10.", other, Recall: true);
            bool second = variant is 1 or 4;
            string target = second ? other : log;
            var filter = new Step($"Покажите все записи {tag} в {target}", Search(tag, target),
                "По номеру видна вся история одной заявки, даже если между отметками прошла смена.",
                searchTip, second ? $"Проверена отметка {tag}." : $"Обе отметки относятся к {tag}.", target, Recall: true);
            // The assignment can start at the second desk, or ask to confirm
            // the first log before crossing over to the other one.
            Step[] steps = variant switch
            {
                2 or 5 => [paired with { Recall = false }, late with { Recall = true }, earlier, filter],
                0 or 4 => [late, earlier, filter, paired],
                _ => [late, earlier, paired, filter]
            };
            return new("Прочитать конец журнала", "В двух журналах остались записи одной смены. Найдите время и проверьте номер.",
                windows ? "Get-Content файл -Tail 3  ·  ↑ — вернуть команду" : "tail -n 3 файл  ·  ↑ — вернуть команду",
                $"{opening} в {time}. Номер {tag} есть в обоих журналах.", files,
                steps, "Последние записи", "Сверка по номеру", 2);
        }

        Lesson lesson = index switch
        {
            0 => new("Прочитать записку", "Вы впервые открыли терминал. Найдите дежурную записку и проверьте, где лежат материалы.",
                $"pwd — путь  ·  {list} — список  ·  {read} — чтение",
                $"Вы нашли дежурную записку и проверили, где искать следующие материалы.",
                new() { [notes] = memo + "\n",
                    ["followup.txt"] = $"Следующий материал: {followupFolder}/{followupFile}. Оригинал оставьте на месте.\n",
                    [$"{followupFolder}/{followupFile}"] = $"Записка №{number}. Уточните адрес у дежурного.\n",
                    ["board.txt"] = "Сначала проверьте время в записке дежурного.\n" },
                [
                    new("Узнайте, в какой папке вы находитесь", "pwd",
                        "Командная строка принимает команду и аргументы. У pwd аргументов нет. Нажмите Enter, чтобы её выполнить.",
                        windows ? "pwd выводит адрес рабочей папки. В PowerShell полное имя команды — Get-Location."
                                : "pwd выводит адрес рабочей папки. Знак ~ в приглашении означает домашнюю папку.",
                        "Вы в домашней папке учебного компьютера.", "Домашняя папка"),
                    new("Посмотрите имена файлов и папок", list,
                        $"{list} показывает содержимое рабочей папки. Ищите имя {notes}.",
                        listTip, $"В этой папке есть {notes}.", "Домашняя папка"),
                    new($"Прочитайте {notes} и узнайте, когда началось дежурство", $"{read} {notes}",
                        $"У {read} есть аргумент — имя файла. Отделите его от команды пробелом.",
                        readTip, memo, notes),
                    new("Прочитайте followup.txt и выясните, где продолжить работу", $"{read} followup.txt",
                        "Используйте ту же операцию с другим файлом.", historyTip,
                        $"Следующий материал — {followupFile} в {followupFolder}.", "followup.txt", Recall: true)
                ], "Имя рабочей папки", "Вторая записка", 3),
            1 => new("Перейти в нужную папку", "Записка о выдаче лежит в загрузках. Прочитайте её и перейдите к записке дежурного в Documents.",
                $"cd Downloads — войти  ·  cd .. — подняться  ·  {list} — сверить",
                $"Вы прочитали {item} из Downloads и нашли записку дежурного в Documents.",
                new() { ["Downloads/" + item] = pickupText, ["Documents/" + notes] = $"Рабочие материалы принесли на переднюю стойку в {time}.\n" },
                [
                    new("Перейдите в папку Downloads", "cd Downloads",
                        "cd меняет рабочую папку. В следующей команде относительные имена будут отсчитываться от неё.",
                        CdTip("Downloads"), "Приглашение изменилось: вы в Downloads.", "Downloads"),
                    new($"Прочитайте {item} из Downloads", $"{read} {item}",
                        "Вы уже в нужной папке, поэтому в команде достаточно имени файла.",
                        readTip, "Записка подтверждает выдачу у передней стойки.", item, Recall: true),
                    new("Вернитесь в родительскую папку", "cd ..",
                        "Две точки обозначают папку на уровень выше, одна точка — текущую папку.",
                        "Поставьте между cd и двумя точками пробел.", "Вы вернулись в домашнюю папку.", "Домашняя папка"),
                    new("Теперь перейдите в соседнюю папку Documents", "cd Documents",
                        "Обе папки лежат на одном уровне. После возврата домой можно открыть Documents.",
                        CdTip("Documents"), "Папка документов открыта.", "Documents", Recall: true),
                    new($"Прочитайте {notes} из рабочей папки", $"{read} {notes}",
                        "Вы уже в Documents, поэтому перед именем файла не нужен путь к этой папке.",
                        readTip, $"Рабочие материалы принесли на переднюю стойку в {time}.", notes, Recall: true)
                ], "Переход в загрузки", "Записка в документах", 3),
            2 => new("Открыть файл с пробелом", "В Documents лежат адрес выдачи и время проверки. Оба файла содержат пробелы в имени.",
                $"{list} Documents  ·  {read} \"{minutePath}\"  ·  Tab — дополнить",
                $"Время проверки — {time}, место выдачи — передняя стойка.",
                new() { ["Documents/" + minuteFile] = "Выдача у передней стойки.\nДежурный сверит оба экземпляра.\nВремя проверки указано в check time.txt.\n",
                    ["Documents/check time.txt"] = $"Проверка комплекта назначена на {time}.\n" },
                [
                    new("Посмотрите содержимое Documents", $"{list} Documents",
                        $"Имя папки после {list} позволяет заглянуть внутрь, оставаясь на месте.",
                        listTip, $"В имени {minuteFile} есть пробел.", "Documents"),
                    new($"Прочитайте «{minuteFile}» из Documents", $"{read} \"{minutePath}\"",
                        "Терминал обычно делит аргументы по пробелам. Кавычки удерживают путь с пробелом целиком.",
                        pathTip, "Стойка выдачи найдена. Теперь проверьте время.", minuteFile, Example: ExampleKind.CompletePath),
                    new("Прочитайте check time.txt из той же папки", $"{read} \"{timePath}\"",
                        "Снова укажите полный относительный путь к файлу, имя которого содержит пробел.",
                        windows ? "После Documents\\ нажмите Ctrl+Пробел. Выберите файл стрелками. Первый Enter примет имя, второй прочитает файл." : pathTip,
                        $"Лист сверят в {time}.", "check time.txt", Recall: true,
                        Example: windows ? ExampleKind.ChoosePath : ExampleKind.CompletePath),
                    new("Откройте Documents, чтобы продолжить работу рядом с записками", "cd Documents",
                        "Два чтения не меняли рабочую папку. Для перехода нужна команда cd.",
                        CdTip("Documents"), "Теперь вы находитесь рядом с рабочими записками.", "Documents", Recall: true)
                ], "Путь с пробелом", "Место и время выдачи", 2),
            3 => new("Подготовить папку", "Создайте папку для выдачи и положите туда копию записки. Исходный файл останется в Documents.",
                $"mkdir — создать папку  ·  cd — войти  ·  {list} — проверить",
                $"В папке {Path(directory + "/copies")} лежит копия записки. Оригинал остался в Documents.",
                new() { ["Documents/" + notes] = "Положите сюда копию записки для дежурного.\n" },
                [
                    new("Перейдите в Documents", "cd Documents", "Рабочую папку создадим рядом с запиской.",
                        CdTip("Documents"), "Открыта папка Documents.", "Documents"),
                    new($"Создайте папку {directory}", $"mkdir {directory}",
                        "mkdir создаёт папку с указанным именем. Рабочая папка при этом не меняется.",
                        "Укажите одно имя после mkdir. Пустой ответ обычно означает, что команда сработала.", "Рабочая папка создана.", directory),
                    new("Проверьте созданную папку по списку", list,
                        "Проверьте точное имя папки рядом с запиской.",
                        listTip, $"В списке есть {directory}.", directory, Recall: true),
                    new($"Перейдите в {directory}", $"cd {directory}", "Следующая папка должна находиться внутри новой.",
                        CdTip(directory), "Открыта папка рабочих материалов.", directory, Recall: true),
                    new("Создайте внутри папку copies", "mkdir copies",
                        "Вложенная папка отделит материалы выдачи от остальных записок.",
                        "После mkdir укажите copies.", "Есть отдельное место для записки.", "copies", Recall: true),
                    new($"Скопируйте {notes} из Documents в copies", $"{copy} {Path("../" + notes)} copies",
                        "Две точки ведут к исходной записке. Папка copies примет её копию.",
                        "Первым аргументом укажите исходник, вторым — папку назначения.", "Копия находится в папке выдачи.", "copies", Recall: true)
                ], "Рабочая папка", "Место для копии", 2),
            4 => new("Проверить копию файла", "Сделайте копии двух материалов и откройте нужную именно из папки назначения.",
                $"{copy} — источник и назначение  ·  {list} — проверка копии",
                $"Копия под именем {copyPath} готова для дежурного. Файл {item} остался в загрузках.",
                new() { ["Downloads/" + item] = pickupText, ["Downloads/old-note.txt"] = "Пробные материалы лежат у дежурного.\n",
                    ["Downloads/instructions.txt"] = "Выдайте рабочую копию в конверте.\n" },
                [
                    new("Найдите записку в Downloads", $"{list} Downloads",
                        "Откройте список. Имя записки начинается с pickup-.",
                        listTip, $"Нужен файл {item}.", "Downloads"),
                    new($"Скопируйте {item} как desk-copy.txt в Documents", $"{copy} {sourcePath} {copyPath}",
                        "Первый путь указывает исходный файл. Второй задаёт папку и новое имя копии.",
                        "Проверьте оба пути. Если файл назначения уже существует, копирование может заменить его.",
                        "Копия получила отдельное имя. Оригинал остался в загрузках.", "desk-copy.txt"),
                    new("Прочитайте desk-copy.txt в Documents", $"{read} {copyPath}",
                        "Откройте копию по её пути и сверьте адрес выдачи.",
                        pathTip, "Адрес выдачи сохранён в копии.", "desk-copy.txt", Recall: true),
                    new("Скопируйте instructions.txt из Downloads в Documents под прежним именем", $"{copy} {Path("Downloads/instructions.txt")} Documents",
                        "Когда второй аргумент — уже существующая папка, файл сохраняет своё имя.",
                        "После пути к instructions.txt укажите папку Documents.", "У памятки теперь отдельная копия.", "instructions.txt", Recall: true),
                    new("Проверьте, что оба оригинала остались в Downloads", $"{list} Downloads",
                        "По списку видно, что копирование сохранило исходные файлы.",
                        listTip, $"{item} и instructions.txt остались на месте.", "Downloads", Recall: true)
                ], "Именованная копия", "Проверка оригиналов", 2),
            5 => new("Переименовать и перенести", "В загрузках есть записка с временным именем. Назовите её по назначению и перенесите в Documents.",
                windows ? "ren — переименовать  ·  move — перенести" : "mv файл имя — переименовать  ·  mv файл папка/ — перенести",
                $"Рабочая записка теперь в {Path("Documents/" + testimony)}. В загрузках её больше нет.",
                new() { [$"Downloads/intake-{number}.txt"] = statement + "\n", ["Downloads/delivery.log"] = "Журнал поступлений.\n" },
                [
                    new("Откройте Downloads", "cd Downloads", "В загрузках лежит записка с временным именем.",
                        CdTip("Downloads"), "Вы в загрузках.", "Downloads"),
                    new($"Переименуйте intake-{number}.txt в {testimony}", $"{rename} intake-{number}.txt {testimony}",
                        "Сначала укажите прежнее имя, затем новое. Оба пути ведут в одну папку.",
                        windows ? "ren — короткая форма Rename-Item. Для нового имени не требуется путь."
                            : "В Bash mv меняет имя, когда второй аргумент — новое имя, а не существующая папка.",
                        $"Теперь записка называется {testimony}.", testimony),
                    new($"Перенесите {testimony} в Documents", $"{move} {testimony} {Path("../Documents")}",
                        "Две точки ведут на уровень выше, где лежит папка Documents. Перенос уберёт исходный файл из загрузок.",
                        pathTip, "Записка перенесена в папку документов.", testimony, Recall: true),
                    new("Проверьте, что осталось в Downloads", list, "Проверьте исходную папку, прежде чем читать записку.",
                        listTip, "В загрузках остался журнал поступлений.", "Downloads", Recall: true),
                    new($"Прочитайте {testimony} из Documents, оставаясь в Downloads", $"{read} {Path("../Documents/" + testimony)}",
                        "Относительный путь начинается в текущей папке. Через две точки можно обратиться к соседней.",
                        pathTip, statement, testimony, Recall: true)
                ], "Переименование", "Перенос записки", 2),
            6 => new("Искать слово и фразу", "Узнайте, где поставить свободную коробку, и найдите в журнале время приёма.",
                windows ? "Select-String -Path файл -Pattern текст  ·  ↑ — изменить команду"
                    : "grep текст файл  ·  ↑ — изменить команду",
                $"Ячейка {archive} свободна, приём начинается в {time}.",
                new() { ["shelves.txt"] = $"BIN01 OCCUPIED\n{archive} AVAILABLE\nBIN99 RESERVED\nBIN81 OCCUPIED\n",
                    ["handover.log"] = $"07:00 CLOSED\n{time} CHECK IN\n18:15 CHECK OUT\n" },
                [
                    new("Прочитайте список ячеек shelves.txt", $"{read} shelves.txt",
                        "В каждой строке есть номер ячейки и её состояние.",
                        readTip, "Слово AVAILABLE отмечает свободное место.", "shelves.txt"),
                    new("Найдите строку с AVAILABLE", Search("AVAILABLE", "shelves.txt"),
                        $"{searchName} оставляет строки, в которых встречается указанный текст.",
                        searchTip, $"Свободна ячейка {archive}.", "shelves.txt"),
                    new("Найдите все занятые ячейки по слову OCCUPIED", Search("OCCUPIED", "shelves.txt"),
                        "У одного слова может быть несколько совпадений. Все подходящие строки видны в ответе.",
                        historyTip, "Заняты две ячейки, их оставляем как есть.", "shelves.txt", Recall: true),
                    new("Найдите время начала приёма по фразе CHECK IN в handover.log",
                        Search("\"CHECK IN\"", "handover.log"), "Поиск умеет работать с фразой. Передайте её как один аргумент.",
                        searchTip + " Возьмите фразу в кавычки.", $"Приём начинается в {time}.", "handover.log", Recall: true)
                ], "Поиск по слову", "Поиск по фразе", 2),
            7 => Handoff(),
            8 => ShiftLog(),
            9 => new("Выдать комплект файлов", "Подготовьте документы для выдачи на стойке. Оставьте загрузку на месте и проверьте номер стойки в рабочей копии.",
                $"{list}  ·  mkdir  ·  {copy}  ·  cd  ·  {rename}  ·  {read}  ·  {searchName}",
                $"Комплект в {package} готов для выдачи в {pickupTime}. Оригинал остался в Downloads.",
                new() { ["Downloads/" + item] = $"ITEM {number}\nDESK FRONT\nCOPIES TWO\nPICKUP {pickupTime}\nEND\n",
                    ["Downloads/summary.txt"] = $"Записку сверили в {time}. Выдача в {pickupTime}.\n" },
                [
                    new("Посмотрите список файлов в Downloads", $"{list} Downloads",
                        "Найдите запись по префиксу pickup-. Если забудете команду, откройте подсказку F1.",
                        listTip, $"Рабочий документ — {item}.", "Downloads", Recall: true),
                    new($"Создайте папку {directory} в Documents", $"mkdir {package}",
                        "Укажите путь к новой папке, оставаясь дома.",
                        "После mkdir укажите путь с именем новой папки.", "Папка для выдачи готова.", directory, Recall: true),
                    new($"Скопируйте {item} из Downloads в {package}", $"{copy} {sourcePath} {package}",
                        "Работайте с отдельной копией. Оставьте исходный файл в загрузках.",
                        "Первым аргументом укажите исходный файл. Вторым — папку для копии.", "Оригинал остался в загрузках.", item, Recall: true),
                    new($"Перейдите в {package}", $"cd {package}",
                        "Теперь в командах достаточно короткого имени рабочего файла.",
                        pathTip, "Рабочая папка содержит копию.", directory, Recall: true),
                    new($"Переименуйте {item} в pickup.txt", $"{rename} {item} pickup.txt",
                        "Дайте копии постоянное имя перед передачей дежурному.",
                        "Укажите прежнее имя и новое через пробел.", "Рабочая копия получила имя pickup.txt.", "pickup.txt", Recall: true),
                    new("Прочитайте pickup.txt", $"{read} pickup.txt",
                        "Сверьте стойку и число экземпляров.",
                        readTip, "В комплекте два экземпляра. Их заберут у передней стойки.", "pickup.txt", Recall: true),
                    new("Найдите строку PICKUP в pickup.txt", Search("PICKUP", "pickup.txt"),
                        "Выведите только строку со временем выдачи.",
                        searchTip, $"Комплект забирают в {pickupTime}.", "pickup.txt", Recall: true)
                ], "Подготовка копии", "Проверка выдачи", 3),
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };
        // These checks use independent files. Either order is useful once the
        // source and destination are known, and the second task still uses recall.
        if (shorterLog && index == 4)
            (lesson.Steps[2], lesson.Steps[3]) = (lesson.Steps[3], lesson.Steps[2]);
        if (shorterLog && index == 5)
            (lesson.Steps[3], lesson.Steps[4]) = (lesson.Steps[4], lesson.Steps[3]);
        return lesson;
    }
}
