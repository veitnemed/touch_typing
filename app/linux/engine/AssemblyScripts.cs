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
        // Full lines.
        [
            new("Последнее место в зале", new("ticket", "СВОБОДНЫЙ ПОКАЗ",
                "Билет КОНТУРа ждёт замены", "Зал «Своды»", "Ряд 4 · место 7", "Бесплатное место отмечено"), """
                ░
                ░
                ░
                ░
                """, "Своды · ряд 4, место 7",
                [
                    new("hall = 'Своды'"),
                    new("row, seat = 4, 7"),
                    new("ticket = f'ряд {row}, место {seat}'"),
                    new("print(f'{hall} · {ticket}')"),
                ],
                ["show = 'Пыль на стекле'", "doors_open = '18:30'", "aisle_seats = (1, 12)"]),
            new("Заголовок для ночного канала", new("signal", "НОЧНОЙ ЭФИР",
                "На заставке ещё имя КОНТУРа", "Студия «Парус»", "Номер канала 108", "Запись хора готова"), """
                ░
                ░
                signal = f'{station} · канал {channel}'

                ░
                ░
                """, "Парус · канал 108 · в эфире",
                [
                    new("station = 'Парус'"),
                    new("channel = 108"),
                    new("status = 'в эфире'"),
                    new("print(f'{signal} · {status}')"),
                ],
                ["studio = 'верхняя'", "editions = (102, 105)", "preview = False"]),
            new("Резерв ночного эфира", new("score", "ЭКРАНЫ КОНТУРА",
                "Решите, где прервётся реклама", "В сети восемь экранов", "Пять займёт подпольный клип", "Остальные экраны ждут своей очереди"), """
                ░
                ░
                if requested <= ready:
                ░
                ░
                """, "Свободно экранов: 3",
                [
                    new("ready = 8"),
                    new("requested = 5"),
                    new("def reserve(ready, requested):\n    ready -= requested",
                        "    ready -= requested"),
                    new("print(f'Свободно экранов: {ready}')"),
                ],
                ["floor = 'нулевой'", "row = 'задний'", "capacity = 12"]),
            new("Плашка к открытию", new("label", "ВРЕМЯ ПОКАЗА",
                "Пустая плашка вместо логотипа", "Название станет заглавными", "На плашке появится час", "Назначено время для двора"), """
                def stamp(place, hour):
                ░
                ░

                ░
                ░
                """, "ДВОР · 08:00",
                [
                    new("def heading(place):\n    city = place.upper()",
                        "    city = place.upper()"),
                    new("def sample(city, hour):\n    return f'{city} · {hour}:00'",
                        "    return f'{city} · {hour}:00'"),
                    new("dispatch = ('двор', '08')"),
                    new("print(stamp(*dispatch))"),
                ],
                ["font = 'крупный'", "closing = '19:00'", "screen = 2"]),
            new("Хор выходит первым", new("label", "ПОРЯДОК ЭФИРА",
                "Заставка КОНТУРа стоит первой", "В программе появится хор", "Хор поставлен перед заставкой", "В программе два номера"), """
                program = ['Заставка']
                ░
                ░
                ░
                ░
                """, "К началу: Хор · всего номеров 2",
                [
                    new("number = 'Хор'"),
                    new("program.insert(0, number)"),
                    new("label = f'всего номеров {len(program)}'"),
                    new("print(f'К началу: {program[0]} · {label}')"),
                ],
                ["rehearsal = 'двор'", "seconds = 14", "subtitle = False"]),
        ],
        // Full lines and individual words.
        [
            new("Цвет на четыре минуты", new("receipt", "ПЛАН ПОДСВЕТКИ",
                "КОНТУР оставил холодную подсветку", "Включатся две панели", "Время показа в минутах", "Подготовлен янтарный свет"), """
                color = 'янтарный'
                minutes = 4
                ░
                ░
                label = f'Свет {░} · {panels} панели'
                print(f'{label} на {░} {unit}')
                """, "Свет янтарный · 2 панели на 4 мин",
                [
                    new("panels = 2"),
                    new("unit = 'мин'"),
                    new("color = 'меловой'", "color"),
                    new("minutes = 5", "minutes"),
                ],
                ["surface = 'стекло'", "brightness = 50", "fade = False"]),
            new("Второй экран", new("ticket", "СЕТКА ПОКАЗА",
                "Какой экран сменит рекламу?", "Назначен выпуск № 18", "Второй экран свободен", "Для зала «Арка» готов заголовок"), """
                room = 'Арка'
                ░
                ░
                sign = ░.░()
                print(f'{sign} · {episode}, экран {screen}')
                """, "АРКА · № 18, экран 2",
                [
                    new("episode = '№ 18'"),
                    new("screen = 2"),
                    new("room = 'Двор'", "room"),
                    new("sample = 'своды'.upper()", "upper"),
                ],
                ["airtime = '12:40'", "rooms = 6", "preview = True"]),
            new("Новое сочетание для витрины", new("receipt", "ДВА ЦВЕТА",
                "Новая витрина ждёт палитру", "Два цвета через «+»", "Подготовлена подпись", "Пара оттенков для показа"), """
                colors = ('охра', 'индиго')
                ░
                pair = separator.░(░)
                ░
                print(f'{caption}: {pair}')
                """, "Палитра: охра + индиго",
                [
                    new("separator = ' + '"),
                    new("tint = ' '.join(('медь', 'серебро'))", "join"),
                    new("colors = ('шалфей', 'мел')", "colors"),
                    new("caption = 'Палитра'"),
                ],
                ["layers = 12", "width = 60", "background = 'матовый'"]),
            new("Стрелки для нулевого", new("signal", "СХЕМА ВЫСТАВКИ",
                "В схеме появится нулевой этаж", "Добавлены отметки", "Считаем поштучно", "У схемы три остановки"), """
                path = ('арка', 'фойе', 'нулевой')
                ░
                ░
                print(f'{caption}: {░(░)} {unit}')
                """, "Метки: 3 шт.",
                [
                    new("caption = 'Метки'"),
                    new("unit = 'шт.'"),
                    new("size = len(('двор', 'крыша'))", "len"),
                    new("path = ('двор', 'крыша')", "path"),
                ],
                ["color = 'янтарный'", "size_px = 2", "preview = True"]),
            new("Указатель вместо эмблемы", new("compass", "ТАБЛИЧКА У ЛИФТА",
                "Эмблему сменит указатель", "Стрелка вверх", "Угол 0°", "Кнопка добавлена в макет"), """
                title = 'Указатель'
                target = 'в зал'
                ░
                ░
                print(f'{░}: {░} {arrow} {degrees}°')
                """, "Указатель: в зал ↑ 0°",
                [
                    new("arrow = '↑'"),
                    new("degrees = 0"),
                    new("title = 'Этаж'", "title"),
                    new("target = 'на крышу'", "target"),
                ],
                ["floor = 'нулевой'", "font = 'узкий'", "left = '←'"]),
        ],
        // Short expressions and full lines.
        [
            new("Третий фрагмент на афише", new("poster", "ПРОГРАММА",
                "Соберите афишу без речи директора", "Раздел «Ночь»", "Выбрана запись «Шёпот»", "В программе три записи"), """
                tracks = ('Стекло', 'Шаги', 'Шёпот')
                ░
                name = ░
                total = ░
                ░
                """, "Ночь: Шёпот из 3",
                [
                    new("caption = 'Ночь'"),
                    new("selected = tracks[-1]", "tracks[-1]"),
                    new("size = len(tracks)", "len(tracks)"),
                    new("print(f'{caption}: {name} из {total}')"),
                ],
                ["room = 'под крышей'", "seconds = 8", "loop = False"]),
            new("Разворот стрелки на стене", new("compass", "МАКЕТ КАДРА",
                "Выберите новый угол указателя", "Поворот на 45°", "Стрелка стоит под углом 225°", "Учтён сдвиг на 5 пикселей"), """
                ░
                offset = -5
                heading = ░
                drift = ░
                ░
                """, "Угол 225° · сдвиг 5 пикселей",
                [
                    new("turn = 45"),
                    new("bearing = 270 - turn", "270 - turn"),
                    new("distance = abs(offset)", "abs(offset)"),
                    new("print(f'Угол {heading}° · сдвиг {drift} пикселей')"),
                ],
                ["layer = 'стрелка'", "screens = 2", "mirror = False"]),
            new("Короткое имя для афиши", new("ticket", "МЕТКА МАКЕТА",
                "Длинное имя не помещается на афише", "Серия «ВЫВЕСКА»", "Первые буквы ВЫВ", "Номер дополнен нулём"), """
                ░
                issue = '7'
                prefix = ░
                number = ░
                ░
                """, "Афиша: ВЫВ-07",
                [
                    new("series = 'ВЫВЕСКА'"),
                    new("abbrev = series[:3]", "series[:3]"),
                    new("serial = issue.zfill(2)", "issue.zfill(2)"),
                    new("print(f'Афиша: {prefix}-{number}')"),
                ],
                ["paper = 'серый'", "editions = 3", "hall = 'Своды'"]),
            new("Бумага для новых объявлений", new("score", "ЛИСТЫ НА ЗАМЕНУ",
                "Подготовьте бумагу вместо старых афиш", "2 кг + 5 кг + 3 кг", "Общий вес 10 кг", "Получилось пять пачек по 2 кг"), """
                ░
                points = ░
                reward = ░
                report = f'Бумага: {points} кг'
                ░
                """, "Бумага: 10 кг · пачек: 5",
                [
                    new("weights = [2, 5, 3]"),
                    new("mass = sum(weights)", "sum(weights)"),
                    new("score = points // 2", "points // 2"),
                    new("print(f'{report} · пачек: {reward}')"),
                ],
                ["poster = 'Конец рекламы'", "trays = 3", "both_sides = True"]),
            new("Четыре немых кадра", new("receipt", "ДЛИТЕЛЬНОСТЬ ПОКАЗА",
                "Подсчитайте паузу в сетке КОНТУРа", "Четыре немых кадра", "Кадр держится 30 секунд", "В эфире будет две минуты тишины"), """
                stock = {'немой': 4, 'речь': 2}
                count = ░
                ░
                total = ░
                ░
                """, "Немых кадров: 4 · 120 с",
                [
                    new("quantity = stock.get('немой', 0)", "stock.get('немой', 0)"),
                    new("seconds = 30"),
                    new("duration = seconds * count", "seconds * count"),
                    new("print(f'Немых кадров: {count} · {total} с')"),
                ],
                ["font = 'прямой'", "speakers = 2", "cuts = ('финал', 'пауза')"]),
        ],
        // Two-line blocks with their indentation and smaller fragments.
        [
            new("Сместить надпись", new("signal", "РАМКА КАДРА",
                "Надпись упирается в правый край", "Поправка в пикселях", "Исходный сдвиг −1 пиксель", "Текст передвинут к центру"), """
                def badge(value):
                ░

                ░
                print(░(░))
                """, "Сдвиг: -3 пикселя",
                [
                    new("def sample(value):\n    mark = 'Сдвиг'\n    return f'{mark}: {value} пикселя'",
                        "    mark = 'Сдвиг'\n    return f'{mark}: {value} пикселя'"),
                    new("reading = -1"),
                    new("formatter = badge", "badge"),
                    new("corrected = reading - 2", "reading - 2"),
                ],
                ["layer = 'надпись'", "align = 'право'", "screen = 2"]),
            new("Два зала на схеме", new("compass", "НОВАЯ СХЕМА",
                "Добавьте залы на схему КОНТУРа", "Залы «Двор» и «Арка»", "Метки по алфавиту", "Отмечено два зала"), """
                pins = []
                ░
                for hall in halls:
                ░
                print(░, ░)
                """, "2 АРКА / ДВОР",
                [
                    new("halls = ['Двор', 'Арка']"),
                    new("def pin(pins, hall):\n    pins.append(hall.upper())\n    pins.sort()",
                        "    pins.append(hall.upper())\n    pins.sort()"),
                    new("total = len(pins)", "len(pins)"),
                    new("labels = ' / '.join(pins)", "' / '.join(pins)"),
                ],
                ["scale = 5000", "floor = 'нулевой'", "reopen = False"]),
            new("Луна на табло", new("poster", "РЕЖИМ ПОКАЗА",
                "Смените табличку по времени суток", "Сейчас 21:00", "Время ночного показа", "На табличке луна"), """
                ░
                if ░:
                ░
                else:
                    text, icon = 'Дневная заставка', '☀'
                ░
                """, "☾ Ночной показ",
                [
                    new("hour = 21"),
                    new("night = hour >= 20", "hour >= 20"),
                    new("def night_sign():\n    text = 'Ночной показ'\n    icon = '☾'",
                        "    text = 'Ночной показ'\n    icon = '☾'"),
                    new("print(f'{icon} {text}')"),
                ],
                ["hall = 'Своды'", "morning = 8", "volume = 4"]),
            new("Три слайда на замену", new("score", "СЧЁТЧИК СЛАЙДОВ",
                "Проверьте новую подборку для экрана", "В запасе три слайда", "Считаем по одному", "Запас слайдов разобран"), """
                ░
                count = 0
                while ░:
                ░
                ░
                """, "Готово слайдов: 3",
                [
                    new("slides = 3"),
                    new("remaining = slides > 0", "slides > 0"),
                    new("def prepare(count, slides):\n    count += 1\n    slides -= 1",
                        "    count += 1\n    slides -= 1"),
                    new("print(f'Готово слайдов: {count}')"),
                ],
                ["seconds = 26", "screen = 4", "frame = 'матовая'"]),
            new("Пятый день показа", new("label", "ТИТРЫ ВЫСТАВКИ",
                "Замените подпись к работе", "Название и день показа", "Подготовлены две работы", "Первой выбрана «Петля»"), """
                def label(piece, day):
                ░

                ░
                print(label(░, ░))
                """, "Петля · день 5",
                [
                    new("def sample(piece, day):\n    name = piece.title()\n    return f'{name} · день {day}'",
                        "    name = piece.title()\n    return f'{name} · день {day}'"),
                    new("works = ['петля', 'отблеск']"),
                    new("first = works[0]", "works[0]"),
                    new("elapsed = 3 + 2", "3 + 2"),
                ],
                ["gallery = 'нулевой этаж'", "minutes = 250", "preview = True"]),
        ],
        // A mix of selections in longer code structures.
        [
            new("Шестой день полосы", new("poster", "ГРАФИКА НА ФАСАДЕ",
                "Подготовьте завтрашнюю строку афиши", "Сегодня пятый день", "Форма и номер дня", "Завтра на фасаде будет «Линия»"), """
                shape_names = ('линия', 'круг')
                ░

                def describe(shape, number):
                ░

                print(describe(░[0], ░))
                """, "Линия: день 6",
                [
                    new("day = 5"),
                    new("def heading(shape, number):\n    title = shape.capitalize()\n    return f'{title}: день {number}'",
                        "    title = shape.capitalize()\n    return f'{title}: день {number}'"),
                    new("shape_names = ('квадрат',)", "shape_names"),
                    new("next_day = day + 1", "day + 1"),
                ],
                ["layer = 'передний'", "clock = '23:15'", "border = False"]),
            new("Три квадрата вместо заставки", new("signal", "СВЕТ НА ТАБЛО",
                "Соберите узор вместо эмблемы", "Пробел разделяет квадраты", "Заполненный и пустой", "Узор готов к показу"), """
                tiles = {'A': '■', 'B': '□'}
                pattern = 'ABA'
                ░
                display = separator.join(
                    ░ for letter in ░
                )
                ░
                """, "■ □ ■",
                [
                    new("separator = ' '"),
                    new("symbol = tiles[letter]", "tiles[letter]"),
                    new("pattern = 'AB'", "pattern"),
                    new("print(display)"),
                ],
                ["border = '.'", "margin = '-'", "duration_ms = 80"]),
            new("Длинные подписи на табло", new("score", "МАСТЕРСКИЕ",
                "Проверьте подписи перед показом", "Список из трёх мастерских", "Отбираем имена длиннее трёх букв", "Выбраны два имени"), """
                crews = ('Шов', 'Искра', 'Парус')
                ░
                for crew in ░:
                ░
                print('Подписи:', ░)
                """, "Подписи: Искра / Парус",
                [
                    new("shortlist = []"),
                    new("crews = ('Плёнка',)", "crews"),
                    new("def select(crew, shortlist):\n    if len(crew) > 3:\n        shortlist.append(crew)",
                        "    if len(crew) > 3:\n        shortlist.append(crew)"),
                    new("names = ' / '.join(shortlist)", "' / '.join(shortlist)"),
                ],
                ["mode = 'показ'", "frames = 4", "screen = 2"]),
            new("Первый файл монтажной", new("label", "ОЧЕРЕДЬ ФАЙЛОВ",
                "Упорядочите части нового показа", "Три фрагмента в одной строке", "Фрагменты по алфавиту", "Афиша первой в очереди"), """
                inventory = 'звук,афиша,титры'
                items = ░
                ordered = ░(items)
                report = ░[0]
                ░
                """, "Первый файл: афиша",
                [
                    new("entries = inventory.split(',')", "inventory.split(',')"),
                    new("sample = sorted(['кадр', 'логотип'])", "sorted"),
                    new("ordered = ['заставка', 'подпись']", "ordered"),
                    new("print(f'Первый файл: {report}')"),
                ],
                ["folder = 'монтажная'", "capacity = 8", "preview = True"]),
            new("Кого зовут на бис", new("score", "ГОЛОСА ЗРИТЕЛЕЙ",
                "Посчитайте голоса для финального номера", "Впереди джаз", "Три голоса и один бонус", "Название вынесено на табло"), """
                acts = {'Хор': 2, 'Джаз': 3}
                bonus = 1
                ░
                points = ░ + bonus
                label = winner.░()
                ░
                """, "ДЖАЗ: 4 голоса",
                [
                    new("winner = max(acts, key=acts.get)"),
                    new("score = acts[winner]", "acts[winner]"),
                    new("name = 'номер'.upper()", "upper"),
                    new("print(f'{label}: {points} голоса')"),
                ],
                ["hall = 'Своды'", "rehearsals = 3", "preview = False"]),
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
