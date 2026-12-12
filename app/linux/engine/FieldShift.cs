using System;
using System.Linq;
using static TouchTypingStudio.FieldOp;

namespace TouchTypingStudio;

internal static partial class FieldCatalog
{
    // One workspace links a browser entry, a document and the relevant line
    // of a script. The dispatch note is populated only from the learner's input.
    private sealed record ShiftBrief(string Title, string Brief, string Home, string Source, string Domain,
        string File, string Extension, string Parameter, string Receipt);

    private static readonly ShiftBrief[] Shifts =
    [
        new("Записка на видеостене", "Поставьте на видеостену КОНТУРа записку вместо логотипа. Соберите ссылку на показ, макет и строку с номером экрана.",
            "Видеостена", "Показы на стене", "wall", "note", "pdf", "screen", "Записка появилась на видеостене"),
        new("Вывеска по частям", "Два куска вывески лежат в разных файлах. Соберите их с карточкой вывески и числом секунд показа.",
            "Новая вывеска", "Вывески", "signage", "segment", "csv", "seconds", "Вывеска собрана из двух частей"),
        new("Пустите зрителей", "КОНТУР оставил выставку в режиме репетиции. Добавьте объявление и переключите её на показ для зрителей.",
            "Открытие выставки", "Выставки", "gallery", "invite", "pdf", "viewers", "Выставка вышла из режима репетиции"),
        new("Снежинки на табло", "Откройте закрытую вкладку с ночным показом и добавьте свежий порядок сцен. Табло покажет метель вместо биржевых цифр.",
            "Ночной показ", "Показы табло", "snow", "scenes", "xlsx", "frames", "В сетке табло стоит ночная метель"),
        new("Карты под плитой", "Верните закрытую вкладку с проектом и приложите две карты забытого этажа к новому путеводителю КОНТУРа.",
            "Путеводитель", "Этажи", "atlas", "level", "svg", "scale", "В путеводителе появился забытый этаж"),
        new("Три двери открываются", "Для коридора КОНТУРа готовят световую выставку. Соберите ссылку на маршрут, номер сцены и чертежи трёх дверей.",
            "Световой маршрут", "Световые маршруты", "doors", "door", "pdf", "scene", "Три двери добавлены в световой маршрут"),
        new("Канал после рекламы", "Переключите афишу с пробного режима на показ. Соберите обложку, карточку выпуска и строку с номером канала.",
            "Афиша эфира", "Выпуски", "stream", "cover", "png", "channel", "Афиша объявляет новый канал после рекламы"),
        new("Неоновое затмение", "Поставьте паузу вместо фоновой заставки. Соберите выдержку из журнала, карточку смены и длительность паузы.",
            "Пауза на вывеске", "Смены вывески", "neon", "interval", "txt", "pause", "Пауза внесена в план неоновой вывески"),
        new("Стопка вместо лозунга", "Найдите свежий макет афиши, возьмите число копий и замените рекламную листовку КОНТУРа приглашением.",
            "Печатная очередь", "Макеты тиража", "print", "flyer", "pdf", "copies", "Приглашение заняло место рекламной листовки"),
        new("Своя сцена в расписании", "Поставьте концерт в расписание КОНТУРа. Приложите две афиши, снимите режим пробы и возьмите число мест.",
            "Афиша концерта", "Сцены", "stage", "poster", "png", "seats", "Расписание переключено на концерт")
    ];

    private static FieldPlan Shift(int index, bool circle, bool windows, Random rng, int ticket)
    {
        if (circle) return Circuit(index, windows, rng, ticket);
        var s = Shifts[index];
        var names = Mix(Names, rng);
        string name = names[^1];
        int number = rng.Next(21, 94);
        var mail = new FieldPage(s.Home, "Исходящие / " + s.Home, "workday", $"{s.Title}  ·  №{ticket}",
            "Вложение", "Содержание", "Состояние") { Recipient = s.Domain + "@kontur.test" };
        var plan = new FieldPlan(s.Title, s.Brief, "Alt+Tab · Ctrl+C · Ctrl+Enter", mail,
            $"{s.Receipt} · {name} №{ticket}");
        var browser = Site(s.Source, s.Domain, s.Source, "Номер", "Название", "Статус");
        var page = Listings(browser, rng, ticket, "W", name, "Готово", "Черновик", names,
            i => i%3 == 0 ? "Черновик" : "Готово");
        var files = FolderPage("Вложения", windows);
        int count = index is 1 or 4 or 9 ? 2 : index == 5 ? 3 : 1;
        var file = FileSet(files, rng, ticket, s.File, s.Extension, count, index is 3 or 8);
        var script = Script("handoff.py", "kontur", $"# {s.Title}", $"# {name} №{ticket}", "");
        var live = script.Add("preview = True");
        var release = script.Add("# preview = False");
        script.Add("");
        int offset = ticket - rng.Next(2, 8);
        string[] parameter = null;
        for (int i = offset; i < offset + 11; i++)
        {
            var row = script.Add($"{s.Parameter}_{i} = {(i == ticket ? number : rng.Next(21, 94))}");
            if (i == ticket) parameter = row;
        }
        var apps = new[]{browser, files, script};
        rng.Shuffle(apps);
        plan.Pages.AddRange(apps);
        void SiteStep(FieldOp action)
        {
            string cmd = action == Link ? "Перенесите ссылку на карточку" :
                action == Bookmark ? "Добавьте в закладки карточку" : "Перенесите строку с карточкой";
            plan.Step(action, browser, $"«{s.Source}» · {cmd} «{name}» со статусом «Готово».",
                s.Source, $"W{ticket} · {name}", page, problem:"Сверьте название и статус карточки");
        }
        void FileStep()
        {
            string wanted = count > 1 ? $"все {count} файла №{ticket}" :
                index is 3 or 8 ? $"последнюю версию №{ticket}" : file[0];
            plan.Step(Copy, files, $"Из «Вложений» добавьте в «{s.Home}» {wanted}.", "Вложения",
                count > 1 ? $"{count} файла · {s.File}" : file[0], file, count);
        }
        void ScriptStep() => plan.Step(Copy, script,
            $"Перенесите из {script.Title} строку с {s.Parameter}_{ticket} в «{s.Home}».",
            "Параметр", $"{s.Parameter} = {number}", parameter);
        void Activate()
        {
            plan.Step(Comment, script, $"В {script.Title} закомментируйте строку preview = True.", "Репетиция", "Отключена", live);
            plan.Step(Uncomment, script, $"В {script.Title} раскомментируйте строку preview = False.", "Режим", "Показ", release);
            plan.Step(Save, script, $"Сохраните изменения в {script.Title}.", "Настройки", "Сохранены");
        }
        void RestoreTab()
        {
            browser.Hidden = true;
            // Keep a visible browser window for the keyboard restoration.
            plan.Pages.Remove(script);
            plan.Pages.Add(Site("Почта", "mail", "Входящие", "Тема", "От кого", "Дата"));
            plan.Pages[^1].Add("Восстановить вкладку", s.Home, "Сегодня");
            plan.Step(Restore, browser, $"Из окна «Почта» верните закрытую вкладку «{s.Source}».", "Вкладка", s.Source);
        }
        switch (index)
        {
            case 0: SiteStep(Link); FileStep(); ScriptStep(); break;
            case 1: ScriptStep(); SiteStep(Copy); FileStep(); break;
            case 2: FileStep(); SiteStep(Bookmark); Activate(); break;
            case 3: RestoreTab(); SiteStep(Link); FileStep(); break;
            case 4: RestoreTab(); FileStep(); SiteStep(Bookmark); break;
            case 5: SiteStep(Link); ScriptStep(); FileStep(); break;
            case 6: Activate(); ScriptStep(); SiteStep(Link); FileStep(); break;
            case 7: ScriptStep(); FileStep(); SiteStep(Link); break;
            case 8: FileStep(); ScriptStep(); SiteStep(Bookmark); break;
            case 9: SiteStep(Link); FileStep(); Activate(); ScriptStep(); break;
        }
        plan.Step(Send, mail, $"Вернитесь в «{s.Home}» и отправьте собранный пакет.", "Отправка", "Доставлено");
        return plan;
    }
}
