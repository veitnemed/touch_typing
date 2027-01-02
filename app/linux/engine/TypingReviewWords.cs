using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// Prefer complete words. For an uncommon finger transition, make stems with a
// vowel and a syllable around it, so the exact target stays in the exercise.
internal sealed class TypingReviewWords
{
    private const string ShortEn = "a i an as at by do go he if in is it me my no of on or so to up us we";
    private const string ShortRu = "а в и к о с у я бы вы да до из ли мы на не но ну об он от по ты уж за";

    // Extra words for doubles, clusters and rare keys. Keep them specific to review
    // so the regular course and its progression stay unchanged.
    private const string PracticeEn = """
        abbreviate abscess abyss academic accelerate accident accidentally acclaim accommodate accompany
        accomplish accordion account accrue accuracy achievement acquaintance acquire adjacent adjective
        adjust adjustment admissible admission advantage affect affidavit aggressive agility agreement
        allegiance alley allocate allowance alphabet alphabetically amateur amazing ambulance analysis
        anatomy announce announcement anonymous anxiety anxious anyway apparatus apparent appeal appetite
        applause approach appropriate approximate aquarium aquatic arithmetic arrival arrow artificial
        asparagus assembly assessment assign assistance assumption atmosphere attachment attack attempt
        attention attract audience available awkward awkwardly axiom axis
        babble backpack backward baggage baggy balloon bamboo banjo barbecue barefoot barrel barrier
        baseball basketball bathtub battlefield beautiful bellbird benefit berry billboard binoculars
        biscuit bizarre blizzard blossom blueberry bobbin bookcase bookkeeper bookstore boomerang boost
        bottleneck bouquet boxcar boxer bracelet bracket breakfast breathtaking brilliant broccoli brochure
        bubble buddy buffalo building burglar butterfly buzzer
        cabbage cactus calendar camouflage candidate cappuccino captain caramel career carriage carrot
        cartoon cassette catalog catcher ceiling cemetery ceremony certain challenge champion chapter cheese
        chess chestnut chicken chilly chocolate choose chronic chuckle church citizen clarify classroom
        cliff clockwise clothes coax coffee colleague collect college collision combination comfortable
        committee communicate commute competition complex concentrate conclusion condition confess
        confidence confusion congratulate conjure connect conquer conscience conscious consequence
        consistent contact context convenient cooperate correct corridor cough council country courage
        cricket criticize crossword crucial cucumber curious curtain cycle cylinder
        dazzle dazzling deadline decrease definite delicious deliver dentist describe dessert develop
        diagonal difference disappear disappearance disappoint discipline discover discuss disease dismiss
        distance document doorway dozen drizzle drought duckling duplex
        earthquake economy education eerie efficient egg eggnog eggplant electric elevator embarrass
        emergency engineer enormous envelope environment equality equation equator equinox equitable
        equivalent especially essential establish estimate evolve exact exaggerate exaggeration exam examine
        example excellent excess excited excitement exclusion excursion excuse executing executive exempt
        exercise exhibit exhilarating exit exotic exotoxin expectation expensive experience expert expiry
        explain explosion explosive express external extra extract extreme eyebrow eyesight
        factory fashion fax feather feedback fifteen fixed fizz fizzle fizzy flexible fluff fluffy football
        foreign forgetful forward fossil foxglove frazzle freeze freezer frequent frequently frighten frizzy
        frozen fulfill
        gaggle gallery gazelle gearbox general geography gesture giggle giraffe glimpse glitch goggles
        gorgeous government grammar greeting grizzly grocery guarantee
        happiness harvest hazard hazelnut headache healthy height helpful hesitate hexagon highway hiss
        history hitchhiker holiday horizontal hospital household however
        iceberg identify illegal illness illustrate imagine immense immigrant improve include increase index
        industry initial injury injustice innocent intelligence intelligent interesting interrupt
        investigate involved issue
        jackal jackknife jackpot jagged jam jammed jargon jasmine javelin jaw jawbone jealous jeep jelly
        jellybean jersey jest jet jewel jewelry jig jigsaw jingle jinx job jockey jog join jojoba jolly
        jostle journal journey joyful joyride joystick judge judgment judicious juggle juice juicer juicy
        jujitsu jujube jukebox jumbo jumping jumpy junction jungle justice justify
        kangaroo kayak keyboard kickback kickoff knack knapsack kneecap kneel knight knit knock knot
        knowledge knuckle kookaburra
        lagoon language leather leeway license lily lizard llama lollipop loosely lowercase loyalty luggage
        lullaby luxury
        machine magazine magnificent major mammal manager marriage matrix maximum mayonnaise medicine
        message mezzanine millennium million minimum miscellaneous misspell mistake misunderstand mixture
        momentum mosquito movement muffin mummy murmuring muzzle
        narrator necessary necklace needle neighbor neither nervous nineteen nonsense nozzle nuisance
        nutrition nuzzle
        object objection observe obsession obvious occasion occurrence offline omission onion opaque opinion
        opportunity ordinary oscillate overbook overlook overwhelm oxygen ozone
        pajamas parallel particular passenger patience peaceful pepper permission photograph physical
        picture picturesque pineapple pixel pizza playful poppy popular possession possibility possible
        prepare private probably problem process produce programmer project promise proposal protect
        psychology punctuation puppet puppy purpose puzzle
        quadruple quaint qualify quality quantity quantum quarantine quarter quartet quench query
        questionnaire queueing quickness quicksand quicksilver quietly quilted quinoa quinquennial quirk
        quirky quit quizzed quizzes quotation quote
        raccoon railroad raspberry rearrange receipt receive recognition recognize recommend reflex
        refrigerator reject relax remember renewable repeated request requirement reservoir revival revive
        rhythm
        saddle scholarship science scissors screwdriver seizure sentence separate serious session shuffle
        silhouette sixteen sixty sizzle skiing slippery sneeze source special speech speed squabble squash
        squawk squeak squeeze squid squint squirm squirrel stadium statistics strawberries strength strict
        structure stubborn student subject success successful suddenly suggestion surprise survival
        suspicious swimming switch symmetry syntax
        tattoo tax teenager teeth telephone textbook texture thorough threshold tongue toxin traffic
        tranquil treasure triangle tricky trouble truth tunnel turquoise turtle twist
        umbrella uncommon underestimate understand unique universe unlikely unusual unzip upper upright
        upset upstairs urgent useful usefulness usually
        vacation valley valuable value valve variety vegetable vehicle veteran victory viewer viewpoint
        violin virtual visible vivid volcano volleyball vowels voyage
        waffle walkway wallet wallpaper warmth wastewater waxwork waxy weight wheelbarrow whirlwind whisper
        widow wildlife windward woodwork workout worldwide wow wrinkle wrist writer
        xenial xenograft xenon xenophile xenophobe xenophobia xenophobic xeriscape xerographic xerography
        xerophyte xylene xylitol
        yacht yawn yearbook yearly yeast yell yelp yesterday yield yoga yogurt yoke yolk young youthfulness
        yucca yummy
        zany zap zenith zephyr zestful zigzag zillion zip zipper zodiac zombie zonal zoo zoologist zoology
        zucchini
        """;

    private const string PracticeRu = """
        абажур аббревиатура абрикос абстракция авангард авиабилет автовокзал авторитет агентство агрессия
        адресат ажиотаж азбука аккорд аккордеон аккумулятор аккуратность аллея алюминий ананас аннотация
        аппарат аппетит аппликация аромат ассоциация аттестат аттракцион аудитория афиша аэродром аэропорт
        аэроэкспресс
        багаж балалайка балкон балл баллада барабан барьер бассейн батальон бегемот безбрежный бездействие
        безделье бездорожье беззаботный беззвучный безмолвие безоблачный безъядерный безымянный белоснежный
        бельё бережливый берёза бескрайний бессонница бесчисленный блестящий близнецы блинчик богатство
        больничный большой брошюра брызги будильник будущий бульон быстрый бьётся бюджет бюллетень бюро
        ванна варенье вблизи введение вверх вверху весенний взвешивать взгляд вздрогнуть взрослый
        взъерошенный взъерошить взъехать внезапный внимательность вовремя водоворот возвращающийся
        возможность воображение воробьи восемь восемьдесят воскресенье воскресный воспитание воюю
        впечатление вращение всерьёз вскользь вследствие вспоминать вспышка встреча вторник въедливый
        въезжать въехать выбор выиграть выигрыш выключатель вымыть выносливость выпрыгнуть высокий высыпать
        выучить вычисление вычислительный выяснить вьюнок вьющийся вьётся
        газета галерея гамма гараж география геология гибкость гигант гигантский гигиена гигиенический
        гиппопотам главное глагол гладкий глубина гнездо гнёздышко гогот гололёд горизонт горизонтальный
        горячий гостиная гость грамматика грамотность графика громкоговоритель грузовик группа грушевый
        гудеть гулять гуськом гуща
        дальность движение двойной двоюродный девять дежурный действие деление деятельность джаз джем джинсы
        дирижёр дискуссия длинноногий длинноухий добавление доверие дождаться дождевик дождливый
        доказательство долина домашний дорожка достоинство дощечка дребезжать дрессировка дрожжи дрожит
        дрожь дружба дружелюбный друзья друзьями дубль дыхание дышать дядя
        европейский еда единица единый ежевика ежегодник ежегодный ежедневник ежемесячный ежиха езда ездить
        еле елец еловый ельник ерунда естественный
        ёжится ёжиться ёкнуть ёлочка ёлочки ёмко ёрзать ёрничать ёршик ёршистый
        жаворонок жажда жалюзи жара ждать жевать железнодорожник железо жемчуг жемчужина жечь жжение жжёный
        жжёт живопись жизнерадостный жильё жираф житель жонглёр жужжание жужжать жужжит журавль журнал жюри
        жёлоб жёлтый жёлудь жёсткий
        заблуждение завтрак загадка загадочный загрузка заезд зажечь зажигалка зажужжать заземление зайка
        зайчонок заказ замёрзнуть занятие запятая заряжать зашуршать защищать защищающий заявление звёздный
        здание земляника зеркало зеркальный зигзаг зимнюю зимняя знаки знание зрение зритель зуб зубчатый
        иголка игрушка идея известный издали изжога излагать изменение измерение изъятие изъять изящный
        иллюзия иллюминатор именной индейка инженер инженерный инициатива инструмент интервью интересный
        интересоваться интуиция искусство исправление история исчезнуть итальянский июль июльскую июнь
        йог йога йогин йогиня йогуртница йодид йодирование йодированный йодировать йодистый йотированный
        кабинет кажущийся календарь каллиграфия капюшон кассета кассир качели качество килограмм кислород
        клавиатура классика клещ клюква клюю клюёт клёцки князь коварство коллектив коллекционер коллекция
        колодец комиссия компьютер концентрация концепция коньки коридор коробка корректор кофе кошка
        коэффициент край крайний красота красочный кристалл крошечный круглый крылья кувшинка кузнечик
        кукуруза кукушка культура кухня
        ладонь ландшафт лежать лейка лекарство лестница лестничный летнюю летняя ливень лилия линия лисичка
        ложь лошадь лужайка лучик лучше лыжник лыжный льняной льстить льют льётся любимый любительский люблю
        любовь любой любопытство любуюсь люди люлька люстра лягушка лягушонок лёгкая лёгкий лёгкость лётчик
        магазин майка майонез майский максимум малина мамонт маршрутка массаж масштаб математика материал
        машина маятник мгновение медведь межзвёздный мелочь мелькать меньше местность мечта мешочек миллион
        мимика мимо минимум минута младший многоугольник множество можжевельник мозг мокрый молния молоко
        молочный молчаливый молчание момент монета морковь мороженое мороженщик морозный морщиться мостовая
        мрамор мудрость муравьи мыльница мытьё мышление мягкий мягкость мяч мячик
        набережная навык надежда название наоборот напряжение настойчивый настоящее настроение наушники
        невидимый недвижимость неделя неизвестный неисправность нельзя необходимость необъяснимый
        необъятность необычный неожиданный неподъёмный непременно нижний ножницы ноябрь нужный нырнуть
        нянька
        обед обещание обещающий облако область обложка образец обстоятельство общение общество объезд объект
        объектив объективный объехать объявить объявиться объясняться объятие объятия объёмный обыкновенный
        обычай обычно овощи одежда одиннадцать одиночество одновременно ожог окружающий оловянный опаздывать
        оранжевый орфография осенний осеннюю осенью осторожность ответственность отдых открытие открыть
        отличие отличный отчёт отъезд отъезжать отъехать офлайн охотник очередь очищающий очки ошибка ощупь
        ощущать ощущение
        павильон пальто пальцы пальчик память папа пассажир пассажирский перевернуть переезд переписка
        переплёт перерыв пересечение перестройка пересчёт переходный перчатки печенье пицца пишешь пища
        платье площадь пляж победа поведение повторение погода поддержка подросток подъездная подъездный
        подъезжать подъехать подъём подъёмный поездка поздний поиск покупка польза пользоваться полёт помощь
        понедельник порядок постоянный потрясённый пою появление появляться правило правильность предложение
        предпочтение предъявить прекрасный привет приветствие привлекательность приезжать приехать
        приложение пример причина приятный пробка проведение прогресс произношение профессия процесс
        прощание прыгать прямой птичьи пчела пшеница пыльный пьедестал пятизвёздочный пятнадцать пятница
        пятый
        работа разбежаться развитие раздевалка размер разъединить разъезд разъезжаться разъехаться
        разъярённый разъяснить разъём район рассада рассвет рассеянный рассказ рассказчик рассмешить
        рассмотреть рассуждать растение расчёска расчёт реальный ребёнок режиссёр ремонт репетиция решение
        рисую рожь рубашка русский ручьи рыжий рюкзак рябина
        салют самолёт самолётик самостоятельность сапожник светофор свидетельство сегодняшний сельдь семью
        семья сентябрь серьёзный сжечь синюю сияние скатерть скользить скорость сложность случай смеяться
        смысл снеговик собака совещание современный соединение сознание соловьи сообщение соответствие
        соседний состояние сочинение спасибо специалист спешишь спокойствие среда средство стеклянный
        стесняться столько странный строительство стулья суббота субботний существительное счастливый
        счастье счёт съедать съедобный съезжать съесть съехать съёжиться съёмка съёмный сырники сырой сытый
        сюжет сюрприз
        таблица тайна танцую твёрдый телефон темнота температура терраса территория теряться техника тишина
        товарищ тоже тонна точность традиция трещотка трудность трудный трёхзвёздочный трёхколёсный
        трёхкомнатный трёхэтажный тщательный тысяча тюбик тюльпан тюльпаны тяжёлый тёплый тётя
        убедиться уважение угощение удивление удовольствие уезжать улица улучшить улыбка улыбчивый умение
        университет управление упражняться условие успех усталость утреннюю участие учащийся учительница
        учиться учёба уши уют уютную уютный
        фабрика фамилия фантазия фарфор февраль фейерверк фельетон фиалка фигура физика философия финик
        финиш фиолетовый фокус фольклор форма фото фотоаппарат фотографировать фотоэффект фраза фрукт
        функция футбол футбольный фуфайка фырчать
        хаос характер хвост хижина химия хирург хихиканье хихикать хищник хлебный хмурый хозяин
        хозяйственный хозяйство хоккей хомяк хореография хорошенький хохот хохотать хрупкий хруст хрусталь
        хрустящий художник хуже
        царапина цветной целиться целлофан целлюлоза целый цель цена ценный центнер центр цепочка цеце
        цивилизация циклон цилиндр циркуль цистерна цитата цитрус цифра цокать цоколь цыплёнок цыпочки
        чаепитие чайный чашечка чаща чаще человечек человечество червячок черепаха черничный чертёж четверг
        четыре четырёхколёсный четырёхэтажный чехол чечевица чечётка число чистый читать читаю чувство
        чудовище чуть чутьё чучело чья чёрный чёрточка
        шаг шалаш шапка шахматы шашки шептать шепчешь шесть шеф шины широкий шишечка шишка школа шлейф шнур
        шнурок шорох шоссе шофёр шрифт шуршание шуршать шустрый шутка шёлковый шёпот шёпотом
        щавель щебень щебет щебетать щегол щедрый щекотать щекотка щелчок щенок щенячий щепка щепотка щетина
        щи щипцы щупальце щуриться щучий щёки щёлкать щёлкнуть щёлочь щёточка
        эволюция экзамен экзаменатор экземпляр экипаж экипировка экология экономика экосистема экскурсия
        экспертиза экспорт экспресс эластичный элегантность электричество электроника электроэнергетика
        электроэнергия элемент эмоции эмоция энергия энциклопедия эрудит эскалатор эстафета эстрада этажерка
        этикет эффект эффективный эффектный
        юбилей юбилейную юбка ювелир юг юмор юнга юннат юноша юрисдикция юрист юркий юркнуть юстиция ютиться
        яблоко яблоня явление являться ягода ядро яичница яйцо якорь яма январь янтарь яркая яркий ярмарка
        ярус ясная ясный ястреб ячейка ящерица
        """;

    private static readonly Dictionary<string, string[]> Bundled = new()
    {
        ["EN"] = Build("EN", ShortEn, PracticeEn),
        ["RU"] = Build("RU", ShortRu, PracticeRu)
    };

    private readonly Dictionary<string, string[]> words;
    private readonly Dictionary<string, HashSet<string>> local;
    private readonly Dictionary<(string Layout, string Pattern), string[]> matches = new();

    internal TypingReviewWords(IReadOnlyDictionary<string, string[]> extra)
    {
        local = Bundled.Keys.ToDictionary(layout => layout, layout => (extra?.GetValueOrDefault(layout) ?? [])
            .Where(word => IsWord(word, layout)).Select(word => word.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal));
        words = Bundled.ToDictionary(row => row.Key, row => local[row.Key].Count == 0 ? row.Value
            : row.Value.Concat(local[row.Key]).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
    }

    private static string[] Build(string layout, string shortWords, string practiceWords) =>
        ReadingCourse.ReviewWords(layout).Concat(TypingCurriculum.ReviewWords(layout == "EN")).Concat(shortWords.Split(' '))
            .Concat(practiceWords.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
            .Where(word => IsWord(word, layout)).Select(word => word.ToLowerInvariant())
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

    private static bool IsLexical(string value, string layout) => value is { Length: >= 1 and <= 24 } &&
        value.ToLowerInvariant().All(c => layout == "RU" ? c is >= 'а' and <= 'я' or 'ё' : c is >= 'a' and <= 'z');

    private static bool IsWord(string word, string layout) => IsLexical(word, layout) &&
        (word.Length != 1 || (layout == "RU" ? "авикосуя" : "ai").Contains(char.ToLowerInvariant(word[0])));

    internal string[] Find(string layout, string pattern)
    {
        var key = (layout, pattern);
        if (matches.TryGetValue(key, out var known)) return known;
        if (pattern == " ") return matches[key] = words[layout].Where(word => word.Length is >= 3 and <= 8).ToArray();
        if (!IsLexical(pattern, layout)) return matches[key] = [];

        string lower = pattern.ToLowerInvariant();
        var bank = words[layout];
        if (pattern == lower)
            return matches[key] = bank.Where(word => word != "i" && word.Contains(pattern, StringComparison.Ordinal)).ToArray();

        // Title case can produce an initial uppercase transition. Words in all
        // caps cover a requested uppercase key even if it never starts a word.
        var initial = bank.Where(word => word.StartsWith(lower, StringComparison.Ordinal))
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..]).ToArray();
        if (initial.Any(word => word.StartsWith(pattern, StringComparison.Ordinal)))
            return matches[key] = initial.Where(word => word.StartsWith(pattern, StringComparison.Ordinal)).ToArray();
        if (pattern == pattern.ToUpperInvariant())
            return matches[key] = bank.Where(word => word.Contains(lower, StringComparison.Ordinal))
                .Select(word => word.ToUpperInvariant()).ToArray();
        return matches[key] = [];
    }

    internal string[] Fill(string layout, int length) => words[layout].Where(word => word != "i" && word.Length == length).ToArray();

    internal static string[] Pseudo(string layout, string pattern, bool repeated = false, bool compact = false)
    {
        if (!IsLexical(pattern, layout)) return [];
        bool capitalized = pattern[0] != char.ToLowerInvariant(pattern[0]);
        bool allCaps = pattern.Length > 1 && pattern == pattern.ToUpperInvariant();
        if (!capitalized && pattern.Any(char.IsUpper) ||
            capitalized && !allCaps && pattern.Skip(1).Any(char.IsUpper)) return [];
        string vowels = layout == "RU" ? "аеёиоуыэюя" : "aeiou";
        string[] syllables = layout == "RU" ? ["ра", "пе", "то", "ми", "су", "ле", "на", "во"] :
            ["pe", "ra", "to", "mi", "su", "le", "na", "vo"];
        return vowels.SelectMany((vowel, index) => syllables.Select((syllable, stem) =>
        {
            string sound = repeated ? pattern + vowel + pattern : pattern + vowel;
            string syllableFragment = compact ? syllable[..1] : syllable;
            bool prefix = !repeated && !compact && !capitalized && (index + stem) % 2 != 0;
            string word = prefix ? syllableFragment + sound : sound + syllableFragment;
            return allCaps ? word.ToUpperInvariant() : word;
        })).Distinct(StringComparer.Ordinal).ToArray();
    }

    internal bool FromLocal(string layout, string word) => local[layout].Contains(word.ToLowerInvariant());
}
