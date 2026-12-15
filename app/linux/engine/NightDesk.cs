using System;
using System.Runtime.InteropServices;
using static TouchTypingStudio.FieldOp;

namespace TouchTypingStudio;

internal static partial class FieldCatalog
{
    internal static FieldPlan NightWork(BroadcastDeal story, bool windows, Random random) => story.Chapter.Index switch
    {
        1 => NightDesk(story, random),
        2 => NightCopies(story, windows, random),
        4 => NightCaptions(story, random),
        5 => NightHandoff(story, windows, random),
        _ => throw new ArgumentOutOfRangeException(nameof(story))
    };

    private static FieldPage Edition(string domain, string title, string name, BroadcastDeal story, Random rng, out string[] chosen)
    {
        var page = Site(title, domain, name, "Лист", "Источник", "Время");
        int ticket = story.Ticket;
        string Prefix(int i) => domain[0].ToString().ToUpperInvariant() + i;
        string Stamp(NightSource source, int i) => domain switch
        {
            "north" => "21:00 · выпуск",
            "proof" => $"{NightRecord.CourierIntakeTime} · принято",
            "voice" => story.RecordAt(i).ReadyTime + " · к эфиру",
            _ => source.Call + " · сегодня"
        };
        chosen = page.Add(Prefix(ticket), story.Source.Name, Stamp(story.Source, story.Slot));
        for (int i = 0; i < NightSource.All.Length; i++)
        {
            var witness = NightSource.For(i);
            if (i != story.Slot)
                page.Add(Prefix(story.Number(i)), witness.Name, Stamp(witness, i));
            if (domain == "voice") continue;
            page.Add(Prefix(25 + i), witness.Name, domain switch
            {
                "north" => "18:00 · первый выпуск",
                "proof" => "19:4" + i + " · черновик",
                _ => "17:1" + i + " · вчера"
            });
        }
        if (domain == "calls")
            page.Add(NightSource.ReturnId, NightSource.ReturnCall, NightSource.ReturnTime + " · повторный");
        page.Shuffle(rng);
        return page;
    }

    private static FieldPlan NightDesk(BroadcastDeal story, Random rng)
    {
        var desk = Site("Лист смены", "shift", $"Уэст-Пайк · №{story.Ticket}", "Раздел", "Материал", "Проверка");
        var c = story.Chapter;
        var plan = new FieldPlan(c.Title, c.Brief, "Ctrl+F · Ctrl+L · Ctrl+Tab", desk, story.Source.Receipt(1)) { Skill = c.Skill, Dossier = WebDossier.Night(story) };
        var calls = Edition("calls", "Телефон", "Журнал звонков", story, rng, out var call);
        var news = Edition("north", "Выпуски", "Заголовки новостей", story, rng, out var storyRow);
        var proof = Edition("proof", "Приёмная", "Доставка документов", story, rng, out var docket);
        plan.Pages.AddRange([calls, news, proof]);
        void Need(FieldPage page, FieldOp op, string[] row)
        {
            string target = $"«{row[1]}», {row[2]}";
            string text = op switch
            {
                Bookmark => $"«{page.Title}» · добавьте в закладки страницу «{row[1]}» за {row[2][..5]}.",
                Copy => $"Со вкладки «{page.Title}» перенесите в лист смены запись {target}.",
                _ => $"Со вкладки «{page.Title}» перенесите в лист смены ссылку на {target}."
            };
            plan.Step(op, page, text, page.Title, string.Join(" · ", row),
                row, problem: $"На вкладке «{page.Title}» нужна запись {target}.");
        }
        plan.Stage("Обращение");
        if (story.Route == 1)
        {
            calls.Hidden = true;
            plan.Step(Restore, calls, "Верните закрытую вкладку «Телефон».", "Вкладка", calls.Title);
        }
        if (story.Route == 2)
        {
            string address = news.RowAddress(storyRow)["https://".Length..];
            plan.Step(InHistory, news, $"В истории откройте {address}.", "Вечерние новости", storyRow[1], storyRow, value: address);
            Need(news, Link, storyRow);
        }
        Need(calls, story.Route == 1 ? Link : Copy, call);
        plan.Stage("Что прозвучало в эфире");
        if (story.Route == 0)
            plan.Step(FindTab, news, "Через поиск по вкладкам откройте «Выпуски» на north.test.", "Вкладка", news.Title, value: "north.test");
        if (story.Route != 2) Need(news, story.Route == 1 ? Copy : Link, storyRow);
        Need(proof, story.Route == 2 ? Bookmark : Link, docket);
        plan.Step(Run, desk, "Вернитесь в «Лист смены» и подшейте обращение.", "Подшито", plan.Result);
        rng.Shuffle(CollectionsMarshal.AsSpan(plan.Pages)[1..]);
        return plan;
    }
}
