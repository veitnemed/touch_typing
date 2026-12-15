using System;

namespace TouchTypingStudio;

internal sealed partial class FieldTerminal
{
    internal const int NightSteps = 5;
    internal static readonly NightWork LineWork = new("terminal",
        s => $"Первый звонок в {s.Call}. В сводке его нет.",
        s => $"Звонок в {s.Call} · снято с выпуска", null);

    private void NightLine(BroadcastDeal story, Random rng)
    {
        var entry = story.Document;
        string tag = entry.Tag;
        string folder = story.Route == 1 ? "proof" : story.Route == 2 ? "press" : "night";
        string calls = story.Route == 0 ? "calls.log" : "phone/desk.log";
        string edits = story.Route == 2 ? "desk/changes.log" : "cut.log";
        var line = new System.Collections.Generic.List<string>();
        var desk = new System.Collections.Generic.List<string>();
        for (int i = 0; i < NightSource.All.Length; i++)
        {
            if (i == 2) line.Add($"20:18  HS-105  CALL  sports  SCORE");
            line.Add(story.RecordAt(i).Incoming);
            desk.Add(story.RecordAt(i).Received);
        }
        if (rng.Next(2) == 1) desk.Add("20:52  HS-105  CUE  sports after weather");
        for (int i = 0; i < NightSource.All.Length; i++) desk.Add(story.RecordAt(i).Removed);
        desk.Add("21:00  ST-001  START  city news");
        line.Add($"{NightSource.ReturnTime}  {NightSource.ReturnId}  CALL  {NightSource.For(0).Slug}  CORRECTION");
        File(calls, Rows(line.ToArray()));
        File(edits, Rows(desk.ToArray()));
        File("brief.txt", Rows("CITY DESK / THURSDAY 18 OCT", "WP = West Pike / HS = High school / ST = Studio",
            "The paper copy is marked RECEIVED. HOLD keeps a quote out of the rundown."));
        string accepted = Rows(entry.Incoming);
        string notes = Rows(entry.Received, entry.Removed);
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
                $"Из {edits} сохраните обе строки {tag} в {b}.", $"В {entry.WithdrawalTime} редактор снял цитату.",
                (edits, $"Нужны обе записи с номером {tag}.")));
        Stage("Хронология");
        if (story.Route == 2)
            ExtractEdge(b, 1, true, folder + "/hold.txt", Rows(entry.Removed),
                $"Последнюю строку {b} положите отдельно в {folder}/hold.txt.", "Пометка о снятии найдена.");
        Assemble(a, accepted, b, notes, result,
            $"Соберите {result} из {a} и {b}. Сначала звонок, затем пометки редакции.", "Три отметки по одному делу.");
        if (story.Route == 0)
            CountLines(result, folder + "/count.txt", 3,
                $"Посчитайте строки в {result}. Сохраните число в {folder}/count.txt.", "В выписке все три отметки.");
        Folder("copy");
        Deliver(result, $"copy/{entry.ExtractFile}", accepted + notes,
            $"Скопируйте {result} в copy/{entry.ExtractFile} для выпуска.", "Оригинал сохранён.", true);
        brief = $"Уэст-Пайк, {story.Source.Name.ToLowerInvariant()}. Квитанция {entry.SignedFile}.\n" +
            $"В строках с номером {tag} остались время звонка и решение редактора.";
        conclusion = $"{tag} · звонок в {story.Source.Call}, снято с выпуска в {entry.WithdrawalTime}.";
        if (goals.Count != NightSteps) throw new InvalidOperationException("Неверное число шагов ночной смены.");
    }
}
