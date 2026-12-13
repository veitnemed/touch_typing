using System;
using static TouchTypingStudio.FieldOp;

namespace TouchTypingStudio;

internal static partial class FieldCatalog
{
    private sealed record CircuitBrief(string Title, string Brief, string Keys, string Skill, string Destination,
                                       string Receipt, string[] Stages);
    private sealed record RoundMaterial(string Label, string Stem, string Entry, string Status, string Companion,
                                        string Check, string Draft, string First, string Last);

    private static readonly RoundMaterial[][] CircuitMaterials =
    [
        [
            new("Открытие помещения", "entry", "Вход команды", "После 11:00", "Кто открывает", "Марта, стойка", "Утренний вход", "Документы на стойке", "Ключ у дежурного"),
            new("Встреча в отделе", "meeting", "Малая комната", "Сбор в 10:45", "Ведущий встречи", "Луис, зал B2", "Предварительный сбор", "Встреча в B2", "Свободный вход"),
            new("Передача папки", "handoff", "Рабочая опись", "Принята дежурным", "Место выдачи", "Шкаф 12", "Черновая опись", "Папка в шкафу 12", "Копия осталась")
        ],
        [
            new("Заказ афиш", "posters", "Афиша встречи", "Утверждена", "Формат афиши", "Лист А3", "Проба цвета", "Афиши в тубусе", "40 копий"),
            new("Информация для гостей", "guest-list", "Памятка гостям", "Макет принят", "Тираж памятки", "18 копий", "Пробная памятка", "Подложить к билетам", "Выдача у входа"),
            new("Выдача табличек", "signs", "Таблички на двери", "К выдаче", "Инструкция завхозу", "Верхняя полка", "Старая подпись", "Таблички на полке", "Передать Луису")
        ],
        [
            new("Встреча курьера", "courier", "Приём коробок", "Стойка открыта", "Встречающий", "Рэй у входа", "Пробный пропуск", "Две коробки", "Рэй ждёт снаружи"),
            new("Ключи для гостей", "keys", "Выдача ключей", "После 12:30", "Ячейка ключей", "Ячейка 9", "Дневной регламент", "Ключи в ячейке 9", "Вернуть дежурному"),
            new("Книги в архив", "archive", "Возврат книг", "Принят", "Запись хранителя", "Шкаф C", "Старая опись", "Книги в шкафу C", "Подпись у Мэй")
        ]
    ];

    private static readonly CircuitBrief[] Rounds =
    [
        new("Собрать рабочие ссылки", "Соберите по две ссылки на каждое из трёх поручений. Коллеге нужны сама запись и связанное уточнение.",
            "Ctrl+L · Ctrl+C · Ctrl+1", "Копирование адреса страницы", "Письмо с адресами",
            "Шесть рабочих ссылок готовы к передаче",
            ["Основной комплект", "Следующее поручение", "Последняя проверка"]),
        new("Выбрать файлы серией", "Возьмите в трёх папках по серии файлов и по одному листу описи. Количество файлов в серии будет расти.",
            "Ctrl+F · Shift+↓ · Ctrl+C", "Выбор диапазона файлов", "Письмо с сериями",
            "Каждая серия сохранена вместе со своим листом описи",
            ["Короткая серия", "Средняя серия", "Полный комплект"]),
        new("Найти точную строку", "Скопируйте из трёх памяток по две записи. Найдите строки с нужным номером среди похожих заявок.",
            "Ctrl+F · Ctrl+L · Ctrl+C", "Поиск точной строки", "Короткая сводка",
            "В сводке все три заявки и их уточнения",
            ["Первая заявка", "Вторая заявка", "Заявка среди похожих"]),
        new("Отобрать закладки", "Сохраните по две рабочие карточки из каждого каталога. Сверяйте имя и состояние перед добавлением.",
            "F3 · Enter · Ctrl+D", "Отбор карточек в закладки", "Подборка закладок",
            "В закладках шесть проверенных страниц",
            ["Первый каталог", "Действующая редакция", "Раздел среди копий"]),
        new("Сверить версии документов", "В трёх папках есть оригиналы, старые версии и свежие копии. Возьмите версию, указанную в поручении, и её лист согласования.",
            "Ctrl+F · Ctrl+C · Ctrl+V", "Выбор последней версии", "Письмо с проверенными версиями",
            "Версии трёх записок сверены по поручениям",
            ["Первая записка", "Следующая редакция", "Третий комплект"]),
        new("Подготовить шаблоны", "В трёх местных шаблонах ещё включены пробные строки. Отключите их, включите согласованные сообщения и сохраните файлы.",
            "Ctrl+/ · Ctrl+S · Ctrl+Tab", "Блочная правка и сохранение", "Письмо с шаблонами",
            "Три файла сохранены с рабочими сообщениями",
            ["Одна строка", "Две строки", "Три строки"]),
        new("Перенести между окнами", "Соберите записку из браузера, папки и редактора. Из каждого окна возьмите два связанных материала.",
            "Alt+Tab · Ctrl+C · Ctrl+V", "Перенос между окнами", "Общая записка",
            "В записке две карточки, два вложения и две строки уточнений",
            ["Карточки в браузере", "Файлы из папки", "Строки из памятки"]),
        new("Перенести блоки текста", "Скопируйте три блока из разных памяток. Блоки становятся длиннее, исходные строки остаются на месте.",
            "Ctrl+L · Shift+↓ · Ctrl+V", "Перенос блоков строк", "Письмо с памятками",
            "В письме три полных блока с уточнениями",
            ["Две строки", "Три строки", "Четыре строки"]),
        new("Свести документы по номеру", "Соберите три пары из документа и записки к нему. Похожие номера и старые копии остаются в папках.",
            "Ctrl+F · Ctrl+C · Ctrl+V", "Сверка файлов по номеру", "Письмо с парами",
            "Каждый документ приложен со своей запиской",
            ["Первая пара", "Пара с редакциями", "Пара среди копий"]),
        new("Закрыть проверенные вкладки", "В каждой вкладке сохраните закладку и рабочую ссылку. Закройте вкладку, когда её материалы будут в подборке.",
            "Ctrl+D · Ctrl+L · Ctrl+W", "Закладки и закрытие вкладок", "Письмо с подборкой",
            "Три вкладки разобраны, ссылки и закладки сохранены",
            ["Первый источник", "Соседняя вкладка", "Последний источник"])
    ];

    private static FieldPlan Circuit(int index, bool windows, Random rng, int ticket, int material = 0)
    {
        var spec = Rounds[index];
        var desk = new FieldPage(spec.Destination, "Исходящие / " + spec.Destination, "workday",
            $"{spec.Title}  ·  №{ticket}", "Источник", "Данные", "Состояние")
            { Recipient = $"desk{index + 1}@office.test" };
        var plan = new FieldPlan(spec.Title, spec.Brief, spec.Keys, desk, $"{spec.Receipt} · №{ticket}")
            { Skill = spec.Skill };
        var rounds = CircuitMaterials[material];
        for (int i = 0; i < rounds.Length; i++)
        {
            int role = (i + material) % rounds.Length;
            string stage = spec.Stages[index == 6 ? role : i];
            plan.Stage(stage);
            int id = ticket + i * 16;
            var round = rounds[role];
            string suffix = round.Stem;
            if (index is 0 or 3 or 9 || index == 6 && role == 0)
            {
                var site = Site(stage, $"desk-{index + 1}-{suffix}", stage, "Код", "Запись", "Отметка");
                var names = Mix(DeskDrafts, rng);
                var main = Listings(site, rng, id, "A", round.Entry, round.Status, round.Draft, names,
                    n => n % 2 == 0 ? round.Status : round.Draft);
                var check = site.Add($"B{id}", round.Companion, round.Check);
                for (int n = 1; n <= i + 1; n++)
                    site.Add($"B{id + n}", round.Companion, n == 1 ? "Предыдущая версия" : "На проверке");
                site.Shuffle(rng);
                plan.Pages.Add(site);
                FieldOp action = index switch { 0 => Link, 3 or 9 => Bookmark, _ => Copy };
                if (material == 2 && index != 9)
                {
                    CircuitCard(plan, site, check, action);
                    CircuitCard(plan, site, main, action);
                }
                else
                {
                    CircuitCard(plan, site, main, action);
                    CircuitCard(plan, site, check, index == 9 ? Link : action);
                }
                if (index == 9)
                    plan.Step(Close, site, $"Ссылки сохранены. Закройте просмотренную вкладку «{site.Title}».",
                        "Вкладка закрыта", site.Title);
            }
            else if (index is 1 or 4 or 8 || index == 6 && role == 1)
            {
                var folder = FolderPage(stage, windows);
                FileAsset primary, check;
                switch (index)
                {
                    case 1:
                        primary = new(suffix + "-page", "pdf", "серии листов", i + 2);
                        check = new(suffix + "-index", "txt", "лист описи");
                        break;
                    case 4:
                        primary = new(suffix + "-memo", "txt", "рабочую записку", Versions: true, EarlierApproved: material == 2);
                        check = new(suffix + "-approval", "pdf", "последний лист согласования", Versions: true);
                        break;
                    case 8:
                        primary = new(suffix + "-document", "pdf", "рабочий документ", Versions: i > 0, EarlierApproved: material == 2);
                        check = new(suffix + "-note", "txt", "соответствующую записку", Versions: i > 1);
                        break;
                    default:
                        primary = new(suffix + "-plan", "pdf", "утверждённый план");
                        check = new(suffix + "-notes", "txt", "последнюю записку", Versions: true);
                        break;
                }
                var mainRows = ArchiveFileSet(folder, rng, id, primary, slots: 7 + i);
                var checkRows = ArchiveFileSet(folder, rng, id, check, slots: 6 + i);
                SortArchive(folder);
                plan.Pages.Add(folder);
                if (material == 0 && i == 1 || material == 2)
                {
                    CircuitAttachment(plan, folder, check, checkRows, id);
                    CircuitAttachment(plan, folder, primary, mainRows, id);
                }
                else
                {
                    CircuitAttachment(plan, folder, primary, mainRows, id);
                    CircuitAttachment(plan, folder, check, checkRows, id);
                }
            }
            else
            {
                var script = Script(suffix + (index == 5 ? ".py" : ".md"), "desk", $"# {round.Label} · памятка №{id}", "");
                plan.Pages.Add(script);
                if (index == 5)
                {
                    string[] old = null, ready = null;
                    string[] markers = [round.Draft, "Проверка отправки", "Пробный получатель"];
                    string[] lines = [round.First, round.Last, round.Check];
                    for (int n = 0; n <= i; n++)
                    {
                        var row = script.Add($"print('Проба · {markers[n]}')");
                        if (n == 0) old = row;
                    }
                    script.Add("");
                    for (int n = 0; n <= i; n++)
                    {
                        var row = script.Add($"# print('{lines[n]}')");
                        if (n == 0) ready = row;
                    }
                    string range = i == 0 ? "строку" : $"{i + 1} строки";
                    plan.Step(Comment, script, $"В {script.Title} отключите {range} блока «Проба».",
                        "Служебные строки", "Отключены", old, i + 1);
                    plan.Step(Uncomment, script, $"В {script.Title} включите {range} для «{round.Label}».",
                        "Сообщение", round.Label, ready, i + 1);
                    plan.Step(Save, script, $"Сохраните {script.Title} и приложите его к комплекту.",
                        "Сценарий", script.Title);
                }
                else
                {
                    int count = index == 7 ? i + 2 : 1;
                    string cue = index == 7 ? "Памятка" : "Заявка";
                    string[] first = null;
                    string[] check = null;
                    string[] lines = [round.First, round.Last, round.Status];
                    int position = rng.Next(1, 5);
                    for (int n = 0; n < 6 + i; n++)
                    {
                        int number = id + n - position;
                        string mark = number == id ? round.Check : DeskDrafts[(material * 5 + n + i) % DeskDrafts.Length];
                        var row = script.Add($"{cue} №{number}: {mark}");
                        for (int f = 1; f < count; f++)
                            script.Add($"Действие {f}: {(number == id ? lines[f - 1] : round.Draft)}");
                        if (number == id) first = row;
                    }
                    script.Add("");
                    int proof = rng.Next(1, 5);
                    for (int n = 0; n < 6 + i; n++)
                    {
                        string reading = n == proof ? round.Status : DeskDrafts[(material * 5 + n + i + 2) % DeskDrafts.Length];
                        var row = script.Add($"Уточнение №{id + n - proof}: {reading}");
                        if (n == proof) check = row;
                    }
                    string part = count == 1 ? "строку" : $"{count} строки блока";
                    void CopyEntry() => plan.Step(Copy, script,
                        $"Из {script.Title} перенесите в письмо {part}, начиная с «{cue} №{id}».",
                        "Строка для письма", round.Check, first, count);
                    void CopyCheck() => plan.Step(Copy, script,
                        $"Перенесите из {script.Title} строку «Уточнение №{id}» в письмо.",
                        "Уточнение", round.Status, check);
                    if (material == 2) { CopyCheck(); CopyEntry(); }
                    else { CopyEntry(); CopyCheck(); }
                }
            }
        }
        // The visits follow the three rounds, while the initial window order
        // changes independently of the sequence in the brief.
        var pages = plan.Pages.GetRange(1, 3).ToArray();
        rng.Shuffle(pages);
        plan.Pages.RemoveRange(1, 3);
        plan.Pages.AddRange(pages);
        plan.Step(Send, desk, $"Проверьте собранные материалы в «{desk.Title}» и отправьте письмо.", "Итог", "Отправлено");
        return plan;
    }

    private static void CircuitCard(FieldPlan plan, FieldPage site, string[] row, FieldOp op)
    {
        string action = op switch { Bookmark => "Добавьте в закладки", Link => "Перенесите ссылку для", _ => "Скопируйте строку для" };
        plan.Step(op, site, $"«{site.Title}» · {action} «{row[1]}» с отметкой «{row[2]}».",
            site.Title, $"{row[1]} · {row[2]}", row, problem: "Откройте указанную карточку");
    }

    private static void CircuitAttachment(FieldPlan plan, FieldPage folder, FileAsset asset, string[] row, int id)
    {
        string selection = asset.Count > 1 ? $"{asset.Count} файла серии {asset.Name} №{id}" :
            asset.Versions ? VersionChoice(asset, row, id) : row[0];
        plan.Step(Copy, folder, $"Возьмите из «{folder.Title}» {selection}. Приложите к письму {asset.Use}.",
            folder.Title, asset.Count > 1 ? $"{row[0]} · {asset.Count} файла" : row[0], row, asset.Count,
            problem: "Проверьте имя и версию файла");
    }
}
