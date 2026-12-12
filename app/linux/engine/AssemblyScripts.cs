using System;
using System.Text;

namespace TouchTypingStudio;

internal sealed record AssemblyPiece(int Start, int Length);

internal sealed record AssemblyScript(string Title, string Source, string Template,
                                      string Output, AssemblyPiece[] Pieces);

internal sealed class AssemblyScripts(Random random)
{
    private sealed record Snippet(string Code, string Selection)
    {
        internal Snippet(string code) : this(code, code) { }
    }

    private sealed record Project(string Title, string Template, string Output,
                                  Snippet[] Targets, string[] Distractors);

    private static readonly Project[][] Levels = [
        // Full lines.
        [
            new("Билет в планетарий", """
                ░
                ░
                ░
                ░
                """, "Купол · ряд 4, место 7",
                [
                    new("hall = 'Купол'"),
                    new("row, seat = 4, 7"),
                    new("ticket = f'ряд {row}, место {seat}'"),
                    new("print(f'{hall} · {ticket}')"),
                ],
                ["show = 'Небо мая'", "doors_open = '18:30'", "aisle_seats = (1, 12)"]),
            new("Радиомаяк", """
                ░
                ░
                signal = f'{station} {band} МГц'

                ░
                ░
                """, "Маяк 108 МГц · в эфире",
                [
                    new("station = 'Маяк'"),
                    new("band = 108"),
                    new("status = 'в эфире'"),
                    new("print(f'{signal} · {status}')"),
                ],
                ["antenna = 'восток'", "channels = (102, 105)", "backup = False"]),
            new("Мастерская значков", """
                ░
                ░
                if requested <= ready:
                ░
                ░
                """, "Осталось значков: 3",
                [
                    new("ready = 8"),
                    new("requested = 5"),
                    new("def fulfill(ready, requested):\n    ready -= requested",
                        "    ready -= requested"),
                    new("print(f'Осталось значков: {ready}')"),
                ],
                ["design = 'Луна'", "tray = 'верхняя'", "batch_size = 12"]),
            new("Почтовый штемпель", """
                def stamp(place, hour):
                ░
                ░

                ░
                ░
                """, "ПОРТ · 08:00",
                [
                    new("def postmark(place):\n    city = place.upper()",
                        "    city = place.upper()"),
                    new("def sample(city, hour):\n    return f'{city} · {hour}:00'",
                        "    return f'{city} · {hour}:00'"),
                    new("dispatch = ('порт', '08')"),
                    new("print(stamp(*dispatch))"),
                ],
                ["courier = 'дежурный'", "closing = '19:00'", "counter = 2"]),
            new("Книжная полка", """
                shelf = ['Атлас']
                ░
                ░
                ░
                ░
                """, "Книг: 2 · первой стоит Сказки",
                [
                    new("book = 'Сказки'"),
                    new("shelf.insert(0, book)"),
                    new("label = f'Книг: {len(shelf)}'"),
                    new("print(f'{label} · первой стоит {shelf[0]}')"),
                ],
                ["loan_days = 14", "section = 'детская'", "bookmark = 'синий'"]),
        ],
        // Full lines and individual words.
        [
            new("Чай по рецепту", """
                blend = 'чабрец'
                minutes = 4
                ░
                ░
                drink = f'{░}: {cups} чашки'
                print(f'{drink} за {░} {unit}')
                """, "чабрец: 2 чашки за 4 мин",
                [
                    new("cups = 2"),
                    new("unit = 'мин'"),
                    new("blend = 'мята'", "blend"),
                    new("minutes = 5", "minutes"),
                ],
                ["kettle = 'стальной'", "water_ml = 500", "strong = False"]),
            new("Табло электрички", """
                station = 'Лесная'
                ░
                ░
                sign = ░.░()
                print(f'{sign} · {train}, путь {platform}')
                """, "ЛЕСНАЯ · № 18, путь 2",
                [
                    new("train = '№ 18'"),
                    new("platform = 2"),
                    new("station = 'Садовая'", "station"),
                    new("sample = 'депо'.upper()", "upper"),
                ],
                ["departure = '12:40'", "carriages = 6", "stops_here = True"]),
            new("Лавка мороженого", """
                flavors = ('манго', 'пломбир')
                ░
                pair = separator.░(░)
                ░
                print(f'{dessert}: {pair}')
                """, "Два шарика: манго + пломбир",
                [
                    new("separator = ' + '"),
                    new("topping = ' '.join(('орех', 'какао'))", "join"),
                    new("flavors = ('дыня', 'груша')", "flavors"),
                    new("dessert = 'Два шарика'"),
                ],
                ["cones = 12", "price = 60", "sauce = 'шоколад'"]),
            new("Садовые фонарики", """
                path = ('вход', 'арка', 'сад')
                ░
                ░
                print(f'{lamp}: {░(░)} {unit}')
                """, "Фонари: 3 шт.",
                [
                    new("lamp = 'Фонари'"),
                    new("unit = 'шт.'"),
                    new("size = len(('двор', 'пруд'))", "len"),
                    new("path = ('двор', 'пруд')", "path"),
                ],
                ["color = 'янтарный'", "power = 2", "sensor = True"]),
            new("Карманный компас", """
                title = 'Курс'
                north = 'север'
                ░
                ░
                print(f'{░}: {░} {arrow} {degrees}°')
                """, "Курс: север ↑ 0°",
                [
                    new("arrow = '↑'"),
                    new("degrees = 0"),
                    new("title = 'Ориентир'", "title"),
                    new("north = 'север'", "north"),
                ],
                ["south = 'юг'", "east = 'восток'", "west = 'запад'"]),
        ],
        // Short expressions and full lines.
        [
            new("Карта звёзд", """
                marks = ('Арктур', 'Вега', 'Сириус')
                ░
                name = ░
                total = ░
                ░
                """, "Небо: Сириус из 3",
                [
                    new("caption = 'Небо'"),
                    new("selected = marks[-1]", "marks[-1]"),
                    new("size = len(marks)", "len(marks)"),
                    new("print(f'{caption}: {name} из {total}')"),
                ],
                ["scope = 'север'", "magnification = 8", "visibility = 'ясно'"]),
            new("Точка разворота", """
                ░
                offset = -5
                heading = ░
                drift = ░
                ░
                """, "Курс 225°, снос 5 м",
                [
                    new("turn = 45"),
                    new("bearing = 270 - turn", "270 - turn"),
                    new("distance = abs(offset)", "abs(offset)"),
                    new("print(f'Курс {heading}°, снос {drift} м')"),
                ],
                ["dock = 'восточный'", "trips = 2", "wind = 'запад'"]),
            new("Подсказка квеста", """
                ░
                code = '7'
                prefix = ░
                number = ░
                ░
                """, "Дверь: МАЯ-07",
                [
                    new("key = 'МАЯК'"),
                    new("abbrev = key[:3]", "key[:3]"),
                    new("serial = code.zfill(2)", "code.zfill(2)"),
                    new("print(f'Дверь: {prefix}-{number}')"),
                ],
                ["clue = 'ищи свет'", "tries = 3", "exit_name = 'башня'"]),
            new("Эко-счётчик", """
                ░
                points = ░
                reward = ░
                report = f'Собрано: {points} кг'
                ░
                """, "Собрано: 10 кг · баллы: 5",
                [
                    new("weights = [2, 5, 3]"),
                    new("mass = sum(weights)", "sum(weights)"),
                    new("score = points // 2", "points // 2"),
                    new("print(f'{report} · баллы: {reward}')"),
                ],
                ["material = 'бумага'", "bins = 3", "rounded = True"]),
            new("Витрина пекарни", """
                stock = {'булка': 4, 'хлеб': 2}
                count = ░
                ░
                total = ░
                ░
                """, "Булочки: 4 · 120 руб.",
                [
                    new("quantity = stock.get('булка', 0)", "stock.get('булка', 0)"),
                    new("price = 30"),
                    new("revenue = price * count", "price * count"),
                    new("print(f'Булочки: {count} · {total} руб.')"),
                ],
                ["filling = 'мак'", "tray_count = 2", "offers = ('хлеб', 'бублик')"]),
        ],
        // Two-line blocks with their indentation and smaller fragments.
        [
            new("Уличный термометр", """
                def badge(value):
                ░

                ░
                print(░(░))
                """, "мороз: -3°C",
                [
                    new("def sample(value):\n    mark = 'мороз'\n    return f'{mark}: {value}°C'",
                        "    mark = 'мороз'\n    return f'{mark}: {value}°C'"),
                    new("reading = -1"),
                    new("formatter = badge", "badge"),
                    new("corrected = reading - 2", "reading - 2"),
                ],
                ["season = 'зима'", "outside = True", "forecast = 'снег'"]),
            new("Острова на карте", """
                pins = []
                ░
                for island in islands:
                ░
                print(░, ░)
                """, "2 КИТОВЫЙ / ЛИСИЙ",
                [
                    new("islands = ['Лисий', 'Китовый']"),
                    new("def pin(pins, island):\n    pins.append(island.upper())\n    pins.sort()",
                        "    pins.append(island.upper())\n    pins.sort()"),
                    new("total = len(pins)", "len(pins)"),
                    new("labels = ' / '.join(pins)", "' / '.join(pins)"),
                ],
                ["scale = 5000", "area = 'север'", "marked = False"]),
            new("Тихий час", """
                ░
                if ░:
                ░
                else:
                    text, icon = 'День', '☀'
                ░
                """, "☾ Тихий час",
                [
                    new("hour = 21"),
                    new("quiet = hour >= 20", "hour >= 20"),
                    new("def quiet_sign():\n    text = 'Тихий час'\n    icon = '☾'",
                        "    text = 'Тихий час'\n    icon = '☾'"),
                    new("print(f'{icon} {text}')"),
                ],
                ["hallway = 'восточный'", "morning = 8", "volume = 4"]),
            new("Ремонт велосипеда", """
                ░
                count = 0
                while ░:
                ░
                ░
                """, "Подтянуто: 3",
                [
                    new("bolts = 3"),
                    new("remaining = bolts > 0", "bolts > 0"),
                    new("def tighten(count, bolts):\n    count += 1\n    bolts -= 1",
                        "    count += 1\n    bolts -= 1"),
                    new("print(f'Подтянуто: {count}')"),
                ],
                ["wheel_size = 26", "spares = 4", "tool = 'ключ'"]),
            new("Бирки для сада", """
                def label(plant, day):
                ░

                ░
                print(label(░, ░))
                """, "Тимьян · день 5",
                [
                    new("def sample(plant, day):\n    name = plant.title()\n    return f'{name} · день {day}'",
                        "    name = plant.title()\n    return f'{name} · день {day}'"),
                    new("beds = ['тимьян', 'мята']"),
                    new("first = beds[0]", "beds[0]"),
                    new("elapsed = 3 + 2", "3 + 2"),
                ],
                ["soil = 'песок'", "water_ml = 250", "shade = True"]),
        ],
        // A mix of selections in longer code structures.
        [
            new("Лунный журнал", """
                phase_names = ('серп', 'диск')
                ░

                def describe(phase, number):
                ░

                print(describe(░[0], ░))
                """, "Серп: день 6",
                [
                    new("day = 5"),
                    new("def heading(phase, number):\n    title = phase.capitalize()\n    return f'{title}: день {number}'",
                        "    title = phase.capitalize()\n    return f'{title}: день {number}'"),
                    new("phase_names = ('полнолуние',)", "phase_names"),
                    new("next_day = day + 1", "day + 1"),
                ],
                ["seeing = 'хорошая'", "clock = '23:15'", "filter_used = False"]),
            new("Азбука Морзе", """
                alphabet = {'S': '...', 'O': '---'}
                message = 'SOS'
                ░
                code = separator.join(
                    ░ for letter in ░
                )
                ░
                """, "... --- ...",
                [
                    new("separator = ' '"),
                    new("symbol = alphabet[letter]", "alphabet[letter]"),
                    new("message = 'SO'", "message"),
                    new("print(code)"),
                ],
                ["dot = '.'", "dash = '-'", "pause_ms = 80"]),
            new("Парад роботов", """
                crew = ('Рэй', 'Искра', 'Маяк')
                ░
                for bot in ░:
                ░
                print('Лидеры:', ░)
                """, "Лидеры: Искра / Маяк",
                [
                    new("shortlist = []"),
                    new("crew = ('Сфера',)", "crew"),
                    new("def nominate(bot, shortlist):\n    if len(bot) > 3:\n        shortlist.append(bot)",
                        "    if len(bot) > 3:\n        shortlist.append(bot)"),
                    new("names = ' / '.join(shortlist)", "' / '.join(shortlist)"),
                ],
                ["mode = 'марш'", "batteries = 4", "speed = 2"]),
            new("Карманный список", """
                inventory = 'скотч,ключ,карта'
                items = ░
                ordered = ░(items)
                report = ░[0]
                ░
                """, "Первый предмет: карта",
                [
                    new("entries = inventory.split(',')", "inventory.split(',')"),
                    new("sample = sorted(['чай', 'рис'])", "sorted"),
                    new("ordered = ['бинт', 'книга']", "ordered"),
                    new("print(f'Первый предмет: {report}')"),
                ],
                ["pocket = 'боковой'", "capacity = 8", "waterproof = True"]),
            new("Турнир во дворе", """
                teams = {'Совы': 2, 'Лисы': 3}
                bonus = 1
                ░
                points = ░ + bonus
                label = winner.░()
                ░
                """, "ЛИСЫ: 4 очка",
                [
                    new("winner = max(teams, key=teams.get)"),
                    new("score = teams[winner]", "teams[winner]"),
                    new("name = 'игрок'.upper()", "upper"),
                    new("print(f'{label}: {points} очка')"),
                ],
                ["field = 'школьный двор'", "rounds = 3", "tie = False"]),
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
                                  project.Output, pieces);
    }
}
