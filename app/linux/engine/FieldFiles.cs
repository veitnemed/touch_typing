using System;
using static TouchTypingStudio.FieldOp;

namespace TouchTypingStudio;

internal static partial class FieldCatalog
{
    // One profile opens independent Explorer windows, the other opens Files
    // tabs. Both operate on a private set of folders built for this attempt.
    private sealed record Packet(string Title, string Brief, string Folder, string Source, string Primary,
        string Extra, string Secondary, string Receipt, string Format = "pdf", string OtherFormat = "csv");

    private static readonly Packet[] FileCases =
    [
        new("Кнопка под краской", "В старом лифте под краской нашли кнопку «0». Скопируйте схему и знак в новую папку.",
            "zero", "Схемы лифтов", "floor", "Таблички", "zero", "На схеме снова есть нулевой этаж", OtherFormat: "png"),
        new("Кадры до облавы", "Зал опечатают к утру. Скопируйте план и перенесите три кадра в папку показа.",
            "basement", "Фотолаборатория", "frame", "Чертежи", "plan", "Сохранились три кадра открытого зала", "jpg", "pdf"),
        new("Знак сквозь дым", "Ночью в дымке видны только крыши. Возьмите свежий рисунок знака и его палитру для сигнала своим.",
            "rooftop", "Рисунки для крыши", "symbol", "Палитры", "palette", "На крыше вспыхнул знак. Ему ответили через улицу", "svg", "png"),
        new("Листовка после отбоя", "В клуб пускают всех, кто узнает новую обложку. Уберите черновик, соберите текст и обложку.",
            "leaflet", "Тексты для печати", "leaflet", "Обложки", "cover", "Листовка дошла до тех, кому закрыли вход", "odt", "png"),
        new("Трое у микрофона", "Последнее интервью станции записали на три дорожки. Перенесите их в новый комплект и приложите монтажный лист.",
            "loudspeaker", "Голоса зала", "voice", "Монтажные листы", "sequence", "В записи снова слышно всех троих", "wav", "txt"),
        new("Сеанс после запрета", "Ночной сеанс объявили отменённым. Удалите и верните анонс, затем скопируйте письмо со временем показа.",
            "encore", "Снятые анонсы", "notice", "Письма об эфире", "airtime", "Анонс вернулся. У двери уже слышны голоса", "pdf", "eml"),
        new("Бобина с позывным", "На бобине сохранился запрещённый позывной. Перенесите свежий архив джингла и приложите контрольную сумму.",
            "reel", "Резерв эфира", "jingle", "Контрольные суммы", "reel", "Позывной сохранён. Наши услышат его ночью", "tar", "sha256"),
        new("Две погасшие панели", "Две тёмные панели скрывают следы старой надписи. Уберите устаревшую таблицу и соберите схемы и журнал подсветки.",
            "afterlight", "Таблицы подсветки", "panel", "Журнал вывесок", "lights", "Панели загорелись. Надпись проступила целиком", "csv", "pdf"),
        new("Немой сеанс", "У старого фильма отрезали звуковую дорожку. Соберите свежую копию, субтитры и стоп-кадр.",
            "silent", "Фильмы для экрана", "film", "Субтитры", "subtitle", "Показ начался. Слова вернулись в титрах", "mp4", "srt"),
        new("Архив горящих витрин", "КОНТУР стирает ночные витрины по одной. Сохраните опись, свежий каталог и три снимка.",
            "museum", "Описи витрин", "inventory", "Каталоги", "catalog", "В архиве остались три витрины, которых уже нет")
    ];

    private static readonly Packet[] ExplorerCases =
    [
        new("Вход по чёрной метке", "На кассе подпольного зала появилась чёрная метка. Соберите объявление о свободном входе и знак для окна.",
            "turnstile", "Объявления кассы", "entry", "Знаки у входа", "mark", "Знак в кассе. Люди заходят один за другим", OtherFormat: "png"),
        new("Лица на витрине", "На пустой витрине появятся лица закрытой мастерской. Скопируйте подпись и перенесите три снимка.",
            "display", "Снимки витрин", "display", "Подписи к фото", "caption", "На витрине снова лица тех, кто здесь работал", "jpg", "docx"),
        new("Зал задержал дыхание", "Между слайдами оставили паузу для одной запрещённой фразы. Найдите свежую презентацию и порядок показа.",
            "silence", "Слайды для зала", "slides", "Порядок показа", "order", "Наступила пауза. Кто-то в зале сказал эту фразу", "pptx", "xlsx"),
        new("Надпись под распоряжением", "Старый лозунг всё ещё занимает городские панели. Уберите его файл и соберите новый текст с номерами панелей.",
            "banner", "Тексты вывесок", "slogan", "Номера панелей", "panels", "Запретную фразу прочли от первой буквы до точки", "docx", "xlsx"),
        new("Таблички тайных этажей", "На трёх лифтовых табличках видны следы стёртых цифр. Соберите сканы и переименуйте список этажей.",
            "shaft", "Таблички этажей", "plate", "Списки этажей", "floors", "Следы совпали. В лифте есть ещё три остановки", "png", "xlsx"),
        new("Подпись на полях", "Рисунок вычеркнули из выставки. Проверьте, как он восстанавливается из корзины, и приложите карточку автора.",
            "restore", "Эскизы выставки", "drawing", "Карточки авторов", "credit", "Рисунок вернули. Теперь его подписал сам автор", "docx", "pdf"),
        new("Лица до рассвета", "Ночные экраны ещё помнят смену, которую КОНТУР распустил. Перенесите свежий архив заставок и приложите лист смены.",
            "dawn", "Архивы заставок", "screens", "Листы смены", "rotation", "До рассвета на экранах будут лица всей смены", "zip", "txt"),
        new("Последний городской час", "За час до отключения сети готовится последний показ. Уберите старый график, соберите два новых и сводку по залам.",
            "offhour", "Графики показа", "schedule", "Сводки залов", "rooms", "Два расписания сошлись. Залы успеют принять зрителей", "xlsx", "pdf"),
        new("Эхо пустого зала", "Станция прощается с пустым зрительным залом. Соберите свежую презентацию, музыку и снимок.",
            "emptyhall", "Показы", "program", "Звук для показа", "sound", "Музыка звучит в пустом зале. Эхо слышно на улице", "pptx", "mp3"),
        new("Стенд вычеркнутых работ", "После запрета на показ уцелели три фотографии. Соберите их с программой и свежим списком заявок.",
            "tableau", "Программы стенда", "show", "Заявки работ", "entries", "Имена трёх авторов снова на стенде", "pdf", "xlsx")
    ];

    private static FieldPage FolderPage(string name, bool windows, string tail = "") =>
        new(name, (windows ? @"C:\Users\Student\" : "/home/student/") + name + tail,
            windows ? "windows" : "ubuntu", name, "Имя", "Изменён", "Размер");

    private static string[] FileSet(FieldPage page, Random rng, int ticket, string stem, string extension,
        int group, bool versions)
    {
        int position = rng.Next(1, 10), latest = rng.Next(4, 10);
        string[] selected = null;
        for (int i = 0; i < 12; i++)
        {
            int id = ticket + i - position;
            bool target = i == position;
            if (versions && target)
                page.Add($"{stem}-{ticket}-v{latest - 1}.{extension}", "Вчера, 16:00", $"{rng.Next(3, 80)} КБ");
            for (int j = 0; j < (target ? group : 1); j++)
            {
                string suffix = versions ? $"-v{(target ? latest : rng.Next(1, 8))}" :
                    group > 1 ? $"-{j+1:00}" : "";
                string[] row = page.Add($"{stem}-{id}{suffix}.{extension}",
                    $"Сегодня, {rng.Next(8,21):00}:{rng.Next(60):00}", $"{rng.Next(2, 80)} КБ");
                if (target && j == 0) selected = row;
            }
        }
        return selected;
    }

    private static FieldPlan Files(int index, bool windows, Random rng, int ticket)
    {
        var item = (windows ? ExplorerCases : FileCases)[index];
        string target = $"{item.Folder}-{ticket}";
        bool create = index is 0 or 4 or 6 or 9;
        bool locate = index is 3 or 4 or 6 or 7 or 8 or 9;
        var desk = FolderPage(create ? "Документы" : target, windows);
        string open = windows ? "Ctrl+N" : "Ctrl+T";
        string keys = index switch
        {
            0 => "Ctrl+Shift+N · Ctrl+C · Ctrl+V",
            2 => "Ctrl+F · F2 · Ctrl+V",
            3 or 7 => $"Delete · {open} · Ctrl+X",
            4 => $"Ctrl+Shift+N · {open} · F2",
            5 => "Delete · Ctrl+Z · Ctrl+C",
            6 or 9 => $"Ctrl+Shift+N · {open} · Ctrl+V",
            8 => $"{open} · Shift+↓ · F2",
            _ => "Shift+↓ · Ctrl+X · Ctrl+V"
        };
        var plan = new FieldPlan(item.Title, item.Brief, keys, desk, $"{item.Receipt} · {target}");
        var source = FolderPage(item.Source, windows);
        var extra = FolderPage(item.Extra, windows);
        plan.Pages.AddRange([source, extra]);
        int count = index is 1 or 4 ? 3 : index == 7 ? 2 : 1;
        bool versions = index is 2 or 6 or 8;
        var first = FileSet(source, rng, ticket, item.Primary, item.Format, count, versions);
        var second = FileSet(extra, rng, ticket, item.Secondary, item.OtherFormat, 1, index == 9);
        if (create)
        {
            plan.Step(Folder, desk, $"Создайте в «Документах» папку {target}.", "Создана папка", target, value: target);
            plan.Step(OpenFolder, desk, $"Откройте новую папку {target}.", "Открыта папка", target, value: target);
        }
        void LocateFolder(FieldPage page, string id)
        {
            page.Hidden = true;
            page.Path = (windows ? @"C:\work\" : "/home/student/") + id + "-" + ticket;
            string where = windows ? "новом окне" : "новой вкладке";
            plan.Step(Address, page, $"Откройте «{page.Title}» в {where} по адресу {page.Path}",
                "Папка", page.Title, value:page.Path);
        }
        if (index is 3 or 5 or 7)
        {
            string[] old = [index == 5 ? first[0] : $"old-{ticket}.{item.Format}", "Вчера, 11:10", "20 КБ"];
            if (index == 5) old = first;
            else source.Rows.Insert(rng.Next(1, source.Rows.IndexOf(first) + 1), old);
            plan.Step(Discard, source, $"В «{source.Title}» переместите в корзину {old[0]}.", "Убрано", old[0], old);
            if (index == 5)
                plan.Step(Undo, source, $"Верните {old[0]} из корзины. Отмените последнее удаление.", "Восстановлено", old[0]);
        }
        void Transfer(FieldPage page, string[] row, bool move, int amount = 1, bool newest = false)
        {
            string pick = amount > 1 ? $"все {amount} файла с номером {ticket}" :
                newest ? $"последнюю версию №{ticket}" : row[0];
            string verb = move ? "Переместите" : "Скопируйте";
            plan.Step(move ? Move : Copy, page, $"{verb} из «{page.Title}» в {target} {pick}.",
                page.Title, row[0], row, amount,
                problem: newest ? $"Сравните версии v… у файлов №{ticket}" : $"Сверьте номер и расширение в «{page.Title}»");
        }
        void RenameFile(string[] row, string stem, string ext)
        {
            string name = $"{stem}-{ticket}.{ext}";
            plan.Step(Rename, desk, $"В {target} переименуйте {row[0]} в {name}.", "Переименовано", name, row, value:name);
        }
        if (index == 1) Transfer(extra, second, false);
        Transfer(source, first, index is 1 or 4 or 6 or 7, count, versions);
        if (index == 2) RenameFile(first, "final", item.Format);
        if (locate) LocateFolder(extra, item.Secondary);
        if (index != 1) Transfer(extra, second, index is 3 or 9, newest:index == 9);
        if (index is 1 or 4) RenameFile(second, "list", item.OtherFormat);
        if (index >= 8)
        {
            var gallery = FolderPage(windows ? "Изображения" : "Снимки", windows);
            plan.Pages.Add(gallery);
            var photo = FileSet(gallery, rng, ticket, "photo", "jpg", index == 9 ? 3 : 1, false);
            if (index == 9) LocateFolder(gallery, "photo");
            Transfer(gallery, photo, index == 8, index == 9 ? 3 : 1);
            RenameFile(first, "main", item.Format);
        }
        return plan;
    }
}
