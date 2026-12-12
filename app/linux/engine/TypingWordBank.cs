using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace TouchTypingStudio;

// Uses authored vocabulary and the words already present in the offline reading course.
internal static class TypingWordBank
{
    internal const string RussianAlphabet = "абвгдеёжзийклмнопрстуфхцчшщъыьэюя";
    internal const string EnglishAlphabet = "abcdefghijklmnopqrstuvwxyz";
    private const int LongestWord = 24;

    private const string RussianWords =
        "бы вы да до за из ли мы на не но ну об он от по ты уж ум ус яд луг рак жук вол бык ёж шов шум час хор дух " +
        "кит сом кот пёс пыл дым рис сыр чай сок суп бор мох лес сад дом пол зал куб кол мел пир тир рот лоб нос ухо " +
        "луч суд ход шут пух дар жар лёд лён мёд йод юла ель оса ива эхо ура мир миг мак лак бак шар ключ " +
        "дверь стул стол плащ пояс шаль шарф свод щит щука щель ёлка ёжик овёс орех хмель лоза ветка лист ствол " +
        "ручей река вода волна берег море озеро пруд судно парус весло бухта плот суша дождь гроза ветер туман " +
        "снег иней град утро вечер ночь день весна лето осень зима месяц закат луна небо туча звено " +
        "шмель гусь утка чиж грач клюв дрозд сова орёл лиса волк рысь мышь заяц барс тигр зебра коза овца " +
        "сено корм поле корка мука крупа хлеб тост каша лапша рыба икра мята банан слива груша айва репа лук " +
        "тыква лимон укроп перец зёрна масло соус салат вилка нож ложка чашка миска банка ковш " +
        "сумка билет карта касса вагон поезд кран корт каток лыжи конёк склон тропа цепь лента нить клей кисть " +
        "книга том глава текст буква почта адрес цирк сцена пьеса актёр музей вход " +
        "выход съезд съём съел объём изъян едет идёт бежит несёт берёт даёт поёт ждёт спит " +
        "сидит стоит лежит дует течёт шьёт врёт моет видит знает пишет ищет хочет может любит цапля хвоя";

    private const string EnglishWords =
        "an as at be by do go he if in is it me my no of on or so to up us we am can had has her him his may let " +
        "not now one our out put say she see set the too two use was way who why yes yet you all any and are but " +
        "for new old few very many much well more less most only just even still there here these those both same " +
        "each other every never often again after until while under over along near above about from into with " +
        "when where what which then than them they this that take bring carry leave stay stand keep tell speak " +
        "think learn read write make draw move climb jump float swim walk run ride turn watch show look meet " +
        "open close click press start stop save print copy paste phone paper book page check card ink pen note " +
        "line title task plan list name clock time date month week day night dawn dusk noon rain cloud storm snow " +
        "wind sun moon star sky light frost ice calm warm cold cool fresh dark clear fire flame smoke water sea " +
        "lake pond brook pool river coast beach shore bay dune wave tide foam boat ship raft dock port sail oar " +
        "field farm grass leaf tree oak elm pine plant root stem moss fern reed seed grain wheat corn bread cake " +
        "peach pear plum fruit grape apple honey milk cream rice soup stew toast eggs meat beans roast salt " +
        "sweet spice lemon lime mint dish bowl glass cup mug jar plate fork knife spoon tray box fox wax axe next " +
        "text mix six taxi quiz quick quilt quail queen quiet equal zebra zero zone zest zinc jazz buzz maze prize " +
        "cat dog duck owl goose hare mouse deer bear wolf sheep goat calf horse tiger crane raven crow eagle " +
        "wing tail tooth paw claw nest shell hive wool yarn cloth patch dress shirt skirt socks shoes " +
        "train track trail path lane road route bus van cart truck bike wheel brake bell door gate lock " +
        "keys wall brick floor roof attic house room hall porch desk chair shelf couch yard park store " +
        "shop shade tall short small large wide thin thick deep sharp soft rough clean muddy gray green " +
        "blue black white pink red brown tan gold shy bold kind brave glad happy proud smile laugh";

    private const string RussianExtensions =
        "адъютант объявление разъяснение съёмочный подъёмник объездной объединение разъединение предъюбилейный межъярусный " +
        "трёхъярусный сверхъестественный киносъёмка рождественский ёлочный ёмкость шёлковистый ещё несъёмный необъятный " +
        "йогуртовый майонезный районный муравейник чайник акварельный троллейбус швейцарский брандспойт ружьё вьюжный " +
        "щебёночный щавелевый чересчур циферблат цветочный циркуляция общежитие шерстяной экранный экскаватор " +
        "приключение любознательный путешественник исследователь изобретательный деревообработка программирование " +
        "планетарий созвездие фотолаборатория художественный словосочетание словоупотребление музееведение " +
        "библиотечный звукозапись колокольня кораблестроение благоустройство железнодорожный воздухоплавание " +
        "подсолнух древесина колыбельная черепица чертёжник ледоход землетрясение стеклодув гончарный " +
        "геометрический экваториальный равноденствие водохранилище земледелие дальновидный предусмотрительный " +
        "здравствуйте путешественница свирель преподаватель черновой привычный шершавый ощупывать подсчитывать " +
        "съём съезд съел съела съели въезд объём изъян съешь съест съели пьёт шьём льёт вьёт дрёма щука " +
        "щека щепа ёрш ёмкий йота йети юрта юный фьорд флюс фрак этаж эскиз эхо это эра мячи ярлык " +
        "цапля вожжи южный стриж скрип клин штрих сбой лыжня льдина лови клёст лён люк лютик";

    private const string EnglishExtensions =
        "quartz quiver quotient quadrant quadrangle qualification quintessential aqueduct equilibrium equestrian " +
        "exquisite expedition exceptional experiment exhibition flexibility approximation exploratory " +
        "xylophone xenolith juxtaposition journeyman jellyfish jackrabbit journalistic jurisdiction jacaranda " +
        "jazzy jazzily jubilant gingerbread zigzagging zincwork zestfully zookeeper zoological mesmerizing " +
        "quizzical visualization civilization recognizable modernizing woodworking waterwheel whistling " +
        "weatherproof transatlantic wilderness horticulture groundcover greenhouse windbreaker switchback " +
        "wishbone blackberry hummingbird spoonbill songbird featherweight photosynthetic constellation ultraviolet " +
        "telescope microscope monochromatic watercolor architecture craftsmanship storyteller " +
        "bibliography typography calligraphy lithography photographer documentary cinematography cartographer " +
        "craftspeople troubleshooting programming asynchronous synchronous interpolation accumulation compressor " +
        "decode encode debug proxy login zoom jolt jury joke jug jade jute judo java aqua equid vex hex fox ox " +
        "flax box ax wax xylem zippy zeal zebra zero zine zest zinc zesty quill quack quart quake " +
        "fuzzy dizzy lazy haze hazel prize blaze brave crave grove clove olive dusk lark wren swan newt vole";

    private static readonly string[][] Banks =
    [
        Load("RU", RussianAlphabet, RussianWords, RussianExtensions),
        Load("EN", EnglishAlphabet, EnglishWords, EnglishExtensions)
    ];

    private static string[] Load(string layout, string alphabet, params string[] seeds) =>
        seeds.SelectMany(seed => seed.Split(' ')).Concat(ReadingCourse.ReviewWords(layout))
            .Select(word => word.ToLowerInvariant())
            .Where(word => word.Length is >= 2 and <= LongestWord && word.All(alphabet.Contains))
            .Distinct(StringComparer.Ordinal).ToArray();

    internal static IEnumerable<string> Words(bool english, int min = 2, int max = LongestWord) =>
        Banks[english ? 1 : 0].Where(word => word.Length >= min && word.Length <= max);

    internal static IEnumerable<string> CoveredTokens(IEnumerable<string> source, string alphabet, Random random)
    {
        var candidates = source.Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(word => (Word: word, Letters: LetterMask(word, alphabet))).ToArray();
        if (candidates.Length == 0) yield break;
        random.Shuffle(candidates);
        var chosen = new HashSet<string>(StringComparer.Ordinal);
        ulong missing = (1UL << alphabet.Length) - 1;
        var coverage = new List<string>();
        while (missing != 0)
        {
            string best = null;
            ulong bestLetters = 0;
            int most = 0;
            foreach (var (word, letters) in candidates)
            {
                if (chosen.Contains(word)) continue;
                int count = BitOperations.PopCount(letters & missing);
                if (count <= most) continue;
                best = word;
                bestLetters = letters;
                most = count;
            }
            if (best == null) break;
            chosen.Add(best);
            missing &= ~bestLetters;
            coverage.Add(best);
        }
        var selected = coverage.ToArray();
        random.Shuffle(selected);
        foreach (string word in selected) yield return word;
        foreach (var (word, _) in candidates)
            if (!chosen.Contains(word)) yield return word;
    }

    private static ulong LetterMask(string word, string alphabet)
    {
        ulong letters = 0;
        foreach (char symbol in word)
        {
            int position = alphabet.IndexOf(char.ToLowerInvariant(symbol));
            if (position >= 0) letters |= 1UL << position;
        }
        return letters;
    }

    internal static IEnumerable<string> Deal(IEnumerable<string> source, Random random)
    {
        string[] words = source.Distinct(StringComparer.Ordinal).ToArray();
        if (words.Length == 0) yield break;
        string previous = null;
        while (true)
        {
            random.Shuffle(words);
            if (words.Length > 1 && previous == words[0])
                (words[0], words[1]) = (words[1], words[0]);
            foreach (string word in words) yield return word;
            previous = words[^1];
        }
    }

    internal static string Text(IEnumerable<string> words, int minimum)
    {
        var selected = new List<string>();
        int size = -1;
        foreach (string word in words)
        {
            selected.Add(word);
            size += word.Length + 1;
            if (size >= minimum) break;
        }
        return string.Join(' ', selected);
    }

    internal static string Practice(Random random, bool russian, int level)
    {
        string alphabet = russian ? RussianAlphabet : EnglishAlphabet;
        var (min, max) = level switch { 0 => (2, 5), 1 => (3, 10), _ => (6, LongestWord) };
        // Keep room for the last complete word and the fragment separator.
        int target = ClassicTypingPlan.MaxUnits - LongestWord - 1;
        return Text(CoveredTokens(Words(!russian, min, max), alphabet, random), target);
    }
}
