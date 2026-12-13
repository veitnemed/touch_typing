using System;

namespace TouchTypingStudio;

// Project diagnostics retain their own offsets. Either can be fixed first,
// so inserting a separator only shifts the marks that follow it.
internal sealed class DiagnosticProject : EditorProject
{
    internal sealed record Repair(string Title, string File, string Objective, string Code,
                                  string First, string Progress, string Second, string Result, bool ResumeBetweenProblems = false);

    internal static readonly Repair[] Bank =
    [
        new("Опись расходников", "stock", "Восстановите разделители между названиями и количеством.",
            "def line(label, count):\n    return f'{label} · {count} шт.'\n\n" +
            "paper = line('Бумага'░ 25)\nlabels = line('Этикетки'░ 90)\n\nprint(paper, labels, sep=' / ')\n",
            "Бумага · ошибка в строке", "Бумага · 25 шт.", "Этикетки · ошибка в строке", "Бумага · 25 шт. / Этикетки · 90 шт."),
        new("Два расхода", "expenses", "Исправьте список сумм, чтобы отчёт снова считался.",
            "checks = [240░ 360,\n          220░ 180]\n\nprint(f'Расходы: {sum(checks)} ₽')\n",
            "Первые два чека · нужен разделитель", "Первая пара расходов исправлена", "Последние два чека · нужен разделитель", "Расходы: 1000 ₽"),
        new("Параметры архива", "backup", "Восстановите разделители в настройках копирования.",
            "options = {\n    'hour': 2░\n    'retention': 14░\n    'compress': True,\n}\n" +
            "\nprint(f\"Копия в {options['hour']:02d}:00 · {options['retention']} дней хранения\")\n",
            "Время копии · пропущен разделитель", "Время копии исправлено", "Срок хранения · пропущен разделитель", "Копия в 02:00 · 14 дней хранения", ResumeBetweenProblems: true),
        new("Окно приёма", "schedule", "Отделите начало дежурства от конца в обоих графиках.",
            "weekday = (9░ 18)\nweekend = (10░ 14)\n\nprint(f'Будни: {weekday[0]}–{weekday[1]} · Сб: {weekend[0]}–{weekend[1]}')\n",
            "Будни · часы слиплись", "График будней исправлен", "Суббота · часы слиплись", "Будни: 9–18 · Сб: 10–14"),
        new("Шапка CSV", "header", "Исправьте разделители колонок в двух строках выгрузки.",
            "field = 'заказ'\norder = 'A104'\nheader = ['дата'░ field, 'количество']\nrow = ['12.05', order░ '3']\n" +
            "\nprint(','.join(header))\nprint(','.join(row))\n",
            "Шапка · два поля слились", "Поля шапки разделены", "Строка заказа · два поля слились", "дата,заказ,количество\n12.05,A104,3", ResumeBetweenProblems: true),
        new("Доставка за смену", "freight", "Исправьте параметры вызовов для двух маршрутов.",
            "def planned(city, *, stops):\n    return f'{city}: {stops} ост.'\n\n" +
            "south = planned('Тула'░ stops=6)\nnorth = planned('Углич'░ stops=3)\nprint(south, north, sep=' · ')\n",
            "Тула · вызов с ошибкой", "Тула: 6 ост.", "Углич · вызов с ошибкой", "Тула: 6 ост. · Углич: 3 ост."),
        new("Замеры температуры", "sensor", "Разделите показания по дням, чтобы получить два набора замеров.",
            "today = [18, 19, 20]\nyesterday = [21, 20░ 22]\nreadings = (today░ yesterday)\n\n" +
            "print(f'Сегодня: {max(readings[0])} °C · вчера: {max(readings[1])} °C')\n",
            "Вчера · ошибка между замерами", "Вчерашние замеры разделены", "Дни · ошибка между наборами", "Сегодня: 20 °C · вчера: 22 °C", ResumeBetweenProblems: true),
        new("Цены и скидки", "pricing", "Отделите цену от скидки в обеих позициях.",
            "items = {'папки': (120░ 30), 'ручки': (50░ 5)}\n\n" +
            "print(' / '.join(f'{name}: {cost - discount} ₽' for name, (cost, discount) in items.items()))\n",
            "Папки · значения не разделены", "папки: 90 ₽", "Ручки · значения не разделены", "папки: 90 ₽ / ручки: 45 ₽"),
        new("Метки в календаре", "calendar", "Разделите дату, время и название для импорта в календарь.",
            "day = '12.05'\nstart = '14:30'\nentry = (day░ start░ 'Встреча с поставщиком')\n\nprint(' · '.join(entry))\n",
            "Дата и время слились", "Дата отделена от времени", "Время и название слились", "12.05 · 14:30 · Встреча с поставщиком", ResumeBetweenProblems: true),
        new("Версия сборки", "version", "Исправьте компоненты номера версии в настройках.",
            "version = (3░ 8░ 2)\n\nprint('Сборка ' + '.'.join(map(str, version)))\n",
            "Версия · не хватает первого разделителя", "Основной номер отделён", "Версия · не хватает второго разделителя", "Сборка 3.8.2")
    ];

    private readonly Repair repair;
    private readonly int[] gaps;
    private readonly bool[] fixedGap = new bool[2];
    private int marked;
    private bool Searching => Solved % 2 == 0;

    internal DiagnosticProject(Repair item) : base(item.Title, item.Objective)
    {
        repair = item;
        gaps = [item.Code.IndexOf('░'), item.Code.LastIndexOf('░') - 1];
        Files = [new(item.File + ".py", item.Code.Replace("░", "", StringComparison.Ordinal))];
        if (item.ResumeBetweenProblems) Current.Place(gaps[0] + 1);
    }

    internal override string Task => Searching ? "Перейдите к следующей ошибке" :
        "Вставьте запятую в отмеченное место";
    internal override string Guidance() => Searching ? "F8 — к следующей проблеме · Shift+F8 — к предыдущей" :
        "Запятая на месте курсора. EN — справа от M, RU — Shift + клавиша с точкой.";
    internal override ProjectArtifact Artifact => Preview("receipt", "ПРОВЕРКА ФАЙЛА",
        Current.Caret > gaps[0] && Current.Caret < gaps[1] ? "Курсор между двумя ошибками" : "В файле две ошибки",
        Problem, Progress, Problem);
    internal override string Output => repair.Result;
    private string Problem => marked == 0 ? repair.First : repair.Second;
    private string Progress => fixedGap[0] ? repair.Progress : "Пропуск дальше по тексту исправлен";

    internal void MatchPreviewStart(DiagnosticProject live)
    {
        if (live.Solved == 0) Current.Place(live.Current.Caret);
        else
        {
            int first = live.fixedGap[0] ? 0 : live.fixedGap[1] ? 1 : live.marked;
            Current.Place(first == 0 ? 0 : gaps[0]);
        }
    }

    internal override EditorAction Press(EditorKey key)
    {
        if (key.Motion)
        {
            if (Searching && !key.Alt) Current.Move(key.Key, key.Ctrl, key.Shift);
            return default;
        }
        if (key.Key == "F8" && (key.Ctrl || key.Alt || !Searching)) return default;
        if (Searching)
        {
            if (key.Key != "F8")
                return Miss("F8", "К ошибке", "Используйте переход к следующей или предыдущей проблеме.");
            // F8 and Shift+F8 wrap if the caret has no problem ahead or behind.
            if (fixedGap[0]) marked = 1;
            else if (fixedGap[1]) marked = 0;
            else if (key.Shift) marked = Current.Caret > gaps[0] && Current.Caret <= gaps[1] ? 0 : 1;
            else marked = Current.Caret >= gaps[0] && Current.Caret < gaps[1] ? 1 : 0;
            int point = gaps[marked];
            int line = Current.Text.AsSpan(0, point).Count('\n') + 1;
            Current.Place(point);
            Current.Mark(point, point + 1);
            return Credit(key.Shift ? "Shift + F8" : "F8", "К ошибке", $"Строка {line} · {Problem}");
        }
        if (key.Printable != ',')
            return Miss(",", "Вставить запятую", "Курсор уже у ошибки. Вставьте запятую в отмеченное место.");
        int caret = Current.Caret;
        Current.Mark(caret, caret);
        Current.Insert(",");
        Current.Mark(-1, -1);
        fixedGap[marked] = true;
        if (gaps[1 - marked] > caret) gaps[1 - marked]++;
        return Credit(",", "Вставить запятую", Solved == 3 ? Output : Progress);
    }
}
