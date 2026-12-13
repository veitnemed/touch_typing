using System;
using static TouchTypingStudio.FieldOp;

namespace TouchTypingStudio;

internal static partial class FieldCatalog
{
    // Signatures and times come from the intake book. The two sides stay
    // adjacent on name sort. Re-sorting never changes the receipt identities.
    private static string[] NightDocument(FieldPage folder, string path, string time, int size) =>
        folder.Add(path, "1984-10-18 " + time, $"{size} КБ");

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
            story.Source.Receipt(2)) { Skill = c.Skill };
        if (rng.Next(2) == 1) plan.Pages.AddRange([ledger, scans]);
        else plan.Pages.AddRange([scans, ledger]);
        string[] cover = null, signed = null;
        int pages = story.Route == 2 ? 3 : 2;
        for (int i = 0; i < NightSource.All.Length; i++)
        {
            var n = story.Number(i);
            var document = NightSource.For(i);
            var first = NightDocument(scans, $"scan-{n}-01.jpg", "20:51", rng.Next(612, 971));
            NightDocument(scans, $"scan-{n}-02.jpg", "20:51", rng.Next(560, 767));
            if (i == story.Slot ? pages == 3 : i % 3 == 2)
                NightDocument(scans, $"scan-{n}-03.jpg", "20:51", rng.Next(526, 841));
            bool newer = rng.Next(2) == 0;
            NightDocument(ledger, $"{document.Slug}-{n}-{(newer ? "a" : "b")}.pdf", "16:04", rng.Next(121, 218));
            var final = NightDocument(ledger, $"{document.Slug}-{n}-{(newer ? "b" : "a")}.pdf", document.Call, rng.Next(132, 248));
            if (i == story.Slot) { cover = first; signed = final; }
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
            plan.Step(Copy, ledger, $"«Вахта» · скопируйте в {destination} более поздний PDF с номером {number}.",
                "Подпись", signed[0], signed, problem: $"Нужен №{number} с отметкой {story.Source.Call}.");
            string name = story.Document.SignedFile;
            plan.Step(Rename, desk, $"В {destination} переименуйте {signed[0]} в {name}.",
                "Копия", name, signed, value: name);
        }
        void Photocopies()
        {
            plan.Stage("Приложения курьера");
            plan.Step(Copy, scans, $"Из папки «Курьер» скопируйте в {destination} все {pages} скана №{number} одним выделением.",
                "Сканы", cover[0], cover, pages, problem: $"Начните с {cover[0]}.");
        }
        if (story.Route == 2) { Docket(); Photocopies(); }
        else { Photocopies(); Docket(); }
        return plan;
    }
}
