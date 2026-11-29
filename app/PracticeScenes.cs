using System;
using System.Globalization;
using System.Linq;

namespace TouchTypingStudio
{
    // Keep verbs with objects they can actually act on. Russian objects are
    // authored in the accusative, and each pair describes the same action.
    internal sealed class TypingPassageTheme
    {
        internal readonly string Folder;
        private readonly string[] verbs, objects;
        private readonly string[] eventName, circumstance, reason;

        private TypingPassageTheme(string folder, string topic, string when, string why, string actions, string things)
        {
            Folder = folder;
            eventName = topic.Split('/');
            circumstance = when.Split('/');
            reason = why.Split('/');
            verbs = actions.Split('|');
            objects = things.Split('|');
        }

        internal static readonly TypingPassageTheme[] All = {
            new TypingPassageTheme("library", "книжная выставка/book fair", "перед открытием/before the doors open",
                "читатели скоро придут/the first readers will be here soon",
                "найди/найти/find|отложи/отложить/set aside|принеси/принести/bring",
                "сборник рассказов/the book of stories|каталог новинок/the catalogue of new books|атлас звёздного неба/the star atlas|роман о море/the novel about the sea"),
            new TypingPassageTheme("trails", "поход к озеру/lakeside walk", "перед выходом/before we leave",
                "дальше связь пропадает/we lose the signal further along the trail",
                "проверь/проверить/check|возьми/взять/take|найди/найти/find",
                "карту троп/the trail map|запасной фонарь/the spare torch|походный компас/the hiking compass|схему перевала/the map of the pass"),
            new TypingPassageTheme("gallery", "открытие выставки/gallery opening", "после осмотра зала/after the gallery tour",
                "куратор ждёт эскизы/the curator is waiting for the sketches",
                "рассмотри/рассмотреть/examine|сфотографируй/сфотографировать/photograph|покажи/показать/show",
                "акварель с маяком/the watercolour of the lighthouse|морской пейзаж/the seascape|рисунок моста/the drawing of the bridge|портрет скрипача/the portrait of the violinist"),
            new TypingPassageTheme("studio", "репетиция хора/choir rehearsal", "после распевки/after the warmup",
                "до записи ещё есть время/we still have time before the recording",
                "сыграй/сыграть/play|повтори/повторить/repeat|запиши/записать/record",
                "первый аккорд/the first chord|тихое вступление/the quiet introduction|последнюю ноту/the last note|главную мелодию/the main melody"),
            new TypingPassageTheme("orchard", "урожай в саду/orchard harvest", "до обеда/before lunch",
                "скоро начнётся дождь/rain is on the way",
                "собери/собрать/gather|взвесь/взвесить/weigh|упакуй/упаковать/pack",
                "спелые яблоки/the ripe apples|жёлтые груши/the yellow pears|мелкие сливы/the small plums|позднюю вишню/the late cherries"),
            new TypingPassageTheme("bakery", "утро в пекарне/morning at the bakery", "после первой партии/after the first batch",
                "к полудню придут гости/the guests arrive at noon",
                "попробуй/попробовать/taste|нарежь/нарезать/slice|подай/подать/serve",
                "ржаной хлеб/the rye bread|яблочный пирог/the apple pie|медовую коврижку/the honey cake|лимонный кекс/the lemon loaf"),
            new TypingPassageTheme("station", "поездка на север/northbound trip", "до посадки/before boarding",
                "наш поезд отправится вовремя/our train will leave on time",
                "проверь/проверить/check|сохрани/сохранить/save|покажи/показать/show",
                "электронный билет/the electronic ticket|номер вагона/the carriage number|схему пересадки/the transfer map|новое расписание/the updated timetable"),
            new TypingPassageTheme("parcels", "отправка посылок/parcel dispatch", "перед отправкой/before dispatch",
                "курьер уже в пути/the courier is already on the way",
                "взвесь/взвесить/weigh|осмотри/осмотреть/inspect|подпиши/подписать/label",
                "большую коробку/the large box|плотный конверт/the padded envelope|маленькую посылку/the small parcel|длинный тубус/the long mailing tube"),
            new TypingPassageTheme("harbour", "выход в море/sailing day", "до отплытия/before we sail",
                "лодка уходит на рассвете/the boat sets out at dawn",
                "осмотри/осмотреть/inspect|принеси/принести/bring|найди/найти/find",
                "моток верёвки/the coil of rope|запасное весло/the spare oar|сигнальный фонарь/the signal lamp|спасательный жилет/the life jacket"),
            new TypingPassageTheme("workshop", "урок столярного дела/woodworking class", "перед уроком/before class",
                "ученики уже собрались/the students have arrived",
                "подготовь/подготовить/prepare|принеси/принести/bring|проверь/проверить/check",
                "деревянную рамку/the wooden frame|узкую доску/the narrow board|набор стамесок/the set of chisels|круглую заготовку/the circular blank"),
            new TypingPassageTheme("archive", "семейный архив/family archive", "после встречи/after the meeting",
                "оригиналы скоро вернут владельцу/the originals go back to the owner soon",
                "отсканируй/отсканировать/scan|сохрани/сохранить/save|скопируй/скопировать/copy",
                "старую открытку/the old postcard|письмо из деревни/the letter from the village|снимок вокзала/the station photograph|семейный портрет/the family portrait"),
            new TypingPassageTheme("festival", "городской фестиваль/town festival", "перед концертом/before the concert",
                "первые зрители уже у входа/the first visitors are already at the entrance",
                "распечатай/распечатать/print|раздай/раздать/hand out|подготовь/подготовить/prepare",
                "программу вечера/the evening programme|схему площадки/the site map|цветную афишу/the colour poster|список участников/the list of performers")
        };

        private static readonly string[] RuNames = "Анна Вера Илья Олег Даша Лев Ирина Марк Зоя Никита Ольга Павел".Split(' ');
        private static readonly string[] EnNames = "Nora Leo Maya Emma Sam Alex Ben Iris Alice Dan Robin Tess".Split(' ');
        internal static string Name(Random r, bool ru) { return Pick(r, ru ? RuNames : EnNames); }
        internal static TypingPassageTheme Any(Random r) { return All[r.Next(All.Length)]; }
        internal string Topic(bool ru) { return eventName[ru ? 0 : 1]; }
        private static T Pick<T>(Random r, T[] values) { return values[r.Next(values.Length)]; }
        internal static string Capital(string s) { return char.ToUpperInvariant(s[0]) + s.Substring(1); }

        internal string[] Instructions(Random r)
        {
            var verb = Pick(r, verbs).Split('/');
            var obj = Pick(r, objects).Split('/');
            return new[] { verb[0] + " " + obj[0], verb[2] + " " + obj[1],
                verb[1] + " " + obj[0], circumstance[0], circumstance[1] };
        }

        internal string Sentence(Random r, bool ru, int level)
        {
            var action = Instructions(r);
            string what = action[ru ? 0 : 1], when = circumstance[ru ? 0 : 1], why = reason[ru ? 0 : 1];
            string name = Name(r, ru);
            if (level == 0)
            {
                switch (r.Next(3))
                {
                    case 0: return Capital(what) + " " + when + ".";
                    case 1: return name + (ru ? " просит " + action[2] : " wants to " + what) + ".";
                    default: return Capital(why) + ". " + Capital(what) + ".";
                }
            }
            if (level == 1)
            {
                switch (r.Next(3))
                {
                    case 0: return name + ", " + when + " " + what + ". " + Capital(why) + ".";
                    case 1: return Capital(why) + (ru ? ", поэтому " : ", so ") + what + " " + when + ".";
                    default: return (ru ? "Кто сможет " + action[2] : "Who can " + what) + " " + when + "? " +
                        (ru ? "Сейчас уточню." : "I will ask around.");
                }
            }
            string time = Clock(r);
            return Pick(r, new[] {
                name + (ru ? " напоминает: \"" : " left a reminder: \"") + Capital(what) + (ru ? " к " : " by ") + time + ".\"",
                (ru ? "Пункт " : "Item ") + r.Next(2, 39) + ": " + what + " " + when + " (" + time + ").",
                Capital(why) + "; " + (ru ? "в списке на " : "the list for ") + time + (ru ? " есть пометка: " : " has a note: ") + what + "."
            });
        }

        internal static string Date(Random r)
        {
            return new DateTime(2024, 1, 1).AddDays(r.Next(366)).ToString("dd.MM", CultureInfo.InvariantCulture);
        }

        internal static string Clock(Random r)
        {
            return r.Next(7, 22).ToString("00", CultureInfo.InvariantCulture) + ":" +
                (5 * r.Next(12)).ToString("00", CultureInfo.InvariantCulture);
        }
    }

    internal static class BilingualWorkMaterial
    {
        private static string Pick(Random r, params string[] choices) { return choices[r.Next(choices.Length)]; }

        internal static string Note(Random r, int round)
        {
            var scene = TypingPassageTheme.Any(r);
            var action = scene.Instructions(r);
            string name = TypingPassageTheme.Name(r, true), time = TypingPassageTheme.Clock(r), date = TypingPassageTheme.Date(r);
            int id = r.Next(101, 990), copies = r.Next(2, 9);
            string file = scene.Folder + "/" + Pick(r, "notes", "schedule", "summary", "checklist") + id + ".txt";
            string mark = Pick(r, "Ready", "Checked", "Approved", "Complete");
            string contact = Pick(r, "editor", "team", "desk", "office", "studio") + "@example.test";
            string intro = Pick(r, "отправляю материалы к нашей встрече.", "пересылаю последнюю версию плана.", "в папке уже лежат материалы для встречи.");
            string next = Pick(r, "Отметь изменения в общей таблице.", "Передай копию координатору встречи.", "Прикрепи итоговую версию к письму.");
            if (r.Next(3) == 0)
                return "Тема: просьба проверить вложение №" + id + "\n" + name + ", у нас изменилась программа на " + date + ". Новое время встречи: " + time + ". " +
                    "В приложении " + file + " есть раздел \"" + scene.Topic(false) + "\". Сверь его с общей таблицей, прежде чем печатать копии (" + copies + " шт.).\n" +
                    TypingPassageTheme.Capital(action[0]) + " " + action[3] + ". Если заметишь расхождение, отправь исправленный файл на " + contact + " и укажи номер заявки.\n" +
                    "Review: " + mark + ". Keep one copy for the team.";
            if (r.Next(2) == 0)
                return "Тема: итоги встречи, " + scene.Topic(true) + "\n" + name + ", оставляю список договорённостей от " + date + ". Первым делом " + action[0] + " " + action[3] + ". " +
                    "После этого загляни в " + file + " и отметь, какие пункты готовы. Для печати понадобятся копии (" + copies + " шт.).\n" +
                    "Когда всё закончишь, пришли ссылку на " + contact + ". В теме письма укажи №" + id + ", чтобы ответ попал в нужную папку до " + time + ".\n" +
                    "Follow up: " + mark + ". Please send the link only once.";
            return "Тема: " + scene.Topic(true) + ", заявка №" + id + "\n" + name + ", " + intro + " В файле " + file + " есть план на " + date + " и список участников. " +
                TypingPassageTheme.Capital(action[3]) + " " + action[0] + ". Для встречи пригодятся копии (" + copies + " шт.).\n" +
                next + " До " + time + " напиши на " + contact + ", укажи номер заявки и пометку " + mark + ".\n" +
                "Status: " + mark + ". Please keep the original file and confirm the changes by email.";
        }

        internal static string Code(Random r, int round)
        {
            string[][] samples = {
                new[] { "prices", "цен", "sum" }, new[] { "scores", "очков", "max" },
                new[] { "times", "замеров", "min" }, new[] { "lengths", "отрезков", "sum" }
            };
            var sample = samples[r.Next(samples.Length)];
            string values = string.Join(", ", Enumerable.Range(0, r.Next(3, 7)).Select(_ => r.Next(3, 98)));
            return sample[0] + " = [" + values + "]\n# Список " + sample[1] +
                " для проверки\nresult = " + sample[2] + "(" + sample[0] + ")\nprint(result)";
        }
    }
}
