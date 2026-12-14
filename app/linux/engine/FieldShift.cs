using System;
using static TouchTypingStudio.FieldOp;

namespace TouchTypingStudio;

internal static partial class FieldCatalog
{
    private sealed record DeskDetail(string Label, string Value);
    private sealed record ShiftBrief(string Title, string Brief, string Home, string Source, string Domain,
        string Extension, string Receipt, string Skill, string First, string Second, string Detail, string Check = "");
    private sealed record ShiftMaterial(string Edition, string Criterion, string Alternate, string File,
        string Detail, string Check = "", string Companion = "", string Superseded = "");

    // The neighbouring requests must look plausible under the same heading.
    private static string OtherRequest(int shift, int field, int row, int ticket)
    {
        string[] options = (shift, field) switch
        {
            (0 or 5, 0) => ["08:45", "09:20", "11:15", "13:25", "15:40", "16:10"],
            (0, 1) => ["Илья, у лифта", "Раиса, касса 2", "Эмма, главный вход", "Дин, на парковке", "Генри, у афиши", "Майя, южный вход"],
            (1, 0) => ["План, затем смета", "Реестр по отделам", "Выдать под подпись", "Пропуска по алфавиту", "Сначала сопроводительный лист", "Вложить копию описи"],
            (2, 0) => ["Дежурный пост", "Служба доставки", "Стойка возврата", "Помощник директора", "Приёмная архива", "Редакция"],
            (5 or 9, 1) => ["У окна выдачи", "В папку у входа", "На столе охраны", "На третьей полке", "В комнате 12", "В левый ящик"],
            (6, 1) => ["Номер заявки", "Индекс корпуса", "Срок выдачи", "Отметка охраны", "Телефон для связи", "Количество мест"],
            (7, 0) => ["Открыт второй вход", "Водитель задерживается", "Начинаем в 11:15", "Кафе открыто до шести", "Регистрация на первом этаже", "Группа едет поездом"],
            (8, 0) => ["12 копий", "24 копии", "32 копии", "80 копий", "50 копий", "8 копий"],
            (8, 1) => ["до 10:15", "к полудню", "до 15:30", "к 16:00", "после 17:00", "до 18:20"],
            (9, 0) => ["Ада", "Николай", "Лора", "Сильвия", "Сергей", "Лиза"],
            _ => ["Анна, редакция", "Курьерская служба", "Алекс, приёмная", "Зал регистрации", "Марта, печать", "Ночной администратор"]
        };
        return options[(ticket + row) % options.Length];
    }

    private static void SendSavedTemplate(FieldPlan plan, FieldPage script, FieldPage folder)
    {
        string[] row = [script.Title, "", ""];
        plan.SavedTemplates.Add(script, (folder, row));
        plan.Step(Save, script, $"Сохраните {script.Title} в папке «{folder.Title}».", "Сохранён файл", script.Title);
        plan.Step(Copy, folder, $"Из папки «{folder.Title}» приложите к письму {script.Title}.",
            "Шаблон", script.Title, row);
    }

    private static readonly ShiftBrief[] Shifts =
    [
        new("Передать место встречи", "Команда уточнила место встречи. Отправьте координатору действующую ссылку, памятку, время и контакт.",
            "Письмо координатору", "Места встречи", "meetup", "pdf", "Координатор получил ссылку, памятку и контакты",
            "Перенос из нескольких окон", "Источник и время", "Памятка и контакт", "Время сбора", "Встречает"),
        new("Приложить полный комплект", "Коллеге нужны все части комплекта и порядок работы. Отберите файлы одной серии и добавьте актуальную запись из каталога.",
            "Письмо о комплекте", "Опись комплектов", "packages", "pdf", "Коллега получил полный комплект и порядок работы",
            "Перенос группы файлов", "Для рабочего комплекта", "Комплект и получатель", "Порядок работы", "Получатель"),
        new("Включить готовое уведомление", "Подготовьте подтверждение для команды. Сохраните локальный шаблон с готовым сообщением, приложите образец и отметьте источник.",
            "Письмо о готовности", "Шаблоны уведомлений", "notices", "txt", "В письме готовое уведомление, образец и адрес доставки",
            "Две правки и сохранение", "Шаблон и образец", "Готовое уведомление", "Куда отправить"),
        new("Вернуть закрытую вкладку", "Вкладку с рабочей записью закрыли. Верните её из окна «Почта», найдите действующее правило и приложите свежую таблицу.",
            "Письмо об изменении", "Рабочие распоряжения", "desk-orders", "xlsx", "В письме действующая ссылка, новое правило и проверенная таблица",
            "Возврат вкладки и сверка", "Возврат источника", "Правило и таблица", ""),
        new("Обновить ссылку в письме", "В готовом письме осталась ссылка на архив. Найдите действующую инструкцию, замените прежнюю ссылку и приложите два документа.",
            "Письмо с инструкцией", "Справочник команды", "guide", "pdf", "Коллега получил действующий адрес и оба приложения",
            "Замена устаревшей ссылки", "Нужный раздел", "Ссылка и приложения", ""),
        new("Передать три приложения", "К встрече нужны три части одного комплекта. Проверьте карточку, добавьте серию и укажите, где её оставить.",
            "Письмо о встрече", "Порядок встречи", "schedule", "pdf", "Для встречи доступны все три приложения, время и место",
            "Сборка комплекта к сроку", "Подготовка встречи", "Комплект и место", "Время", "Оставить"),
        new("Сохранить рабочий шаблон", "В папке лежит шаблон с пробной строкой. Включите утверждённую строку, сохраните файл и подготовьте письмо с источником и приложением.",
            "Письмо с шаблоном", "Утверждённые шаблоны", "templates", "pdf", "В письме сохранённый шаблон, ссылка и приложение",
            "Правка перед отправкой", "Рабочий шаблон", "Вложения и получатель", "Кому", "Что проверить"),
        new("Описать изменение плана", "План обновили после подготовки черновика. Сверьте рабочую запись, поправьте пояснение, приложите ссылку и таблицу и укажите, кого предупредить.",
            "Письмо об изменениях", "Журнал изменений", "changes", "csv", "Команда получила новую версию с коротким объяснением",
            "Сверка обновления", "Что изменилось", "Таблица и уточнение", "Изменение", "Кому сообщить"),
        new("Передать макет в печать", "Найдите утверждённую версию макета для печати. Сверьте тираж, сохраните закладку и укажите срок передачи.",
            "Письмо в печать", "Готовые макеты", "print", "pdf", "Печатник получил актуальный макет, тираж и срок",
            "Сверка версии перед печатью", "Макет и тираж", "Закладка и срок", "Тираж", "Передать"),
        new("Закончить передачу дел", "Соберите комплект документов для следующего дежурного. В местном шаблоне включите рабочее сообщение и добавьте имя принимающего.",
            "Письмо дежурному", "Подготовленные передачи", "handoffs", "txt", "Дежурный получил готовое сообщение, файлы и действующую ссылку",
            "Правка без потери вложений", "Подготовка передачи", "Сообщение дежурному", "Принимает", "Куда положить")
    ];

    private static readonly ShiftMaterial[][] ShiftMaterials =
    [
        [
            new("Сбор у входа", "Боковой вход", "Главный вход", "entrance-meeting", "10:30", "Марта, у гардероба"),
            new("Сбор в малой комнате", "Малая комната", "Большой зал", "meeting-rooms", "14:45", "Луис, у боковой двери"),
            new("Сбор на складе", "Вход со двора", "Вход с улицы", "warehouse-entrance", "09:55", "Хелен, у стойки")
        ],
        [
            new("Комплект пропусков", "На выдачу", "На проверку", "staff-badges", "Список, затем пропуска", "Сэм, охрана"),
            new("Комплект заявок", "Подписан", "Ожидает подписи", "supply-orders", "Смета, затем бланк", "Тесс, снабжение"),
            new("Комплект рассылки", "Проверена", "Пробный список", "weekly-mailing", "Письмо, затем адресаты", "Рэй, связь")
        ],
        [
            new("Уведомление о доставке", "Версия для водителя", "Версия для склада", "arrival-sample", "Стойка доставки", "Доставка после 10:30", Superseded: "Проверка отправки"),
            new("Подтверждение заявки", "Версия для команды", "Личная копия", "approval-sample", "Список участников", "Заявка согласована", Superseded: "Тестовое подтверждение"),
            new("Сообщение о возврате", "Версия для владельца", "Версия для архива", "return-sample", "Журнал возврата", "Папка вернулась на стойку", Superseded: "Проверка возврата")
        ],
        [
            new("Выдача ключей", "После 14:00", "До 14:00", "keys-roster", "", "У стойки дежурного", "Правило после закрытия"),
            new("Парковка для команды", "Со стороны двора", "С улицы", "crew-parking", "", "Свободны места 4–8", "Обновление парковки"),
            new("Заказ воды", "Поставка в пятницу", "Поставка в четверг", "water-order", "", "Примет Эд на складе", "Подтверждение заказа")
        ],
        [
            new("Копия рабочих файлов", "Актуальный порядок", "Архивный порядок", "backup-guide", "", "Каталог backups, затем опись", "Проверка копии"),
            new("Передача папки", "Действующая схема", "Снятая схема", "folder-handoff", "", "Папка и подпись получателя", "Пункт приёма"),
            new("Очередь задач", "Готовый регламент", "Черновой регламент", "task-queue", "", "Сначала задачи на сегодня", "Действующий приоритет")
        ],
        [
            new("Встреча с поставщиком", "Подтверждено", "На согласовании", "supplier-pack", "11:50", "Переговорная, стол у входа"),
            new("Встреча смен", "Готово", "Нужно согласование", "shift-brief", "15:00", "Офис, малая комната"),
            new("Инструктаж команды", "Главный комплект", "Запасной комплект", "orientation-notes", "08:10", "Склад, стойка выдачи")
        ],
        [
            new("Подтверждение входа", "Для посетителей", "Для персонала", "entrance-card", "Группа посетителей", "Адрес бокового входа",
                "Вход со двора открыт", "Пробный адрес входа"),
            new("Памятка о шкафчике", "Для дежурного", "Для уборки", "locker-map", "Дежурная Мэй", "Номер ячейки 12",
                "Ключ ждёт в ячейке 12", "Тестовая ячейка"),
            new("Памятка о курьере", "Для курьера", "Для архива", "delivery-map", "Курьер Джо", "Заявка у стойки",
                "Заявку заберут у стойки", "Пробная выдача")
        ],
        [
            new("Перенос сбора", "Новый зал", "Старый зал", "meeting-change", "Сбор теперь в зале B2", "Марта и дежурные"),
            new("Замена маршрута", "Через северный вход", "Через главный вход", "route-change", "Основной вход закрыт", "Луис и курьеры"),
            new("Сдвиг доставки", "Доставить к 15:00", "Доставить к 14:00", "delivery-change", "Приём на час позже", "Хелен и кладовая")
        ],
        [
            new("Афиша встречи", "Подписано в печать", "На цветопробе", "event-poster", "40 копий", "до 14:45"),
            new("Памятка для гостей", "Макет готов", "Есть правки", "guest-handout", "18 копий", "до 09:55"),
            new("Таблички на двери", "Финальная полоса", "Старая подпись", "door-signs", "6 копий", "до 15:00")
        ],
        [
            new("Передача гардероба", "Подтверждено дежурным", "Черновик", "coat-check", "Сара", "У стойки",
                "Остались две пронумерованные коробки", "Пробный подсчёт"),
            new("Закрытие комнаты", "Согласовано", "На уточнении", "room-close", "Джордж", "В ячейку с ключом",
                "Комната закрыта, ключ на месте", "Шаблон закрытия"),
            new("Возврат инвентаря", "Закрыта заявка", "Открыта заявка", "stock-return", "Мэй", "На нижнюю полку",
                "Бланки и таблички вернули", "Тестовый возврат")
        ]
    ];

    private sealed record ShiftChange(string Caption, string Previous, string Current, string[] ShortForms,
        string EditAction, bool StartsBlank = false)
    {
        internal string Record(bool currentFirst) => currentFirst ? $"Действует: {Current}. Прежнее: {Previous}." :
            $"Прежнее: {Previous}. Действует: {Current}.";
    }

    private static ShiftChange ChangeNotice(int material, int ticket)
    {
        int variant = ticket % 3;
        if (material == 0)
        {
            string room = new[] { "B2", "B4", "C1" }[variant];
            return new("Зал сбора", "Зал A1", $"Зал {room}", [room, $"Сбор в зале {room}"], "Укажите новый зал");
        }
        if (material == 1)
        {
            var route = new[] { ("Северный вход", "Через северный вход"), ("Вход со двора", "Через вход со двора"),
                ("Южный вход", "Через южный вход") }[variant];
            return new("Вход для группы", "Главный вход", route.Item1, [route.Item2], "Впишите новый вход", StartsBlank: true);
        }
        var time = new[] { ("14:00", "15:00"), ("10:30", "11:15"), ("16:15", "17:15") }[variant];
        return new("Доставить к указанному времени", $"К {time.Item1}", $"К {time.Item2}",
            [time.Item2, $"Доставить к {time.Item2}"], "Исправьте время доставки");
    }

    private static FieldPlan Shift(int index, bool circle, bool windows, Random rng, int ticket, int material = 0)
    {
        if (circle) return Circuit(index, windows, rng, ticket, material);
        var s = Shifts[index];
        var m = ShiftMaterials[index][material];
        var change = index == 7 ? ChangeNotice(material, ticket) : null;
        if (change != null)
            m = m with { Criterion = "Действующая запись", Alternate = "Устаревшая запись",
                Detail = change.Record(material == 1) };
        var mail = new FieldPage(s.Home, "Исходящие / " + s.Home, "workday", $"{m.Edition} · №{ticket}",
            "Вложение", "Содержание", "Состояние") { Recipient = s.Domain + "@office.test" };
        var plan = new FieldPlan(s.Title, s.Brief, "Alt+Tab · Ctrl+C · Ctrl+Enter", mail,
            $"{s.Receipt} · №{ticket}") { Skill = s.Skill, Envelope = Correspondence[index][material] };
        var browser = Site(s.Source, s.Domain, s.Source, "Номер", "Материал", "Состояние");
        var (names, state) = OfficeBulletin.Issue(s.Domain, rng);
        var card = Listings(browser, rng, ticket, "W", m.Edition, m.Criterion, m.Alternate, names, state);
        string[] adjacent = null;
        if (index is 3 or 4)
        {
            adjacent = browser.Add($"F{ticket}", m.Companion, m.Check);
            var archive = browser.Add($"F{ticket + 1}", m.Companion, "Старая редакция");
            if (index == 4) plan.StaleUrl = browser.RowAddress(archive);
            browser.Shuffle(rng);
        }
        var files = FolderPage("Вложения", windows);
        int count = index switch { 1 => material + 2, 4 => 2, 5 => 3, 9 => material == 2 ? 3 : 2, _ => 1 };
        bool versions = index is 3 or 8;
        var asset = new FileAsset(m.File, s.Extension, s.Home, count, versions, EarlierApproved: versions && material == 2);
        var file = ArchiveFileSet(files, rng, ticket, asset);
        bool editable = index is 2 or 6 or 9;
        var script = Script(m.File + (editable ? ".py" : "-notes.md"), "desk", $"# {m.Edition}", $"# Памятка №{ticket}", "");
        string[] hide = null, reveal = null;
        if (editable)
        {
            string published = index == 2 ? m.Check : m.Companion;
            hide = script.Add(index == 6 ? "preview = True" : $"print('{m.Superseded}')");
            reveal = script.Add(index == 6 ? "# preview = False" : $"# print('{published}')");
            if (index == 6)
            {
                script.Add($"message = '{published}'");
                script.Add("print(f'[Проба] {message}' if preview else message)");
            }
            script.Add("");
        }
        var detail = new DeskDetail(s.Detail, m.Detail);
        var note = new DeskDetail(s.Check, m.Check);
        string[] write = AddNote(detail);
        string[] check = AddNote(note);
        if (change != null)
            plan.DraftChange = new(change.Caption, change.StartsBlank ? "" : change.Previous,
                change.Current, change.ShortForms, script, $"{detail.Label} №{ticket}");
        var apps = new[] { browser, files, script };
        rng.Shuffle(apps);
        plan.Pages.AddRange(apps);

        string[] AddNote(DeskDetail note)
        {
            if (note.Label.Length == 0) return null;
            script.Add((editable ? "# " : "## ") + note.Label);
            int position = rng.Next(1, 5);
            string[] target = null;
            for (int n = 0; n < 6; n++)
            {
                int id = ticket + n - position;
                string status = id == ticket ? note.Value : change != null && note == detail
                    ? ChangeNotice(material, id).Record(material == 1) : OtherRequest(index, note == detail ? 0 : 1, n, ticket);
                string[] row = script.Add($"{(editable ? "# " : "")}{note.Label} №{id}: {status}");
                if (id == ticket) target = row;
            }
            script.Add("");
            return target;
        }

        void SiteStep(FieldOp action, string[] row = null)
        {
            row ??= card;
            string task = action switch
            {
                Link => $"Перенесите в письмо ссылку на «{row[1]}» с отметкой «{row[2]}».",
                Bookmark => $"Добавьте в закладки «{row[1]}» с отметкой «{row[2]}».",
                ReviseLink => $"Замените прежнюю ссылку в письме ссылкой на «{row[1]}» с отметкой «{row[2]}».",
                _ => $"Перенесите в письмо строку «{row[1]}» с отметкой «{row[2]}»."
            };
            plan.Step(action, browser, task, s.Source, $"{row[1]} · {row[2]}", row);
            if (action == ReviseLink)
                plan.Step(VerifyLink, browser, "Проверьте ссылку из письма в новой вкладке.",
                    "Проверка", "Открыта рабочая инструкция", row);
        }

        void Order(Action first, Action second)
        {
            if (material == 1) { first(); second(); }
            else { second(); first(); }
        }

        void FileStep()
        {
            string wanted = count > 1 ? $"все {count} файла серии {m.File} с номером {ticket}" :
                asset.Versions ? VersionChoice(asset, file, ticket) : file[0];
            plan.Step(Copy, files, $"В «Вложениях» выберите {wanted} и приложите к письму «{mail.Heading}».",
                "Вложения", count > 1 ? $"{count} файла · {m.File}" : file[0], file, count);
        }

        void ScriptStep(DeskDetail note, string[] row) =>
            plan.Step(Copy, script, $"В {script.Title} найдите «{note.Label} №{ticket}» и перенесите эту строку в письмо.",
                note.Label, note.Value, row);

        void UpdateDraft()
        {
            plan.Step(Save, mail, $"Сверьте «{plan.DraftChange.Lookup}» в {script.Title}. " +
                $"{change.EditAction} и сохраните черновик.",
                "Уточнение письма", "Черновик сохранён");
        }

        void PrepareScript()
        {
            plan.Step(Comment, script, $"В {script.Title} отключите пробную строку «{hide[0]}».", "Пробная строка", "Отключена", hide);
            plan.Step(Uncomment, script, $"В {script.Title} включите рабочую строку «{reveal[0][2..]}».", "Рабочая строка", "Включена", reveal);
            SendSavedTemplate(plan, script, files);
        }

        void RestoreTab()
        {
            browser.Hidden = true;
            // Keep the inbox open in Chrome for the history shortcut.
            plan.Pages.Remove(script);
            plan.Pages.Add(Site("Почта", "mail", "Входящие", "Письмо", "Тема", "Время"));
            Inbox.Populate(plan.Pages[^1]);
            plan.Step(Restore, browser, $"Из окна «Почта» верните закрытую вкладку «{s.Source}».", "Вкладка", s.Source);
        }

        plan.Stage(s.First);
        switch (index)
        {
            case 0:
                if (material == 2) { SiteStep(Link); FileStep(); }
                else Order(() => SiteStep(Link), () => ScriptStep(detail, write));
                plan.Stage(material == 2 ? "Время и контакт" : s.Second);
                if (material == 2) { ScriptStep(detail, write); ScriptStep(note, check); }
                else Order(FileStep, () => ScriptStep(note, check));
                break;
            case 1:
                if (material == 0) { SiteStep(Copy); FileStep(); }
                else { ScriptStep(detail, write); SiteStep(Copy); }
                plan.Stage(material == 0 ? "Порядок и получатель" : s.Second);
                if (material == 0) ScriptStep(detail, write);
                else FileStep();
                ScriptStep(note, check);
                break;
            case 2:
                if (material == 2) PrepareScript();
                else Order(FileStep, () => SiteStep(Bookmark));
                plan.Stage(material == 2 ? "Образец и доставка" : s.Second);
                if (material == 2) { SiteStep(Bookmark); FileStep(); }
                else PrepareScript();
                ScriptStep(detail, write);
                break;
            case 3:
                RestoreTab(); SiteStep(Link);
                plan.Stage(s.Second);
                Order(() => SiteStep(Copy, adjacent), FileStep);
                break;
            case 4:
                RestoreTab();
                if (material == 2) SiteStep(ReviseLink, adjacent);
                else SiteStep(Bookmark);
                plan.Stage(material == 2 ? "Закладка и приложения" : s.Second);
                if (material == 2) { SiteStep(Bookmark); FileStep(); }
                else Order(FileStep, () => SiteStep(ReviseLink, adjacent));
                break;
            case 5:
                if (material == 0) { FileStep(); ScriptStep(note, check); }
                else Order(() => SiteStep(Link), () => ScriptStep(detail, write));
                plan.Stage(material == 0 ? "Карточка и время" : s.Second);
                if (material == 0) { SiteStep(Link); ScriptStep(detail, write); }
                else Order(FileStep, () => ScriptStep(note, check));
                break;
            case 6:
                PrepareScript();
                plan.Stage(s.Second);
                Order(() => ScriptStep(detail, write), () => SiteStep(Link));
                Order(FileStep, () => ScriptStep(note, check));
                break;
            case 7:
                if (material == 0) { FileStep(); SiteStep(Link); }
                else if (material == 1) { SiteStep(Link); UpdateDraft(); }
                else { SiteStep(Link); ScriptStep(note, check); }
                plan.Stage(material == 1 ? "Таблица и адресаты" : "Уточнение черновика");
                if (material == 1) { FileStep(); ScriptStep(note, check); }
                else
                {
                    if (material == 0) ScriptStep(note, check);
                    else FileStep();
                    UpdateDraft();
                }
                break;
            case 8:
                if (material == 2) { SiteStep(Bookmark); ScriptStep(detail, write); }
                else Order(FileStep, () => ScriptStep(detail, write));
                plan.Stage(material == 2 ? "Макет и срок" : s.Second);
                if (material == 2) { FileStep(); ScriptStep(note, check); }
                else Order(() => SiteStep(Bookmark), () => ScriptStep(note, check));
                break;
            case 9:
                if (material == 0) PrepareScript();
                else Order(() => SiteStep(Link), FileStep);
                plan.Stage(material == 0 ? "Ссылка и приложения" : s.Second);
                if (material == 0) { SiteStep(Link); FileStep(); }
                else PrepareScript();
                Order(() => ScriptStep(detail, write), () => ScriptStep(note, check));
                break;
        }
        plan.Stage("Письмо к отправке");
        plan.Step(Send, mail, $"Проверьте письмо «{mail.Heading}» и отправьте его. Получатель — {plan.Envelope.To}.", "Отправка", "Доставлено");
        return plan;
    }
}
