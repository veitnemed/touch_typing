using System;
using static TouchTypingStudio.FieldOp;

namespace TouchTypingStudio;

internal static partial class FieldCatalog
{
    // Each circuit repeats a specific gesture on three related objects. The
    // prompts intentionally give a criterion rather than a fixed row number.
    private static readonly (string Title, string Brief, string Keys, string Destination, string Receipt)[] Rounds =
    [
        ("Трансляция вне закона", "Городской канал оборвал фильм на середине. Соберите по ссылке для трёх экранов.",
            "Ctrl+L · Ctrl+C · Ctrl+1", "Ночная сетка", "На трёх экранах фильм дошёл до титров"),
        ("Лица под грифом", "Цензоры вычеркнули свидетелей из фильма. Соберите по два образца цвета для их силуэтов.",
            "Shift+↓ · Ctrl+C · Ctrl+V", "Палитра стенда", "Три силуэта легли на стенд. Лица остались в тени"),
        ("Мёртвый диктор", "Синтетический голос читает приказы покойного диктора. Соберите паузы из трёх сценариев для ответа зала.",
            "Ctrl+F · Ctrl+L · Ctrl+C", "Пауза в залах", "Диктор замолк. Теперь в залах слышно зрителей"),
        ("Маршрут тихих фонарей", "Ночью дворовые фонари ведут на нелегальную выставку. Отметьте готовую страницу каждой из трёх остановок.",
            "F3 · Enter · Ctrl+D", "Вечерний маршрут", "Крыша, зал и двор отмечены. На первой остановке уже ждут"),
        ("Знак на ладони", "Тот, кто увидит этот знак, узнает своих. Соберите рисунок, миниатюру и лист для печати.",
            "Ctrl+F · Ctrl+C · Ctrl+V", "Пакет вывески", "Знак готов для стены, кармана и листовки"),
        ("Цензор опоздал", "КОНТУР купил рекламную паузу, чтобы отменить показ. Закомментируйте рекламу в трёх залах.",
            "Ctrl+/ · Ctrl+S · Ctrl+Tab", "Звук трёх залов", "Объявление не вышло. Киномеханик уже крутит плёнку"),
        ("Буквы под краской", "Под краской в фойе проступило имя запрещённой газеты. Соберите макет плаката, фон и два размера подписи.",
            "Ctrl+Tab · Ctrl+C · Ctrl+V", "Плакат для фойе", "Название газеты снова видно с дальнего края фойе"),
        ("Припев под запретом", "Три запрещённые песни собрали на одной плёнке. Перенесите длительности песен и пауз из трёх файлов.",
            "Ctrl+L · Shift+↓ · Ctrl+V", "Утренние фрагменты", "Все три песни прозвучали на рассвете"),
        ("Свидетели в тени", "Трое техников видели, как закрывали городской эфир. Соберите карточку записи и расшифровку для каждой комнаты.",
            "Ctrl+F · Ctrl+Tab · Enter", "Три комнаты", "В трёх комнатах рассказывают одну и ту же историю"),
        ("Два уцелевших кадра", "После закрытия станции уцелели два кадра. Отметьте показ, приложите оба кадра и уберите из сценария рекламу.",
            "Ctrl+D · Shift+↓ · Ctrl+S", "Финальный экран", "В финале видно, чьи руки удерживали дверь студии")
    ];

    private static FieldPlan Circuit(int index, bool windows, Random rng, int ticket)
    {
        var spec = Rounds[index];
        var desk = new FieldPage(spec.Destination, "Монтаж / " + spec.Destination, "workday",
            $"{spec.Title}  ·  №{ticket}", "Источник", "Данные", "Состояние")
            { Recipient = $"screen{index+1}@kontur.test" };
        var plan = new FieldPlan(spec.Title, spec.Brief, spec.Keys, desk, $"{spec.Receipt} · №{ticket}");
        string[] all = Mix(Names, rng);
        var order = new[]{0, 1, 2};
        rng.Shuffle(order);
        foreach (int i in order)
        {
            string tag = all[^1], suffix = new[]{"roof", "hall", "court"}[i];
            int id = ticket + i;
            if (index is 0 or 3 || index is 6 or 9 && i == 0)
            {
                string section = index switch
                {
                    0 => new[]{"Экран на крыше", "Экран в зале", "Экран во дворе"}[i],
                    3 => new[]{"Крыша", "Старый зал", "Двор"}[i],
                    6 => "Макеты плакатов",
                    _ => "Финальные показы"
                };
                var site = Site(section, suffix, section, "Код", "Серия", "Статус");
                var record = Listings(site, rng, id, "A", tag, "Готово", "Черновик", all,
                    n => n%2 == 0 ? "Готово" : "Черновик");
                bool bookmark = index is 3 or 9;
                plan.Pages.Add(site);
                string request = bookmark ? "Добавьте в закладки" : "Перенесите ссылку на";
                plan.Step(bookmark ? Bookmark : Link, site, $"«{section}» · {request} материал «{tag}» со статусом «Готово».",
                    section, $"A{id} · {tag}", record, problem:"Сверьте серию и статус материала");
            }
            else if (index is 1 or 4 or 8 || index is 6 or 9 && i == 1)
            {
                string name = index switch
                {
                    1 => new[]{"Меловой белый", "Медный красный", "Тёплый чёрный"}[i],
                    4 => new[]{"Рисунки вывесок", "Миниатюры", "Листы для печати"}[i],
                    8 => new[]{"Комната A", "Комната B", "Комната C"}[i],
                    6 => "Фоновые рисунки",
                    _ => "Кадры заставки"
                };
                var folder = FolderPage(name,windows);
                string ext = index == 4 ? new[]{"raw", "jpg", "pdf"}[i] : index == 8 ? "pdf" : "png";
                int count = index is 1 or 9 ? 2 : 1;
                if (index == 4) id = ticket;
                string stem = index switch
                {
                    1 => new[]{"chalk", "copper", "coal"}[i],
                    4 => "sign", 6 => "background", 8 => "recording", 9 => "frame", _ => suffix
                };
                var row = FileSet(folder, rng, id, stem, ext, count, false);
                plan.Pages.Add(folder);
                string selection = count > 1 ? $"два файла №{id}" : row[0];
                plan.Step(Copy, folder, $"Из «{name}» перенесите в «{desk.Title}» {selection}.", name, row[0], row, count);
                if (index == 8)
                {
                    var second = FileSet(folder, rng, id, "transcript", "txt", 1, false);
                    plan.Step(Copy, folder, $"Приложите текст записи №{id}. Возьмите из «{name}» {second[0]}.", "Текст записи", second[0], second);
                }
            }
            else
            {
                var file = Script(suffix + ".py", "kontur", $"# {spec.Title} · {id}", "");
                plan.Pages.Add(file);
                if (index is 5 or 9)
                {
                    file.Add("volume = 0.6");
                    file.Add("fade_in = True");
                    if (rng.Next(2) == 0) file.Add("stereo = True");
                    string[] advertisement = file.Add($"advert = '{suffix}-{id}'");
                    file.Add("mode = 'show'");
                    file.Add("print(mode)");
                    plan.Step(Comment, file, $"В {file.Title} закомментируйте строку «{advertisement[0]}».", file.Title, "Реклама снята", advertisement);
                    plan.Step(Save, file, $"Сохраните {file.Title}.", "Запись", file.Title);
                }
                else
                {
                    int start = ticket - rng.Next(1, 7);
                    string[] selected = null;
                    int count = index is 7 or 6 ? 2 : 1;
                    string first = index == 6 ? "line_width" : index == 7 ? "song_seconds" : "pause_seconds";
                    string second = index == 6 ? "letter_height" : "pause_seconds";
                    for (int j = start; j < start + 10; j++)
                    {
                        var r = file.Add($"{first}_{j} = {rng.Next(12, 87)}");
                        if (j == ticket) selected = r;
                        if (count == 2) file.Add($"{second}_{j} = {rng.Next(12,87)}");
                    }
                    string part = count == 1 ? $"строку с {first}_{ticket}" : $"две строки начиная с {first}_{ticket}";
                    plan.Step(Copy, file, $"Из {file.Title} перенесите в «{desk.Title}» {part}.", file.Title, selected[0], selected, count);
                }
            }
        }
        // Keep window positions independent of the order in the brief.
        var pages = plan.Pages.GetRange(1, 3).ToArray();
        rng.Shuffle(pages);
        plan.Pages.RemoveRange(1, 3);
        plan.Pages.AddRange(pages);
        plan.Step(Send, desk, $"Отправьте результат в окне «{desk.Title}».", "Итог", "Отправлено");
        return plan;
    }
}
