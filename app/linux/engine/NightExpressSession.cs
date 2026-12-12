using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class NightExpressSession : EditorSession
{
    internal const string Id = "night-express";
    private const int Total = ExpressNotebook.Total;
    private static readonly EditorLesson Mission = new(Id, "Ночной экспресс",
        "КОНТУР запретил альбом Ники. Отправьте последнюю копию ночным поездом.", "Ctrl+F · Ctrl+L · Ctrl+Tab · Ctrl+Enter", Total);
    internal static object Catalog(StudioProfile profile) => new
    {
        Mission.Id, Mission.Title, Mission.Description, Mission.Shortcuts, icon = LiveBadges.For(Id), available = true, total = Total,
        best = SelectionTraining.Record(Mission.Best(profile), Total)
    };

    private readonly ExpressNotebook book;
    private readonly ExpressFreight freight;
    private readonly AssemblyDocument[] files;
    private readonly ExpressFind[] searches;
    private readonly HashSet<string> held = [];
    private readonly List<int> recent = [0, 1, 2, 3];
    private readonly HashSet<string> learned = [];
    private int Active => recent[0];
    private AssemblyDocument Document => files[Active];
    private ExpressFind Find => searches[Active];
    private int Solved => book.Solved;
    internal override bool Paused => paused;
    internal override int PreviewIndex => Solved;
    internal override bool Finished => Solved == Total;
    private int preview = -1;
    private string clipboard = "", feedback = "";
    private int source = -1, errors, taskErrors;
    private bool paused, manualHint, newRecord;
    private long elapsed;
    private long? runningSince;
    private long Time(long now) => elapsed + (runningSince.HasValue ? Math.Max(0, now - runningSince.Value) : 0);

    internal NightExpressSession(ExpressFreight data)
    {
        freight = data;
        files = data.Documents();
        searches = files.Select(file => new ExpressFind(file)).ToArray();
        book = new(data);
    }

    private void Freeze(long now)
    {
        elapsed = Time(now);
        runningSince = null;
        held.Clear();
        preview = -1;
    }

    internal override void Pause(long now)
    {
        if (paused || Finished) return;
        paused = true;
        Freeze(now);
    }

    internal override void Resume(long now)
    {
        if (!paused) return;
        paused = false;
        if (Solved > 0) runningSince = now;
    }

    private bool Ctrl => held.Contains("LCtrl") || held.Contains("RCtrl");

    internal override void Key(string key, bool pressed, bool repeat, long now, string character = null)
    {
        if (paused || Finished || string.IsNullOrEmpty(key)) return;
        if (!pressed)
        {
            if (held.Remove(key) && preview >= 0 && !Ctrl) Activate(recent[preview]);
            return;
        }
        if (repeat && !held.Contains(key)) return;
        bool fresh = held.Add(key);
        if (KeyChord.IsModifier(key) || held.Contains("LSuper") || held.Contains("RSuper") ||
            key is "NumLock" or "CapsLock" or "ScrollLock") return;
        var k = new EditorKey(key, Ctrl, held.Contains("LShift") || held.Contains("RShift"),
            held.Contains("LAlt") || held.Contains("RAlt"), character);
        if (!fresh && (!k.Motion && key is not ("Backspace" or "Delete") || k.Alt)) return;
        feedback = "";
        if (k.Ctrl && !k.Alt && key == "Tab")
        {
            preview = (Math.Max(0, preview) + files.Length + (k.Shift ? -1 : 1)) % files.Length;
            return;
        }
        if (preview >= 0)
        {
            if (key == "Esc") preview = -1;
            return;
        }
        if (k.Bare && key == "F1") { manualHint = !manualHint; return; }
        if (k.Alt && !k.Ctrl && !k.Shift && key.Length == 1 && key[0] is >= '1' and <= '4')
            Activate(key[0] - '1');
        else if (k.Control && key is "PageDown" or "PageUp")
            Activate((Active + files.Length + (key == "PageDown" ? 1 : -1)) % files.Length);
        else if (Active == 0) NotebookKey(k, now);
        else FileKey(k);
    }

    private void Activate(int next)
    {
        preview = -1;
        if (next == Active) return;
        if (next == Solved) learned.Add("open");
        if (next == 0 && source == Solved) learned.Add("return");
        held.RemoveWhere(EditorKey.IsMotion);
        recent.Remove(next);
        recent.Insert(0, next);
    }

    private void FileKey(EditorKey key)
    {
        if (key.Key == "Esc") Find.Close();
        else if (key.Control && key.Key == "F")
        {
            Find.Open();
            learned.Add("find");
        }
        else if (key.Control && key.Key == "L")
        {
            Find.Blur();
            Document.SelectLine();
            learned.Add("line");
        }
        else if (key.Control && key.Key == "C")
        {
            if (Document.Selected.Length == 0) Document.SelectLine();
            string selected = Document.Selected.TrimEnd('\n');
            if (selected.Length > 240 || selected.Count(c => c == '\n') > 5)
            {
                feedback = "Скопируйте только строки для этого заказа";
                return;
            }
            clipboard = selected;
            source = Active;
            learned.Add("copy");
            feedback = recent[1] == 0 ? "Скопировано  ·  Ctrl+Tab — к блокноту" : "Скопировано  ·  Alt+1 — к блокноту";
        }
        else if ((key.Key == "F3" || key.Enter && Find.Focused) && !key.Ctrl && !key.Alt)
        {
            Find.Next(key.Shift);
            if (Find.Count > 1) learned.Add("next");
        }
        else if (Find.Focused) Find.Edit(key);
        else if (key.Motion && !key.Alt) Document.Move(key.Key, key.Ctrl, key.Shift);
    }

    private void NotebookKey(EditorKey key, long now)
    {
        if (key.Bare && key.Key is "Up" or "Down" or "J" or "K")
            book.Move(key.Key is "Up" or "K" ? -1 : 1);
        else if (key.Control && key.Key == "V")
        {
            if (Solved == 0) feedback = "Сначала запустите первую ячейку";
            else if (clipboard.Length == 0) feedback = "Сначала скопируйте строку из CSV";
            else
            {
                book.Paste(clipboard);
                learned.Add("paste");
            }
        }
        else if (key.Control && key.Enter)
        {
            if (book.Selected != Solved)
            {
                feedback = book.Selected < Solved ? "Эта ячейка уже выполнена" : "Сначала выполните предыдущую ячейку";
                return;
            }
            if (!book.Run())
            {
                taskErrors++;
                errors++;
                return;
            }
            runningSince ??= now;
            taskErrors = 0;
            manualHint = false;
            if (Finished) Freeze(now);
        }
    }

    private string Hint()
    {
        if (Finished || paused || preview >= 0) return "";
        string Teach(string skill, string text) => manualHint || taskErrors >= 3 || !learned.Contains(skill) ? text : "";
        if (Active == 0 && (Solved == 0 || book.Pending) && book.Selected != Solved)
            return book.Selected < Solved ? "↓ — к ячейке с заданием" : "↑ — к ячейке с заданием";
        if (Active == 0 && (Solved == 0 || book.Pending))
            return "Ctrl+Enter — выполнить ячейку";
        if (Solved == 0) return "Alt+1 — открыть блокнот";
        if (Active == 0 && source == Solved && !book.HasRejected(clipboard))
            return Teach("paste", "Ctrl+V — вставить в следующую ячейку");
        if (Active != Solved)
            return Teach("open", $"Alt+{Solved + 1} — открыть {files[Solved].Name}");
        string selected = Document.Selected.TrimEnd('\n');
        if (source == Solved && clipboard == selected && !book.HasRejected(clipboard))
            return Teach("return", recent[1] == 0 ? "Ctrl+Tab — к блокноту" : "Alt+1 — к блокноту");
        if (Find.Focused && Find.Count == 0)
            return Find.Query.Length == 0 ? $"Введите {book.Target}" : $"Нет совпадений  ·  Проверьте запрос {book.Target}";
        if (Solved == 3 && Find.Count > 1 && book.HasRejected(selected))
            return "F3 — следующее совпадение";
        if (Document.Selected.Contains(','))
        {
            if (Solved == 2 && Document.Selected.Count(c => c == '\n') < 3)
                return "Shift+↓ — добавить строку склада";
            return Teach("copy", "Ctrl+C — скопировать");
        }
        if (Find.Count > 0)
        {
            if (Solved == 3 && Find.Count == 2 && !learned.Contains("next"))
                return "F3 — сравнить рейсы  ·  Ctrl+L — выделить строку";
            return Teach("line", "Ctrl+L — выделить строку");
        }
        return Teach("find", $"Ctrl+F — найти {book.Target}");
    }

    internal override void Save(ProfileStore store, ref StudioProfile profile)
    {
        if (!Finished || Saved) return;
        var attempt = new SelectionRecord { Correct = Total, Errors = errors, Seconds = elapsed / 1000d };
        bool improved = false;
        var updated = store.Update(current => improved = Mission.Submit(current, attempt));
        SaveError = store.Error;
        if (SaveError != null) return;
        profile = updated;
        newRecord = improved;
        Saved = true;
    }

    internal override object State(long now) => new
    {
        session, lessonId = Id, Mission.Title, active = Active, files = files.Select(file => file.View),
        solved = Solved, total = Total, errors, taskErrors, seconds = Time(now) / 1000d,
        waitingForInput = Solved == 0, paused, finished = Finished, clipboard, feedback,
        hint = Hint(), wrong = book.Failed, notebook = book.View, find = Find.View,
        switcher = preview < 0 ? null : new { order = recent, selected = recent[preview] },
        report = !Finished ? null : new
        {
            accuracy = 100d * Total / (Total + errors), errors, seconds = elapsed / 1000d,
            newRecord, Saved, saveError = SaveError ?? ""
        }
    };
}
