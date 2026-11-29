using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace TouchTypingStudio;

// Keep the original material addressable by saved attempts and historical records.
internal static class LegacyTypingCurriculum
{
    internal sealed record Entry(Lesson Lesson, string Group, string GroupTitle, string Specimen);
    internal static readonly Entry[] Entries = [.. Russian(), .. English()];
    private const int RoundCount = 5;
    private const string Home = "home", Reach = "reach", Words = "words",
        Punctuation = "punctuation", Numbers = "numbers", Symbols = "symbols";

    internal static Lesson Find(string id) => Entries.FirstOrDefault(entry => entry.Lesson.Id == id)?.Lesson;

    private static Entry[] Russian()
    {
        const Layout layout = Layout.Russian;
        Entry Drill(string id, string title, string group, string left, string right) =>
            Keys(layout, id, title, group, left, right);
        Entry Text(string id, string title, string group, string specimen, params string[] samples) =>
            Material(layout, id, title, group, specimen, samples);

        return
        [
            Drill("anchor", "Опорные А и О", Home, "а", "о"),
            Drill("home-middle", "Средние и безымянные", Home, "ыв", "лд"),
            Drill("home-index", "Указательные на среднем ряду", Home, "апв", "рол"),
            Drill("home-outer", "Мизинцы на среднем ряду", Home, "фыа", "жэо"),
            Drill("upper-center", "К центру верхнего ряда", Reach, "уке", "нгш"),
            Drill("upper-outer", "К краям верхнего ряда", Reach, "йцу", "щзхъ"),
            Drill("lower-center", "К центру нижнего ряда", Reach, "мси", "тьб"),
            Drill("lower-outer", "К краям нижнего ряда", Reach, "ячс", "бю."),
            Drill("distant", "Дальние буквы и Ё", Reach, "ёяй", "хъю"),
            Drill("row-mix", "Переходы между рядами", Reach, "фывапйцукечсмияё", "рнгошлщдзжхэътьбю"),
            Text("alphabet", "Слова на разные буквы", Words, "абрикос · яхта",
                "абрикос берег весло глина дятел ель ёж жаворонок закат", "ива йогурт клён лента мост ниша облако почта",
                "река сосна туман улитка фонарь холм цапля чайка", "шарф щётка экран юла яхта бугор выезд тишь"),
            Text("short-words", "Короткие слова", Words, "луг · дым · окно",
                "мак ива луг лес дом сад дым ключ", "кран хлеб свет мост чай снег", "ветка лоза лодка брат река",
                "лес окно утро рыба пена край поле", "луна кедр рама сруб лиса енот", "июнь мел пыль ёж звук путь"),
            Text("long-words", "Длинные слова", Words, "набережная · путешествие",
                "набережная путешествие библиотека искусствоведение", "экскурсовод перекрёсток водохранилище наблюдение",
                "расписание приключение экспедиция иллюстрация", "велосипедист ландшафт фотография воображение",
                "лестничная мастерская причудливый перебрасывать", "сотрудничество гостеприимство последовательность"),
            Text("capitals", "Прописные буквы и имена", Words, "Вера · Томск",
                "Вера Егор и Инна", "Марина и Фёдор", "Казань Томск Псков", "Яна и Лидия",
                "Ёлка Жёлтая Груша", "Юрий Софья и Василий", "Кама Волга и Ока", "Елена приехала в Выборг",
                "Борис приехал в Йошкар-Олу", "Хабаровск Цна и Шатура", "Чехов и Щукин", "ВЫЕЗД СЪЁМКА ТЕНЬ"),
            Text("pauses", "Точка, запятая и паузы", Punctuation, ". , : ;",
                "На столе: карта, линейка, компас.", "Осталось два дела; оба успеем до обеда.",
                "Пёс зевнул, перевернулся и уснул.", "Я взял сумку; зонт остался дома.",
                "В распорядке: завтрак, дорога, встреча.", "Анна кивнула, и дверь тихо закрылась."),
            Text("questions", "Вопросы и восклицания", Punctuation, "? !",
                "Где поворот? Кажется, мы уже рядом!", "Это наш поезд? Смотри, он уже подходит!",
                "На улице ещё светло? Невероятно!", "Ты видел следы? Они ведут к ручью!",
                "Кто там? Надя, проходи!", "Долго ещё ждать? Уже открыто!"),
            Text("quotes", "Кавычки и скобки", Punctuation, "\" \" ( )",
                "На табличке: \"Выход\".", "Третий пункт (слева) отмечен мелом.",
                "Он добавил: \"Позвоню утром\".", "(Пауза.) Занавес снова поднялся.",
                "Слово \"лук\" встречается в примере.", "В списке есть кофе (и чай)."),
            Text("punctuation-mix", "Фразы со знаками", Punctuation, ". , : ; ? !",
                "\"Ты готов?\" - спросила Таня.", "Вот план: сначала карта, затем компас!",
                "У окна (справа) тише; сядем там?", "Я взял термос, а ты? Вот и остановка!",
                "Режим \"день/ночь\" переключается рядом с часами.", "Книга готова; загляни на последнюю страницу."),
            Drill("digit-center", "Цифры в центре", Numbers, "456", "7"),
            Drill("digit-edges", "Цифры по краям", Numbers, "123", "890"),
            Drill("digit-row", "Цифровой ряд целиком", Numbers, "12345", "67890"),
            EntryForNumbers(layout),
            Text("dates", "Даты, время и номера", Numbers, "07.04 · 16:35 · № 26",
                "№ 26; 07.04 в 16:35.", "№ 51; 25.11 в 09:10.", "№ 84; 31.08 в 21:45.",
                "№ 16; 02.03 в 12:05.", "№ 490; 20.12 в 14:15.", "№ 78; 30.05 в 10:32."),
            Text("calculations", "Счёт, цены и проценты", Numbers, "12 + 9 = 21 · 15%",
                "12 + 9 = 21", "52 - 17 = 35", "6 * 4 = 24", "48 / 8 = 6",
                "Скидка 15%, цена 612,50", "Чек № 82: 139,90 руб."),
            Text("shift-left", "Знаки верхнего ряда слева", Symbols, "!\" №; %:",
                "!\" №; %:", "№! :% \";", ":% ;№ !\"", ";! №% \":", "\"! :; %№"),
            Text("shift-right", "Скобки и знаки справа", Symbols, "(?) (*)",
                "(?) (*)", "()* ** ?", "?(*) ?**", "(?) *?*", "*() (?)"),
            Text("line-symbols", "Дефис, подчёркивание и косая черта", Symbols, "слот_1/корпус-2",
                "дом-7/2", "слот_1 корпус-2", @"путь\отчёт/май", "ровно_7/8", "окно-4/блок_2", @"этап\номер-9"),
            Text("symbols-mix", "Смешанный набор знаков", Symbols, "№ 13 · 25% · (2+3)*5",
                "№ 13: 25%; (2+3)*5=25.", "Время 10:40; № 94.", "№ 26: \"да\" / \"нет\".",
                "книга_5 - 10%!", "Готово 7/9; осталось 2.", @"глава\урок-3; № 18?")
        ];
    }

    private static Entry[] English()
    {
        const Layout layout = Layout.English;
        Entry Drill(string id, string title, string group, string left, string right) =>
            Keys(layout, id, title, group, left, right);
        Entry Text(string id, string title, string group, string specimen, params string[] samples) =>
            Material(layout, id, title, group, specimen, samples);

        return
        [
            Drill("anchor", "Опорные F и J", Home, "f", "j"),
            Drill("home-middle", "Средние и безымянные", Home, "sd", "kl"),
            Drill("home-index", "Указательные на среднем ряду", Home, "fgd", "hjk"),
            Drill("home-outer", "Мизинцы на среднем ряду", Home, "asf", ";'j"),
            Drill("upper-center", "К центру верхнего ряда", Reach, "ert", "yui"),
            Drill("upper-outer", "К краям верхнего ряда", Reach, "qwe", "op["),
            Drill("lower-center", "К центру нижнего ряда", Reach, "cvb", "nm,"),
            Drill("lower-outer", "К краям нижнего ряда", Reach, "zxc", ",./"),
            Drill("distant", "Дальние клавиши", Reach, "qaz", "]\\/"),
            Drill("row-mix", "Переходы между рядами", Reach, "asdfgqwertzxcvb", "hjkl;yuiopnm,."),
            Text("alphabet", "Слова на разные буквы", Words, "acorn · zebra",
                "acorn birch cloud drift elm frost grain", "harbor ink jolt kite lamp maple nest",
                "oar plum quill reed stone thimble urn", "violet willow xylophone yarrow zebra", "jazzy bright fox explores velvet paths"),
            Text("short-words", "Короткие слова", Words, "dew · leaf · sand",
                "sun dew fog ash leaf sand", "nest wave boat lamp moon", "fern rock clay foam trail",
                "oak pine rain wind snow", "path gate shed door beam", "seed bud root twig bark"),
            Text("long-words", "Длинные слова", Words, "watercolor · observation",
                "watercolor observation neighborhood", "conservation atmosphere library breathtaking",
                "photography measurement afternoon collection", "riverside architecture expedition imagination",
                "quicksilver vocabulary documentary greenhouse", "friendship countryside wilderness"),
            Text("capitals", "Прописные буквы и имена", Words, "Nora · Bristol",
                "Nora and Felix", "Hazel met Adrian", "Bristol York and Oxford", "June and Patrick",
                "Eastern Pine Grove", "Mira saw Zoe in July", "Ada visited Lake Rowan",
                "Kara Quinn and Xavier", "Uma and Vera"),
            Text("pauses", "Точка, запятая и паузы", Punctuation, ". , : ;",
                "We need three tools: a brush, a cloth, and glue.", "The path splits; take the left fork.",
                "Small waves touched the stones.", "Warm bread, ripe pears, fresh milk.",
                "The gate was locked; we waited by the bench.", "Note: the final stop is Cedar Lane."),
            Text("questions", "Вопросы и восклицания", Punctuation, "? !",
                "Are we close? I can see the roof!", "Did you catch it? What a throw!",
                "Which shelf is empty? The top one!", "Can you hear the bell? Let's go!",
                "Is the tide coming in? Look at the rocks!", "What's in the box? A compass!"),
            Text("quotes", "Кавычки и скобки", Punctuation, "\" \" ' ( )",
                "\"Try again,\" she said.", "I found Sam's note (under a cup).",
                "It's warm today (even in the shade).", "They wrote \"Closed until Monday\" on the sign.",
                "The last page (page seven) had a map.", "Say \"hello\" to Ben's sister."),
            Text("punctuation-mix", "Фразы со знаками", Punctuation, ". , : ; ? !",
                "\"Ready?\" asked June. \"Let's go!\"", "Check the first/last column; leave the rest.",
                "The courier left a note: \"Back at seven.\"", "Outside (by the gate) it was quiet; inside we heard music.",
                "Wait - did we leave the light on?", "Take the stairs, turn left, and look for \"Room A\"."),
            Drill("digit-center", "Цифры в центре", Numbers, "456", "7"),
            Drill("digit-edges", "Цифры по краям", Numbers, "123", "890"),
            Drill("digit-row", "Цифровой ряд целиком", Numbers, "12345", "67890"),
            EntryForNumbers(layout),
            Text("dates", "Даты, время и номера", Numbers, "04/07 · 16:35 · #26",
                "#26; 04/07 at 16:35.", "#51; 11/25 at 09:10.", "#84; 08/31 at 21:45.",
                "#16; 03/02 at 12:05.", "#490; 12/20 at 14:15.", "#78; 05/30 at 10:32."),
            Text("calculations", "Счёт, цены и проценты", Numbers, "12 + 9 = 21 · $8.40",
                "12 + 9 = 21", "52 - 17 = 35", "6 * 4 = 24", "48 / 8 = 6",
                "15% off; price $8.40.", "Receipt #82: $19.90."),
            Text("shift-left", "Знаки верхнего ряда слева", Symbols, "!@ #$ %^",
                "!@ #$ %^", "!! @@ ##", "@# $% ^!", "#! @^ $%", "%$ ^# !@"),
            Text("shift-right", "Скобки и знаки справа", Symbols, "(&) (*) _+",
                "(&) (*) _+", "&* () +_", "_& +* ()", "(*&) _+_", "+_ &() *"),
            Text("brackets", "Квадратные, фигурные и угловые скобки", Symbols, "[x] {y} <z>",
                "[row] {item} <tag>", "[3] {n=2}", "{blue, green} <8", "[start:end] {ready}", "<low> [high]", "a[7] < b[2]"),
            Text("lines", "Косые черты и вертикальная черта", Symbols, @"src\data | a/b",
                @"src\data", "draft_5 | paper_7", "left/right", @"docs\log / 2", "red | green | blue", @"img\last/file"),
            Text("symbols-mix", "Смешанный набор знаков", Symbols, "`rate` ~ 9% · a & b",
                "`notes`: a < b", "(3^2) - 4 = 5", "plan_a | plan_b", "code@work.test",
                @"{x,y} ~ [4/9] \ 2", "#12: a & b", "$8.50 * 2 + $5.00")
        ];
    }

    private static Entry EntryForNumbers(Layout layout) =>
        Material(layout, "numbers", "Числа от 1 до 99", Numbers, "1  9  42  99",
            Enumerable.Range(1, 99).Select(number => number.ToString(CultureInfo.InvariantCulture)).ToArray());

    private static Entry Keys(Layout layout, string id, string title, string group, string left, string right)
    {
        // Interleave the hands and include repeats from each side. Every key
        // occurs even in the first round and comes up in several neighbours.
        var samples = Enumerable.Range(0, Math.Max(left.Length, right.Length)).Select(i =>
        {
            char l = left[i % left.Length], r = right[i % right.Length];
            char nextLeft = left[(i + 1) % left.Length], nextRight = right[(i + 1) % right.Length];
            return $"{l}{r}{l}{nextRight} {r}{l}{r}{nextLeft}";
        }).ToArray();
        return Material(layout, id, title, group, $"{left}  {right}", samples);
    }

    private static Entry Material(Layout layout, string id, string title, string group, string specimen, string[] samples)
    {
        string language = layout == Layout.Russian ? "ru" : "en";
        string groupTitle = group switch
        {
            Home => "Средний ряд",
            Reach => "Верхний и нижний ряды",
            Words => "Слова и прописные буквы",
            Punctuation => "Пунктуация в тексте",
            Numbers => "Цифры и числа",
            _ => "Символы и знаки"
        };
        string[] rounds = Enumerable.Range(0, RoundCount).Select(i => Round(samples, i)).ToArray();
        var lesson = new Lesson($"keys-{language}-{id}", title, groupTitle, "Курс печати", specimen, layout, rounds)
            { WholeRounds = true };
        return new Entry(lesson, group, groupTitle, specimen);
    }

    private static string Round(string[] samples, int variant)
    {
        var result = new StringBuilder(samples[0]);
        var random = new Random(variant + 170);
        int targetLength = 360 + variant * 24;
        string previous = samples[0];
        // Keep whole words and phrases. Vary the order of samples between
        // rounds instead of cutting words off at a fixed character budget.
        while (result.Length < targetLength)
        {
            foreach (string sample in samples.OrderBy(_ => random.Next()))
            {
                if (samples.Length > 1 && sample == previous) continue;
                result.Append(' ').Append(sample);
                previous = sample;
                if (result.Length >= targetLength) break;
            }
        }
        return result.ToString();
    }
}
