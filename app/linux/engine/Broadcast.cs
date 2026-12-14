using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// A story file is a stable join across five different applications. All
// operations still go through the public Field workspaces and input checks.
internal sealed record BroadcastChapter(int Index, string Title, int Minute, string App,
    string Skill, string Brief, string Result, string Next)
{
    internal string Id => $"field-night-{Index:00}";
    internal string Platform(bool windows) => App == "files" ? windows ? "windows" : "ubuntu" : App;
    internal string Time(int slot) => $"{(Minute + 2 * slot) / 60:00}:{(Minute + 2 * slot) % 60:00}";
}

internal static class Broadcast
{
    internal const int Required = 6;
    private static readonly DateOnly Evening = new(1984, 10, 18);
    internal static string Date => Evening.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    private const int Range = 135;
    // The intake book is numbered once, including rows that are not in focus.
    internal static int TicketAt(int first, int slot) => 120 + slot * Range + (first - 120 + slot * 37) % Range;
    internal static readonly BroadcastChapter[] Chapters =
    [
        new(1, "Звонок из 614-й", 21*60+6, "chrome", "Поиск и адрес страницы",
            "Сопоставьте обращения жильцов с выпуском новостей.",
            "Шесть звонков с Уэст-Пайк",
            "Ведущий сказал, что жильцы сдали ключи. Курьер помнит другую формулировку. У него две версии ведомости."),
        new(2, "Второй комплект ключей", 21*60+24, "files", "Отбор версий и копирование",
            "Соберите подписанные экземпляры. Оригиналы останутся у курьера.",
            "Найдены расписки о выдаче дубликатов",
            "Ключи взяли на день, пока меняли замки. В новостях этого не сказали. Когда в редакцию пришла вторая страница?"),
        new(3, "Ночная линия", 21*60+48, "terminal", "Выдержки из журналов",
            "Сверьте время звонков со сводкой дежурного и сохраните строки.",
            "Возражения сняли с выпуска до девяти",
            "До эфира оставалось девять минут. Редактор получил обе страницы и снял все шесть реплик. В 22:58 пойдёт тот же выпуск."),
        new(4, "Без имён", 22*60+12, "code", "Правка и сохранение",
            "Подготовьте к выпуску слова жильцов. Оставьте контакты в редакции.",
            "Готовы шесть подписей без личных данных",
            "Нина осталась у второго пульта. Пока в студии крутят запись, мы прервём её и дадим слово жильцам."),
        new(5, "Второе включение", 22*60+46, "workday", "Передача между окнами",
            "Передайте ночной смене открытые материалы по каждому обращению.",
            "Вместо повтора вышли голоса жильцов",
            "В 22:58 запись оборвалась. В городе услышали шесть голосов с Уэст-Пайк. Утром «Север» выпустил опровержение.")
    ];

    internal static bool Owns(string id) => id.StartsWith("field-night-", StringComparison.Ordinal);

    // Keep only an unbroken chain of earned receipts. A duplicate slot,
    // a foreign ticket or a partially written later chapter cannot unlock one.
    internal static List<BroadcastFile> Read(StudioProfile profile)
    {
        List<BroadcastFile> files = [];
        for (int i = 0; i < Required; i++)
        {
            int low = 120 + i * Range;
            var saved = profile?.NightFiles?.FirstOrDefault(f => f != null && f.Slot == i &&
                f.Ticket >= low && f.Ticket < low + Range && f.Chapter >= 1 && f.Chapter <= Chapters.Length);
            if (saved == null || i != 0 && TicketAt(files[0].Ticket, i) != saved.Ticket) break;
            files.Add(new() { Slot = i, Ticket = saved.Ticket, Chapter = saved.Chapter });
        }
        // While a chapter is in progress, all previous ones must be complete.
        int last = files.Count == Required ? files.Min(f => f.Chapter) : 0;
        bool gap = false;
        foreach (var file in files)
        {
            if (file.Chapter <= last) gap = true;
            file.Chapter = gap ? last : last + 1;
        }
        return files;
    }

    private static int Collected(List<BroadcastFile> files, int index) => files.Count(f => f.Chapter >= index);

    internal static BroadcastChapter Require(string id, StudioProfile profile)
    {
        var chapter = Array.Find(Chapters, item => item.Id == id);
        if (chapter == null || chapter.Index > 1 && Collected(Read(profile), chapter.Index - 1) != Required)
            throw new InvalidOperationException("Сначала завершите предыдущую главу.");
        return chapter;
    }

    // The catalog is reconstructed from the committed, contiguous case
    // files. Never expose a later finding from an open or unsaved handoff.
    private static object Folder(List<BroadcastFile> files, bool finished)
    {
        const string correction = "Вчера в девятичасовом выпуске мы сообщили, что из дома на Уэст-Пайк выехал последний жилец. Это неверно. Люди остались в своих квартирах. Ключи они отдали на время замены замков.\n\nВторую страницу ведомости мы получили в 20:51, за девять минут до эфира. Мы не дали жильцам слова. Приносим им извинения.";
        return new
        {
            correction = finished ? correction : "",
            items = files.Where(file => file.Chapter >= 1).Select(file =>
            {
                var record = new NightRecord(file.Slot, file.Ticket);
                var source = record.Source;
                return new
                {
                    title = source.Name, tag = record.Tag, call = source.Call, voice = record.Quote,
                    report = source.Report,
                    document = file.Chapter >= 2 ? $"{source.Object} · {record.SignedFile}" : "",
                    proof = file.Chapter >= 2 ? source.Proof : "",
                    held = file.Chapter >= 3 ? record.WithdrawalTime : "",
                    caption = file.Chapter >= 4 ? record.CaptionFile : "",
                    sent = file.Chapter >= 5
                };
            }).ToArray()
        };
    }

    internal static object Catalog(StudioProfile profile, bool windows)
    {
        var files = Read(profile);
        int completed = Chapters.Count(c => Collected(files, c.Index) == Required);
        bool finished = completed == Chapters.Length;
        int current = Math.Min(Chapters.Length - 1, completed);
        return new
        {
            title = "Второе включение", dateline = Evening.ToString("'Чикаго,' d MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")),
            lead = finished ? "«Теперь нас слышно»" : "«Если дом пустой, кто вам звонит из 614-й?»",
            summary = completed == 0 ? "В девять вечера канал «Север» объявил, что с Уэст-Пайк уехал последний жилец. Через шесть минут снова позвонили с шестого этажа."
                : Chapters[completed - 1].Next,
            current = Chapters[current].Id, finished, folder = Folder(files, finished),
            chapters = Chapters.Select(c =>
            {
                int count = Collected(files, c.Index);
                bool complete = count == Required, available = c.Index <= completed + 1;
                return new
                {
                    c.Id, app = c.Platform(windows), c.Index, c.Title, time = c.Time(0), c.Skill,
                    description = available ? c.Brief : "", icon = LiveBadges.For(c.Id), available, complete,
                    collected = count, required = Required, receipt = complete ? c.Result : count > 0 ? NightSource.For(count - 1).Receipt(c.Index) : ""
                };
            }).ToArray()
        };
    }

    internal static BroadcastDeal Draw(string id, StudioProfile profile, int seed, int variant, int previous, bool? replay)
    {
        var chapter = Require(id, profile);
        var files = Read(profile);
        int count = Collected(files, chapter.Index);
        int types = FieldCatalog.MaterialCount;
        int slot = count < Required ? count : previous < 0 ? new Random(seed).Next(Required) : (previous / types + 1) % Required;
        int first = files.Count == 0 ? 120 + new Random(seed).Next(Range) : files[0].Ticket;
        // Keep the witness and the saved evidence, vary the route to it.
        // A straight +1 would tie every witness to the same route forever
        // (six records, three setups). Break that tie at each half-turn.
        int route = count < Required ? slot % types
            : previous < 0 ? variant : (previous % types + (slot % types == 0 ? 2 : 1)) % types;
        // Reaching the sixth item doesn't turn the rest of the same practice into a replay.
        return new(chapter, slot, first, seed, route, count, replay ?? count == Required);
    }
}

internal sealed class BroadcastDeal(BroadcastChapter chapter, int slot, int first, int seed, int route, int collected, bool replay)
{
    internal BroadcastChapter Chapter => chapter;
    internal bool Replay => replay;
    internal int Slot => slot;
    internal int Ticket => Number(slot);
    internal int Number(int index) => Broadcast.TicketAt(first, index);
    internal int Route => route;
    internal NightRecord RecordAt(int index) => new(index, Number(index));
    internal NightRecord Document => RecordAt(slot);
    internal NightSource Source => Document.Source;
    internal string Time => chapter.Time(slot);
    private int count = collected;

    internal void Record(StudioProfile current)
    {
        var files = Broadcast.Read(current);
        if (chapter.Index == 1 && slot == files.Count)
            files.Add(new() { Slot = slot, Ticket = Ticket, Chapter = 1 });
        else if (slot < files.Count && files[slot].Ticket == Ticket && files[slot].Chapter == chapter.Index - 1 &&
                 files.Count(f => f.Chapter >= chapter.Index) == slot)
            files[slot].Chapter = chapter.Index;
        // A replay, a stale window or a repeated save can never overwrite the
        // first edition, skip a slot or move story progress backwards.
        current.NightFiles = files;
    }

    internal void Refresh(StudioProfile profile) =>
        count = Broadcast.Read(profile).Count(f => f.Chapter >= chapter.Index);

    internal object View() => new
    {
        chapter.Id, chapter.Title, chapter.Index, date = Broadcast.Date, time = Time, collected = count, required = Broadcast.Required,
        complete = count == Broadcast.Required, Replay, line = Source.Line(chapter.Index),
        receipt = count == Broadcast.Required ? chapter.Result : count > 0 ? NightSource.For(count - 1).Receipt(chapter.Index) : "",
        nextId = count == Broadcast.Required && chapter.Index < Broadcast.Chapters.Length ? Broadcast.Chapters[chapter.Index].Id : ""
    };

    internal FieldSession Workspace(bool windows)
    {
        string app = chapter.Platform(windows);
        var rng = new Random(seed);
        var plan = app == "terminal" ? null : FieldCatalog.NightWork(this, windows, rng);
        var lesson = new EditorLesson(chapter.Id, chapter.Title, chapter.Brief, plan?.Keys ?? "", plan?.Goals.Count ?? FieldTerminal.NightSteps);
        var entry = new FieldEntry(app, chapter.Index - 1, lesson, chapter.Skill) { Story = this };
        if (plan == null) return new FieldConsole(entry, windows, rng, route);
        return new FieldBoard(entry, windows, plan, slot * FieldCatalog.MaterialCount + route);
    }
}
