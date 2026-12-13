using System;

namespace TouchTypingStudio;

internal sealed partial class FieldTerminal
{
    internal const int NightSteps = 5;

    private void NightLine(BroadcastDeal story, Random rng)
    {
        string tag = "WP-" + story.Ticket;
        string folder = story.Route == 1 ? "proof" : story.Route == 2 ? "press" : "night";
        string calls = story.Route == 0 ? "calls.log" : "phone/desk.log";
        string edits = story.Route == 2 ? "desk/changes.log" : "cut.log";
        string Incoming(int i) => $"{NightSource.For(i).Call}  WP-{story.Number(i)}  CALL  {NightSource.For(i).Slug}  KEYS";
        string Removed(int i) => $"20:{53+i:00}  WP-{story.Number(i)}  HOLD  remove from 21:00";
        string Reply(int i) => $"20:51  WP-{story.Number(i)}  RECEIVED  signed-{story.Number(i)}.pdf";

        int slot = story.Slot;
        var line = new System.Collections.Generic.List<string>();
        var desk = new System.Collections.Generic.List<string>();
        for (int i = 0; i < NightSource.All.Length; i++)
        {
            if (i == 2) line.Add($"20:18  HS-105  CALL  sports  SCORE");
            line.Add(Incoming(i));
            desk.Add(Reply(i));
        }
        if (rng.Next(2) == 1) desk.Add("20:52  HS-105  CUE  sports after weather");
        for (int i = 0; i < NightSource.All.Length; i++) desk.Add(Removed(i));
        desk.Add("21:00  ST-001  START  city news");
        line.Add("21:06  ST-002  CALL  landing  CORRECTION");
        File(calls, Rows(line.ToArray()));
        File(edits, Rows(desk.ToArray()));
        File("brief.txt", Rows("CITY DESK / THURSDAY 18 OCT", "WP = West Pike / HS = High school / ST = Studio",
            "The paper copy is marked RECEIVED. HOLD keeps a quote out of the rundown."));
        string accepted = Rows(Incoming(slot));
        string notes = Rows(Reply(slot), Removed(slot));
        string a = folder + "/call.txt", b = folder + "/desk.txt", result = folder + "/" + story.Source.Slug + ".txt";
        if (story.Route == 1)
        {
            Stage("Отдельная папка");
            Directory(folder, $"Создайте папку {folder} для выписки по {tag}.", "Выписки не смешаются с оригиналами.");
        }
        else Folder(folder);
        Stage("Сопоставление записей");
        InOrder(story.Route == 2,
            () => Extract(calls, tag, a, accepted,
                $"Из {calls} сохраните строку {tag} в {a}.", $"Звонок приняли в {story.Source.Call}.",
                (calls, $"Нужная строка содержит {tag}.")),
            () => Extract(edits, tag, b, notes,
                $"Из {edits} сохраните обе строки {tag} в {b}.", $"В 20:{53+slot} редактор снял цитату.",
                (edits, $"Нужны обе записи с номером {tag}.")));
        Stage("Хронология");
        if (story.Route == 2)
            ExtractEdge(b, 1, true, folder + "/hold.txt", Rows(Removed(slot)),
                $"Последнюю строку {b} положите отдельно в {folder}/hold.txt.", "Пометка о снятии найдена.");
        Assemble(a, accepted, b, notes, result,
            $"Соберите {result} из {a} и {b}. Сначала звонок, затем пометки редакции.", "Три отметки по одному делу.");
        if (story.Route == 0)
            CountLines(result, folder + "/count.txt", 3,
                $"Посчитайте строки в {result}. Сохраните число в {folder}/count.txt.", "В выписке все три отметки.");
        Folder("copy");
        Deliver(result, $"copy/wp-{story.Ticket}.txt", accepted + notes,
            $"Скопируйте {result} в copy/wp-{story.Ticket}.txt для выпуска.", "Оригинал сохранён.", true);
        brief = $"Уэст-Пайк, {story.Source.Name.ToLowerInvariant()}. Квитанция signed-{story.Ticket}.pdf.\n" +
            $"В строках с номером {tag} остались время звонка и решение редактора.";
        conclusion = $"{tag} · звонок в {story.Source.Call}, снято с выпуска в 20:{53+slot}.";
        if (goals.Count != NightSteps) throw new InvalidOperationException("Неверное число шагов ночной смены.");
    }
}
