using System;
using System.Linq;
using static TouchTypingStudio.FieldOp;

namespace TouchTypingStudio;

internal static partial class FieldCatalog
{
    internal static readonly NightWork CaptionWork = new("code", s => s.Quote,
        s => $"«{s.Name}» · подпись без имени", (story, _, rng) => NightCaptions(story, rng));

    private static FieldPlan NightCaptions(BroadcastDeal story, Random rng)
    {
        var c = story.Chapter;
        var source = story.Source;
        string folder = "west-pike";
        int ticket = story.Ticket;
        var entry = story.Document;
        string caption = entry.CaptionFile;
        var desk = Script("notes.md", folder, "# Ночной выпуск", "",
            $"Лист WP-{ticket} · {source.Name}", $"Звонок {source.Call} · возражение снято в {entry.WithdrawalTime}",
            "", "Имя и номер квартиры оставляем у дежурного.", "В эфир идёт прямая речь.", $"Памятку Нине подготовьте в {entry.CueFile}.");
        var plan = new FieldPlan(c.Title, c.Brief, "Ctrl+P · Ctrl+Shift+K · Alt+↑ · Ctrl+S", desk,
            c.Work.Receipt(source)) { Skill = c.Skill };
        string contact = $"Перезвонить: {source.Caller}", room = $"Квартира {source.Room}";
        string heading = entry.Heading;
        string words = entry.Quote;
        string withdrawn = "В эфире только сводка ведущего";
        bool separate = story.Route == 1;
        string[] lines = story.Route switch
        {
            0 => [contact, room, withdrawn, words, heading, ""],
            1 => [heading, contact, words, room, ""],
            _ => [words, heading, withdrawn, contact, room, ""]
        };
        var page = Script(caption, folder, lines);
        var note = Script(entry.CueFile, folder, entry.Cue(prepared: false));
        plan.Pages.AddRange([page, note]);
        if (rng.Next(2) == 1)
        {
            plan.Pages.Add(Script($"voice-{ticket}-draft.txt", folder, "Первый текст ведущего", source.Report));
            if (story.Route != 0) page.Hidden = true;
        }
        var daily = Script("decisions.md", folder, "# Решения выпуска", "",
            $"{NightRecord.CourierIntakeTime} Курьер принёс второй лист", $"{entry.WithdrawalTime} WP-{ticket} снято", "21:00 Только текст ведущего",
            "", "22:10 Жильцы согласны на публикацию без имён");
        daily.Hidden = true;
        plan.Pages.Add(daily);
        rng.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(plan.Pages)[1..]);

        void Remove(string line, int count = 1)
        {
            string target = count == 1 ? $"строку «{line}»" : $"две строки, начиная с «{line}»";
            plan.Step(DeleteLine, page, $"В {caption} удалите {target}.", "Удалено", line,
                page.Rows.Single(row => row[0] == line), count, problem: $"Выберите {target} в {caption}.");
        }
        void Keep(FieldPage file) => plan.Step(Save, file, $"Сохраните {file.Title}.", "Сохранено", file.Title);

        plan.Stage("Экземпляр для эфира");
        if (separate) { Remove(room); Remove(contact); }
        else
        {
            Remove(contact, 2);
            Remove(withdrawn);
            bool up = story.Route == 0;
            string line = up ? heading : words;
            string verb = up ? "заголовок на строку вверх" : "цитату на строку вниз";
            plan.Step(up ? LineUp : LineDown, page, $"В {caption} сдвиньте {verb}.",
                "Сначала заголовок", heading, page.Rows.Single(row => row[0] == line));
        }
        Keep(page);
        plan.Stage("Реплика ведущего");
        int off = note.Rows.FindIndex(row => row[0].StartsWith("print(", StringComparison.Ordinal));
        var mute = note.Rows[off];
        var live = note.Rows[off + 1];
        plan.Step(Comment, note, $"В {note.Title} закомментируйте строку «{mute[0]}».", "Убрана строка записи", mute[0], mute);
        plan.Step(Uncomment, note, $"В {note.Title} раскомментируйте строку с «Прямая линия».", "Подготовлена реплика", live[0], live);
        Keep(note);
        return plan;
    }
}
