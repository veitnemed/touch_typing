namespace TouchTypingStudio;

internal sealed partial class DiagnosticProject
{
    internal sealed record RepairFile(string Name, string Label, string Template, string SummaryKey,
                                      string Message, string Damage = "")
    {
        internal int Slot => Template.IndexOf('░');
        internal char Sign => Template[Slot + 1];
    }
    internal sealed record Repair(string Title, string Objective, RepairFile First, RepairFile Second);

    private static RepairFile Comma(string file, string label, string body, string key) =>
        new(file, label, body.Replace("░,\n  ", "░, ", System.StringComparison.Ordinal), key, "Ожидается запятая");

    private static RepairFile Colon(string file, string label, string body, string key) =>
        new(file, label, body, key, "После имени поля ожидается двоеточие");

    private static RepairFile Bracket(string file, string label, string body, string key) =>
        new(file, label, body, key, "Ожидается закрывающая скобка массива", ")");

    internal static readonly Repair[] Bank =
    [
        new("Опись расходников", "На выдаче не открываются две описи. Восстановите обе.",
            Comma("paper.json", "Пачки бумаги", "{\n  \"shelf\": \"A3\",\n  \"paper\": 25░,\n  \"unit\": \"ream\",\n  \"size\": \"A4\"\n}\n", "paper"),
            Colon("labels.json", "Этикетки, шт.", "{\n  \"shelf\": \"B1\",\n  \"labels\"░: 90,\n  \"size_mm\": [52, 29],\n  \"adhesive\": \"removable\"\n}\n", "labels")),
        new("График приёма", "Подготовьте часы приёма на будни и субботу.",
            Comma("weekday.json", "Будни", "{\n  \"desk\": \"west\",\n  \"days\": [\"Mon\", \"Tue\", \"Wed\", \"Thu\", \"Fri\"],\n  \"hours\": [9░, 18],\n  \"break\": [13, 14]\n}\n", "hours"),
            Bracket("weekend.json", "Суббота", "{\n  \"desk\": \"east\",\n  \"days\": [\"Sat\"],\n  \"hours\": [10, 14░],\n  \"by_appointment\": true\n}\n", "hours")),
        new("Параметры архива", "Ночное копирование остановилось. Исправьте файлы расписания и хранения.",
            Colon("schedule.json", "Копия", "{\n  \"source\": \"documents\",\n  \"time\"░: \"02:00\",\n  \"weekdays_only\": false,\n  \"compress\": true\n}\n", "time"),
            Comma("retention.json", "Хранение, дней", "{\n  \"group\": \"documents\",\n  \"days\": 14░,\n  \"copies\": 2,\n  \"keep_monthly\": 6\n}\n", "days")),
        new("Доставка за смену", "Проверьте настройки двух маршрутов перед передачей диспетчеру.",
            Bracket("north.json", "Север, остановки", "{\n  \"depot\": \"Углич\",\n  \"departure\": \"08:40\",\n  \"stops\": [2, 4, 7░],\n  \"van\": \"А-12\"\n}\n", "stops"),
            Comma("south.json", "Юг, остановки", "{\n  \"depot\": \"Тула\"░,\n  \"departure\": \"09:15\",\n  \"stops\": [1, 3, 5],\n  \"van\": \"Б-04\"\n}\n", "stops")),
        new("Приём заявок", "Восстановите лимит записи и адрес стойки приёма.",
            Comma("capacity.json", "Мест в очереди", "{\n  \"session\": \"fri-am\",\n  \"limit\": 36░,\n  \"waiting\": true,\n  \"reserve\": 4\n}\n", "limit"),
            Colon("queue.json", "Очередь", "{\n  \"session\": \"fri-am\",\n  \"enabled\": true,\n  \"desk\"░: \"Северный вход\",\n  \"opens\": \"08:45\"\n}\n", "desk")),
        new("Замеры температуры", "Верните в сводку утренние и вечерние замеры со станции № 5.",
            Bracket("morning.json", "Утро, °C", "{\n  \"station\": 5,\n  \"start\": \"06:00\",\n  \"interval_min\": 60,\n  \"readings\": [18, 19, 20░]\n}\n", "readings"),
            Comma("evening.json", "Вечер, °C", "{\n  \"station\": 5,\n  \"start\": \"18:00\",\n  \"interval_min\": 60,\n  \"readings\": [21░, 20, 22]\n}\n", "readings")),
        new("Метки в календаре", "Проверьте время встречи и резервный интервал перед импортом в календарь.",
            Colon("event.json", "Начало", "{\n  \"room\": 12,\n  \"name\": \"Встреча с поставщиком\",\n  \"start\"░: \"14:30\",\n  \"minutes\": 20\n}\n", "start"),
            Bracket("reserve.json", "Запасное окно", "{\n  \"room\": 12,\n  \"hours\": [\"15:00\", \"15:20\"░],\n  \"priority\": \"low\"\n}\n", "hours")),
        new("Таблички в зале", "К печати идут два макета. Исправьте настройки и сохраните тираж.",
            Colon("entrance.json", "Вход, копий", "{\n  \"file\": \"welcome.pdf\",\n  \"format\": \"A3\",\n  \"copies\"░: 4,\n  \"color\": true\n}\n", "copies"),
            Comma("hall.json", "Зал, копий", "{\n  \"file\": \"programme.pdf\",\n  \"copies\": 6░,\n  \"format\": \"A4\",\n  \"sides\": 2\n}\n", "copies")),
        new("Резерв проектора", "Восстановите список входов проектора и запасных залов.",
            Comma("inputs.json", "Входы", "{\n  \"room\": \"Галерея\",\n  \"ports\": [\"HDMI\"░, \"USB-C\"],\n  \"audio\": \"line out\"\n}\n", "ports"),
            Bracket("rooms.json", "Резервные залы", "{\n  \"floor\": 2,\n  \"rooms\": [12, 14░],\n  \"available_from\": \"18:00\",\n  \"ports\": [\"HDMI\"]\n}\n", "rooms")),
        new("План рассылки", "К субботнему выпуску нужны получатели и время отправки.",
            Bracket("audience.json", "Получатели", "{\n  \"issue\": 3,\n  \"groups\": [\"редакция\", \"архив\"░],\n  \"include_drafts\": false\n}\n", "groups"),
            Colon("release.json", "Выпуск", "{\n  \"issue\": 3,\n  \"subject\": \"Субботняя программа\",\n  \"time\"░: \"16:00\",\n  \"draft\": false\n}\n", "time"))
    ];
}
