using System;
using System.Linq;
using static TouchTypingStudio.FieldOp;

namespace TouchTypingStudio;

// The learner always gets the text, value or location to work with.
// Ready-made examples in the two notebooks are never programming questions.
internal static partial class FieldCatalog
{
    private static FieldPage Script(string name, string folder, params string[] lines)
    {
        var file = new FieldPage(name, folder + " / " + name, "code", name);
        foreach (var line in lines) file.Add(line);
        return file;
    }

    private sealed record DeskJob(string Folder, string Name, string Venue, string Item, string Event, string Code,
        string Contact, string Schedule, string Destination, string Tag);

    private static readonly DeskJob[] EditorJobs =
    [
        new("press", "афиша", "Riviera", "афиш", "Ночное кино", "poster", "guests", "doors", "poster.md", "show"),
        new("dispatch", "рассылка", "Lincoln", "писем", "Открытие выставки", "invite", "readers", "pickup", "letter.md", "send"),
        new("team", "заявка", "Midway", "пропусков", "Встреча редакции", "pass", "crew", "meeting", "passes.md", "team")
    ];

    // Each change belongs to the line that contains it. The editor sees only
    // the source with the missing character, never a placeholder to overwrite.
    private static void PrepareProofs(FieldPlan plan, DeskJob job, Random rng, int ticket, int material,
        string sign, string room, string time, Func<string, string[], FieldPage> file)
    {
        void Repair(FieldPage page, string[] row)
        {
            int at = row[0].IndexOf('░');
            char mark = row[0][at + 1];
            row[0] = row[0].Remove(at, 2);
            string problem = mark switch
            {
                ',' => "Между значениями нет разделителя",
                ':' when row[0].StartsWith("def ") => "После параметров функции нужно двоеточие",
                ':' when row[0].StartsWith("for ") => "Перед началом цикла нужно двоеточие",
                ':' => "После имени поля нужно двоеточие",
                ')' => "Вызов print не закрыт",
                _ => throw new InvalidOperationException("Неизвестный знак в задании редактора.")
            };
            var issue = new FieldDiagnostic(at, mark, problem);
            string location = $"{page.Title}:{page.Rows.IndexOf(row) + 1}";
            plan.Step(FindIssue, page, $"Перейдите к ошибке в {location}", "Пропуск", location,
                row, diagnostic: issue);
            plan.Step(InsertMark, page, issue.Fix, "Исправлено", location, row, diagnostic: issue);
        }

        // Two independent scripts share the event and the delivery time.
        // Reading names in file order keeps F8's path consistent across tabs.
        int edition = ticket % 3;
        foreach (string name in new[] { job.Code, job.Contact }.Order(StringComparer.Ordinal))
        {
            int amount = rng.Next(10, 98);
            bool roster = name == job.Contact;
            string[] lines = (roster, edition) switch
            {
                (true, 0) => [
                    $"# Кто отвечает за выдачу к {time}",
                    $"desk = ('{room}'░, '{sign}')",
                    "room, contact = desk", "",
                    "print(room, contact, sep=' · '░)"],
                (true, 1) => [
                    "# Памятка для встречи",
                    "meeting = {", $"    'room'░: '{room}',",
                    $"    'time': '{time}',", $"    'host': '{sign}',", "}", "",
                    "print(meeting['host'], meeting['room']░, meeting['time'])"],
                (true, _) => [
                    "# Передать список на стойку", "arrivals = [",
                    $"    ('{sign}'░, '{room}'),", "    ('Старший смены', 'Вахта'),", "]", "",
                    "for name, desk in arrivals░:", "    print(desk, name)"],
                (false, 0) => [
                    "# Выдача по площадкам",
                    $"copies = {{'{job.Venue}': {amount}, 'Запас': 4}}", "",
                    "for venue, count in copies.items()░:", "    print(venue, count)",
                    "print('Всего', sum(copies.values())░)"],
                (false, 1) => [
                    "# Лист выдачи",
                    $"order = ('{job.Venue}'░, {amount})", "venue, count = order", "",
                    $"print(venue, count, 'к {time}'░)"],
                _ when material == 1 => [
                    "def label(place, quantity)░:", $"    return f'{{place}} · {job.Item}: {{quantity}}'", "",
                    $"print(label('{job.Venue}'░, {amount}))"],
                _ => [
                    "# Напечатать список", $"venue = '{job.Venue}'",
                    $"order = (venue░, {amount})", "",
                    "print(*order, sep=' · '░)"]
            };
            var page = file(name + ".py", lines);
            var pair = page.Rows.Where(row => row[0].Contains('░')).ToArray();
            if (pair.Length != 2) throw new InvalidOperationException("Проверьте оба пропуска в " + page.Title);
            plan.Stage(page.Title);
            // Sometimes the urgent error is further down the file. The
            // backward route stays available even if it is not the shortest.
            if (roster ? edition == 1 || material == 2 : edition == 0) Array.Reverse(pair);
            foreach (var row in pair) Repair(page, row);
            plan.Step(Save, page, $"Сохраните изменения в {page.Title}.", "Сохранено", page.Title);
        }
    }

    // Values are the published card suffixes, not display positions. The
    // opening card has a separate identity (night-express). Never renumber.
    private enum StudioLesson
    {
        Summary = 2, Draft = 3, Definition = 4, Cleanup = 5, Note = 6,
        Diagnostics = 7, Order = 8, QuickOpen = 9, LineEdits = 10, Extract = 11
    }

    private static FieldPlan Studio(StudioLesson lesson, bool windows, Random rng, int ticket, int material)
    {
        var job = EditorJobs[material];
        string place = job.Venue, item = job.Item, tag = job.Tag;
        int boxes = rng.Next(4, 12), count = rng.Next(10, 26), start = rng.Next(17, 22);
        string time = $"{start}:{rng.Next(0, 4) * 15:00}", room = $"{(char)('A' + rng.Next(5))}{rng.Next(11, 34)}";
        string sign = Names[rng.Next(Names.Length)];
        FieldPlan plan = null;
        void Start(string title, string skill, string brief, string keys, string result, FieldPage desk = null)
        {
            desk ??= new FieldPage("check.ipynb", job.Folder + " / check.ipynb", "code", $"Сводка №{ticket}",
                "Ячейка", "Значение", "Статус");
            plan = new(title, brief, keys, desk, result) { Skill = skill };
        }
        FieldPage File(string file, params string[] lines)
        {
            var script = Script(file, job.Folder, lines);
            plan.Pages.Add(script);
            script.Rows.Insert(0, [$"# {job.Event} · заявка {ticket}"]);
            script.Rows.Insert(1, [""]);
            if (rng.Next(2) == 1) script.Rows.Insert(1, [$"# {place} · {sign}"]);
            return script;
        }
        string[] At(FieldPage p, string line) => p.Rows.Single(row => row[0].Trim() == line);
        void Take(FieldPage p, string first, int size = 1, string label = "Строка")
        {
            var row = At(p, first);
            string portion = size == 1 ? $"строку «{first}»" : $"{size} строки с «{first}»";
            plan.Step(Copy, p, $"Перенесите из {p.Title} в {plan.Desk.Title} {portion}.", label, first, row, size,
                problem: $"Начните со строки «{first}»", editorSearch: lesson is StudioLesson.Summary or StudioLesson.Extract ? first.Split(' ', 2)[0] : "");
        }
        void Edit(FieldPage p, FieldOp op, string first, int size = 1)
        {
            string verb = op == Comment ? "Закомментируйте" : op == Uncomment ? "Раскомментируйте" : "Удалите";
            string range = size == 1 ? $"строку «{first}»" : $"{size} строки начиная с «{first}»";
            plan.Step(op, p, $"{verb} в {p.Title} {range}.",
                op == Comment ? "Отключено" : op == Uncomment ? "Включено" : "Удалено", first,
                At(p, first), size, problem: $"Нужна строка «{first}» в {p.Title}");
        }
        void Keep(FieldPage p) => plan.Step(Save, p, $"Сохраните изменения в {p.Title}.", "Сохранено", p.Title);
        void Look(FieldPage p, string call, string target) =>
            plan.Step(Definition, p, $"В {p.Title} перейдите от «{call}» к определению {target}.",
                "Определение", target, At(p, call), value: target);
        void Return(FieldPage p) => plan.Step(Back, p, $"Вернитесь к месту вызова в {p.Title}.", "Возврат", p.Title);
        void Run(string check, string code, string output = null) => plan.Step(FieldOp.Run, plan.Desk,
            "В check.ipynb запустите " + check + ".", "Сводка", output ?? plan.Result, value: code);
        string[] Series(int amount, string keyName, Func<int, int> value)
        {
            int from = ticket - rng.Next(2, amount-1);
            return Enumerable.Range(from, amount).Select(i => $"{keyName}{i} = {value(i)}").ToArray();
        }
        FieldPage Brief(params string[] lines)
        {
            var brief = Script("brief.md", job.Folder, [$"# {job.Event} · №{ticket}", "", .. lines]);
            brief.Heading = $"{job.Event} · №{ticket}";
            return brief;
        }
        FieldPage Note() => Script(job.Destination, job.Folder, $"# {job.Event} · {ticket}", "");
        void Order(FieldPage doc, string row, bool up)
        {
            string way = up ? "вверх" : "вниз";
            plan.Step(up ? LineUp : LineDown, doc, $"В {doc.Title} сдвиньте «{row}» на строку {way}.",
                "Порядок", row, At(doc, row));
        }

        switch (lesson)
        {
            case StudioLesson.Summary:
            {
                string panel = $"panel_{ticket}";
                Start("Строки для сводки", "Поиск в файле и перенос строк",
                    "Соберите данные о тираже из двух файлов. Готовые ячейки посчитают итог.",
                    "Ctrl+F · Ctrl+L · Ctrl+Enter", $"{place} · {time} · {item}: {count * boxes}");
                var inventory = File("panels.py", ["# Количество в одной коробке",
                    .. Series(14, "panel_", i => i == ticket ? count : rng.Next(8, 41))]);
                var times = File("timings.py", "# План на вечер", $"draft = {boxes-1}", $"boxes = {boxes}", "",
                    $"place = '{place}'", $"time = '{time}'", "", $"event = '{job.Event}'", $"unit = '{item}'");
                plan.Stage("Объём заказа");
                Take(inventory, $"{panel} = {count}", 1, "В коробке");
                Take(times, $"boxes = {boxes}", 1, "Коробок");
                Run("готовый подсчёт", $"total = {panel} * boxes\nprint(total)", (count * boxes).ToString());
                plan.Stage("Куда и когда");
                Take(times, $"place = '{place}'", 2, "Место и время");
                Run("строку доставки", "print(place, time)", $"{place} {time}");
                plan.Stage("Проверить сводку");
                Take(times, $"event = '{job.Event}'", 2, "Подпись");
                Run("итоговую сводку", "print(place, '·', time, '·', unit + ':', total)");
                break;
            }
            case StudioLesson.Draft:
            {
                Start("Отключить черновик", "Комментарии к блоку строк",
                    "Уберите пробную подпись и включите готовый текст сразу в двух файлах.",
                    "Ctrl+L · Ctrl+/ · Ctrl+S", $"Выпуск {ticket} · подпись и адрес обновлены",
                    Brief("Измените две пары строк. Пробу можно будет вернуть позже."));
                var station = File("station.py", "# Пробный выпуск", "source = 'buzz'", "draft = True", "",
                    "# Новая подпись", $"# source = '{job.Code}_{ticket}'", "# draft = False", "", "print(source)");
                var note = File(job.Contact + ".py", "# Черновик", "venue = 'Studio'", "office = 'B1'", "",
                    "# Получатель", $"# venue = '{place}'", $"# office = '{room}'", "", "print(venue, office)");
                plan.Stage("Подпись");
                Edit(station, Comment, "source = 'buzz'", 2);
                Edit(station, Uncomment, $"# source = '{job.Code}_{ticket}'", 2);
                Keep(station);
                plan.Stage("Адрес");
                Edit(note, Comment, "venue = 'Studio'", 2);
                Edit(note, Uncomment, $"# venue = '{place}'", 2);
                Keep(note);
                break;
            }
            case StudioLesson.Definition:
            {
                Start("От вызова к источнику", "Определение и точный возврат",
                    "Соберите два значения из определений и вернитесь к исходным строкам.",
                    "F12 · Ctrl+L · " + EditorLesson.BackKey(windows), $"{place} · {count} мин · зал {room}");
                string fn = $"duration_{ticket}", hall = $"room_{ticket}";
                var duration = File("duration.py", $"def {fn}():", $"    minutes = {count}", "    return minutes", "",
                    $"def {hall}():", $"    place = '{place}'", $"    room = '{room}'", "    return place, room");
                var loop = File("loop.py", $"from duration import {fn}, {hall}", "",
                    $"total = {fn}()", $"destination = {hall}()", "print(total, destination)");
                plan.Stage("Время");
                Look(loop, $"total = {fn}()", fn);
                Take(duration, $"minutes = {count}", 1, "Минут");
                Return(loop);
                plan.Stage("Адрес");
                Look(loop, $"destination = {hall}()", hall);
                Take(duration, $"place = '{place}'", 2, "Зал");
                Return(loop);
                plan.Stage("Общая строка");
                Run("карточку встречи", "print(place, '·', minutes, 'мин · зал', room)");
                break;
            }
            case StudioLesson.Cleanup:
            {
                Start("Убрать лишние строки", "Удаление целых строк",
                    "В двух списках остались пробные записи. Удалите только указанные строки.",
                    "Ctrl+G · Ctrl+Shift+K · Ctrl+S", $"Два списка для {place} очищены от пробных записей",
                    Brief("Рабочие контакты должны остаться в обоих списках."));
                var roster = File(job.Contact + ".md", "## Участники", "North", "Пробная запись", "Отменено",
                    sign, "", "## Допуск", $"Зал {room}", "Копия для пробы", $"Начало {time}");
                var hours = File(job.Schedule + ".md", "## Расписание", $"Группа {ticket}", "Старый адрес",
                    "Старое время", $"Открытие {time}", $"{place} · {room}");
                plan.Stage("Список участников");
                Edit(roster, DeleteLine, "Пробная запись", 2);
                Edit(roster, DeleteLine, "Копия для пробы");
                Keep(roster);
                plan.Stage("Расписание");
                Edit(hours, DeleteLine, "Старый адрес", 2);
                Keep(hours);
                break;
            }
            case StudioLesson.Note:
            {
                Start("Собрать записку", "Блоки строк и буфер обмена",
                    "Соберите один документ из трёх фрагментов. Исходные файлы останутся на месте.",
                    "Ctrl+L · Ctrl+C · Ctrl+Tab · Ctrl+V", $"Готова записка {job.Destination} · {place}, {time}", Note());
                var address = File("contacts.md", "## Днём", "Oak Park", "", "## Вечером", $"Адрес · {place}",
                    $"Зал · {room}", $"Дежурный · {sign}");
                var shifts = File(job.Schedule + ".md", "Ранее", "Начало · 16:00", "", "Утверждено",
                    $"Начало · {time}", $"Группа · {ticket}", "Распечатать до обеда");
                plan.Stage("Место");
                Take(address, $"Адрес · {place}", 2);
                plan.Stage("Сбор");
                Take(shifts, $"Начало · {time}", 2);
                Take(address, $"Дежурный · {sign}");
                Keep(plan.Desk);
                break;
            }
            case StudioLesson.Diagnostics:
            {
                Start("Переход между ошибками", "Переход между ошибками",
                    "Исправьте четыре отмеченных пропуска в двух файлах и сохраните результат.",
                    "F8 · Shift+F8 · Ctrl+S", "Пропуски исправлены. Оба файла сохранены.",
                    Brief("F8 и Shift+F8 переходят между проблемами всех файлов. Сверяйте имя и номер строки."));
                PrepareProofs(plan, job, rng, ticket, material, sign, room, time, File);
                break;
            }
            case StudioLesson.Order:
            {
                Start("Расставить по порядку", "Перемещение строк",
                    "В двух памятках перепутаны действия. Поменяйте порядок целых строк без перепечатки.",
                    "Alt+↑ · Alt+↓ · Ctrl+S", $"Порядок в двух памятках для {sign} восстановлен",
                    Brief("Первой идёт встреча, последней — передача материалов."));
                var memo = File("schedule.md", "## Вечер", "Войти", "Договориться о встрече", $"Занять зал {room}",
                    "Передать папку", "Проверить содержимое коробки", "Подписать отчёт");
                var handoff = File(job.Code + ".md", $"Пакет №{ticket}", $"Напечатать {count} копий",
                    "Сверить список", "Отправить", "Подписать пакет");
                plan.Stage("Вечер");
                Order(memo, "Договориться о встрече", true);
                Order(memo, "Передать папку", false);
                Keep(memo);
                plan.Stage("Передача");
                Order(handoff, "Сверить список", true);
                Order(handoff, "Отправить", false);
                Keep(handoff);
                break;
            }
            case StudioLesson.QuickOpen:
            {
                Start("Быстро найти файлы", "Поиск в проекте по имени",
                    "Откройте три нужных файла среди похожих имён и соберите контактную карточку.",
                    "Ctrl+P · Ctrl+L · Ctrl+V", $"Все три контакта записаны в {job.Destination}", Note());
                (string Stem, string Target)[] contacts =
                [
                    (job.Contact, $"Встречает {sign}"), (job.Schedule, $"Сбор в {time}"), ("location", $"Вход через {room}")
                ];
                plan.Stage("Контакты");
                for (int i = 0; i < contacts.Length; i++)
                {
                    if (i == contacts.Length - 1) plan.Stage("Проверка карточки");
                    var (stem, target) = contacts[(i + material) % contacts.Length];
                    File(stem + "-old.md", "Из старой заявки", "Встреча отменена").Hidden = true;
                    if (i == material)
                        File($"{stem}-{ticket}-draft.md", "Черновик", "Данные ещё не сверены").Hidden = true;
                    var contact = File($"{stem}-{ticket}.md", "Утверждено", target, "", $"Площадка {place}");
                    contact.Hidden = true;
                    Take(contact, target);
                }
                rng.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(plan.Pages)[1..]);
                Keep(plan.Desk);
                break;
            }
            case StudioLesson.LineEdits:
            {
                Start("Правка по номеру строки", "Переход к строке и сохранение",
                    "Примените правки по номеру строки. Отключите старые значения или верните утверждённые.",
                    "Ctrl+P · Ctrl+G · Ctrl+/ · Ctrl+S", $"Пометки выпуска {ticket} обновлены и сохранены",
                    Brief("Переходите по адресу файла и номеру строки. Проверьте, какую строку нужно включить."));
                for (int i = 0; i < 2; i++)
                {
                    string stem = i == material % 2 ? tag : job.Schedule;
                    var doc = File(stem + ".py", Series(26, stem + "_", _ => rng.Next(5, 37)));
                    plan.Stage(doc.Title);
                    int[] rows = [rng.Next(4, 11), rng.Next(15, 25)];
                    if (material == 2) Array.Reverse(rows);
                    for (int step = 0; step < rows.Length; step++)
                    {
                        int row = rows[step];
                        bool restore = material == 1 && step == i || material == 2 && i == 0;
                        if (restore) doc.Rows[row][0] = "# " + doc.Rows[row][0];
                        string verb = restore ? "раскомментируйте" : "закомментируйте";
                        plan.Step(restore ? Uncomment : Comment, doc,
                            $"В {doc.Title} {verb} строку {row+1} · {doc.Rows[row][0]}.",
                            restore ? "Включено" : "Отключено", doc.Rows[row][0], doc.Rows[row]);
                    }
                    Keep(doc);
                }
                break;
            }
            case StudioLesson.Extract:
            {
                Start("Выписка из двух журналов", "Поиск версии и перенос блока",
                    "У одной заявки есть архивная и действующая версии. Сверьте отметки, соберите выписку и сохраните файл.",
                    "Ctrl+F · F3 · Ctrl+L · Ctrl+C · Ctrl+V · Ctrl+S",
                    $"Выписка №{ticket} · {place}, {room}, {time} · {sign}", Note());

                void Extract(string stem, string stage, string entry, string obsolete, bool archiveFirst)
                {
                    string key = $"{stem}_{ticket}";
                    string current = key + " · утверждено", archive = key + " · архив";
                    string[] kept = [current, entry], past = [archive, obsolete];
                    var log = File(stem + ".md", [
                        $"## {stage}", "", $"{stem}_{ticket - 1} · утверждено", "Другая заявка", "",
                        .. (archiveFirst ? past : kept), "", $"{stem}_{ticket + 1} · в работе", "Ожидает сверки", "",
                        .. (archiveFirst ? kept : past), "", "Конец журнала"]);
                    plan.Stage(stage);
                    Take(log, current, 2, stage);
                }
                bool archiveFirst = rng.Next(2) == 0;
                Extract(job.Schedule, "Время и место", $"{time} · {place}, зал {room}",
                    $"16:00 · {place}, зал F02", archiveFirst);
                Extract(job.Contact, "Встречающий", $"{sign} · группа из {count} человек",
                    "Группа не назначена", !archiveFirst);
                plan.Stage("Готовая выписка");
                Keep(plan.Desk);
                break;
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(lesson));
        }
        if (plan.Desk.Editor && plan.Desk.Title == job.Destination)
            plan.Desk.Seek(plan.Desk.Rows.Count - 1);
        return plan;
    }
}
