using System;
using System.Text;

namespace TouchTypingStudio;

internal sealed record AssemblyPiece(int Start, int Length);

internal sealed record AssemblyPreview(string Kind, string Caption, string Start, string First, string Second, string Third);

internal sealed record AssemblyScript(string Title, string Objective, string Source, string Template,
                                      string Output, AssemblyPiece[] Pieces, AssemblyPreview Preview);

internal sealed class AssemblyScripts(Random random)
{
    private sealed record Snippet(string Code, string Selection)
    {
        internal Snippet(string code) : this(code, code) { }
    }

    private sealed record Project(string Title, string Objective, AssemblyPreview Preview, string Template, string Output,
                                  Snippet[] Targets, string[] Distractors);

    private static readonly Project[][] Levels =
    [
        // Copy whole lines into a new file without changing the source.
        [
            new("Ярлык коробки", "Перенесите поля для складского ярлыка.",
                new("label", "ЯРЛЫК КОРОБКИ", "Ярлык пуст", "Код товара перенесён", "Количество указано", "Ячейка склада указана"),
                "░\n░\n░\n░", "A-031 · 12 шт. · B-14",
                [new("sku = 'A-031'"), new("count = 12"), new("bin_code = 'B-14'"),
                 new("print(f'{sku} · {count} шт. · {bin_code}')")],
                ["colour = 'серый'", "batch = 2", "weight = 5"]),
            new("Запись на приём", "Соберите строку записи для напоминания клиенту.",
                new("ticket", "ЗАПИСЬ НА ПРИЁМ", "Напоминание пусто", "День указан", "Время указано", "Кабинет указан"),
                "░\n░\n░\n░", "Ср · 14:30 · кабинет 12",
                [new("day = 'Ср'"), new("time = '14:30'"), new("room = 'кабинет 12'"),
                 new("print(day, time, room, sep=' · ')")],
                ["queue = 2", "zone = 'южная'", "staff = 5"]),
            new("Настройки кэша", "Перенесите параметры для локального запуска сервиса.",
                new("signal", "ПРОФИЛЬ КЭША", "Профиль пока пуст", "Хост указан", "Порт указан", "Срок хранения указан"),
                "░\n░\n░\n░", "localhost:6379 · 60 с",
                [new("host = 'localhost'"), new("port = 6379"), new("ttl = 60"),
                 new("print(f'{host}:{port} · {ttl} с')")],
                ["tries = 2", "workers = 4", "region = 'test'"]),
            new("Акт выдачи", "Заполните строку передачи инвентаря сотруднику.",
                new("receipt", "ВЫДАЧА ИНВЕНТАРЯ", "Акт пуст", "Предмет указан", "Получатель указан", "Дата возврата указана"),
                "░\n░\n░\n░", "Проектор → отдел обучения · до 12 мая",
                [new("item = 'Проектор'"), new("recipient = 'отдел обучения'"),
                 new("due = '12 мая'"), new("print(f'{item} → {recipient} · до {due}')")],
                ["room = 'склад'", "price = 220", "stock = 3"]),
            new("Файл выгрузки", "Перенесите параметры имени ежемесячной выгрузки.",
                new("compass", "ИМЯ ВЫГРУЗКИ", "У файла ещё нет имени", "Раздел выбран", "Месяц указан", "Формат указан"),
                "░\n░\n░\n░", "sales-2026-04.csv",
                [new("category = 'sales'"), new("month = '2026-04'"), new("extension = 'csv'"),
                 new("print(f'{category}-{month}.{extension}')")],
                ["encoding = 'utf-8'", "rows = 20", "region = 'west'"]),
        ],
        // Copy complete lines and exact identifiers within other lines.
        [
            new("Уведомления о заказах", "Подключите адрес для подтверждений и отдельный адрес для возвратов.",
                new("label", "АДРЕСА УВЕДОМЛЕНИЙ", "Маршруты писем пусты", "Адрес подтверждений внесён", "Адрес возвратов внесён", "Подтверждения получат адрес"),
                "░\n░\nprint(f'{░} / {░}')", "orders@shop.test / returns@shop.test",
                [new("order = 'orders@shop.test'"), new("returns = 'returns@shop.test'"),
                 new("notify_buyer = order", "order"), new("notify_team = returns", "returns")],
                ["locale = 'ru'", "priority = 2", "enabled = True"]),
            new("Место самовывоза", "Подключите к карточке адрес входа и номер окна выдачи.",
                new("compass", "АДРЕС САМОВЫВОЗА", "В адресе нет ориентиров", "Вход найден в исходнике", "Номер окна найден", "Вход внесён в карточку"),
                "░\n░\nprint(f'Вход {░} · окно {░}')", "Вход Б · окно 4",
                [new("entry = 'Б'"), new("window = 4"),
                 new("entrance_code = entry", "entry"), new("desk_number = window", "window")],
                ["floors = 2", "item = 'коробка'", "building = 9"]),
            new("Диапазон страниц", "Укажите первую и последнюю страницы отчёта для печати.",
                new("score", "НАСТРОЙКИ ПЕЧАТИ", "Диапазон не указан", "Первая страница найдена", "Последняя страница найдена", "Начало подставлено в диапазон"),
                "░\n░\nprint(f'Страницы {░}–{░}')", "Страницы 18–21",
                [new("start = 18"), new("end = 21"),
                 new("first_page = start", "start"), new("last_page = end", "end")],
                ["copies = 2", "paper = 'A4'", "scale = 100"]),
            new("Шапка счёта", "Свяжите шапку счёта с названием организации и номером заказа.",
                new("poster", "ШАПКА СЧЁТА", "Шапка ещё не собрана", "Организация найдена", "Номер заказа найден", "Организация внесена в шапку"),
                "░\n░\nprint(f'{░} · заказ {░}')", "Листва · заказ 502",
                [new("company = 'Листва'"), new("order_id = 502"),
                 new("legal_name = company", "company"), new("account = order_id", "order_id")],
                ["tax = 20", "filled = False", "currency = 'RUB'"]),
            new("Резервная папка", "Укажите, куда сохранять рабочие и резервные выгрузки.",
                new("label", "ПАПКИ ВЫГРУЗКИ", "Назначение папок не указано", "Рабочая папка найдена", "Резервная папка найдена", "Рабочий путь подключён"),
                "░\n░\nprint(f'Рабочая: {░} · резерв: {░}')", "Рабочая: ./out · резерв: ./backup",
                [new("export_dir = './out'"), new("backup_dir = './backup'"),
                 new("current_path = export_dir", "export_dir"), new("reserve_path = backup_dir", "backup_dir")],
                ["compress = True", "retention_days = 7", "formatting = 'csv'"]),
        ],
        // Transfer literals and calculations without the surrounding assignments.
        [
            new("Прирост заявок", "Сравните число заявок за эту и прошлую неделю.",
                new("score", "НЕДЕЛЬНАЯ СВОДКА", "Нужна разница по неделям", "Число за эту неделю внесено", "Прошлая неделя внесена", "Разница посчитана"),
                "░\nprevious = ░\nextra = ░\n░", "+65 заявок за неделю",
                [new("current = 90"), new("weeks = [25, 90]", "25"),
                 new("difference = current - previous", "current - previous"),
                 new("print(f'{extra:+d} заявок за неделю')")],
                ["month = 'май'", "staff = 10", "team = 'поддержка'"]),
            new("Свободный бюджет", "Сложите расходы и проверьте остаток бюджета.",
                new("receipt", "ОСТАТОК БЮДЖЕТА", "Хватит ли бюджета отдела?", "Расходы внесены", "Сумма рассчитана", "Остаток рассчитан"),
                "░\ntotal = ░\nreserve = ░\n░", "Расход: 82 тыс. ₽ · остаток: 8 тыс. ₽",
                [new("expenses = [24, 36, 22]"), new("spent = sum(expenses)", "sum(expenses)"),
                 new("free = 90 - total", "90 - total"),
                 new("print(f'Расход: {total} тыс. ₽ · остаток: {reserve} тыс. ₽')")],
                ["invoices = 2", "discount = 0", "currency = 'RUB'"]),
            new("Разброс показаний", "Сравните показания двух комнатных датчиков.",
                new("ticket", "СВЕРКА ДАТЧИКОВ", "Нужно проверить разброс", "Замеры выписаны", "Максимум определён", "Разброс рассчитан"),
                "░\nhighest = ░\nspread = ░\n░", "Разница датчиков: 3 °C",
                [new("readings = [17, 20]"), new("high = max(readings)", "max(readings)"),
                 new("delta = highest - min(readings)", "highest - min(readings)"),
                 new("print(f'Разница датчиков: {spread} °C')")],
                ["rooms = 2", "calibrated = True", "reading_date = 'среда'"]),
            new("Коробки на полке", "Проверьте, сколько коробок помещается на полке.",
                new("label", "МЕСТА НА ПОЛКЕ", "Нужно проверить вместимость", "Длина полки внесена", "Ширина коробки внесена", "Коробки посчитаны"),
                "░\nwidth = ░\ncount = ░\n░", "96 см · поместится коробок: 3",
                [new("available = 96"), new("widths = [30, 48]", "30"),
                 new("boxes = available // width", "available // width"),
                 new("print(f'{available} см · поместится коробок: {count}')")],
                ["shelf = 4", "box_height = 22", "weight = 3"]),
            new("Дедлайн по заявке", "Укажите, к какому дню нужно ответить на заявку.",
                new("ticket", "СРОК ОТВЕТА", "Срок ещё не отмечен", "День подачи известен", "Лимит ожидания известен", "Крайний день рассчитан"),
                "░\nlimit = ░\ndue = ░\n░", "Заявка 12 мая · ответ до 17 мая",
                [new("submitted = 12"), new("response_days = [5, 10]", "5"),
                 new("deadline = submitted + limit", "submitted + limit"),
                 new("print(f'Заявка {submitted} мая · ответ до {due} мая')")],
                ["request_type = 'обычная'", "priority = 2", "closed = False"]),
        ],
        // Copy multiline blocks together with their indentation.
        [
            new("Очередь записей", "Перенесите готовую сортировку времени для листа приёма.",
                new("compass", "ПОРЯДОК ПРИЁМА", "Записи идут вперемешку", "Время трёх записей внесено", "Блок сортировки перенесён", "Список подключён"),
                "░\ndef schedule(items):\n░\n\nprint(schedule(░), 'приём', sep=░)", "08:00 / 14:00 / 16:00 · приём",
                [new("hours = [16, 8, 14]"),
                 new("def order(items):\n    ordered = sorted(items)\n    return ' / '.join(f'{item:02d}:00' for item in ordered)",
                     "    ordered = sorted(items)\n    return ' / '.join(f'{item:02d}:00' for item in ordered)"),
                 new("selected = hours", "hours"), new("separator = ' · '", "' · '")],
                ["day = 3", "room = 'переговорная'", "duration = 45"]),
            new("Заказы к выдаче", "Перенесите фильтр готовых заказов для стойки выдачи.",
                new("label", "ГОТОВЫЕ ЗАКАЗЫ", "В списке есть незавершённый заказ", "Подготовлен пустой список", "Проверка статуса перенесена", "Число готовых заказов подсчитано"),
                "orders = [('A104', True), ('A105', False), ('A106', True)]\n░\nfor name, ready in orders:\n░\nprint(░, ░)", "2 A104 / A106",
                [new("approved = []"),
                 new("def keep(name, ready, approved):\n    if ready:\n        approved.append(name)",
                     "    if ready:\n        approved.append(name)"),
                 new("count = len(approved)", "len(approved)"),
                 new("names = ' / '.join(approved)", "' / '.join(approved)")],
                ["express = True", "limit = 4", "queue = 'основная'"]),
            new("Режим отчёта", "Перенесите параметры сводки для рабочего профиля.",
                new("poster", "ПРОФИЛЬ ОТЧЁТА", "Профиль нужно проверить", "Настройка среды перенесена", "Условие выбора перенесено", "Параметры отчёта заданы"),
                "░\nif ░:\n░\nelse:\n    label = 'черновик'\n    keep_days = 1\n░", "Отчёт · хранить 30 дней",
                [new("profile = 'work'"), new("enabled = profile == 'work'", "profile == 'work'"),
                 new("def settings():\n    label = 'Отчёт'\n    keep_days = 30",
                     "    label = 'Отчёт'\n    keep_days = 30"),
                 new("print(f'{label} · хранить {keep_days} дней')")],
                ["cache = True", "delay = 2", "email = False"]),
            new("Вес партии", "Перенесите счётчик коробок и суммарного веса.",
                new("score", "ВЕС ПАРТИИ", "Партия без итогового веса", "Вес коробок внесён", "Единица измерения указана", "Блок подсчёта перенесён"),
                "░\ntotal = count = 0\n░\nfor weight in weights:\n░\n░", "3 коробки · 90 кг",
                [new("weights = [25, 30, 35]"), new("unit = 'кг'"),
                 new("def add(total, count, weight):\n    total += weight\n    count += 1",
                     "    total += weight\n    count += 1"),
                 new("print(f'{count} коробки · {total} {unit}')")],
                ["count = 0", "limit = 100", "container = 'палета'"]),
            new("Карточка мониторинга", "Перенесите формат показания и подпись датчика.",
                new("signal", "СТАТУС ДАТЧИКА", "Показание пока без подписи", "Формат показания перенесён", "Замер внесён", "Формат связан с замером"),
                "def caption(value):\n░\n░\nlabel = ░\nprint(label, ░, sep=' · ')", "Кабинет 9 · 21 °C · норма",
                [new("def format_reading(value):\n    name = 'Кабинет 9'\n    return f'{name} · {value} °C'",
                     "    name = 'Кабинет 9'\n    return f'{name} · {value} °C'"),
                 new("reading = 21"), new("line = caption(reading)", "caption(reading)"),
                 new("status = 'норма'", "'норма'")],
                ["threshold = 28", "interval = 1", "active = True"]),
        ],
        // Mix full lines, identifiers, expressions and indented blocks.
        [
            new("Сводка отдела", "Перенесите шаблон заголовка для еженедельной сводки.",
                new("poster", "ЗАГОЛОВОК СВОДКИ", "Заголовок не собран", "Числа за недели внесены", "Шаблон заголовка перенесён", "Название отдела подключено"),
                "teams = ('поддержка', 'доставка')\n░\n\ndef summary(name, count):\n░\n\nprint(summary(░[0], ░))", "Поддержка · 90 заявок",
                [new("counts = [25, 90]"),
                 new("def format_title(name, count):\n    team = name.capitalize()\n    return f'{team} · {count} заявок'",
                     "    team = name.capitalize()\n    return f'{team} · {count} заявок'"),
                 new("items = teams", "teams"), new("current = counts[1]", "counts[1]")],
                ["region = 'север'", "day = 'пятница'", "automatic = False"]),
            new("Путь к отчёту", "Перенесите шаблон пути для сохранения апрельского отчёта.",
                new("compass", "ПУТЬ СОХРАНЕНИЯ", "Каталоги пока не связаны", "Разделитель задан", "Части пути подключены", "Порядок каталогов указан"),
                "folders = {3: '04.csv', 1: 'reports', 2: '2026'}\norder = (1, 2, 3)\n░\npath = separator.join(░ for n in ░)\n░", "reports/2026/04.csv",
                [new("separator = '/'"), new("part = folders[n]", "folders[n]"),
                 new("sequence = order", "order"), new("print(path)")],
                ["file_count = 3", "root = '.'", "formatting = 'csv'"]),
            new("Что заказать", "Перенесите проверку, которая отбирает расходники для закупки.",
                new("receipt", "ЗАКУПКА РАСХОДНИКОВ", "Нужен список заканчивающихся позиций", "Список закупки подготовлен", "Остатки подключены", "Правило отбора перенесено"),
                "needed = {'этикетки': True, 'папки': False, 'конверты': True}\n░\nfor name in ░:\n░\nprint('Заказать:', ░)", "Заказать: этикетки / конверты",
                [new("shopping = []"), new("items = needed", "needed"),
                 new("def keep(needed, name, shopping):\n    if needed[name]:\n        shopping.append(name)",
                     "    if needed[name]:\n        shopping.append(name)"),
                 new("label = ' / '.join(shopping)", "' / '.join(shopping)")],
                ["sku_count = 3", "department = 'офис'", "budget = 2000"]),
            new("Старшая заявка", "Перенесите поиск заявки, которая ждёт дольше остальных.",
                new("ticket", "ОЧЕРЕДЬ ЗАЯВОК", "Нужно найти самую раннюю заявку", "Сортировка по времени перенесена", "Самая ранняя заявка выбрана", "Время взято из записи"),
                "tickets = {'A042': '08:30', 'A037': '08:03', 'A048': '09:21'}\norder = ░(tickets, key=tickets.get)\nname = ░[0]\ntime = ░[name]\n░", "Первая заявка · A037 · 08:03",
                [new("lookup = sorted(tickets)", "sorted"), new("chronology = order", "order"),
                 new("arrival = tickets", "tickets"), new("print(f'Первая заявка · {name} · {time}')")],
                ["team = 'поддержка'", "priority = 2", "queue = 1"]),
            new("Предел хранилища", "Перенесите расчёт остатка места для новой выгрузки.",
                new("score", "ЛИМИТ ХРАНИЛИЩА", "Нужно проверить свободное место", "Размеры папок внесены", "Занятое место подсчитано", "Свободное место найдено"),
                "limit = 90\n░\nused = ░\nrest = ░\n░", "Занято: 85 ГБ · свободно: 5 ГБ",
                [new("folders = [25, 30, 30]"), new("storage = sum(folders)", "sum(folders)"),
                 new("available = limit - used", "limit - used"),
                 new("print(f'Занято: {used} ГБ · свободно: {rest} ГБ')")],
                ["drives = 3", "compression = 1", "folder = 'reports'"]),
        ],
    ];

    // Draw without replacement at each difficulty. On an immediate replay,
    // even the boundary between two shuffled decks must offer a new project.
    private readonly Project[][] decks = Array.ConvertAll(Levels, items => (Project[])items.Clone());
    private readonly int[] positions = new int[Levels.Length];

    internal AssemblyScript[] Deal()
    {
        var scripts = new AssemblyScript[decks.Length];
        for (int level = 0; level < decks.Length; level++)
        {
            Project[] deck = decks[level];
            if (positions[level] % deck.Length == 0)
            {
                var last = positions[level] == 0 ? null : deck[^1];
                random.Shuffle(deck);
                if (deck.Length > 1 && deck[0] == last)
                    (deck[0], deck[1]) = (deck[1], deck[0]);
                positions[level] = 0;
            }
            scripts[level] = Build(deck[positions[level]++], random);
        }
        return scripts;
    }

    private static AssemblyScript Build(Project project, Random random)
    {
        int[] order = [0, 1, 2, 3];
        random.Shuffle(order);
        if (order is [0, 1, 2, 3])
            (order[0], order[1]) = (order[1], order[0]);

        string[] distractors = (string[])project.Distractors.Clone();
        random.Shuffle(distractors);

        var source = new StringBuilder();
        var pieces = new AssemblyPiece[order.Length];
        for (int position = 0; position < order.Length; position++)
        {
            if (position > 0)
                source.Append(distractors[position - 1]).Append('\n');

            int target = order[position];
            Snippet snippet = project.Targets[target];
            int offset = snippet.Code.IndexOf(snippet.Selection, StringComparison.Ordinal);
            pieces[target] = new AssemblyPiece(source.Length + offset, snippet.Selection.Length);
            source.Append(snippet.Code).Append('\n');
        }

        return new AssemblyScript(project.Title, project.Objective, source.ToString(), project.Template.ReplaceLineEndings("\n") + "\n",
                                  project.Output, pieces, project.Preview);
    }
}
