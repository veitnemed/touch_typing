using System;
using System.Linq;

namespace TouchTypingStudio;

internal static class BilingualPractice
{
    internal const string Mode = "Bilingual", Title = "Смена раскладки";
    internal const string DigitsMode = "BilingualDigits", DigitsTitle = "RU / EN · цифры";
    internal const string SymbolsMode = "BilingualSymbols", SymbolsTitle = "RU / EN · спецсимволы";

    private static readonly (string En, string Ru)[] Words = [
        ("desk", "стол"), ("book", "книга"), ("window", "окно"), ("lamp", "лампа"), ("river", "река"),
        ("bridge", "мост"), ("shore", "берег"), ("path", "тропа"), ("key", "ключ"), ("lock", "замок"),
        ("box", "ящик"), ("shelf", "полка"), ("snow", "снег"), ("ice", "лёд"), ("boat", "лодка"),
        ("oar", "весло"), ("rope", "верёвка"), ("ticket", "билет"), ("map", "карта"), ("train", "поезд"),
        ("sail", "парус"), ("pencil", "карандаш"), ("brush", "кисть"), ("paint", "краска"), ("frame", "рама"),
        ("violin", "скрипка"), ("note", "нота"), ("choir", "хор"), ("voice", "голос"), ("song", "песня"),
        ("garden", "сад"), ("apple", "яблоко"), ("pear", "груша"), ("plum", "слива"), ("cherry", "вишня"),
        ("bread", "хлеб"), ("honey", "мёд"), ("pie", "пирог"), ("flour", "мука"), ("dough", "тесто"),
        ("paper", "бумага"), ("parcel", "посылка"), ("letter", "письмо"), ("stamp", "марка"), ("photo", "снимок"),
        ("shell", "ракушка"), ("storm", "буря"), ("rain", "дождь"), ("cloud", "облако"), ("wind", "ветер")
    ];

    internal static bool IsMode(string mode) => mode is Mode or DigitsMode or SymbolsMode;

    // The languages have separate topics. Shuffle the second deck on each
    // launch so that practising either starting layout gives new combinations.
    private readonly record struct Sentence(string Start, string Detail, string Ending)
    {
        internal string At(int level) => Start + (level >= 1 ? Detail : "") + (level >= 2 ? Ending : "") + ".";
    }

    private static readonly Sentence[] Russian =
    [
        new("Я иду домой", " по другой стороне улицы", ", потому что там больше тени"),
        new("На море шторм", " с самого рассвета", ", и паром сегодня не выйдет"),
        new("Мы едем в гости", " к бабушке в деревню", ", где в этом году много яблок"),
        new("До обеда есть время", " на одну партию в шахматы", ", если начать прямо сейчас"),
        new("В городе потеплело", " за последние два дня", ", и на бульваре снова людно"),
        new("Телефон звонит", " в соседней комнате", ", но никто не берёт трубку"),
        new("Я помню этот дом", " с раннего детства", ", хотя давно здесь не живу"),
        new("В поезде темно", " уже минут десять", ", и за окном видны звёзды"),
        new("Мне нравится кино", " на языке оригинала", ", даже если приходится читать субтитры"),
        new("Мы видим остров", " в просвете между тучами", ", а за ним уже открытое море"),
        new("Сегодня выходной", " у всей нашей семьи", ", поэтому торопиться не надо"),
        new("Брат готовит обед", " по старому рецепту", ", который нашёл в маминой тетради"),
        new("Ветер меняет направление", " ближе к вечеру", ", и дым от костра уходит в сторону"),
        new("Билеты дешевле", " в будние дни", ", поэтому мы поедем в пятницу"),
        new("Идёт второй тайм", " матча за первое место", ", а на табло всё ещё нули"),
        new("У меня есть время", " до отправления поезда", ", так что я могу тебя проводить"),
        new("Дети строят мост", " из деревянных брусков", ", чтобы перевезти игрушки через реку"),
        new("Радио работает", " от небольшой батарейки", ", которой хватает на всё лето"),
        new("Мы говорим по очереди", " во время обсуждения", ", иначе трудно разобрать слова"),
        new("Воды не хватило", " на всю грядку", ", и я снова пошёл к колодцу"),
        new("Эхо стихло", " в глубине пещеры", ", и мы снова услышали капли воды"),
        new("Юля нашла ключ", " в кармане старой куртки", ", когда собиралась на прогулку"),
        new("Зацвела сирень", " у нашего подъезда", ", и во дворе запахло весной"),
        new("Кот уснул", " на тёплом подоконнике", ", пока за окном шумел дождь"),
        new("Лодка качнулась", " на высокой волне", ", но вёсла остались внутри"),
        new("Зажглись фонари", " вдоль старой аллеи", ", и прохожие раскрыли зонты"),
        new("Мама печёт пирог", " с яблоками и корицей", ", а я накрываю на стол"),
        new("Снег растаял", " на южном склоне холма", ", где уже показалась трава"),
        new("Курьер привёз посылку", " в соседний дом", ", поэтому пришлось идти за ней"),
        new("Дед чинит часы", " у окна в мастерской", ", пока я сортирую винтики"),
        new("Закончился урок", " в музыкальной школе", ", и мы пошли гулять в парк"),
        new("Над рекой висит туман", " с раннего утра", ", хотя на берегу уже тепло"),
        new("Лена открыла книгу", " на нужной странице", ", чтобы прочитать нам сказку"),
        new("Ёж свернулся клубком", " под кустом смородины", ", когда услышал шаги"),
        new("Ветер стих", " перед самым закатом", ", и над полем поднялись ласточки"),
        new("Автобус свернул", " к городскому рынку", ", где нас уже ждали друзья"),
        new("Лыжня петляет", " между высокими елями", ", а потом выходит к озеру"),
        new("В саду тихо", " даже в конце рабочего дня", ", когда весь город спешит домой"),
        new("Щенок зевнул", " у меня на коленях", ", а потом уткнулся носом в рукав"),
        new("Съёмка началась", " ранним утром на площади", ", пока город ещё спал"),
        new("Подъехал трамвай", " с яркой надписью на боку", ", и очередь у остановки растаяла"),
        new("Ёж зашуршал", " в куче сухих листьев", ", когда мы подошли к калитке"),
        new("На кухне тихо", " после шумного обеда", ", только скрипит половица"),
        new("Я ищу фонарь", " на верхней полке в шкафу", ", чтобы заглянуть под кровать"),
        new("Хлеб остыл", " на деревянной доске", ", и я отрезал себе горбушку"),
        new("Рыбак смотал леску", " перед самым ливнем", ", но до дома добежать не успел")
    ];

    private static readonly Sentence[] English =
    [
        new("It is raining", " in the hills this morning", ", so the race will start at noon"),
        new("My sister sings", " in a small choir", ", and I play the violin"),
        new("This train runs", " on Sundays in summer", ", when the beach is busy"),
        new("I miss my friends", " from my first school", ", even though we still write to each other"),
        new("Our town has a cinema", " in the old market hall", ", where tickets cost very little"),
        new("The sun is rising", " behind the mountains", ", turning the snow pink"),
        new("My son is learning to swim", " at the local pool", ", and he can already float"),
        new("It smells of mint", " in the garden after rain", ", especially near the path"),
        new("Rivers rise", " as the snow melts", ", sometimes flooding the road"),
        new("I enjoy writing stories", " on long train journeys", ", especially when I have a window seat"),
        new("Our neighbours grow figs", " in pots on the balcony", ", and the fruit is ripe in August"),
        new("My first visit was brief", " but full of surprises", ", so I went back in June"),
        new("The sign is missing", " from the main entrance", ", so visitors keep walking past"),
        new("This room is yours", " until noon tomorrow", ", unless you decide to stay longer"),
        new("Music fills the air", " on Friday evenings", ", when the street market is open"),
        new("The city is quiet", " on winter mornings", ", even near the station"),
        new("I run five miles", " on a trail by the river", ", then I walk home"),
        new("My cousin studies history", " at a university in York", ", where she also teaches French"),
        new("There is room for us", " in the front row", ", right beside the stage"),
        new("Our show starts soon", " in the main hall", ", so please find your seats"),
        new("A sail appeared", " beyond the harbour wall", ", and the children ran to the pier"),
        new("We picked plums", " in the garden after lunch", ", then made jam together"),
        new("The team won", " the opening match", ", so the fans stayed to celebrate"),
        new("A kite rose", " above the red roofs", ", and its tail caught the light"),
        new("The dog waited", " beside the front gate", ", hoping for a walk"),
        new("A dancer bowed", " at the edge of the stage", ", and the audience stood up"),
        new("The lift stopped", " on the top floor", ", where a guide welcomed us"),
        new("Our tent stood", " near a rocky cliff", ", but the beach was easy to reach"),
        new("The camera clicked", " just before sunset", ", catching a fox in the grass"),
        new("A plane landed", " on the island runway", ", bringing fresh supplies"),
        new("The chef smiled", " at the new menu", ", which featured a local dish"),
        new("We found a fossil", " in a piece of chalk", ", so we took it to the museum"),
        new("The door opened", " at the back of the theatre", ", and the actors stepped out"),
        new("A bell rang", " across the town square", ", calling everyone to the fair"),
        new("The tide turned", " shortly after midnight", ", leaving shells on the sand"),
        new("Our robot moved", " along the blue line", ", but it missed the final turn"),
        new("A cyclist waved", " from the stone bridge", ", then vanished around the bend"),
        new("The potter worked", " on a new set of bowls", ", using clay from a nearby quarry"),
        new("A bee buzzed", " beside my ear", ", and I nearly dropped the cup"),
        new("The lake froze", " during the night", ", trapping a leaf in the ice"),
        new("Zoe found a coin", " in her coat pocket", ", so she bought a postcard"),
        new("A fox paused", " at the edge of the wood", ", then slipped through the fence"),
        new("The quiz began", " just after lunch", ", and our team got the first question right"),
        new("I lost my watch", " on the beach", ", but a child found it in the sand"),
        new("We shared a peach", " on the way home", ", taking a bite each"),
        new("A jazz band played", " outside the station", ", and a small crowd gathered")
    ];

    // Reuse authored neighbours without retaining words from personal text.
    internal static string[][] WordBoundaries(string layout, string pair) =>
        (layout == "RU" ? Russian : English).SelectMany(sentence =>
        {
            var words = sentence.At(2).TrimEnd('.').Split(' ');
            return words.Zip(words.Skip(1), (left, right) => new[] { left, right });
        }).Where(words => words[0][^1] == pair[0] && pair[1] == ' ' ||
                          words[1][0] == pair[1] && pair[0] == ' ').ToArray();

    // Numbers label places and objects. This keeps both sentences grammatical
    // for any number of digits without changing the endings of Russian nouns.
    private static readonly Sentence[] RussianNumbers =
    [
        new("Открой файл {0}, проверь заголовок", " на первой странице", " и отправь мне копию"),
        new("Вот дом {0}, нам сюда", " за свежим хлебом", " и булочками с маком"),
        new("Найди поезд {0}, он уже прибыл", " на дальнюю платформу", " под стеклянной крышей"),
        new("Возьми ключ {0}, он на полке", " у входа в мастерскую", " рядом с синей коробкой"),
        new("Ищи стенд {0}, я уже там", " возле прохода", " с программой выставки в руках"),
        new("Набери номер {0}, я подожду", " у стойки охраны", " возле главного входа"),
        new("Бери билет {0}, он твой", " по итогам жеребьёвки", " среди участников конкурса"),
        new("Проверь заказ {0}, там ошибка", " в названии улицы", " и номере квартиры"),
        new("Открой шкаф {0}, там форма", " для новой команды", " и запасные мячи для игры"),
        new("Найди зал {0}, там выставка", " работ местных художников", " и учеников нашей школы"),
        new("Выбери урок {0}, начни с него", " утреннюю тренировку", " перед первой встречей"),
        new("Запиши код {0}, он понадобится", " при входе в архив", " после обеденного перерыва")
    ];

    private static readonly Sentence[] EnglishNumbers =
    [
        new("At gate {0}, turn left", " towards the cafe", " with the striped awning"),
        new("On page {0}, draw a line", " below the last word", " in the second paragraph"),
        new("For route {0}, follow the signs", " along the canal", " until you reach the mill"),
        new("In box {0}, we found a map", " of the old coast", " with a harbour marked in red"),
        new("At stop {0}, we got off", " beside a small park", " to watch the morning parade"),
        new("At marker {0}, we paused", " for a quick snack", " before the next climb"),
        new("On day {0}, we set up camp", " near the waterfall", " and cooked over an open fire"),
        new("At table {0}, we ordered tea", " with honey and lemon", " while we waited for lunch"),
        new("Near exit {0}, the driver slowed", " for a sharp corner", " beside the petrol station"),
        new("In cabin {0}, we heard a noise", " behind the wall", " as the ship left the dock"),
        new("On channel {0}, the news starts", " just before noon", " with a brief weather report"),
        new("For sample {0}, use a brush", " with a soft tip", " to remove the last bits of dust")
    ];

    internal static Func<Random, string>[] Blocks(string mode, int level, string firstLayout, Random random)
    {
        bool ruFirst = firstLayout == "RU";
        if (mode == SymbolsMode)
            return SymbolBlocks(level, (en, ru) => ruFirst ? ru + " " + en : en + " " + ru);

        bool digits = mode == DigitsMode;
        var ru = digits ? RussianNumbers : Russian;
        var en = digits ? EnglishNumbers : English;
        var first = ruFirst ? ru : en;
        var second = (ruFirst ? en : ru).ToArray();
        random.Shuffle(second);
        return first.Select((sentence, i) => (Func<Random, string>)(r =>
        {
            string left = sentence.At(level);
            string right = second[i].At(level);
            if (!digits) return left + " " + right;
            int min = level == 0 ? 1 : level == 1 ? 10 : 100;
            int a = r.Next(min, min * 10);
            int b = r.Next(min, min * 10 - 1);
            if (b >= a) b++;
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, left, a) + " " +
                string.Format(System.Globalization.CultureInfo.InvariantCulture, right, b);
        })).ToArray();
    }

    private static Func<Random, string>[] SymbolBlocks(int level, Func<string, string, string> pair)
    {
        if (level == 0)
            return Words.Select((word, i) => (Func<Random, string>)(r => (i % 3) switch {
                0 => pair($"[{word.En}]", $"№{r.Next(1, 10)} ({word.Ru})"),
                1 => pair($"{{{word.En}}}", $"{word.Ru}: {r.Next(1, 10)}%"),
                _ => pair($"#{word.En}!", $"\"{word.Ru}\"?")
            })).ToArray();
        return TypingPassageTheme.All.Select((scene, i) => (Func<Random, string>)(r => {
            int n = r.Next(12, 100);
            string topic = scene.Topic(true);
            if (level == 1)
                return (i % 3) switch {
                    0 => pair($"[{scene.Folder}_{n}]", $"№{n}: \"{topic}\""),
                    1 => pair($"{scene.Folder}/note-{n}.txt", $"(папка: {topic})"),
                    _ => pair($"@{scene.Folder} #{n}", $"{topic}: готово на {n}%")
                };
            return (i % 3) switch {
                0 => pair($"[{scene.Folder}] status = \"ready\";", $"Заявка №{n}: \"{topic}\" (готово)."),
                1 => pair($"Contact: {scene.Folder}@example.test", $"Тема: {topic}; номер: №{n}."),
                _ => pair($"{scene.Folder}/notes_{n}.txt -> [archive]", $"Перенос: \"{topic}\"; резерв +{n}%.")
            };
        })).ToArray();
    }
}
