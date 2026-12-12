using System;
using System.Text;

namespace TouchTypingStudio;

internal sealed record AssemblyPiece(int Start, int Length);

internal sealed record AssemblyPreview(string Kind, string Caption, string Start, string First, string Second, string Third);

internal sealed record AssemblyScript(string Title, string Source, string Template,
                                      string Output, AssemblyPiece[] Pieces, AssemblyPreview Preview);

internal sealed class AssemblyScripts(Random random)
{
    private sealed record Snippet(string Code, string Selection)
    {
        internal Snippet(string code) : this(code, code) { }
    }

    private sealed record Project(string Title, AssemblyPreview Preview, string Template, string Output,
                                  Snippet[] Targets, string[] Distractors);

    private static readonly Project[][] Levels = [
        // An erased voice. Full lines.
        [
            new("Почта для мёртвых", new("ticket", "АНОНИМНОЕ ПИСЬМО",
                "Отправитель исчез семь лет назад", "На конверте имя Ники", "На письме метка подполья", "Осталась одна строчка"), """
                ░
                ░
                ░
                ░
                """, "Ника • Проверь голосовую почту",
                [
                    new("sender = 'Ника'"),
                    new("mark = ' • '"),
                    new("line = 'Проверь голосовую почту'"),
                    new("print(sender, line, sep=mark)"),
                ],
                ["year = 2093", "priority = 'низкий'", "ad = 'Будь как все'"]),
            new("Нулевой абонент", new("signal", "БОБИНА № 0",
                "После гудков слышен шёпот", "Кто-то назвал частоту", "Голос называет канал", "На плёнке знакомый припев"), """
                ░
                ░
                radio = f'{band} {unit}'

                ░
                ░
                """, "99.1 FM · Ника, дубль 0",
                [
                    new("band = 99.1"),
                    new("unit = 'FM'"),
                    new("voice = 'Ника, дубль 0'"),
                    new("print(f'{radio} · {voice}')"),
                ],
                ["duration = 9", "studio = 'верхняя'", "noise = True"]),
            new("Пять секунд вне закона", new("score", "ЗАПРЕТ НА ЭФИР",
                "Ники нет в сетке КОНТУРа", "Слышны восемь секунд записи", "Три секунды занял гудок", "Остаток запрещён к показу"), """
                ░
                ░
                if tone < clip:
                ░
                ░
                """, "Голос Ники · 5 с",
                [
                    new("clip = 8"),
                    new("tone = 3"),
                    new("def trim(clip, tone):\n    clip -= tone",
                        "    clip -= tone"),
                    new("print(f'Голос Ники · {clip} с')"),
                ],
                ["price = 0", "show = 'Тихий час'", "mute = True"]),
            new("Имя под чёрной полосой", new("label", "СТЁРТЫЕ ТИТРЫ",
                "В титрах одна чёрная полоса", "Под ней видны четыре буквы", "Возвращаем имя в титры", "Последний дубль спасён"), """
                def restore(name, take):
                ░
                ░

                ░
                ░
                """, "НИКА · дубль 07",
                [
                    new("def lettering(name):\n    title = name.upper()",
                        "    title = name.upper()"),
                    new("def sample(title, take):\n    return f'{title} · дубль {take}'",
                        "    return f'{title} · дубль {take}'"),
                    new("credits = ('ника', '07')"),
                    new("print(restore(*credits))"),
                ],
                ["font = 'моно'", "reel = 'чистовая'", "ad = 'Слушай КОНТУР'"]),
            new("Индекс запрещённых", new("poster", "ЧЁРНЫЙ СПИСОК",
                "КОНТУР опубликовал новый запрет", "Первая фамилия закрашена", "Под краской псевдоним Ники", "В списке две записи"), """
                banned = ['Хор']
                ░
                ░
                ░
                ░
                """, "Ника · запрет 01 из 2",
                [
                    new("singer = 'Ника'"),
                    new("banned.insert(0, singer)"),
                    new("label = f'01 из {len(banned)}'"),
                    new("print(f'{banned[0]} · запрет {label}')"),
                ],
                ["station = 'КОНТУР'", "appeal = False", "bulletin = 303"]),
        ],
        // The trail of Echo. Lines and words.
        [
            new("Эксплойт на виниле", new("receipt", "СЕКРЕТНАЯ ДОРОЖКА",
                "Пластинка крутится без звука", "В канавке спрятаны тринадцать тактов", "Обложка скрывает короткое имя", "На дорожке слышен позывной"), """
                name = 'Эхо'
                beats = 13
                ░
                ░
                label = f'{category} «{░}»'
                print(f'{label} · {░} {unit}')
                """, "Эксплойт «Эхо» · 13 тактов",
                [
                    new("category = 'Эксплойт'"),
                    new("unit = 'тактов'"),
                    new("name = 'Маяк'",
                        "name"),
                    new("beats = 7",
                        "beats"),
                ],
                ["label_color = 'охра'", "speed = 33", "side = 'Б'"]),
            new("Кино для пустого зала", new("ticket", "ЗАКРЫТЫЙ СЕАНС",
                "У входа ни одного зрителя", "На билете название «Эхо»", "В кадре высветился ноль", "На экране адрес тайного клуба"), """
                room = 'ангар'
                ░
                ░
                sign = ░.░()
                print(f'{sign} {hall} · {movie}')
                """, "АНГАР 0 · Эхо",
                [
                    new("movie = 'Эхо'"),
                    new("hall = 0"),
                    new("room = 'Клуб'",
                        "room"),
                    new("sample = 'сцена'.upper()",
                        "upper"),
                ],
                ["showtime = '03:22'", "rows = 6", "curtain = True"]),
            new("Кассета с двумя днами", new("receipt", "ПЛЁНКА БЕЗ МАРКИ",
                "На стороне А только шипение", "Послушайте обе стороны", "Два слова складываются в фразу", "Второй голос принадлежит Нике"), """
                voices = ('Эхо', 'проснётся')
                ░
                phrase = sep.░(░)
                ░
                print(f'{label} · {phrase}')
                """, "Сторона Б · Эхо проснётся",
                [
                    new("sep = ' '"),
                    new("track = ' '.join(('шорох', 'снег'))",
                        "join"),
                    new("voices = ('повтор', 'шум')",
                        "voices"),
                    new("label = 'Сторона Б'"),
                ],
                ["minutes = 90", "noise = 60", "speed = 'обычная'"]),
            new("Туннель под студией", new("compass", "ЗАБЫТАЯ ВЕТКА",
                "Последний поезд ушёл без номера", "На стенах знак «Эха»", "Осталось сосчитать станции", "Линия уходит под студию"), """
                route = ('порт', 'депо', 'студия')
                ░
                ░
                print(f'{line} · {░(░)} {unit}')
                """, "Ветка «Эхо» · 3 станции",
                [
                    new("line = 'Ветка «Эхо»'"),
                    new("unit = 'станции'"),
                    new("count = len(('двор', 'крыша'))",
                        "len"),
                    new("route = ('площадь', 'мост')",
                        "route"),
                ],
                ["fare = 0", "conductor = 'Спит'", "printed = False"]),
            new("Лифт без кабины", new("signal", "ЭТАЖ МИНУС ОДИН",
                "Лифт забрали, кнопки горят", "Стрелка смотрит вниз", "Звук идёт из подвала", "На двери табличка с надписью"), """
                title = 'Студия'
                name = 'Эхо'
                ░
                ░
                print(f'{░} «{░}» {arrow} {floor}')
                """, "Студия «Эхо» ↓ -1",
                [
                    new("arrow = '↓'"),
                    new("floor = -1"),
                    new("title = 'Офис'",
                        "title"),
                    new("name = 'КОНТУР'",
                        "name"),
                ],
                ["roof = 10", "bell = 'до'", "left = '←'"]),
        ],
        // Censored recordings. Expressions and lines.
        [
            new("Три дубля тишины", new("poster", "УТЕЧКА ИЗ СТУДИИ",
                "На плёнке три звуковых дорожки", "КОНТУР пометил запись как брак", "На последней дорожке вдох Ники", "Других копий нет"), """
                tracks = ('Шум', 'Тишина', 'Вдох')
                ░
                name = ░
                total = ░
                ░
                """, "Брак · Вдох, дубль 3",
                [
                    new("stamp = 'Брак'"),
                    new("last = tracks[-1]",
                        "tracks[-1]"),
                    new("size = len(tracks)",
                        "len(tracks)"),
                    new("print(f'{stamp} · {name}, дубль {total}')"),
                ],
                ["room = 'под крышей'", "rig = 'медь'", "loop = False"]),
            new("Голос из зазеркалья", new("compass", "ОБРАТНАЯ СТОРОНА",
                "Последнее слово записано наоборот", "На плёнке видны четыре знака", "Слышно первое слово", "В слове четыре буквы"), """
                tape = 'УВИЖ'
                ░
                word = ░
                length = ░
                ░
                """, "ЖИВУ · 4 буквы",
                [
                    new("unit = 'буквы'"),
                    new("heard = tape[::-1]",
                        "tape[::-1]"),
                    new("size = len(word)",
                        "len(word)"),
                    new("print(f'{word} · {length} {unit}')"),
                ],
                ["side = 'А'", "screens = 2", "echo = False"]),
            new("Дело без фамилии", new("ticket", "РЕЕСТР ЗАПРЕТОВ",
                "На кассете нет фамилии", "Серия совпала с архивом КОНТУРа", "Сохранились только три буквы", "У записи появился номер"), """
                issue = '7'
                ░
                prefix = ░
                number = ░
                ░
                """, "Запрет № ГОЛ-07",
                [
                    new("series = 'ГОЛОС'"),
                    new("mark = series[:3]",
                        "series[:3]"),
                    new("serial = issue.zfill(2)",
                        "issue.zfill(2)"),
                    new("print(f'Запрет № {prefix}-{number}')"),
                ],
                ["case = 'опечатано'", "copies = 0", "hall = 'Своды'"]),
            new("Секунды на чёрном рынке", new("score", "ПРОПАВШЕЕ ВРЕМЯ",
                "У песни вырезали три куска", "Нашли три обрывка ленты", "Они длятся десять секунд", "Хватит на пять тактов"), """
                ░
                seconds = ░
                bars = ░
                report = f'Возвращено {seconds} с'
                ░
                """, "Возвращено 10 с · тактов 5",
                [
                    new("clips = [2, 5, 3]"),
                    new("length = sum(clips)",
                        "sum(clips)"),
                    new("size = seconds // 2",
                        "seconds // 2"),
                    new("print(f'{report} · тактов {bars}')"),
                ],
                ["reel = 'чистовая'", "tags = 3", "sealed = True"]),
            new("Куплет под грифом", new("receipt", "ДЛЯ СЛУЖЕБНОГО УХА",
                "Цензоры вычеркнули припев", "В архиве осталось четыре копии", "Каждая по 30 секунд", "Чистый звук длится две минуты"), """
                stock = {'песня': 4, 'речь': 2}
                count = ░
                ░
                total = ░
                ░
                """, "Плёнок 4 · 120 с без цензуры",
                [
                    new("copies = stock.get('песня', 0)",
                        "stock.get('песня', 0)"),
                    new("duration = 30"),
                    new("length = count * duration",
                        "count * duration"),
                    new("print(f'Плёнок {count} · {total} с без цензуры')"),
                ],
                ["channel = '0'", "interval = 9", "silence = False"]),
        ],
        // Going live. Include multiline blocks.
        [
            new("Красная кнопка", new("signal", "ПУЛЬТ «ЭХА»",
                "Стрелка застыла у нуля", "Слышен гул усилителя", "Запись звучит слишком тихо", "Голос вышел на нужный уровень"), """
                def meter(value):
                ░

                ░
                print(░(░))
                """, "Голос Ники · -3 дБ",
                [
                    new("def sample(value):\n    name = 'Голос Ники'\n    return f'{name} · {value} дБ'",
                        "    name = 'Голос Ники'\n    return f'{name} · {value} дБ'"),
                    new("reading = -9"),
                    new("formatter = meter",
                        "meter"),
                    new("corrected = reading + 6",
                        "reading + 6"),
                ],
                ["reverb = 2", "limit = 0", "tapes = 5"]),
            new("Заговор крыш", new("compass", "НЕЗАВИСИМЫЕ СТАНЦИИ",
                "Кто рискнёт поставить эту песню?", "Маяк и Лис готовы", "Имена появляются на табло", "Обе станции ответили"), """
                names = []
                ░
                for radio in stations:
                ░
                print(░, ░)
                """, "2 ЛИС / МАЯК",
                [
                    new("stations = ['Маяк', 'Лис']"),
                    new("def call(names, radio):\n    names.append(radio.upper())\n    names.sort()",
                        "    names.append(radio.upper())\n    names.sort()"),
                    new("total = len(names)",
                        "len(names)"),
                    new("label = ' / '.join(names)",
                        "' / '.join(names)"),
                ],
                ["hour = 12", "tower = 'восток'", "live = False"]),
            new("Полночь по КОНТУРу", new("poster", "ОКНО ДЛЯ «ЭХА»",
                "КОНТУР заканчивает вещание", "Часы на башне пробили полночь", "Сетка КОНТУРа опустела", "Микрофон переходит подполью"), """
                ░
                if ░:
                ░
                else:
                    voice, show = 'Диктор', 'Сводка'
                ░
                """, "Ника • Живой эфир",
                [
                    new("hour = 0"),
                    new("midnight = hour == 0",
                        "hour == 0"),
                    new("def night():\n    voice = 'Ника'\n    show = 'Живой эфир'",
                        "    voice = 'Ника'\n    show = 'Живой эфир'"),
                    new("print(f'{voice} • {show}')"),
                ],
                ["pause = 2", "rise = 8", "delay = 4"]),
            new("До щелчка", new("score", "ПОСЛЕДНЯЯ СКЛЕЙКА",
                "Три куска ленты в разных руках", "Вся плёнка на столе", "Проверяем каждый кусок", "На катушке снова целая песня"), """
                ░
                joined = 0
                while ░:
                ░
                ░
                """, "Склеено 3 из 3 · мастер готов",
                [
                    new("cuts = 3"),
                    new("remaining = cuts > 0",
                        "cuts > 0"),
                    new("def edit(joined, cuts):\n    joined += 1\n    cuts -= 1",
                        "    joined += 1\n    cuts -= 1"),
                    new("print(f'Склеено {joined} из 3 · мастер готов')"),
                ],
                ["silent = 26", "speed = 4", "seal = 'красная'"]),
            new("Чужое имя в титрах", new("label", "ПРАВО НА ГОЛОС",
                "КОНТУР приписал песню диктору", "Раскрываем настоящие титры", "Два имени в черновике", "Возвращаем Нике её песню"), """
                def credit(name, track):
                ░

                ░
                print(credit(░, ░))
                """, "Ника · трек 05",
                [
                    new("def sample(name, track):\n    author = name.title()\n    return f'{author} · трек {track:02d}'",
                        "    author = name.title()\n    return f'{author} · трек {track:02d}'"),
                    new("artists = ['ника', 'диктор']"),
                    new("lead = artists[0]",
                        "artists[0]"),
                    new("index = 3 + 2",
                        "3 + 2"),
                ],
                ["label = 'КОНТУР'", "minutes = 4", "muted = True"]),
        ],
        // The city answers. Mix ranges inside longer snippets.
        [
            new("Песня под арестом", new("poster", "ПИРАТСКАЯ ПРЕМЬЕРА",
                "До конца запрета ещё год", "Пятый дубль прервал цензор", "Шестую попытку никто не заглушит", "Вступление слышно в каждом районе"), """
                artists = ('ника', 'диктор')
                ░

                def announce(name, take):
                ░

                print(announce(░[0], ░))
                """, "Ника · дубль 6 в эфире",
                [
                    new("tries = 5"),
                    new("def sample(name, take):\n    artist = name.capitalize()\n    return f'{artist} · дубль {take} в эфире'",
                        "    artist = name.capitalize()\n    return f'{artist} · дубль {take} в эфире'"),
                    new("artists = ('ведущий',)",
                        "artists"),
                    new("next_take = tries + 1",
                        "tries + 1"),
                ],
                ["label = 'под запретом'", "clock = '23:15'", "mute = True"]),
            new("Послание в шуме", new("signal", "ПОСЛАНИЕ НИКИ",
                "Шум складывается в слова", "В эфир прорвалось первое слово", "На вокзале слышна пара слов", "Город подхватывает последнюю строку"), """
                lyrics = {3: 'здесь', 1: 'Я', 2: 'всё ещё'}
                order = (1, 2, 3)
                ░
                message = space.join(
                    ░ for n in ░
                )
                ░
                """, "Ника: Я всё ещё здесь",
                [
                    new("space = ' '"),
                    new("word = lyrics[n]",
                        "lyrics[n]"),
                    new("order = (2, 3, 1)",
                        "order"),
                    new("print('Ника:', message)"),
                ],
                ["replay = False", "delay = 9", "song = 'Тишина'"]),
            new("Радио без хозяина", new("score", "ОТКЛИК С УЛИЦ",
                "Станции передают песню друг другу", "Три ответа в наушниках", "Только два передают песню целиком", "Позывные читают в эфире"), """
                radios = {'Лис': 0, 'Искра': 1, 'Маяк': 1}
                ░
                for name in ░:
                ░
                print('Ника в эфире:', ░)
                """, "Ника в эфире: Искра / Маяк",
                [
                    new("live = []"),
                    new("radios = {'Звон': 1}",
                        "radios"),
                    new("def choose(radios, name, live):\n    if radios[name]:\n        live.append(name)",
                        "    if radios[name]:\n        live.append(name)"),
                    new("signals = ' / '.join(live)",
                        "' / '.join(live)"),
                ],
                ["volume = 40", "frames = 4", "screen = 2"]),
            new("Хит вне закона", new("label", "ГОРОДСКОЙ ХИТ-ПАРАД",
                "Жители сами выбирают первую песню", "Три имени в списке", "Голосование закрыто", "Запрет КОНТУРа сорван"), """
                votes = {'Шум': 8, 'Ника': 91, 'Гимн': 4}
                order = ░(votes, key=votes.get, reverse=True)
                voice = ░[0]
                total = ░[voice]
                ░
                """, "Ника · 91 голос",
                [
                    new("chart = sorted(votes)",
                        "sorted"),
                    new("order = ['Гимн', 'Пауза']",
                        "order"),
                    new("votes = {'Пауза': 10}",
                        "votes"),
                    new("print(f'{voice} · {total} голос')"),
                ],
                ["price = 0", "capacity = 8", "studio = 'верхняя'"]),
            new("Пять крыш поют", new("signal", "ГИМН ПОДПОЛЬЯ",
                "Эфир уходит на крыши", "Первыми ответили четыре крыши", "Пятая вышла на связь", "Позывной Ники разносится над городом"), """
                signals = {'Ника': 4, 'Шум': 1}
                last = 1
                ░
                roofs = ░ + last
                call = singer.░()
                ░
                """, "НИКА · 5 крыш поют",
                [
                    new("singer = max(signals, key=signals.get)"),
                    new("count = signals[singer]",
                        "signals[singer]"),
                    new("title = 'песня'.upper()",
                        "upper"),
                    new("print(f'{call} · {roofs} крыш поют')"),
                ],
                ["crew = 'Эхо'", "length = 3", "preview = False"]),
        ],
    ];

    // Draw without replacement at each difficulty. On an immediate replay,
    // even the boundary between two shuffled decks must offer a new project.
    private readonly Project[][] decks = Array.ConvertAll(Levels, items => (Project[])items.Clone());
    private readonly int[] positions = new int[Levels.Length];

    internal AssemblyScript[] Deal()
    {
        var scripts = new AssemblyScript[decks.Length];
        for (int level = 0; level < decks.Length; level++)
        {
            Project[] deck = decks[level];
            if (positions[level] % deck.Length == 0)
            {
                var last = positions[level] == 0 ? null : deck[^1];
                random.Shuffle(deck);
                if (deck.Length > 1 && deck[0] == last)
                    (deck[0], deck[1]) = (deck[1], deck[0]);
                positions[level] = 0;
            }
            scripts[level] = Build(deck[positions[level]++], random);
        }
        return scripts;
    }

    private static AssemblyScript Build(Project project, Random random)
    {
        int[] order = [0, 1, 2, 3];
        random.Shuffle(order);
        if (order is [0, 1, 2, 3])
            (order[0], order[1]) = (order[1], order[0]);

        string[] distractors = (string[])project.Distractors.Clone();
        random.Shuffle(distractors);

        var source = new StringBuilder();
        var pieces = new AssemblyPiece[order.Length];
        for (int position = 0; position < order.Length; position++)
        {
            if (position > 0)
                source.Append(distractors[position - 1]).Append('\n');

            int target = order[position];
            Snippet snippet = project.Targets[target];
            int offset = snippet.Code.IndexOf(snippet.Selection, StringComparison.Ordinal);
            pieces[target] = new AssemblyPiece(source.Length + offset, snippet.Selection.Length);
            source.Append(snippet.Code).Append('\n');
        }

        return new AssemblyScript(project.Title, source.ToString(), project.Template.ReplaceLineEndings("\n") + "\n",
                                  project.Output, pieces, project.Preview);
    }
}
