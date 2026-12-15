using System;
using System.Runtime.InteropServices;
using static TouchTypingStudio.FieldOp;

namespace TouchTypingStudio;

internal static partial class FieldCatalog
{
    internal static readonly NightWork HandoffWork = new("workday",
        _ => "Второй пульт ждёт подписанные материалы.",
        s => $"«{s.Name}» · принято вторым пультом", NightHandoff);

    private static FieldPlan NightHandoff(BroadcastDeal story, bool windows, Random rng)
    {
        var c = story.Chapter;
        var source = story.Source;
        int ticket = story.Ticket;
        var envelope = new FieldEnvelope("Нина", "Второй пульт", story.Slot switch
        {
            0 => "Нина, текст во вложении. По ссылке — согласие на публикацию. До повтора двенадцать минут.",
            1 => "В журнале есть срок возврата. Ключи должны были отдать в тот же день.",
            2 => "Владелица лавки согласилась на цитату. Она всё ещё за прилавком.",
            3 => "Ключ вернули в запечатанном конверте. Снимок конверта остаётся у меня.",
            4 => "Лист с подписями останется у меня. В эфир — только слова из прачечной.",
            _ => "Последний голос. После него оставь в кадре время на расписке."
        });
        var mail = new FieldPage("Пульт", "Исходящие / Ночная смена", "workday", $"{source.Name} · WP-{ticket}",
            "Вложение", "Содержание", "Состояние") { Recipient = "night@north.test" };
        var plan = new FieldPlan(c.Title, c.Brief, "Alt+Tab · Ctrl+C · Ctrl+V · Ctrl+Enter", mail,
            story.Slot == Broadcast.Required - 1 ? c.Result : c.Work.Receipt(source)) { Skill = c.Skill, Envelope = envelope };
        var cards = Edition("voice", "Второй пульт", "Голоса Уэст-Пайк", story, rng, out var quote);
        var files = FolderPage("К выпуску", windows);
        string[] publicCopy = null;
        for (int i = 0; i < NightSource.All.Length; i++)
        {
            var saved = story.RecordAt(i);
            NightDocument(files, saved.CueFile, saved.ReadyTime, 1);
            var row = NightDocument(files, saved.CaptionFile, saved.ReadyTime, 1);
            if (i == story.Slot) publicCopy = row;
        }
        SortArchive(files);
        var entry = story.Document;
        string sourceName = entry.ExtractFile;
        var extract = Script(sourceName, "desk", entry.Incoming, entry.Received, entry.Removed, "");
        var approved = Script(entry.CaptionFile, "desk", entry.Heading, entry.Quote, "");
        var other = NightSource.For((story.Slot + 1) % NightSource.All.Length);
        var previous = Script("news-2100.md", "desk", "# Север · 21:00", "", source.Report, "", other.Report);
        var cue = Script(entry.CueFile, "desk", entry.Cue(prepared: true));
        cue.Hidden = true;
        plan.Pages.AddRange([cards, files, extract, previous, approved, cue]);
        rng.Shuffle(CollectionsMarshal.AsSpan(plan.Pages)[1..]);

        void Caption() => plan.Step(Copy, files, $"Прикрепите текст для Нины из папки «К выпуску» — {publicCopy[0]}.",
            "Текст", publicCopy[0], publicCopy, problem: "Нужен текст для эфира без имён и контактов.");
        void LinkCard() => plan.Step(Link, cards, $"Со вкладки «Второй пульт» перенесите в письмо ссылку на согласие «{source.Name}».",
            "Согласие", source.Name, quote);
        void Note(int at, string label)
        {
            var line = extract.Rows[at];
            plan.Step(Copy, extract, $"Перенесите в письмо строку {label} из {sourceName}.", "Время", line[0], line,
                problem: $"Сверьте отметку {label} в {sourceName}.");
        }
        plan.Stage("Лист у пульта");
        if (story.Route == 0) { Note(0, "CALL"); Note(2, "HOLD"); }
        if (story.Route == 1) { Caption(); Note(1, "RECEIVED"); }
        if (story.Route == 2) { LinkCard(); Note(0, "CALL"); }
        plan.Stage("Передача");
        if (story.Route != 1) Caption();
        if (story.Route != 2) LinkCard();
        if (story.Route == 1) Note(2, "HOLD");
        if (story.Route == 2) Note(1, "RECEIVED");
        plan.Step(Send, mail, $"Отправьте Нине письмо «{mail.Heading}».", "Принято", plan.Result);
        return plan;
    }
}
