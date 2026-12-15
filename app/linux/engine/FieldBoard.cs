using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// A workspace is transient. Search, cursor, selection, edits and clipboard never
// cross a mission boundary and do not touch the user's desktop or clipboard.
internal sealed partial class FieldBoard : FieldSession
{
    private readonly FieldPlan plan;
    private readonly int material;
    private readonly string app;
    private readonly List<FieldPage> recent;
    private readonly Stack<FieldPage> closed = [];
    private readonly Stack<FieldPage> dismissed = [];
    private readonly List<string[]> log = [];
    private readonly bool windows;
    private FieldPage Desk => plan.Desk;
    private bool UsesNotebook => app == "code" && !Desk.Editor;
    private FieldPage Page => recent[0];
    private FieldPage[] Visible => plan.Pages.Where(p => !p.Hidden).ToArray();
    private int Active => Array.IndexOf(Visible, Page);
    private FieldGoal Goal => Finished ? null : plan.Goals[Solved];
    private readonly HashSet<FieldOp> practiced = [];
    private readonly HashSet<string> bookmarks = [];
    private int completed, mistakes;
    private bool failed, manualHint;
    private string feedback = "";
    private int preview = -1;
    private bool previewAlt;
    private int revision;
    private sealed record Clip(FieldPage Page, string[][] Rows, bool Cut, bool Link, string Text,
        int Revision, bool Partial = false, bool FoundInPage = false, bool FoundInFileSearch = false,
        bool FoundInEditor = false, bool SelectedInEditor = false);
    private Clip clip, pending;
    private (FieldPage Page, int Position, int Caret, int Anchor, int RowAnchor)? origin;
    private (FieldPage Page, string[] Row)? discarded;
    protected override int Solved => completed;
    protected override string Outcome => plan.Result;

    internal FieldBoard(FieldEntry entry, bool windows, FieldPlan plan, int material = 0) : base(entry, windows)
    {
        app = entry.App;
        this.windows = windows;
        this.material = material;
        this.plan = plan;
        if (!plan.IsComplete || plan.Goals.Count != Total || Total < 1)
            throw new InvalidOperationException("Не удалось собрать задание.");
        if (windows)
            for (int i = 0; i < plan.Pages.Count; i++)
                if (plan.Pages[i].Files) plan.Pages[i].FileWindow = "explorer-" + i;
        PrepareDraft();
        PrepareChangeDraft();
        PrepareNotebook();
        recent = [.. Visible];
        desktop = new LabScene(windows ? "windows" : "ubuntu", "EN", true)
        {
            GnomeWindows = !windows, Clipboard = ""
        };
        BindWindows();
        SeedHistory();
        foreach (var page in Visible.Reverse()) Remember(page);
        foreach (var g in plan.Goals.Where(g => g.Action == FieldOp.Restore).Reverse()) closed.Push(g.Page);
    }

    private void Notice(string message)
    {
        failed = false;
        feedback = message;
    }

    private void Reject(string reason)
    {
        failed = true;
        feedback = reason;
        mistakes++;
        Errors++;
    }

    private void Accept(Clip transferred = null)
    {
        var g = Goal;
        if (g.Page.Files && g.Action is (FieldOp.Copy or FieldOp.Move) && (pending ?? clip)?.FoundInFileSearch == true)
            Practice?.Used(LiveSkillMap.Search);
        AcceptBrowserFind(g);
        // A tentative selection can be replaced before the paste. Evidence
        // belongs to the accepted transfer, including an earlier notebook paste.
        if (g.Action == FieldOp.Copy && g.Page.Editor && (transferred ?? pending ?? clip) is { } source)
        {
            Practice?.Used(LiveSkillMap.Copy);
            if (source.FoundInEditor) Practice?.Used(LiveSkillMap.Search);
            if (source.SelectedInEditor) Practice?.Used(LiveSkillMap.Select);
        }
        editorFindEvidence.Reset();
        AppendDraft(g);
        log.Add([g.Label, g.Output, "Готово"]);
        if (g.Action == FieldOp.Bookmark) bookmarks.Add(Page.Address);
        practiced.Add(g.Action);
        completed++;
        clip = null;
        if (!Finished && Goal.Action == FieldOp.Back && origin == null)
            throw new InvalidOperationException("Для возврата нужна исходная позиция.");
        pending = null;
        mistakes = 0;
        manualHint = false;
        Notice(g.Output);
        if (Finished) Notice(plan.Result);
    }

    private void Activate(FieldPage next, bool direct = false)
    {
        preview = -1;
        if (next == null || next.Hidden) return;
        if (next == Page) { FocusPage(next); return; }
        if (direct && !Finished && (next == Goal.Page || next == Desk && clip != null))
            Practice?.Used(Host(Page) == Host(next) ? LiveSkillMap.Tabs : LiveSkillMap.Windows);
        SwitchContent(next, focusHost: true);
    }

    private void SwitchContent(FieldPage next, bool focusHost)
    {
        if (next != Page) StopRepeats();
        changeTyping = false;
        if (IssueOpen) Page.Document.Mark(-1, -1);
        SaveBrowserAddress();
        SaveFileAddress();
        EndInput();
        if (IsSite) Host(Page).ChromeMenuSelection = -1;
        if (NotebookActive) notebook.Blur();
        recent.Remove(next);
        recent.Insert(0, next);
        if (focusHost) FocusPage(next);
        else RestoreFileAddress();
        RestoreBrowserAddress();
        Notice("");
    }

    protected override bool Released()
    {
        if (preview < 0 || (previewAlt ? Alt : Ctrl)) return false;
        int choice = preview;
        Activate(recent[choice], true);
        return choice != 0;
    }

    protected override void CancelSwitch()
    {
        preview = -1;
        typePrefix = "";
        desktop.Switcher = false;
        desktop.SwitchTarget = null;
        desktop.SwitchChoices = [];
    }

    private bool CloseDocument(FieldPage page)
    {
        if (page == null || page.Hidden) return false;
        bool transient = temporary.ContainsKey(page);
        if (!transient && recent.Count(p => !temporary.ContainsKey(p)) <= 1)
        {
            Notice("Последнее окно занятия. Esc — пауза");
            return false;
        }
        if (Application(page) == "chrome") return CloseBrowserTab(page, transient);
        if (transient) { RemoveTemporary(page); return true; }
        bool active = Page == page;
        if (page.Files) Visit(page).AddressDraft = null;
        dismissed.Push(page);
        page.Hidden = true;
        recent.Remove(page);
        if (active) EndInput();
        BindWindows();
        if (active) FocusPage(Page);
        Notice("Закрыто: " + page.Title + "  ·  Ctrl+Shift+T — вернуть");
        return true;
    }

    private bool ReopenDocument()
    {
        if (!dismissed.TryPop(out var tab)) return false;
        tab.Hidden = false;
        Activate(tab);
        return true;
    }

    // Navigation history can reopen a closed document. Keep the undo-close
    // order of every other tab.
    private void OpenDocument(FieldPage page)
    {
        if (page.Hidden)
        {
            var others = dismissed.Where(q => q != page).Reverse().ToArray();
            dismissed.Clear();
            foreach (var other in others) dismissed.Push(other);
            page.Hidden = false;
        }
        Activate(page);
    }

    private bool Switch(EditorKey k)
    {
        if (k.Key == "Tab" && k.Ctrl != k.Alt)
        {
            if (k.Alt || Page.Kind == "code")
            {
                PreviewSwitch(k);
            }
            else Cycle(k.Shift);
            return true;
        }
        if (preview >= 0)
        {
            if (k.Key == "Esc") preview = -1;
            return true;
        }
        if (InDesktop && k.Ctrl && k.Alt && !k.Shift && k.Key is ("PageDown" or "PageUp"))
        {
            Cycle(k.Key == "PageUp", fallback: true);
            return true;
        }
        if (k.Control && k.Key is ("PageDown" or "PageUp"))
        {
            Cycle(k.Key == "PageUp");
            return true;
        }
        if (!k.Shift && k.Ctrl != k.Alt && k.Key.Length == 1 && k.Key[0] is >= '1' and <= '9')
        {
            // GNOME Files uses Ctrl+1/2 for view modes. In VS Code Ctrl+number
            // refers to an editor group, never to the nth document in a group.
            if (k.Ctrl != NumberWithControl(Page) && !(IsSite && !windows && k.Alt)) return false;
            var tabs = Hosted(Host(Page));
            int index = k.Key == "9" && k.Ctrl && IsSite ? tabs.Length - 1 : k.Key[0] - '1';
            if (index >= tabs.Length) Notice("Такой вкладки сейчас нет");
            else if (tabs[index] != Page) Activate(tabs[index], true);
            return true;
        }
        return false;
    }

    private bool NumberWithControl(FieldPage page) =>
        page.Browser || page.Kind == "workday" || page.Files && windows;

    private (string Key, int Repeat) TabKey(FieldPage target)
    {
        var tabs = Hosted(Host(target));
        int index = Array.IndexOf(tabs, target);
        bool web = target.Browser || target.Kind == "workday";
        if (index < (web ? 8 : 9)) return ((NumberWithControl(target) ? "Ctrl+" : "Alt+") + (index + 1), 1);
        if (web && index == tabs.Length - 1) return ("Ctrl+9", 1);
        int delta = (index - Array.IndexOf(tabs, Page) + tabs.Length) % tabs.Length;
        return delta > tabs.Length / 2 ? ("Ctrl+PageUp", tabs.Length - delta) : ("Ctrl+PageDown", delta);
    }

    private void Cycle(bool backwards, bool fallback = false)
    {
        // The trainer fallback reaches other windows when the OS intercepts
        // Alt+Tab. It is not evidence of using an application shortcut.
        var tabs = fallback ? Visible : Hosted(Host(Page));
        if (tabs.Length < 2) return;
        Activate(tabs[(Array.IndexOf(tabs, Page) + tabs.Length + (backwards ? -1 : 1)) % tabs.Length], !fallback);
    }

    protected override bool Input(EditorKey k)
    {
        Page.Scroll = null;
        if (!k.Printable.HasValue || field != "" || !Page.Files) typePrefix = "";
        if (k.Key == "F1")
        {
            if (k.Bare && preview < 0)
            {
                string previousHint = Hint();
                manualHint = !manualHint;
                if (manualHint && Hint() is { Length: > 0 } revealed && revealed != previousHint)
                    Practice?.Assisted();
            }
            return false;
        }
        if (fileMenu != "") return MenuKey(k);
        if (FileToolbarKey(k)) return false;
        if (field == "confirm" || (!windows && field is "folder" or "rename"))
        {
            int beforeConfirm = Solved;
            if (k.Key == "Esc") { EndInput(); Notice(""); }
            else Edit(k);
            return Solved != beforeConfirm || k.Printable.HasValue && field is "folder" or "rename";
        }
        if (HandleDesktop(k)) return false;
        if (preview < 0 && k.Ctrl && k.Shift && !k.Alt && k.Key == "T")
        {
            if (IsSite)
            {
                if (RestoreBrowserTab()) return true;
                Notice("Нет закрытых страниц для восстановления");
                return false;
            }
            if (dismissed.Count > 0) return ReopenDocument();
        }
        if (preview < 0 && k.Control && (k.Key == "W" || IsSite && k.Key == "F4")) return CloseDocument(Page);
        int previous = Solved, errors = Errors;
        var before = Page;
        int cursor = Page.Cursor;
        int caret = Page.Editor ? Page.Document.Caret : 0;
        if (Switch(k)) return before != Page;
        if (NotebookActive && field.Length == 0 && !(k.Control && k.Key == "P") &&
            !(Goal.Action == FieldOp.Back && HistoryBack(k)))
        {
            string beforeFeedback = feedback;
            bool handled = notebook.Key(k, InputTime);
            if (handled && errors == Errors && beforeFeedback == feedback && !k.Enter)
                Notice(notebook.Document.Problem);
            return handled && errors == Errors;
        }
        if (field.Length == 0 && ChangeDraftKey(k) is bool changed) return changed;
        Operate(k);
        return errors == Errors && (previous != Solved || before != Page || cursor != Page.Cursor ||
            Page.Editor && caret != Page.Document.Caret ||
            k.Printable.HasValue && field != "" || pending != null || clip != null);
    }

    private void Operate(EditorKey k)
    {
        if (BrowserTools(k) || Page.Files && (InspectKey(k) || SearchListKey(k)) || DirectoryKey(k)) return;
        if (field.Length == 0 && Goal.Action == FieldOp.Back && HistoryBack(k))
        {
            CodeKey(k);
            return;
        }
        if (k.Key == "Esc")
        {
            if (field.Length == 0 && IssueOpen) Page.Document.Mark(-1, -1);
            EndInput();
            Notice("");
            return;
        }
        if (k.Key == "F" && k.Control || k.Control && k.Key == "E" && Page.Files)
        {
            BeginInput("find", Page.Query);
            return;
        }
        if (k.Key == "F3" && !k.Ctrl && !k.Alt) { Find(k.Shift ? -1 : 1); return; }
        if (Page.Editor || app == "code")
        {
            if (k.Key == "P" && k.Control) { BeginInput("quick"); return; }
            if (k.Key == "G" && k.Control && Page.Editor) { BeginInput("line"); return; }
            if (k.Key == "L" && k.Control && Page.Editor)
            {
                EndInput();
                MoveEditor(k);
                Notice("Выделено строк: " + Page.Count);
                return;
            }
        }
        if (k.Control && k.Key == "L" && Page.Files)
        {
            FocusFileAddress();
            return;
        }
        if (UsesNotebook && field is "find" or "quick" && k.Control && k.Key is "C" or "X" or "V")
        {
            Edit(k);
            return;
        }
        if (field == "find" && !IsSite && (k.Control && k.Key is ("C" or "X") || k.Key is "Up" or "Down" or "Tab"))
        {
            if (Page.Query.Length > 0 && Hits(Page.Query).Length == 0)
            {
                Notice("Совпадений нет. Измените запрос или нажмите Esc");
                return;
            }
            EndInput();
            if (Page.Files && Visit(Page).Location != null)
            {
                DirectoryKey(k);
                return;
            }
        }
        if (field.Length > 0)
        {
            Edit(k);
            return;
        }
        if (DraftKey(k)) return;
        if (MoveEditor(k)) { Notice(""); return; }
        if (k.Control && k.Key is "C" or "X") { Copy(k.Key == "X", false); return; }
        if (k.Control && k.Key == "V") { Paste(); return; }
        if (k.Enter && (k.Control || k.Bare) && At(Desk) && !Page.Files && !Page.Editor)
        {
            Commit(k);
            return;
        }
        if (BrowserKey(k) || FilesKey(k) || CodeKey(k)) return;
        if (k.Alt || Page.Detail || Page.Editor) return;
        int delta = k.Key switch
        {
            "Down" => 1, "Up" => -1, "PageUp" => -7, "PageDown" => 7,
            "Tab" => k.Shift ? -1 : 1, "Home" => -Page.Rows.Count, "End" => Page.Rows.Count, _ => 0
        };
        if (delta != 0 && Page.Rows.Count != 0)
        {
            bool extend = k.Shift && k.Key != "Tab";
            if (Page.Files && !extend) ClearFileSearchSelection();
            if (Page.WebSelection is { Row: < 0 }) Page.Seek(k.Key == "End" ? Page.Rows.Count - 1 : 0);
            else Page.Seek(Page.Cursor + delta, extend);
            if (!CurrentBrowserFind || Page.Count != 1) ClearBrowserFind();
            Notice("");
        }
        else if (k.Bare && k.Key == "Space" && Page.Current != null)
        {
            ClearBrowserFind();
            Page.Anchor = Page.Anchor < 0 ? Page.Cursor : -1;
        }
        else if (k.Bare && k.Enter) Notice("F1 — показать действие для этого шага");
    }

    private void Copy(bool cut, bool link, bool siteAction = false)
    {
        if (At(Desk) || Page.Current == null || cut && !Page.Files)
        {
            Notice("Скопируйте данные из вкладки с источником");
            return;
        }
        if (!link && !siteAction && DocumentFor(Page) is { } website)
        {
            // Esc closes Chrome's Find bar but leaves the matched text selected.
            // Copy includes its original case, never the rest of the record.
            if (Page.WebSelection != null)
            {
                string selected = website.SelectedText(Page.WebSelection);
                if (selected.Length > 0) clip = new(Page.Source, [[selected]], false, false, selected, revision, Partial: true);
                Notice("Скопирован фрагмент");
                return;
            }
            if (Page.Detail)
            {
                Notice("Для всей строки выберите «Скопировать запись»");
                return;
            }
        }
        var rows = Page.Selected.Select(i => Page.Rows[i]).ToArray();
        if (rows.Length == 0) { Notice("Сначала выберите файл"); return; }
        if (link && !Page.Detail)
        {
            Notice("Это адрес списка. Откройте запись клавишей Enter");
            return;
        }
        string str = link ? Page.Address :
            string.Join("\n", rows.Select(r => Page.Files ? r[0] : string.Join(" · ", r)));
        bool partial = false, foundInEditor = false, selectedInEditor = false;
        if (Page.Editor && (Page.Anchor >= 0 || TracksEditorSearch))
        {
            var document = Page.Document;
            if (Page.Anchor >= 0)
            {
                string selected = document.Selected;
                partial = selected != str && selected != str + "\n";
                if (partial) str = selected;
            }
            selectedInEditor = !partial && document.Anchor != document.Caret;
            if (TracksEditorSearch && !partial)
            {
                int start = selectedInEditor ? Math.Min(document.Anchor, document.Caret) : Page.Offset(Page.Cursor);
                int end = selectedInEditor ? Math.Max(document.Anchor, document.Caret) : start + str.Length;
                foundInEditor = editorFindEvidence.Copied(document, start, end);
            }
        }
        bool foundInPage = CurrentBrowserFind && rows is [var row] && row == browserFind.Row;
        clip = new(Page.Source, rows, cut, link, str, revision, partial, foundInPage,
            Page.Files && FoundInFileSearch(rows), foundInEditor, selectedInEditor);
        if (Practice != null && Correct(clip))
        {
            if (link) Practice.Used(LiveSkillMap.Address);
            else if (Page.Files && rows.Length > 1) Practice.Used(LiveSkillMap.Group);
            else if (!Page.Files && !Page.Editor && !siteAction)
            {
                Practice.Used(LiveSkillMap.Copy);
                if (Page.Anchor >= 0) Practice.Used(LiveSkillMap.Select);
            }
        }
        if (UsesNotebook && Page.Editor)
        {
            string selected = Page.Document.Selected;
            bool linewise = selected.Length == 0;
            if (linewise)
            {
                string text = Page.Document.Text;
                int caret = Page.Document.Caret;
                selected = text[LabScene.LineStart(text, caret)..Math.Min(text.Length, LabScene.LineEnd(text, caret) + 1)];
                if (!selected.EndsWith('\n')) selected += "\n";
            }
            notebookClipboard.WriteText(selected, clip, linewise);
        }
        if (partial) { Notice("Скопирован фрагмент · " + str.Length + " зн."); return; }
        string summary = rows.Length == 1 ? rows[0][0].Trim() :
            Page.Files ? $"файлов в группе — {rows.Length}" : $"строк в блоке — {rows.Length}";
        Notice(link ? "Ссылка скопирована" : (cut ? "К перемещению: " : "Скопировано: ") + summary);
    }

    private bool Correct(Clip c)
    {
        var g = Goal;
        return g.Action is FieldOp.Copy or FieldOp.Move or FieldOp.Link or FieldOp.ReviseLink &&
            c != null && !c.Partial && c.Revision == revision && c.Page == g.Page &&
            c.Cut == (g.Action == FieldOp.Move) && c.Link == (g.Action is FieldOp.Link or FieldOp.ReviseLink) &&
            c.Rows.Length == g.Count && g.Index >= 0 &&
            (g.Batch != null ? g.Batch.All(c.Rows.Contains) : c.Rows.SequenceEqual(g.Page.StoredRows.Skip(g.Index).Take(g.Count)));
    }

    private string Explain(Clip c)
    {
        if (c.Page != Goal.Page) return "Другой источник. Откройте «" + Goal.Page.Title + "»";
        if (c.Partial && c.Page.Browser)
            return Goal.Action is FieldOp.Link or FieldOp.ReviseLink ? "Вставьте адрес страницы записи" :
                "Нужна вся строка. Откройте запись и выберите «Скопировать запись»";
        if (c.Partial) return "Скопирован фрагмент строки. Выделите строку целиком через Ctrl+L";
        if (c.Revision != revision) return "Данные изменились. Скопируйте их снова";
        if (Goal.Action is FieldOp.Link or FieldOp.ReviseLink && !c.Link) return "Нужна ссылка на запись из адресной строки";
        if (c.Cut != (Goal.Action == FieldOp.Move)) return c.Cut
            ? "Оригинал должен остаться на месте. Скопируйте его" : "Файл нужно переместить. Используйте вырезание";
        if (c.Rows.Length != Goal.Count) return $"Выбрано строк: {c.Rows.Length}. Нужно: {Goal.Count}";
        if (c.Rows[0] != Goal.Row && Goal.Problem.Length > 0) return Goal.Problem;
        return "Выбрана другая запись. Сверьте её с заданием";
    }

    private void Paste()
    {
        if (!At(Desk)) { Notice("Откройте «" + Desk.Title + "», чтобы вставить"); return; }
        if (Goal.Action is not (FieldOp.Copy or FieldOp.Move or FieldOp.Link))
        {
            Notice("Вставка здесь не нужна. F1 — подсказка");
            return;
        }
        if (clip == null) { Notice("Буфер пуст. Сначала скопируйте данные"); return; }
        if (Desk.Files) { PasteFiles(); return; }
        if (Desk.Editor) { PasteLines(); return; }
        pending = clip;
        Notice(clip.Partial ? "Вставлен фрагмент строки" :
            clip.Rows[0][0].Trim() + (clip.Rows.Length > 1 ? $"  ·  строк: {clip.Rows.Length}" : ""));
    }

    private void Commit(EditorKey k)
    {
        bool needsCtrl = Goal.Action == FieldOp.Send;
        if (needsCtrl && !k.Control)
        {
            Notice("Ctrl+Enter — отправить");
            return;
        }
        if (Goal.Action is FieldOp.Send or FieldOp.Run)
        {
            Accept();
            return;
        }
        if (pending == null) { Notice("Здесь ещё нет данных. F1 — подсказка"); return; }
        if (Correct(pending)) Accept();
        else
        {
            Reject(Explain(pending));
            if (clip == pending) clip = null;
            pending = null;
        }
    }
}
