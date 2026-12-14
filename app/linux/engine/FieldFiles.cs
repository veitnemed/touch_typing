using System;
using static TouchTypingStudio.FieldOp;

namespace TouchTypingStudio;

internal static partial class FieldCatalog
{
    // One profile opens independent Explorer windows, the other opens Files
    // tabs. Both operate on a private set of folders built for this attempt.
    private sealed record FileAsset(string Name, string Format, string Use, int Count = 1,
                                    bool Versions = false, bool EarlierApproved = false);

    private static FieldPage FolderPage(string name, bool windows) =>
        new(name, (windows ? @"C:\Users\Student\" : "/home/student/") + name,
            windows ? "windows" : "ubuntu", name, "Имя", "Изменён", "Размер");

    private static void SortArchive(FieldPage page) =>
        page.Rows.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left[0], right[0]));

    private static string[] FileRow(Random rng, string name, FileAsset asset, int day)
    {
        string size = asset.Format switch
        {
            "zip" => $"{rng.Next(18000, 168000)} КБ",
            "png" or "jpg" => $"{rng.Next(230, 990)} КБ",
            "csv" or "txt" => $"{rng.Next(1, 21)} КБ",
            _ => $"{rng.Next(20, 220)} КБ"
        };
        return [$"{name}.{asset.Format}", $"2024-11-{day:00} {rng.Next(8, 21):00}:{rng.Next(60):00}", size];
    }

    private static string[][] ArchiveGroup(Random rng, string stem, FileAsset asset)
    {
        if (asset.Versions)
        {
            // Year and month are shared. The version number gives the order within the series.
            int version = rng.Next(4, 10);
            return [FileRow(rng, $"{stem}-v{version - 1}", asset, 21),
                    FileRow(rng, $"{stem}-v{version}", asset, 22)];
        }
        var rows = new string[asset.Count][];
        for (int i = 0; i < rows.Length; i++)
        {
            string name = asset.Count == 1 ? stem : $"{stem}-{i + 1:00}";
            rows[i] = FileRow(rng, name, asset, 22);
        }
        return rows;
    }

    private static string[] ArchiveFileSet(FieldPage page, Random rng, int ticket, FileAsset asset, int slots = 12)
    {
        int position = rng.Next(1, slots - 1);
        string[] selected = null;
        for (int i = 0; i < slots; i++)
        {
            if (i == position)
            {
                string[][] target = ArchiveGroup(rng, $"{asset.Name}-{ticket}", asset);
                page.Rows.AddRange(target);
                selected = target[asset.Versions && !asset.EarlierApproved ? 1 : 0];
                continue;
            }
            int id = ticket + i - position;
            string suffix = asset.Versions ? $"-v{rng.Next(1, 8)}" : asset.Count > 1 ? "-01" : "";
            page.Rows.Add(FileRow(rng, $"{asset.Name}-{id}{suffix}", asset, rng.Next(18, 23)));
        }
        return selected;
    }

    private static FieldPlan Files(int index, bool windows, Random rng, int ticket, int material = 0)
    {
        var lesson = FileLessons[index];
        var item = (windows ? ExplorerMaterials : FileMaterials)[index][material];
        string target = $"{item.Target}-{ticket}";
        bool create = index is 4 or 9 || material != 2 && index is (0 or 6);
        var desk = FolderPage(create ? "Документы" : target, windows);
        var source = FolderPage(item.Source, windows);
        var extra = FolderPage(item.Extra, windows);
        string open = windows ? "Ctrl+N" : "Ctrl+T";
        var plan = new FieldPlan(windows ? lesson.ExplorerTitle : lesson.FilesTitle,
            item.Brief, lesson.Keys.Replace("{open}", open), desk,
            $"{item.Result} · {target}") { Skill = lesson.Skill };
        plan.Pages.AddRange([source, extra]);

        // Keep a few similar names nearby. The group is contiguous in the
        // initial name order, but the check follows file identity after sorts.
        string[] AddFiles(FieldPage page, string filename, int count = 1, int slots = 7)
        {
            string stem = FileStem(filename), extension = FileExtension(filename);
            int position = rng.Next(1, slots - 1);
            string[] first = null;
            for (int i = 0; i < slots; i++)
            {
                int id = ticket + i - position;
                int files = i == position ? count : 1;
                for (int j = 0; j < files; j++)
                {
                    string suffix = count > 1 ? $"-{j + 1:00}" : "";
                    var row = AddRow(page, $"{stem}-{id}{suffix}.{extension}", rng.Next(14, 23));
                    if (i == position && j == 0) first = row;
                }
            }
            SortArchive(page);
            return first;
        }

        string[] AddRow(FieldPage page, string filename, int day, int size = 0)
        {
            string stamp = $"2026-11-{day:00} {rng.Next(8, 21):00}:{rng.Next(60):00}";
            if (size == 0) size = FileExtension(filename) switch
            {
                "jpg" or "png" => rng.Next(180, 3150),
                "zip" => rng.Next(8000, 67000),
                "txt" => rng.Next(1, 12),
                "csv" => rng.Next(3, 54),
                "pdf" => rng.Next(72, 880),
                _ => rng.Next(12, 340)
            };
            return page.Add(filename, stamp, $"{size} КБ");
        }

        (string[] Earlier, string[] Later) AddVersions(FieldPage page, string filename, bool byDate)
        {
            page.Rows.Remove(AddFiles(page, filename, slots: 5));
            string stem = $"{FileStem(filename)}-{ticket}";
            string extension = FileExtension(filename);
            bool firstIsNewer = byDate && rng.Next(2) == 0;
            string older = byDate ? (firstIsNewer ? "b" : "a") : "v2";
            string newer = byDate ? (firstIsNewer ? "a" : "b") : "v3";
            var earlier = AddRow(page, $"{stem}-{older}.{extension}", byDate ? 13 : 20, 190);
            var later = AddRow(page, $"{stem}-{newer}.{extension}", 23, 140);
            SortArchive(page);
            return (earlier, later);
        }

        void NewDestination()
        {
            plan.Stage("Новая папка");
            plan.Step(Folder, desk, $"Создайте в «Документах» папку {target}.",
                "Создана папка", target, value: target);
            plan.Step(OpenFolder, desk, $"Откройте новую папку {target}.",
                "Открыта папка", target, value: target);
        }

        void Locate(FieldPage page, string folder)
        {
            page.Hidden = true;
            string root = (windows, material) switch
            {
                (true, 0) => @"C:\work\",
                (true, 1) => @"C:\share\",
                (true, _) => @"C:\office\",
                (false, 0) => "/home/student/",
                (false, 1) => "/srv/desk/",
                _ => "/mnt/office/"
            };
            page.Path = $"{root}{folder}-{ticket}";
            string where = windows ? "новом окне" : "новой вкладке";
            plan.Step(Address, page, $"Откройте в {where} папку «{page.Title}» по адресу {page.Path}",
                "Открыта папка", page.Title, value: page.Path);
        }

        void Deliver(FieldOp action, FieldPage page, string[] row, int count = 1,
            string description = null, string problem = "", FieldFileOrder fileOrder = null)
        {
            string verb = action == Move ? "Переместите" : "Скопируйте";
            plan.Step(action, page, $"{verb} из «{page.Title}» в {target} {description ?? row[0]}.",
                page.Title, count == 1 ? row[0] : $"{count} файла · {row[0]}", row, count, problem: problem,
                fileOrder: fileOrder);
        }

        void DeliverGroup(FieldOp action, int count) =>
            Deliver(action, source, AddFiles(source, item.Primary, count), count, $"все {count} файла с номером {ticket}");

        void Remove(FieldPage page, string[] row, string output)
        {
            plan.Step(Discard, page, $"В папке «{page.Title}» отправьте в корзину файл {row[0]}.",
                "Корзина", output, row);
        }

        void GiveName(string[] row, string name)
        {
            plan.Step(Rename, desk, $"В папке {target} переименуйте {row[0]} в {name}.",
                "Переименовано", name, row, value: name);
        }

        var secondary = AddFiles(extra, item.Secondary);
        if (create) NewDestination();

        switch (index)
        {
            case 0:
                var original = AddFiles(source, item.Primary, slots: 12);
                if (material == 2)
                {
                    plan.Stage("Первый источник");
                    Locate(extra, FileStem(item.Secondary));
                    Deliver(Copy, extra, secondary);
                    plan.Stage("Другой источник");
                    Locate(source, FileStem(item.Primary));
                    Deliver(Copy, source, original);
                }
                else
                {
                    plan.Stage("Копии для коллег");
                    if (material == 0) Deliver(Copy, extra, secondary);
                    Deliver(Copy, source, original);
                    if (material == 1) Deliver(Copy, extra, secondary);
                }
                break;
            case 1:
                if (material == 1)
                {
                    plan.Stage("Список для сверки");
                    Deliver(Copy, extra, secondary);
                    plan.Stage("Перенос группы");
                    DeliverGroup(Move, 3);
                }
                else
                {
                    plan.Stage("Перенос группы");
                    DeliverGroup(Move, 2 + material);
                    plan.Stage("Список для сверки");
                    Deliver(Copy, extra, secondary);
                }
                GiveName(secondary, $"list-{ticket}.{FileExtension(item.Secondary)}");
                break;
            case 2:
                plan.Stage("Поиск по имени");
                var versions = AddVersions(source, item.Primary, byDate: false);
                var approved = material == 2 ? versions.Earlier : versions.Later;
                AddRow(extra, approved[0], 23);
                SortArchive(extra);
                string query = $"{FileStem(item.Primary)}-{ticket}-v";
                string version = material == 2 ? "утверждённую версию v2" : "версию с большим номером";
                Deliver(Copy, source, approved, description: $"{version} из серии №{ticket}. Для поиска введите {query}",
                    problem: "Сверьте номер версии после v");
                plan.Stage("Имя готовой копии");
                GiveName(approved, $"final-{ticket}.{FileExtension(item.Primary)}");
                Deliver(Copy, extra, secondary);
                break;
            case 3:
                plan.Stage("Убрать черновик");
                var drafts = material == 2 ? desk : source;
                string[] discarded = AddFiles(drafts, item.Primary, slots: 4);
                Remove(drafts, discarded, $"Убран черновик · {discarded[0]}");
                plan.Stage("Готовая замена");
                Locate(extra, FileStem(item.Secondary));
                Deliver(material == 2 ? Copy : Move, extra, secondary);
                break;
            case 4:
                plan.Stage("Выбор и копирование");
                if (material == 0) Deliver(Copy, extra, secondary);
                DeliverGroup(Copy, material switch { 0 => 3, 1 => 2, _ => 4 });
                if (material != 0) Deliver(Copy, extra, secondary);
                break;
            case 5:
                var retained = AddFiles(source, item.Primary);
                if (material == 0)
                {
                    plan.Stage("Копия памятки");
                    Deliver(Copy, extra, secondary);
                }
                plan.Stage("Отмена удаления");
                Remove(source, retained, "Пришла правка: файл нужен");
                plan.Step(Undo, source, $"Файл понадобился коллегам. Отмените удаление {retained[0]}.",
                    "Восстановлено", retained[0]);
                plan.Stage("Передача после возврата");
                Deliver(material == 2 ? Move : Copy, source, retained);
                if (material != 0) Deliver(Copy, extra, secondary);
                break;
            case 6:
                plan.Stage("Последняя версия");
                string family = $"{FileStem(item.Primary)}-{ticket}-v";
                var newestVersion = AddVersions(source, item.Primary, byDate: false).Later;
                if (material == 2) Locate(source, FileStem(item.Primary));
                Deliver(material == 0 ? Copy : Move, source, newestVersion,
                    description: $"версию с большим номером среди файлов {family}",
                    problem: "Сверьте номер после v");
                plan.Stage("Папка по адресу");
                Locate(extra, FileStem(item.Secondary));
                Deliver(Copy, extra, secondary);
                if (material == 2) GiveName(newestVersion, $"issued-{ticket}.{FileExtension(item.Primary)}");
                break;
            case 7:
                bool smallest = material == 2;
                plan.Stage(smallest ? "Самый маленький файл" : "Самый большой файл");
                AddFiles(source, item.Primary, slots: 8);
                var bySize = source.Rows[rng.Next(source.Rows.Count)];
                bySize[2] = smallest ? FileExtension(item.Primary) == "zip" ? "184 КБ" : "92 КБ"
                    : FileExtension(item.Primary) == "zip" ? "70580 КБ" : "3810 КБ";
                string size = smallest ? "маленький" : "большой";
                Deliver(material == 0 ? Copy : Move, source, bySize,
                    description: $"самый {size} файл. Поможет сортировка по размеру",
                    problem: $"Сравните размеры файлов: нужен самый {size}", fileOrder: new("size", !smallest));
                plan.Stage("Подпись и список");
                string suffix = smallest ? "small" : "full";
                GiveName(bySize, $"{FileStem(item.Primary)}-{suffix}-{ticket}.{FileExtension(item.Primary)}");
                Deliver(Copy, extra, secondary);
                break;
            case 8:
                var dates = AddVersions(source, item.Primary, byDate: true);
                bool oldest = material == 0;
                if (material == 2)
                {
                    plan.Stage("Папка со справкой");
                    Locate(extra, FileStem(item.Secondary));
                    Deliver(Copy, extra, secondary);
                }
                plan.Stage("По дате изменения");
                string date = oldest ? "ранний" : "свежий";
                Deliver(Copy, source, oldest ? dates.Earlier : dates.Later,
                    description: $"самый {date} файл. Поможет сортировка по дате",
                    problem: $"Сравните даты изменения: нужен самый {date} файл", fileOrder: new("modified", !oldest));
                if (material != 2)
                {
                    plan.Stage("Описания рядом");
                    Locate(extra, FileStem(item.Secondary));
                    Deliver(Copy, extra, secondary);
                }
                break;
            case 9:
                var first = AddFiles(source, item.Primary);
                if (material == 1)
                {
                    plan.Stage("Папка по адресу");
                    Locate(source, FileStem(item.Primary));
                    Deliver(Copy, source, first);
                    plan.Stage("С другого места");
                    Locate(extra, FileStem(item.Secondary));
                    Deliver(Move, extra, secondary);
                }
                else
                {
                    plan.Stage("Папка по адресу");
                    Locate(extra, FileStem(item.Secondary));
                    Deliver(material == 0 ? Move : Copy, extra, secondary);
                    plan.Stage("С другого места");
                    Locate(source, FileStem(item.Primary));
                    Deliver(material == 0 ? Copy : Move, source, first);
                }
                break;
        }
        // A working folder has reference material as well as a numbered series.
        // Keep the measurements strictly between both date/size targets.
        if (source.Rows.Count == 0) AddFiles(source, item.Primary, slots: 4);
        AddRow(source, item.SourceNote, 19, index == 7 && material == 2 ? 378 : 0);
        AddRow(extra, item.ExtraNote, 17);
        SortArchive(source);
        SortArchive(extra);
        return plan;
    }

    private static string VersionChoice(FileAsset asset, string[] row, int ticket) =>
        asset.EarlierApproved
            ? $"согласованный файл {row[0]} (файл с большим номером ещё проверяют)"
            : $"последнюю версию серии {asset.Name} №{ticket}";

    private static string FileStem(string name) => name[..name.LastIndexOf('.')];
    private static string FileExtension(string name) => name[(name.LastIndexOf('.') + 1)..];
}
