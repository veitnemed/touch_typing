using System;
using System.Linq;

namespace TouchTypingStudio;

// Independent of lesson excerpts. Each paragraph has a fixed role in the story.
internal static class DocumentExams
{
    internal static readonly TypingExam[] Catalog =
    [
        new("exam:ru-story", "RU", 1, "Рассказ", "Перепечатайте четыре абзаца. На границе абзацев нажимайте Enter.", 0, 110, 8, 1000, ExamMaterial.Story),
        new("exam:ru-log", "RU", 2, "Журнал выдачи", "Сохраните даты, разделители и переносы строк.", 0, 90, 3, 350, ExamMaterial.Log),
        new("exam:mixed-report", "RU+EN", 3, "Две раскладки", "Перепечатайте отчёт. Имена файлов набирайте в английской раскладке.", 0, 85, 5, 600, ExamMaterial.MixedReport),
        new("exam:en-story", "EN", 1, "Short story", "Перепечатайте четыре абзаца. На границе абзацев нажимайте Enter.", 0, 110, 8, 1000, ExamMaterial.Story),
        new("exam:en-log", "EN", 2, "Equipment log", "Сохраните даты, разделители и переносы строк.", 0, 90, 3, 350, ExamMaterial.Log),
        new("exam:python-file", "EN", 3, "Программа на Python", "Наберите программу целиком. Каждый уровень отступа вводите четырьмя пробелами.", 0, 65, 4, 350, ExamMaterial.PythonFile)
    ];

    internal static string Draw(ExamMaterial material, bool ru, Random r)
    {
        string Pick(params string[] options) => options[r.Next(options.Length)];
        if (material == ExamMaterial.Story)
        {
            string who = ru ? Pick("Вера", "Нина", "Лена", "Алина", "Лиза", "Маша") :
                              Pick("Jane", "Helen", "Nora", "Lisa", "Mary", "Ruth");
            string day = ru ? Pick("В субботу", "В среду", "В пятницу", "Во вторник") :
                              Pick("On Monday", "On Sunday", "On Friday", "On Tuesday");
            string place = ru ? Pick("почты", "башни", "пристани", "библиотеки", "школы") :
                                Pick("the pier", "the mill", "the school", "the library", "the station");
            string clue = ru ? Pick("полосатый зонт", "красный платок", "белый фартук", "синий пиджак") :
                               Pick("a striped scarf", "a red coat", "a straw hat", "a blue scarf");
            return ru ? string.Join("\n",
                $"{day} {who} помогала разбирать старые снимки для выставки. {Pick("На обороте почти каждой фотографии стояла дата, а под ней кто-то аккуратно вывел имена всех, кто попал в кадр.", "На старых конвертах ещё можно было разобрать имена и даты. Для каждого снимка уже приготовили карточку.")} Только один снимок был совсем без подписи. На нём мальчик держал за руль новенький велосипед.",
                $"За спиной у мальчика виднелись три ступеньки и край широкой двери. Такие же ступени были у {place}, но дверь там давно заменили. Как узнать, тот ли это дом? {who} взяла снимок с собой и вышла на улицу. До открытия выставки оставался всего один день. Она решила обойти весь квартал, пока на улице ещё светло.",
                $"На углу она встретила соседа. Он долго разглядывал снимок, потом указал пальцем на {clue} у самого края кадра. Там стояла его старшая сестра. Она научила его ездить на велосипеде и однажды даже дала ему свой на целый день. Вот только фотографироваться он тогда не любил.",
                $"Вечером сосед принёс ещё один снимок. От двери до края тротуара тянулась длинная тень, а у стены стоял тот же велосипед. Теперь мальчик смеялся и смотрел прямо в объектив. {who} положила снимки рядом. {Pick("Подпись к ним сосед вызвался написать сам.", "Теперь к выставке оставалось только узнать имя фотографа.", "Утром у этих двух снимков собралась целая очередь.")}")
            : string.Join("\n",
                $"{day} {who} helped sort a box of old photographs for a small exhibition. {Pick("On the back of each print someone had written a date and the names of the people in the picture.", "The prints came in envelopes marked with dates and names. Each picture needed a short caption.")} Only one print had no notes at all. It showed a boy holding a brand new bicycle by the handlebars.",
                $"Behind the boy were three stone steps and the edge of a wide door. The steps looked just like the ones at {place}, but the door there had been replaced years ago. How could she tell if it was the same building? {who} took the print with her and went outside.",
                $"At the corner she met her neighbour. He studied the picture for a while and pointed to {clue} at the very edge of the frame. That was his older sister. She had taught him to ride and had even lent him her bicycle for a whole day. He hated having his picture taken back then.",
                $"That evening he brought over another print. A long shadow stretched from the door to the pavement. The same bicycle stood against the wall. This time the boy was laughing and looking straight at the camera. {who} put the two prints together. {Pick("Her neighbour offered to write the caption himself.", "By noon a small crowd had gathered around the two pictures.", "Only the name of the photographer was still missing.")}");
        }
        if (material == ExamMaterial.Log)
        {
            string[] goods = ru ? ["фонарь", "палатка", "рюкзак", "чайник", "компас", "верёвка", "коврик", "топорик"] :
                                  ["lantern", "compass", "kettle", "jacket", "helmet", "camera", "basket", "saddle"];
            r.Shuffle(goods);
            int month = r.Next(1, 13), serial = r.Next(120, 880);
            return string.Join("\n", goods.Select((name, i) =>
                $"{i+10:00}.{month:00}.2026 / {r.Next(9,19):00}:{r.Next(60):00} / {serial+i}-{r.Next(10,100)} / {name} / {r.Next(1,9)} {(ru ? "шт." : "pcs")}"));
        }
        if (material == ExamMaterial.MixedReport)
        {
            string[] paths = ["garden", "forest", "island", "street", "bridge", "market", "square"];
            r.Shuffle(paths);
            return string.Join("\n", paths.Select((path, i) =>
                $"Снимок {i+1}. Файл {path}_{r.Next(100,999)}.jpg готов к печати. Размер {r.Next(20,35)} на {r.Next(40,55)} см. Копий для выставки: {r.Next(1,6)}."));
        }
        if (material != ExamMaterial.PythonFile) throw new ArgumentException("Неизвестный документ.");
        string unit = Pick("books", "packs", "boxes", "cards", "seats");
        string owner = Pick("team", "group", "shop", "club");
        string[] names = ["North", "South", "East", "West"];
        r.Shuffle(names);
        string rows = string.Join(",\n", names.Select(name => $"    (\"{name}\", {r.Next(10,99)})"));
        return $$"""
            def select_{{unit}}(entries, minimum):
                selected = []
                for {{owner}}, count in entries:
                    if count >= minimum:
                        selected.append(({{owner}}, count))
                return sorted(selected, key=lambda pair: pair[0])

            records = [
            {{rows}}
            ]

            for name, amount in select_{{unit}}(records, {{r.Next(30,70)}}):
                print(f"{name}: {amount}")
            """;
    }
}
