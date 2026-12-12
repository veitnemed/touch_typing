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
        new("Лифт на нулевой", "В подвале КОНТУРа ожил забытый экран. Соберите схему этажей и знак «0» для новой заставки.",
            "zero", "Схемы лифтов", "floor", "Таблички", "zero", "На заставке появилась кнопка нулевого этажа", OtherFormat: "png"),
        new("Три кадра подвала", "Перенесите кадры пустого зала в папку будущей выставки. План подвала оставьте на месте и возьмите копию.",
            "basement", "Фотолаборатория", "frame", "Чертежи", "plan", "Пустой зал готов к открытию на трёх снимках", "jpg", "pdf"),
        new("Знак на крыше", "Замените эмблему КОНТУРа на крыше. Возьмите последнюю версию рисунка и приложите палитру.",
            "rooftop", "Рисунки для крыши", "symbol", "Палитры", "palette", "На крыше загорелся новый знак", "svg", "png"),
        new("Листовка в обход", "Уберите старый призыв купить абонемент. В выпуск пойдут новый текст о бесплатном входе и его обложка.",
            "leaflet", "Тексты для печати", "leaflet", "Обложки", "cover", "Листовка сообщает о бесплатном входе", "odt", "png"),
        new("Голос под потолком", "Вместо рекламной петли в зале прозвучат три записи. Переложите дорожки и обозначьте порядок в монтажном комплекте.",
            "loudspeaker", "Голоса зала", "voice", "Монтажные листы", "sequence", "Зал услышит три голоса вместо рекламы", "wav", "txt"),
        new("Отмена отмены", "Анонс ночного показа помечен к удалению. Верните его из корзины после удаления и приложите письмо с согласованным временем.",
            "encore", "Снятые анонсы", "notice", "Письма об эфире", "airtime", "Анонс вернулся в программу", "pdf", "eml"),
        new("Бобина из резерва", "Заберите свежую копию архива со старым джинглом КОНТУРа. Приложите файл с контрольной суммой этого выпуска.",
            "reel", "Резерв эфира", "jingle", "Контрольные суммы", "reel", "Запись джингла сохранена в резерве", "tar", "sha256"),
        new("Панели гаснут парами", "Уберите устаревшую таблицу. Перенесите две действующие схемы подсветки и приложите журнал переключений.",
            "afterlight", "Таблицы подсветки", "panel", "Журнал вывесок", "lights", "Подсветка переключена по новым схемам", "csv", "pdf"),
        new("Немой пресс-релиз", "На экранах КОНТУРа покажут короткий фильм без звука. Подготовьте последнюю копию, субтитры и стоп-кадр.",
            "silent", "Фильмы для экрана", "film", "Субтитры", "subtitle", "Фильм готов к немому показу", "mp4", "srt"),
        new("Музей витрин", "Соберите архив того, что было на экранах КОНТУРа. В нём нужны опись, копия каталога и три снимка витрин.",
            "museum", "Описи витрин", "inventory", "Каталоги", "catalog", "Музей витрин получил первый комплект")
    ];

    private static readonly Packet[] ExplorerCases =
    [
        new("Билет в никуда", "Вместо продажи билетов КОНТУРа подготовьте объявление о свободном входе и значок для окна кассы.",
            "turnstile", "Объявления кассы", "entry", "Знаки у входа", "mark", "Окно кассы сообщает о свободном входе", OtherFormat: "png"),
        new("Витрина без цен", "Скопируйте подпись к витрине и перенесите в неё три снимка без ценников.",
            "display", "Снимки витрин", "display", "Подписи к фото", "caption", "Витрина показывает работы без ценников", "jpg", "docx"),
        new("Молчание в зале", "КОНТУР приготовил слайды для собрания. Подставьте последнюю версию с паузой в середине и приложите порядок показа.",
            "silence", "Слайды для зала", "slides", "Порядок показа", "order", "На середине презентации наступит тишина", "pptx", "xlsx"),
        new("Надпись поверх лозунга", "Уберите старый лозунг, оставьте новый текст и перенесите таблицу с номерами панелей.",
            "banner", "Тексты вывесок", "slogan", "Номера панелей", "panels", "Маршрут показа собран для новой надписи", "docx", "xlsx"),
        new("Окна в шахте", "Подготовьте три скана табличек для лифтов КОНТУРа и дайте таблице этажей имя для комплекта.",
            "shaft", "Таблички этажей", "plate", "Списки этажей", "floors", "Таблички готовы к смене в лифтах", "png", "xlsx"),
        new("Вторая жизнь рисунка", "Проверьте восстановление рисунка из корзины и приложите карточку автора для выставки.",
            "restore", "Эскизы выставки", "drawing", "Карточки авторов", "credit", "Рисунок снова в программе выставки", "docx", "pdf"),
        new("Экраны до рассвета", "Подготовьте последнюю подборку заставок для ночных экранов и краткое описание смены.",
            "dawn", "Архивы заставок", "screens", "Листы смены", "rotation", "Ночные экраны получили новую подборку", "zip", "txt"),
        new("Час без рекламы", "Уберите старый график рекламы. Перенесите два обновлённых расписания и добавьте сводку по залам.",
            "offhour", "Графики показа", "schedule", "Сводки залов", "rooms", "В расписании освободился целый час", "xlsx", "pdf"),
        new("Подборка для пустого зала", "Соберите последнюю презентацию, музыку и снимок для первого показа в опустевшем зале КОНТУРа.",
            "emptyhall", "Показы", "program", "Звук для показа", "sound", "Показ в пустом зале готов", "pptx", "mp3"),
        new("Самодельное табло", "Откройте на стенде КОНТУРа любительский показ. Соберите его программу, последнюю ведомость заявок и три снимка.",
            "tableau", "Программы стенда", "show", "Заявки работ", "entries", "На стенде готова программа любительского показа", "pdf", "xlsx")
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
