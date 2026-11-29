using System;
using System.Globalization;
using System.Linq;

namespace TouchTypingStudio;

internal static class TypingMaterial
{
    private static string Pick(Random r, params string[] choices) => choices[r.Next(choices.Length)];

    internal static string Exam(Random r, int stage, string lang)
    {
        bool ru = lang == "RU";
        var scene = TypingPassageTheme.Any(r);
        var name = TypingPassageTheme.Name(r, ru);
        switch (stage)
        {
            case 1:
                string alphabet = ru ? "абвгдеёжзийклмнопрстуфхцчшщъыьэюя" : "abcdefghijklmnopqrstuvwxyz";
                var letters = (alphabet + alphabet + alphabet).ToCharArray();
                r.Shuffle(letters);
                return string.Join(" ", letters.Chunk(3).Select(chars => new string(chars)));
            case 2:
                var topics = TypingPassageTheme.All.ToArray();
                r.Shuffle(topics);
                return string.Join(" ", topics.Take(4).Select((topic, i) => {
                    var a = topic.Instructions(r);
                    string person = TypingPassageTheme.Name(r, ru);
                    return i switch {
                        0 => person + (ru ? " предлагает " + a[2] : " offers to " + a[1]),
                        1 => person + (ru ? " поможет " + a[2] : " can help to " + a[1]),
                        2 => person + (ru ? " успеет " + a[2] : " has time to " + a[1]),
                        _ => person + (ru ? " хочет " + a[2] : " wants to " + a[1])
                    };
                }));
            case 3:
                var action = scene.Instructions(r);
                string when = action[ru ? 3 : 4], what = action[ru ? 0 : 1];
                return r.Next(3) switch {
                    0 => ru ? $"Успеем до встречи? {name} отвечает: \"Да, конечно!\" Тогда {what} {when}." :
                        $"Will we finish in time? {name} says, \"Yes, there's time!\" Please {what} {when}.",
                    1 => ru ? $"{name}, вот что меня попросили передать: \"{TypingPassageTheme.Capital(what)} {when}!\" Поможешь?" :
                        $"{name}, here's the message: \"Please {what} {when}!\" Can you help?",
                    _ => ru ? $"О чём мы договорились? {name} напишет: \"{TypingPassageTheme.Capital(what)}, пожалуйста!\" Жду ответа." :
                        $"What's the plan? {name} will write, \"Please {what}!\" I'll wait for a reply."
                };
            case 4:
                string date = TypingPassageTheme.Date(r), clock = TypingPassageTheme.Clock(r);
                int platform = r.Next(1, 20), reservation = r.Next(101, 999), room = r.Next(10, 120);
                return r.Next(3) switch {
                    0 => ru ? $"{name}, бронь {reservation} на {date} подтверждена. Встреча у платформы {platform} в {clock}, затем в зал {room}." :
                        $"{name}, booking {reservation} for {date.Replace('.', '/')} is confirmed. Meet at platform {platform} at {clock}, then go to room {room}.",
                    1 => ru ? $"В накладной {reservation} указано {room} мест. Партию заберут {date} в {clock} со склада {platform}." :
                        $"Invoice {reservation} lists {room} packages. Collect them on {date.Replace('.', '/')} at {clock} from depot {platform}.",
                    _ => ru ? $"На {date} в группе {room} записано {platform} человек. Начало в {clock}. Код для входа: {reservation}." :
                        $"Group {room} has {platform} guests on {date.Replace('.', '/')}. Start at {clock}. Use entry code {reservation}."
                };
            case 5:
                int units = r.Next(3, 15), price = r.Next(4, 28), discount = r.Next(1, 10) * 5;
                string id = r.Next(120, 900).ToString(CultureInfo.InvariantCulture);
                if (r.Next(2) == 0)
                    return ru ? $"Открой запись №{id}: {scene.Topic(true)}. Заполни поле (итог) = {units}*{price}. В графе (резерв) укажи +{discount}%." :
                        $"Open [{scene.Folder}_{id}]. Set total = {units}*{price} and add +{discount}% for reserve. Send the form to desk@example.test.";
                return ru ? $"Заказ №{id} ({scene.Topic(true)}): {units}*{price}={units * price}. Скидка {discount}%. Метка: {Pick(r, "заказ", "чек", "счёт")}_{id}." :
                    $"Order #{id} ({scene.Topic(false)}): {units}*{price}=\u0024{units * price}. Save {discount}%. Send [{scene.Folder}_{id}] to {Pick(r, "team", "desk", "accounts")}@example.test.";
            default:
                return Note(r, lang);
        }
    }

    private static string Note(Random r, string lang)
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

    internal static string NumberPhrase(Random r, string lang, int level)
    {
        bool ru = lang == "RU";
        int n = r.Next(1, level == 0 ? 30 : level == 1 ? 300 : 10000);
        string label = ru ? Pick(r, "заказ", "вагон", "рейс", "этап", "билет", "сектор", "стол", "кабинет", "ящик", "ряд",
            "полка", "путь", "класс", "запись", "страница", "ключ", "склад", "участок", "группа", "маршрут") :
            Pick(r, "order", "car", "flight", "stage", "ticket", "zone", "desk", "room", "box", "row",
                "shelf", "track", "class", "entry", "page", "key", "depot", "plot", "group", "route");
        if (level == 0) return label + " " + n;
        return r.Next(3) switch {
            0 => (ru ? "рейс " : "flight ") + n + (ru ? " в " : " at ") + TypingPassageTheme.Clock(r),
            1 => label + " " + n + (ru ? " от " : " on ") + TypingPassageTheme.Date(r),
            _ => (ru ? "заявка " : "request ") + n + (ru ? " заказ " : " order ") + r.Next(10, 99)
        };
    }

    internal static string Project(Random r, int level)
    {
        var scene = TypingPassageTheme.Any(r);
        string title = TypingPassageTheme.Capital(scene.Instructions(r)[1]);
        string other = TypingPassageTheme.Capital(TypingPassageTheme.Any(r).Instructions(r)[1]) + " tomorrow";
        return level switch {
            0 => $"from tasks import add_task, mark_done\n\n{scene.Folder} = []\nfirst = add_task({scene.Folder}, \"{title}\")\nadd_task({scene.Folder}, \"{other}\")\nmark_done(first)",
            1 => Pick(r,
                $"def pending_{scene.Folder}(tasks):\n    return [task[\"title\"] for task in tasks if not task[\"done\"]]\n\nsample = [{{\"title\": \"{title}\", \"done\": False}}]\nprint(pending_{scene.Folder}(sample))",
                $"from pathlib import Path\n\nnotes = [\"{title}\", \"{other}\"]\npath = Path(\"{scene.Folder}_{r.Next(1, 99)}.txt\")\npath.write_text(\"\\n\".join(notes), encoding=\"utf-8\")"),
            _ => $"from tasks import add_task, find_task, mark_done\n\ndef test_{scene.Folder}():\n    tasks = []\n    item = add_task(tasks, \"{title}\")\n    mark_done(item)\n    assert find_task(tasks, \"{title}\")[\"done\"]\n    assert find_task(tasks, \"{other}\") is None"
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
        }));
    }
}
