using System;

namespace TouchTypingStudio;

// A position is stored for each reported separator. Fixing the first one
// restores the original offset of the second separator in the template.
internal sealed class DiagnosticProject : EditorProject
{
    internal sealed record Repair(string Title, string File, string Objective, string Code,
                                  string First, string Progress, string Second, string Result);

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
            "Время копии · пропущен разделитель", "Время копии исправлено", "Срок хранения · пропущен разделитель", "Копия в 02:00 · 14 дней хранения"),
        new("Окно приёма", "schedule", "Отделите начало дежурства от конца в обоих графиках.",
            "weekday = (9░ 18)\nweekend = (10░ 14)\n\nprint(f'Будни: {weekday[0]}–{weekday[1]} · Сб: {weekend[0]}–{weekend[1]}')\n",
            "Будни · часы слиплись", "График будней исправлен", "Суббота · часы слиплись", "Будни: 9–18 · Сб: 10–14"),
        new("Шапка CSV", "header", "Исправьте разделители колонок в двух строках выгрузки.",
            "field = 'заказ'\norder = 'A104'\nheader = ['дата'░ field, 'количество']\nrow = ['12.05', order░ '3']\n" +
            "\nprint(','.join(header))\nprint(','.join(row))\n",
            "Шапка · два поля слились", "Поля шапки разделены", "Строка заказа · два поля слились", "дата,заказ,количество\n12.05,A104,3"),
        new("Доставка за смену", "freight", "Исправьте параметры вызовов для двух маршрутов.",
            "def planned(city, *, stops):\n    return f'{city}: {stops} ост.'\n\n" +
            "south = planned('Тула'░ stops=6)\nnorth = planned('Углич'░ stops=3)\nprint(south, north, sep=' · ')\n",
            "Тула · вызов с ошибкой", "Тула: 6 ост.", "Углич · вызов с ошибкой", "Тула: 6 ост. · Углич: 3 ост."),
        new("Замеры температуры", "sensor", "Разделите показания по дням, чтобы получить два набора замеров.",
            "today = [18, 19, 20]\nyesterday = [21, 20░ 22]\nreadings = (today░ yesterday)\n\n" +
            "print(f'Сегодня: {max(readings[0])} °C · вчера: {max(readings[1])} °C')\n",
            "Вчера · ошибка между замерами", "Вчерашние замеры разделены", "Дни · ошибка между наборами", "Сегодня: 20 °C · вчера: 22 °C"),
        new("Цены и скидки", "pricing", "Отделите цену от скидки в обеих позициях.",
            "items = {'папки': (120░ 30), 'ручки': (50░ 5)}\n\n" +
            "print(' / '.join(f'{name}: {cost - discount} ₽' for name, (cost, discount) in items.items()))\n",
            "Папки · значения не разделены", "папки: 90 ₽", "Ручки · значения не разделены", "папки: 90 ₽ / ручки: 45 ₽"),
        new("Метки в календаре", "calendar", "Разделите дату, время и название для импорта в календарь.",
            "day = '12.05'\nstart = '14:30'\nentry = (day░ start░ 'Встреча с поставщиком')\n\nprint(' · '.join(entry))\n",
            "Дата и время слились", "Дата отделена от времени", "Время и название слились", "12.05 · 14:30 · Встреча с поставщиком"),
        new("Версия сборки", "version", "Исправьте компоненты номера версии в настройках.",
            "version = (3░ 8░ 2)\n\nprint('Сборка ' + '.'.join(map(str, version)))\n",
            "Версия · не хватает первого разделителя", "Основной номер отделён", "Версия · не хватает второго разделителя", "Сборка 3.8.2")
    ];

    private readonly Repair repair;
    private readonly int[] gaps;
    private bool Searching => Solved % 2 == 0;

    internal DiagnosticProject(Repair item) : base(item.Title, item.Objective)
    {
        repair = item;
        gaps = [item.Code.IndexOf('░'), item.Code.LastIndexOf('░')];
        Files = [new(item.File + ".py", item.Code.Replace("░", "", StringComparison.Ordinal))];
    }

    internal override string Task => Searching ? "Перейдите к следующей ошибке" :
        "Вставьте запятую между отмеченными значениями";
    internal override string Guidance() => Searching ? "F8 — перейти к следующей проблеме" :
        "Запятая на месте курсора. EN — справа от M, RU — Shift + клавиша с точкой.";
    internal override ProjectArtifact Artifact => Preview("receipt", "ПРОВЕРКА ФАЙЛА",
        "В файле две ошибки", repair.First, repair.Progress, repair.Second);
    internal override string Output => repair.Result;

    internal override EditorAction Press(EditorKey key)
    {
        // The exercise owns the marked caret. Navigation and modified F8 do
        // not submit either a diagnostic jump or an edit.
        if (key.Motion || key.Key == "F8" && !key.Bare) return default;
        if (Searching)
        {
            if (!(key.Bare && key.Key == "F8"))
                return Miss("F8", "К ошибке", "Используйте переход к следующей проблеме редактора.");
            int point = gaps[Solved / 2];
            int line = Current.Text.AsSpan(0, point).Count('\n') + 1;
            Current.Place(point);
            Current.Mark(point, point + 1);
            return Credit("F8", "К ошибке", $"Строка {line} · пропущена запятая");
        }
        if (key.Printable != ',')
            return Miss(",", "Вставить запятую", "Курсор уже у ошибки. Нужна запятая между соседними значениями.");
        Current.Mark(Current.Caret, Current.Caret);
        Current.Insert(",");
        Current.Mark(-1, -1);
        return Credit(",", "Вставить запятую", Solved == 3 ? Output : repair.Progress);
    }
}
