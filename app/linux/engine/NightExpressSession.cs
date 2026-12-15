using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class NightExpressSession : EditorSession
{
    internal const string Id = "night-express";
    private const int Total = ExpressNotebook.Total;
    private static readonly EditorLesson Mission = new(Id, "Ночной экспресс",
        "Находите и переносите строки из таблиц в блокнот. Оформите две партии посылок на поезда, где хватает мест.", "Ctrl+F · Ctrl+L · Ctrl+Tab · Ctrl+Enter", Total);
    internal static EditorLesson Card => Mission;
    internal static object Catalog(StudioProfile profile) => new
    {
        Mission.Id, Mission.Title, Mission.Description, Mission.Shortcuts, skill = LiveCue.EditorSkill(Id), icon = LiveBadges.For(Id), available = true, total = Total,
        best = SelectionTraining.Record(Mission.Best(profile), Total)
    };

    private readonly ExpressNotebook book;
    private readonly AssemblyDocument[] files;
    private readonly ExpressFind[] searches;
    private readonly HashSet<string> held = [];
    private readonly List<int> recent = [0, 1, 2, 3];
    private int Active => recent[0];
    private AssemblyDocument Document => files[Active];
    private ExpressFind Find => searches[Active];
    private int Solved => book.Solved;
    internal override bool Paused => paused;
    internal override int PreviewIndex => Solved;
    internal override bool Finished => Solved == Total;
    internal override LiveSample Sample => new(Solved, errors, Solved > 0, runningSince.HasValue,
        "Обе партии отправлены");
    private int preview = -1;
    private readonly NotebookClipboard clipboard = new();
    private string feedback = "";
    private int errors, taskErrors;
    private long interactionTime;
    private bool paused, newRecord;
    private bool? manualHint;
    private bool ShowHint => manualHint ?? (taskErrors >= 2);
    private long elapsed;
    private long? runningSince;
    private long Time(long now) => elapsed + (runningSince.HasValue ? Math.Max(0, now - runningSince.Value) : 0);

    internal NightExpressSession(ExpressFreight data)
    {
        files = data.Documents();
        searches = files.Select(file => new ExpressFind(file)).ToArray();
        book = new(data, clipboard, NotebookGrade);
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
        bool typed = Active == 0 && book.Editor.Editing && !k.Ctrl && !k.Alt &&
            (k.Printable.HasValue || !string.IsNullOrEmpty(k.Character) || k.Bare && k.Enter);
        if (!fresh && (!typed && !k.Motion && key is not ("Backspace" or "Delete") || k.Alt)) return;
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
        if (key == "F1")
        {
            if (k.Bare)
            {
                manualHint = !ShowHint;
                if (manualHint == true && Hint().Length > 0) Practice?.Assisted();
            }
            return;
        }
        if (k.Alt && !k.Ctrl && !k.Shift && key.Length == 1 && key[0] is >= '1' and <= '4')
            Activate(key[0] - '1');
        else if (k.Control && key is "PageDown" or "PageUp")
            Activate((Active + files.Length + (key == "PageDown" ? 1 : -1)) % files.Length);
        else if (Active == 0) { interactionTime = now; book.Editor.Key(k, now); }
        else FileKey(k);
    }

    private void Activate(int next)
    {
        preview = -1;
        if (next == Active) return;
        if (next == book.Source || next == 0 && clipboard.Text.Length > 0) Practice?.Used(LiveSkillMap.Tabs);
        held.RemoveWhere(EditorKey.IsMotion);
        if (Active == 0) book.Editor.Blur();
        recent.Remove(next);
        recent.Insert(0, next);
        if (Active != 0) Find.Blur();
    }

    private void FileKey(EditorKey key)
    {
        if (key.Key == "Esc") Find.Close();
        else if (key.Control && key.Key == "F") Find.Open();
        else if ((key.Key == "F3" || key.Enter && Find.Focused) && !key.Ctrl && !key.Alt)
            Find.Next(key.Shift);
        else if (Find.Focused) Find.Edit(key, clipboard);
        else if (key.Control && key.Key == "L")
        {
            bool keepsMatch = Find.Evidence.Follows(Document);
            Document.SelectLine();
            Find.Evidence.SelectionChanged(Document, keepsMatch);
        }
        else if (key.Control && key.Key == "C")
        {
            int start = Math.Min(Document.Anchor, Document.Caret), end = Math.Max(Document.Anchor, Document.Caret);
            bool linewise = start == end;
            if (linewise)
            {
                start = LabScene.LineStart(Document.Text, start);
                end = Math.Min(Document.Text.Length, LabScene.LineEnd(Document.Text, end) + 1);
            }
            string text = Document.Text[start..end];
            if (linewise && !text.EndsWith('\n')) text += "\n";
            var source = new ExpressCopy(Active, !linewise, Find.Evidence.Copied(Document, start, end));
            clipboard.WriteText(text, source, linewise);
            feedback = "Данные скопированы";
        }
        else if (key.Motion && !key.Alt)
        {
            bool adjustsLine = key.Bare && key.Key is "Left" or "Right" or "Home" or "End";
            bool keepsMatch = (key.Shift || adjustsLine) && Find.Evidence.Follows(Document);
            Document.Move(key.Key, key.Ctrl, key.Shift);
            Find.Evidence.SelectionChanged(Document, keepsMatch, adjustsLine);
        }
    }

    internal bool NotebookPointer(string action, int cell, int offset, int anchor, string id, long now)
    {
        if (paused || Finished || preview >= 0 || Active != 0) return false;
        interactionTime = now;
        feedback = "";
        return book.Editor.Pointer(action, cell, offset, anchor, id, held.Contains("LShift") || held.Contains("RShift"));
    }

    private void NotebookGrade(bool accepted, ExpressCopy source)
    {
        if (!accepted)
        {
            taskErrors++;
            if (taskErrors == 2) manualHint = null;
            errors++;
            return;
        }
        if (source != null)
        {
            Practice?.Used(LiveSkillMap.Copy);
            if (source.Selected) Practice?.Used(LiveSkillMap.Select);
            if (source.Found) Practice?.Used(LiveSkillMap.Search);
        }
        foreach (var search in searches) search.Evidence.Reset();
        Practice?.Used(LiveSkillMap.Execute);
        runningSince ??= interactionTime;
        taskErrors = 0;
        manualHint = null;
        if (Finished) Freeze(interactionTime);
    }

    private bool ClipboardReady => clipboard.Origin is ExpressCopy source && source.File == book.Source &&
        book.AcceptsClipboardRows(clipboard.Text) && !book.HasRejected(clipboard.Text);

    private string Task()
    {
        if (Finished) return "Обе партии в пути";
        if (book.NeedsTemplate && Active == 0) return "Восстановите шаблон ячейки";
        if (Solved == 0) return "Выполните первую ячейку, чтобы получить заказ";
        if (book.Prerequisite >= 0) return "После перезапуска выполните предыдущие ячейки";
        if (book.Pending) return "Проверьте данные в ячейке блокнота";
        string transfer = Active == 0 ? "Вставьте данные в ячейку" : "Перенесите данные в блокнот";
        return ClipboardReady ? transfer : book.Source switch
        {
            1 => $"Найдите заказ №{book.Target}",
            2 => $"Соберите всю партию из ячейки {book.Target}",
            3 => $"Выберите поезд до станции {book.Target} · нужно {book.Capacity}",
            _ => ""
        };
    }

    private string CurrentRow()
    {
        string text = Document.Text;
        int offset = Math.Min(Document.Caret, Document.Anchor);
        int start = offset == 0 ? 0 : text.LastIndexOf('\n', offset - 1) + 1;
        int end = text.IndexOf('\n', offset);
        return text[start..(end < 0 ? text.Length : end)];
    }

    private string Hint()
    {
        if (!ShowHint || Finished || paused || preview >= 0) return "";
        if (Solved == 0 || book.Pending || book.Prerequisite >= 0 || Active == 0 && (book.NeedsTemplate || ClipboardReady))
        {
            if (Active != 0) return "Alt+1 — открыть блокнот";
            int target = book.Prerequisite >= 0 ? book.Editor.IndexOf("dispatch-" + book.Prerequisite) : book.CurrentCell;
            if (book.Editor.TargetHint(target) is { Length: > 0 } hint) return hint;
            if (book.NeedsTemplate && book.Prerequisite < 0)
                return book.Editor.Document.CanUndo ? "Ctrl+Z — вернуть шаблон" : "Esc — начать заново из паузы";
            if (Solved == 0 || book.Pending || book.Prerequisite >= 0) return "Ctrl+Enter — выполнить ячейку";
            return book.PasteHint();
        }
        if (Active != book.Source) return $"Alt+{book.Source + 1} — открыть {files[book.Source].Name}";

        string selected = Document.Selected.TrimEnd('\n');
        string row = CurrentRow();
        if (ClipboardReady && clipboard.Text.TrimEnd('\n') == (selected.Length > 0 ? selected : row))
            return recent[1] == 0 ? "Ctrl+Tab — к блокноту" : "Alt+1 — к блокноту";
        if (Find.Focused && Find.Count == 0)
            return Find.Query.Length == 0 ? $"Введите {book.Target}" : $"Нет совпадений  ·  Проверьте запрос {book.Target}";
        string[] fields = row.Split(',');
        bool rightRow = fields.Length > 1 && (book.Source == 3 ? fields[1] : fields[0]) == book.Target;
        if (book.Source == 3 && Find.Count > 1 && book.LacksRoom(row))
            return "F3 — проверить следующий поезд";
        if (Find.Focused) return rightRow ? "Esc — закрыть поиск и вернуться к строке" : $"Ctrl+A — заменить запрос на {book.Target}";
        if (!rightRow) return $"Ctrl+F — найти {book.Target}";
        if (selected != row && !selected.StartsWith(row + "\n", StringComparison.Ordinal))
            return "Ctrl+L — выделить строку";
        if (book.Source == 2 && selected.Count(c => c == '\n') + 1 < book.CargoLines)
            return "Shift+↓ — добавить строку склада";
        return "Ctrl+C — скопировать";
    }

    internal override void Save(ProfileStore store, ref StudioProfile profile)
    {
        if (!Finished || Saved) return;
        var attempt = new SelectionRecord { Correct = Total, Errors = errors, Seconds = elapsed / 1000d };
        bool improved = false;
        var updated = WriteResult(store, current => improved = Mission.Submit(current, attempt));
        SaveError = store.Error;
        if (SaveError != null) return;
        profile = updated;
        newRecord = improved;
        Saved = true;
    }

    private LiveCue Cue()
    {
        // A projected final frame is still a notebook, never a new order.
        int phase = Solved < 4 ? 1 : Solved < 6 ? 2 : 3;
        string label = phase switch
        {
            1 => "Первая партия", 2 => "Вторая партия",
            _ => Finished ? "Обе партии в пути" : "Поезд для второй партии"
        };
        int target = book.Pending || ClipboardReady ? 0 : book.Source;
        return LiveCue.For(Id, phase, 3, label, Finished ? "" : files[target].Name, LiveCue.EditorSkill(Id));
    }

    internal override object State(long now) => NotebookFrame(now, false);
    internal object NotebookFrame(long now, bool previewOnly) => new
    {
        session, practice = Practice?.View(this, now), lessonId = Id, Mission.Title, cue = Cue(), active = Active, files = files.Select(file => file.View),
        solved = Solved, total = Total, errors, taskErrors, seconds = Time(now) / 1000d,
        waitingForInput = Solved == 0, paused = paused && Practice?.Done != true, finished = !previewOnly && (Finished || Practice?.Done == true),
        clipboard = clipboard.Text, feedback = Active == 0 && feedback.Length == 0 ? book.Editor.Document.Problem : feedback, consumesEscape = preview >= 0 || (Active == 0 ? book.Editor.ConsumesEscape : Find.View != null),
        editorFocus = Active == 0 ? book.Editor.Editing ? "notebook-editor" : "notebook-container" : Find.Focused ? "find" : "editor",
        task = Task(), hint = Hint(), wrong = book.Failed, notebook = book.View, find = Find.View,
        switcher = preview < 0 ? null : new { order = recent, selected = recent[preview] },
        report = previewOnly || !Finished ? null : new
        {
            accuracy = SelectionTraining.Accuracy(Total, errors), errors, seconds = elapsed / 1000d,
            newRecord, Saved, saveError = SaveError ?? ""
        }
    };
}
