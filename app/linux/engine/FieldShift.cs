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
        new("Стена помнит имена", "На стене КОНТУРа проступают имена уволенных дикторов. Соберите ссылку на показ, макет и номер экрана.",
            "Видеостена", "Показы на стене", "wall", "note", "pdf", "screen", "На стене проступил полный список дикторов"),
        new("Разрезанная вывеска", "Старую вывеску радиокружка распилили пополам. Соберите обе части, карточку и длительность показа.",
            "Новая вывеска", "Вывески", "signage", "segment", "csv", "seconds", "Половины сошлись. Кружок снова видно с улицы"),
        new("Репетиция для цензора", "Выставку в подвале пропустили как репетицию. Добавьте приглашение, отметьте карточку и включите показ.",
            "Открытие выставки", "Выставки", "gallery", "invite", "pdf", "viewers", "Первый зритель уже в подвале"),
        new("Метель из плёнки", "Табло хранит «Метель», сбой в ночь закрытия станции. Верните вкладку показа и добавьте свежий порядок сцен.",
            "Ночной показ", "Показы табло", "snow", "scenes", "xlsx", "frames", "Город смотрит, как снег засыпает пустую студию"),
        new("Атлас запретных этажей", "Под лестницей нашли чертежи изъятого этажа. Верните вкладку проекта, отметьте карточку и приложите две карты.",
            "Путеводитель", "Этажи", "atlas", "level", "svg", "scale", "По путеводителю дошли до двери под лестницей"),
        new("Три световых двери", "Свет за тремя дверями станет сигналом к показу. Соберите чертежи, ссылку на маршрут и номер сцены.",
            "Световой маршрут", "Световые маршруты", "doors", "door", "pdf", "scene", "Свет зажёгся под всеми тремя дверями"),
        new("Окно для Эхо-9", "У «Эхо-9» появилась передача. Включите показ афиши и приложите карточку выпуска, обложку и номер канала.",
            "Афиша эфира", "Выпуски", "stream", "cover", "png", "channel", "Афиша в эфире. Позывной «Эхо-9» разошёлся по городу"),
        new("Затмение над вывеской", "Ночью вывеска мешает увидеть сигнал с соседней крыши. Соберите журнал, карточку смены и длительность паузы.",
            "Пауза на вывеске", "Смены вывески", "neon", "interval", "txt", "pause", "Вывеска погасла. На соседней крыше мигнул свет"),
        new("Весточка из типографии", "Типографию опечатают к утру. Возьмите свежий макет афиши, число копий и карточку тиража.",
            "Печатная очередь", "Макеты тиража", "print", "flyer", "pdf", "copies", "Свежие афиши уже у дверей соседних домов"),
        new("Сцена без разрешения", "Оркестр лишился зала после запрета на гастроли. Соберите две афиши, карточку, число мест и включите показ.",
            "Афиша концерта", "Сцены", "stage", "poster", "png", "seats", "Афиши разошлись. Оркестр играет при полном зале")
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
