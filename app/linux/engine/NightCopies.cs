using System;
using static TouchTypingStudio.FieldOp;

namespace TouchTypingStudio;

internal static partial class FieldCatalog
{
    internal static readonly NightWork CopyWork = new("files",
        s => $"«{s.Object}». Курьер принёс и копию, и оригинал.",
        s => $"{s.Object} · копия в папке смены", NightCopies);

    // Signatures and times come from the intake book. The two sides stay
    // adjacent on name sort. Re-sorting never changes the receipt identities.
    private static string[] NightDocument(FieldPage folder, string path, string time, int size) =>
        folder.Add(path, Broadcast.Date + " " + time, $"{size} КБ");

    private static FieldPlan NightCopies(BroadcastDeal story, bool windows, Random rng)
    {
        var c = story.Chapter;
        string number = story.Ticket.ToString();
        string destination = "desk-" + number;
        bool create = story.Route == 1;
        var desk = FolderPage(create ? "Документы" : destination, windows);
        var scans = FolderPage("Курьер", windows);
        var ledger = FolderPage("Вахта", windows);
        var plan = new FieldPlan(c.Title, c.Brief, "Shift+↓ · Ctrl+C · Ctrl+V · F2", desk,
            c.Work.Receipt(story.Source)) { Skill = c.Skill };
        if (rng.Next(2) == 1) plan.Pages.AddRange([ledger, scans]);
        else plan.Pages.AddRange([scans, ledger]);
        string[] cover = null, signed = null;
        int pages = story.Document.ScanCount;
        for (int i = 0; i < NightSource.All.Length; i++)
        {
            var record = story.RecordAt(i);
            // Ticket identity survives shuffling, a different desktop and a
            // restart. Route variation must not rewrite a signed source.
            var stock = new Random(record.Number);
            for (int page = 1; page <= record.ScanCount; page++)
            {
                var scan = NightDocument(scans, record.Scan(page), NightRecord.CourierIntakeTime, stock.Next(526, 971));
                if (i == story.Slot && page == 1) cover = scan;
            }
            bool signedSecond = stock.Next(2) == 0;
            // A re-scan after the newscast can be newer than the signed
            // original. The desk receipt identifies the right copy by time.
            string otherTime = (i + story.Number(0)) % 2 == 0 ? "16:04" : "21:11";
            string file = $"{record.Source.Slug}-{record.Number}-";
            NightDocument(ledger, file + (signedSecond ? "a.pdf" : "b.pdf"), otherTime, stock.Next(121, 218));
            var final = NightDocument(ledger, file + (signedSecond ? "b.pdf" : "a.pdf"), record.Source.Call, stock.Next(132, 248));
            if (i == story.Slot) signed = final;
        }
        SortArchive(scans);
        SortArchive(ledger);
        if (create)
        {
            plan.Stage("Папка ночной смены");
            plan.Step(Folder, desk, $"Создайте в «Документах» папку {destination}.", "Папка смены", destination, value: destination);
            plan.Step(OpenFolder, desk, $"Откройте {destination}.", "Открыта папка", destination, value: destination);
        }
        else
        {
            NightDocument(desk, "intake.txt", "21:20", 2);
            NightDocument(desk, "news-2100.md", "21:01", 4);
        }
        void Docket()
        {
            plan.Stage("Экземпляр с подписью");
            if (story.Route == 0)
            {
                ledger.Hidden = true;
                ledger.Path = windows ? @"C:\desk\keys" : "/home/student/keys";
                string where = windows ? "новом окне" : "новой вкладке";
                plan.Step(Address, ledger, $"Откройте папку «Вахта» в {where} по адресу {ledger.Path}",
                    "Вахта", ledger.Title, value: ledger.Path);
            }
            plan.Step(Copy, ledger, $"«Вахта» приняла подписанный PDF №{number} в {story.Source.Call}. Скопируйте эту версию в {destination}.",
                "Подпись", signed[0], signed, problem: $"Нужен №{number} с отметкой {story.Source.Call}.");
            string name = story.Document.SignedFile;
            plan.Step(Rename, desk, $"В {destination} переименуйте {signed[0]} в {name}.",
                "Копия", name, signed, value: name);
        }
        void Photocopies()
        {
            plan.Stage("Приложения курьера");
            plan.Step(Copy, scans, $"В папке «Курьер» выделите {pages} скана №{number} и скопируйте вместе в {destination}.",
                "Сканы", cover[0], cover, pages, problem: $"Начните с {cover[0]}.");
        }
        if (story.Route == 2) { Docket(); Photocopies(); }
        else { Photocopies(); Docket(); }
        return plan;
    }
}
