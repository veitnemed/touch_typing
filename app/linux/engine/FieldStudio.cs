using System;
using System.Linq;
using static TouchTypingStudio.FieldOp;

namespace TouchTypingStudio;

internal static partial class FieldCatalog
{
    private static FieldPage Script(string name, string folder, params string[] lines)
    {
        var file = new FieldPage(name, folder + " / " + name, "code", name);
        foreach (var line in lines) file.Add(line);
        return file;
    }

    private static FieldPlan Studio(int index, Random rng, int ticket)
    {
        int a = rng.Next(18, 60), b = rng.Next(6, 16), c = rng.Next(3, 10);
        string district = Districts[rng.Next(Districts.Length)], name = Names[rng.Next(Names.Length)];
        string panel = $"panel_{ticket}";
        var notebook = new FieldPage("check.ipynb", "kontur / check.ipynb", "code", $"Проверка показа №{ticket}",
            "Ячейка", "Значение", "Статус");
        FieldPlan plan = null;
        void Start(string title, string description, string keys, string result)
        {
            plan = new(title, description, keys, notebook, result);
        }
        FieldPage File(string file, params string[] lines)
        {
            var script = Script(file, "kontur", lines);
            plan.Pages.Add(script);
            script.Rows.Insert(0, [$"# {plan.Title} · {ticket}"]);
            if (rng.Next(2) == 1) script.Rows.Insert(1, [$"# Квартал «{district}» · площадка «{name}»"]);
            script.Rows.Insert(1, [""]);
            return script;
        }
        string[] At(FieldPage p, string line) => p.Rows.Single(row => row[0].Trim() == line);
        void Take(FieldPage p, string first, int count = 1, string label = "Параметр")
        {
            var row = At(p, first);
            string item = count == 1 ? $"строку «{first}»" : $"{count} строки начиная с «{first}»";
            plan.Step(Copy, p, $"Из {p.Title} перенесите в блокнот {item}.",
                label, count == 1 ? first : $"{count} строки · {p.Title}", row, count,
                problem: $"Начните со строки {first}");
        }
        void Edit(FieldPage p, FieldOp op, string first, int count = 1)
        {
            string verb = op == Comment ? "Закомментируйте" : op == Uncomment ? "Раскомментируйте" : "Удалите";
            string range = count == 1 ? $"строку «{first}»" : $"{count} строки начиная с «{first}»";
            plan.Step(op, p, $"{verb} в {p.Title} {range}.",
                op == Comment ? "Отключено" : op == Uncomment ? "Включено" : "Удалено", first,
                At(p, first), count, problem: $"Нужна строка «{first}» в {p.Title}");
        }
        void Keep(FieldPage p) => plan.Step(Save, p, $"Сохраните изменения в {p.Title}.", "Сохранено", p.Title);
        void Look(FieldPage p, string call, string target)
        {
            plan.Step(Definition, p, $"В {p.Title} перейдите от «{call}» к определению {target}.",
                "Определение", target, At(p, call), value: target);
        }
        void Return(FieldPage p) => plan.Step(Back, p, $"Вернитесь к месту вызова в {p.Title}.", "Возврат", p.Title);
        void Run(string check, string code) => plan.Step(FieldOp.Run, notebook,
            "В check.ipynb запустите " + check + ".", "Проверка", "Выполнена", value: code);
        string[] Series(int amount, string keyName, string separator, Func<int,string> val)
        {
            int start = ticket - rng.Next(2, amount-1);
            return Enumerable.Range(start, amount).Select(i => $"{keyName}{i}{separator}{val(i)}").ToArray();
        }
        switch (index)
        {
            case 0:
            {
                Start("Рамка вместо логотипа", "Уберите логотип КОНТУРа из эфира. Проверьте ширину рамки и время показа своей заставки.",
                    "Ctrl+P · Ctrl+L · Ctrl+Enter", $"Экран {ticket} · рамка шириной {a*10} пикселей появится на {a+60} с");
                var panels = File("panels.py", ["# Ширина рамки в пикселях", .. Series(14, "panel_", " = ",
                    i => (i == ticket ? a*10 : rng.Next(24,62)*10).ToString())]);
                var times = File("timings.py", ["# Время показа в секундах", .. Series(12, "seconds_", " = ",
                    i => (i == ticket ? a+60 : rng.Next(81,122)).ToString())]);
                var preview = File("preview.py", "from panels import " + panel, "from timings import seconds_" + ticket, "",
                    $"width = {panel}", $"seconds = seconds_{ticket}", "", "print(width, seconds)");
                Take(panels, $"{panel} = {a*10}", label:"Ширина рамки");
                Take(times, $"seconds_{ticket} = {a+60}", label:"Время показа");
                Take(preview, $"width = {panel}", 2, "Параметры рамки");
                Run("проверку рамки", $"print('Экран {ticket}', width, 'пикселей', seconds, 'с')");
                break;
            }
            case 1:
            {
                Start("Голос вместо гимна", "В эфирном сценарии КОНТУРа замените корпоративный канал на запись хора. Проверьте номер канала и паузу перед музыкой.",
                    "Ctrl+F · Ctrl+/ · Ctrl+S", $"Студия «{name}» · запись хора на канале {ticket} после паузы в {c} с");
                var settings = File("station.py", "from preview import describe", "",
                    $"studio = '{name}'", "volume = 0.75", "", "# Канал КОНТУРа",
                    "channel = 'corporate'", "delay = 12", "", "# Канал с записью хора",
                    $"# channel = 'choir-{ticket}'", $"# delay = {c}", "", "describe(studio, channel, delay)");
                File("preview.py", "def describe(studio, channel, delay):", "    label = f'{studio} · {channel}'",
                    "    print(label)", "    print('Пауза', delay)");
                Edit(settings, Comment, "channel = 'corporate'", 2);
                Edit(settings, Uncomment, $"# channel = 'choir-{ticket}'", 2);
                Keep(settings);
                Run("проверку канала", "import station\nprint(station.studio, station.channel)");
                break;
            }
            case 2:
            {
                Start("Сколько длится подмена", "Вместо рекламной петли будут повторяться короткие рисунки. Найдите длительность фрагмента и проверьте общее время.",
                    "F12 · Ctrl+Tab · Alt+←", $"Показ №{ticket} · {b} фрагментов по {a} с займут {a*b} с");
                var durations = File("duration.py", "def trailer(n):", "    return n * 70", "",
                    $"def duration_{ticket}(n):", $"    seconds = {a}", "    return n * seconds", "",
                    "def credits(n):", "    return n * 20");
                var app = File("loop.py", $"from duration import duration_{ticket}", "", $"clips = {b}", "",
                    $"total = duration_{ticket}(clips)", "print(total)");
                Look(app, $"total = duration_{ticket}(clips)", "duration_" + ticket);
                Take(durations, $"seconds = {a}", label:"Длительность фрагмента");
                Return(app);
                Take(app, $"clips = {b}", label:"Число фрагментов");
                Run("расчёт длительности", "total = clips * seconds\nprint(clips, '×', seconds, '=', total, 'с')");
                break;
            }
            case 3:
            {
                Start("Премьера без дубля", "Подготовьте фильм на замену ролику КОНТУРа. Уберите две служебные надписи и второй вызов показа.",
                    "Ctrl+G · Ctrl+Shift+K · Ctrl+S", $"Фильм №{ticket} готов к одному показу без служебных надписей");
                var app = File("show.py", "from screen import play", "", $"clip = 'independent_{ticket}'",
                    $"frames = {a*24}", "", "print('Число кадров', frames)", "print('Пробный показ', clip)",
                    "", "play(clip)", "play(clip)  # дубль");
                File("screen.py", "def play(clip):", "    print('Сейчас в эфире', clip)");
                Edit(app, DeleteLine, "print('Число кадров', frames)", 2);
                Edit(app, DeleteLine, "play(clip)  # дубль");
                Keep(app);
                Run("предпросмотр", "import show");
                break;
            }
            case 4:
            {
                Start("Огни под стеклом", "Перехватите подсветку двух витрин КОНТУРа. Найдите пик яркости по трём замерам на каждой.",
                    "Ctrl+L · Shift+↓ · Ctrl+V", $"{district} · проверено 6 значений яркости, максимум {a+3}%");
                foreach (string display in new[]{"lobby", "court"})
                {
                    string start = $"{display}_am = " + (display == "lobby" ? b : a);
                    var readings = File(display + ".py", $"# {district} · витрина {ticket}", "interval = 60", "",
                        "# Яркость утром, днём и вечером", start, $"{display}_day = " + (display == "lobby" ? b+1 : a+3),
                        $"{display}_pm = " + (display == "lobby" ? b+2 : a-1), "", $"print({display}_day)");
                    Take(readings, start, 3, display == "lobby" ? "Витрина в фойе" : "Витрина во дворе");
                }
                var totals = File("brightness.py", "from lobby import lobby_am, lobby_day, lobby_pm",
                    "from court import court_am, court_day, court_pm", "", "lobby = [lobby_am, lobby_day, lobby_pm]",
                    "court = [court_am, court_day, court_pm]", "peak = max(lobby + court)", "", "print(peak)");
                Take(totals, "lobby = [lobby_am, lobby_day, lobby_pm]", 3, "Сравнение");
                Run("проверку яркости", $"print('{district}', len(lobby + court), 'значений, максимум', str(peak) + '%')");
                break;
            }
            case 5:
            {
                Start("Тёплый цвет в ангаре", "Замените холодный фон КОНТУРа на цвет мастерской. Перейдите к функции выбора цвета и включите её второй вариант.",
                    "F12 · Ctrl+/ · Ctrl+S", $"Экран №{ticket} переключён на оттенок {b}");
                var main = File("main.py", "from palette import choose", "", $"screen = {ticket}", "",
                    "tone = choose(screen)", "print(tone)");
                var palette = File("palette.py", "def ready():", "    return True", "", "def choose(screen):",
                    "    shade = 0", $"    # shade = {b}", "    return screen, shade");
                Look(main, "tone = choose(screen)", "choose");
                Edit(palette, Comment, "shade = 0");
                Edit(palette, Uncomment, $"# shade = {b}");
                Keep(palette);
                Return(main);
                Run("проверку цвета", $"from palette import choose\nprint(choose({ticket}))");
                break;
            }
            case 6:
            {
                Start("Буквы на весь квартал", "Проверьте, как будет выглядеть новая надпись на фасаде КОНТУРа. Возьмите квартал и блок настроек нужной панели.",
                    "Ctrl+P · Ctrl+F · Shift+↓", $"{district} · панель {ticket}, строка до {b} символов, шаг между буквами {c} пикселей");
                var panels = File("lettering.py", $"# Панели квартала «{district}»", "");
                int start = ticket - rng.Next(2,7);
                foreach (int i in Enumerable.Range(start, 9))
                {
                    panels.Add($"panel_{i} = {{");
                    panels.Add($"    'length': {(i == ticket ? b : rng.Next(4,23))},");
                    panels.Add($"    'spacing': {(i == ticket ? c : rng.Next(1,11))}}}");
                    panels.Add("");
                }
                var book = File("districts.py", ["# Кварталы показа", .. Series(14, "place_", " = ",
                    i => "'" + (i == ticket ? district : Districts[rng.Next(Districts.Length)]) + "'")]);
                Take(book, $"place_{ticket} = '{district}'", label:"Квартал");
                Take(panels, $"panel_{ticket} = {{", 3, "Настройки панели");
                Run("проверку надписи", $"panel = panel_{ticket}\nprint(place_{ticket}, panel['length'], 'симв.', panel['spacing'], 'пикселей')");
                break;
            }
            case 7:
            {
                Start("Имя под титрами", "Уберите подпись КОНТУРа с финального кадра. Добавьте название мастерской и проверьте титры.",
                    "Ctrl+Shift+K · Ctrl+/ · Ctrl+Enter", $"В титрах показа №{ticket} видна мастерская «{name}» · {district}");
                var captions = File("titles.py", $"part = {ticket}", "title = 'КОНТУР'", "",
                    $"# title = '{name}'", $"district = '{district}'", "", "print(part, title, district)");
                var run = File("render.py", "from titles import part, district, title", "",
                    "caption = f'{part} · {title} · {district}'", "print(caption)");
                Edit(captions, DeleteLine, "title = 'КОНТУР'");
                Edit(captions, Uncomment, $"# title = '{name}'");
                Keep(captions);
                Take(run, "from titles import part, district, title", 3, "Подпись");
                Run("показ титров", "print('Показ №' + caption)");
                break;
            }
            default:
            {
                Start("Строки, которые не пустили", "Вывеска КОНТУРа настроена на пустой текст. Добавьте место для нового обращения и проверьте, влезают ли все строки.",
                    "F12 · Ctrl+/ · Ctrl+L · Ctrl+S", $"Вывеска №{ticket} показывает обращение из {b} строк целиком");
                var main = File("sign.py", "from limits import can_show", "", $"screen = {ticket}", $"lines = {b}",
                    "", "ready = can_show(lines)", "print(screen, ready)");
                var rule = File("limits.py", "def can_show(lines):", "    limit = 0", $"    # limit = {b+1}",
                    "    return lines <= limit", "", "def status():", "    return 'ready'");
                var counts = File("lines.py", ["# Число строк в обращениях", .. Series(16, "count_", " = ",
                    i => (i == ticket ? b : rng.Next(7,18)).ToString())]);
                Look(main, "ready = can_show(lines)", "can_show");
                Edit(rule, Comment, "limit = 0");
                Edit(rule, Uncomment, $"# limit = {b+1}");
                Keep(rule);
                Return(main);
                Take(counts, $"count_{ticket} = {b}", label:"Число строк");
                Run("проверку вывески", $"from limits import can_show\nprint({ticket}, count_{ticket}, can_show(count_{ticket}))");
                break;
            }
        }
        return plan;
    }
}
