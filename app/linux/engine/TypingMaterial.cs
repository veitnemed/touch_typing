using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal static class TypingMaterial
{
    private static string Pick(Random r, params string[] choices) => choices[r.Next(choices.Length)];

    internal static string ExamNote(Random r, string lang)
    {
        var scene = TypingPassageTheme.Any(r);
        var action = scene.Instructions(r);
        string name = TypingPassageTheme.Name(r, lang != "EN"), time = TypingPassageTheme.Clock(r), date = TypingPassageTheme.Date(r);
        int id = r.Next(101, 990), copies = r.Next(2, 9);
        string file = scene.Folder + "/" + Pick(r, "notes", "schedule", "summary", "checklist") + id + ".txt";
        string mark = Pick(r, "Ready", "Checked", "Approved", "Complete");
        string contact = Pick(r, "editor", "team", "desk", "office", "studio") + "@example.test";
        if (lang == "RU+EN")
            return r.Next(3) switch {
                0 => $"{name}, {action[0]} {action[3]}. Открой {file} и поставь отметку {mark}.\nВстреча в {time}. Напиши на {contact}, когда всё будет готово.",
                1 => $"В письме от {contact} лежит план на {date}. В разделе Notes есть строка про {scene.Topic(false)}.\n{name}, {action[0]} и смени статус на {mark}.",
                _ => $"Пометка {mark} относится к файлу {file}. До {time} нужно успеть {action[2]}.\nКогда закончишь, отправь короткий ответ: Ready for review."
            };
        if (lang == "RU")
        {
            if (r.Next(2) == 0)
                return $"К встрече на {date} нужно {action[2]}. {name}, проверь список в папке \"{scene.Topic(true)}\".\n" +
                    $"Копии ({copies} шт.) пригодятся к {time}. Номер заявки для архива: №{id}.";
            return $"{name}, {action[0]} {action[3]}. В папке есть план на {date} и заявка №{id}.\n" +
                $"До {time} добавь пометку в {Pick(r, "отчёт", "список", "архив")}_{id} и передай копии ({copies} шт.).";
        }
        if (r.Next(2) == 0)
            return $"The {scene.Topic(false)} meeting is on {date.Replace('.', '/')} at {time}. Please {action[1]} before then.\n" +
                $"File {file} under request #{id}. Send {copies} copies to {contact} and mark the request {mark}.";
        return $"{name}, {action[1]} {action[4]}. The plan for {date.Replace('.', '/')} is in {file}.\n" +
            $"Mark request #{id} as {mark} and send {copies} copies to {contact} by {time}.";
    }

    private const string RussianNumberLabels =
        "адрес ангар анкета архив абонемент багаж билет блокнот борт вагон ведомость ваучер вкладка выпуск выставка " +
        "глава группа депозит доклад журнал завод заказ запись заявка зал жетон зона каталог кабинет карточка касса " +
        "класс ключ код коллекция команда комплект конверт коридор маршрут место номер накладная номерок образец " +
        "объект окно отдел отчёт пачка папка пароль партия план полка подпись посылка проход пункт рейс ряд " +
        "секция сектор серия склад смета справка стол страница счёт табло товар том точка фактура файл фишка " +
        "чек шкаф шифр экран экспонат этаж этап ящик";

    private const string EnglishNumberLabels =
        "address aisle album annex archive asset batch berth bill binder bin block board boat book booth box bundle " +
        "cabin cabinet card cart case catalog channel chart check class clip code copy counter crate deck depot desk " +
        "directory display dock drawer edition entry exhibit export file flight folder frame gallery gate group hall " +
        "index invoice issue item key kit label lane ledger level locker lot map memo module note office order pack " +
        "page panel parcel pass patch permit phase plan plot port print record report request room route row sample " +
        "section seat service shelf shipment slip slot stage station stock store suite table tag task ticket track train " +
        "tray unit vault vehicle volume voucher waypoint window zone";

    internal static IEnumerable<string> NumberLabels(string lang, Random random) =>
        TypingWordBank.Deal((lang == "RU" ? RussianNumberLabels : EnglishNumberLabels).Split(' '), random);

    internal static string NumberPhrase(Random r, string lang, int level, string label)
    {
        bool ru = lang == "RU";
        int n = r.Next(1, level == 0 ? 30 : level == 1 ? 300 : 10000);
        if (level == 0) return label + " " + n;
        return r.Next(3) switch {
            0 => label + " " + n + (ru ? " в " : " at ") + TypingPassageTheme.Clock(r),
            1 => label + " " + n + (ru ? " от " : " on ") + TypingPassageTheme.Date(r),
            _ => label + " " + n + (ru ? " номер " : " no ") + r.Next(10, 99)
        };
    }

    internal static Func<Random, string> WeakWord(string sequence, string[] words, bool ru)
    {
        var matches = words.Where(w => w.Contains(sequence, StringComparison.OrdinalIgnoreCase)).ToArray();
        return r => string.Join(" ", Enumerable.Range(0, 8).Select(i => {
            if (matches.Length > 0 && i % 4 == 3) return words[r.Next(words.Length)];
            if (matches.Length > 0 && i % 3 != 0)
                return matches[r.Next(matches.Length)].Replace(sequence, sequence, StringComparison.OrdinalIgnoreCase);
            if (matches.Length > 0 || i % 2 == 0) return sequence;
            string anchors = ru ? "аволдж" : "asdfjkl";
            return anchors[r.Next(anchors.Length)] + sequence + anchors[r.Next(anchors.Length)];
        }).Select(word => word[..1] + word[1..].ToLowerInvariant()));
    }
}
