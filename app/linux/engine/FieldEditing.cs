using System;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class FieldBoard
{
    private bool HistoryBack(EditorKey key) => key.Alt && !key.Shift &&
        (windows ? !key.Ctrl && key.Key == "Left" : key.Ctrl && key.Key == "-");

    // Go to Definition acts on the symbol at the caret. Merely visiting the
    // requested line (or putting the caret on the assignment) is insufficient.
    private bool OnCallee()
    {
        if (!AtTarget()) return false;
        int column = Page.Current[0].IndexOf(Goal.Value + "(", StringComparison.Ordinal);
        if (column < 0) return false;
        int start = Page.Offset(Page.Cursor) + column;
        int end = start + Goal.Value.Length;
        var doc = Page.Document;
        return doc.Caret >= start && doc.Caret <= end && doc.Anchor >= start && doc.Anchor <= end;
    }

    private bool CodeKey(EditorKey k)
    {
        if (!Page.Editor && Goal.Action != FieldOp.Back) return false;
        var g = Goal;
        if (k.Bare && k.Key == "F12")
        {
            if (g.Action != FieldOp.Definition) Notice("На этой строке переход к определению не нужен");
            else if (!OnCallee()) Reject("Поставьте курсор на имя «" + g.Value + "» в " + g.Page.Title);
            else
            {
                var target = plan.Pages.First(p => p.Editor && p.Rows.Any(r => r[0].StartsWith("def " + g.Value + "(")));
                origin = (Page, Page.Cursor, Page.Document.Caret, Page.Document.Anchor, Page.Anchor);
                OpenDocument(target);
                Page.Seek(Page.Rows.FindIndex(r => r[0].StartsWith("def " + g.Value + "(")));
                Page.Document.Place(Page.Offset(Page.Cursor) + "def ".Length);
                Accept();
            }
            return true;
        }
        if (HistoryBack(k))
        {
            if (g.Action == FieldOp.Back && origin.HasValue)
            {
                var where = origin.Value;
                OpenDocument(where.Page);
                Page.Seek(where.Position);
                Page.Anchor = where.RowAnchor;
                Page.Document.Place(where.Anchor);
                Page.Document.Place(where.Caret, true);
                origin = null;
                Accept();
            }
            else Notice("Нет предыдущего перехода");
            return true;
        }
        if (k.Control && k.Key == "Z") { UndoEdit(); return true; }
        if (k.Control && k.Key == "S")
        {
            if (g.Action == FieldOp.Save && Page == g.Page && Page.Dirty)
            {
                Page.Dirty = false;
                Accept();
            }
            else Notice(Page.Dirty ? "Завершите правку перед сохранением" : "Нет изменений для сохранения");
            return true;
        }
        if (k.Alt && !k.Ctrl && !k.Shift && k.Key is "Up" or "Down")
        {
            MoveLine(k.Key == "Up");
            return true;
        }
        if (!k.Ctrl && !k.Alt && k.Key == "F8")
        {
            VisitIssue(k.Shift);
            return true;
        }
        if (g.Action == FieldOp.InsertMark && k.Printable.HasValue)
        {
            FillGap(k.Printable.Value);
            return true;
        }
        bool delete = k.Ctrl && k.Shift && !k.Alt && k.Key == "K";
        bool toggle = k.Control && k.Key == "/";
        if (!delete && !toggle) return false;
        if (delete && g.Action != FieldOp.DeleteLine || toggle && g.Action is not (FieldOp.Comment or FieldOp.Uncomment))
        {
            Notice("Эта правка здесь не нужна");
            return true;
        }
        if (!AtTarget())
        {
            Reject(g.Problem != "" ? g.Problem : "Проверьте файл, строку и размер выделения");
            return true;
        }
        BeginEdit();
        int start = Page.First;
        if (delete) Page.Rows.RemoveRange(start, g.Count);
        else
        {
            for (int i = start; i < start + g.Count; i++)
            {
                string line = Page.Rows[i][0];
                int column = line.Length - line.TrimStart().Length;
                Page.Rows[i][0] = g.Action == FieldOp.Comment ? line.Insert(column, "# ") :
                    line.Remove(column, line[column..].StartsWith("# ") ? 2 : 1);
            }
        }
        Page.Seek(start);
        CommitEdit();
        return true;
    }

    private (string Key, int Repeat) DirectWindowKey(int index)
    {
        int delta = (index - Active + Visible.Length) % Visible.Length;
        return delta > Visible.Length / 2 ? ("Ctrl+Alt+PageUp", Visible.Length - delta) : ("Ctrl+Alt+PageDown", delta);
    }

    private string windowFallback = "";
    protected override string WindowFallback => windowFallback;
    private string Hint()
    {
        windowFallback = "";
        if (Finished) return "Enter — ещё раз  ·  Esc — в каталог";
        if (Practice?.Recall == true && !manualHint && mistakes < 2) return "";
        if (fileMenu == "properties") return "Esc — закрыть свойства";
        if (ContextOpen) return "↑ и ↓ — выбрать  ·  Enter — выполнить  ·  Esc — закрыть меню";
        if (fileControl != FileControl.List && FileToolbarHint() is { Length: > 0 } hint) return hint;
        if (fileMenu == SortMenu && Goal.FileOrder is { } menuOrder && At(Goal.Page))
            return $"↑ и ↓ — выберите «{SortOption(menuOrder).Label}»  ·  Enter — применить";
        if (fileMenu != "") return windows ? "← → — вкладки  ·  ↑ ↓ — команды  ·  Esc — закрыть" :
            "↑ и ↓ — выбрать  ·  Enter — открыть  ·  Esc — закрыть меню";
        if (Page.Files && Visit(Page).Location != null && field.Length == 0) return "Esc — вернуться к заданию";
        if (preview >= 0) return previewAlt ? "Отпустите Alt, чтобы перейти" : "Отпустите Ctrl, чтобы перейти";
        if (field == "confirm") return cancelSelected ? "Enter — отменить  ·  Tab — другая кнопка" :
            "Enter — подтвердить  ·  Esc — отменить";
        if (Page.Files && field is ("find" or "results") && Goal.FileOrder is { } fileOrder && At(Goal.Page))
            return $"Esc — закройте поиск и сравните {FileComparison(fileOrder)}";
        if (field == "find" && Page.Files) return "↓ — к результатам  ·  Esc — закрыть поиск";
        if (field == "results") return "↑ и ↓ — выбрать  ·  Tab — к поиску  ·  Esc — закрыть поиск";
        if (field == "find")
        {
            if (TracksEditorSearch)
            {
                var document = Page.Document;
                if (!EditorMatches(document, Page.Query).Any(offset => document.Text.AsSpan(0, offset).Count('\n') == Goal.Index))
                    return $"Введите «{Goal.EditorSearch}»";
                return Page.Cursor == Goal.Index ? "Esc — закрыть поиск" : "F3 — следующее совпадение";
            }
            if (DocumentFor(Page) is { } website) return BrowserFindHint(website);
            return "F3 — следующее совпадение  ·  Esc — закрыть поиск";
        }
        if (field == "address" && Goal.Action == FieldOp.VerifyLink)
            return VerifyAddressHint();
        bool copyingAddress = field == "address" && Page.Detail && Goal.Action is (FieldOp.Link or FieldOp.ReviseLink);
        if (field == "tabs" && Goal.Action == FieldOp.FindTab)
            return "Введите " + Goal.Value + " и нажмите Enter";
        if (OnHistory && field is ("" or "history"))
            return Goal.Action == FieldOp.InHistory ? VisitHint(Goal) : "Ctrl+W — закрыть историю";
        if (field == "quick") return "Введите имя файла " + Goal.Page.Title;
        if (field != "" && !copyingAddress) return "Enter — подтвердить  ·  Esc — отменить";
        var g = Goal;
        string SwitchTo(FieldPage tab)
        {
            if (tab.Files)
            {
                tab = recent.FirstOrDefault(q => q.Files && Visit(q).Location == null && q.Source == tab) ?? tab;
                if (tab == Page && !temporary.ContainsKey(Page)) return "Esc — вернуться к заданию";
            }
            if (tab.Browser || tab.Kind == "workday")
            {
                var open = recent.FirstOrDefault(q => q.Source == tab);
                if (open != null) tab = open;
                else if (tab == Page) return "Alt+← — вернуться к «" + tab.Title + "»";
            }
            var host = Host(tab);
            if (InDesktop && host != Host(Page))
            {
                var windowOrder = recent.Select(Host).Distinct().ToList();
                int index = windowOrder.IndexOf(host);
                var (key, repeat) = DirectWindowKey(Array.IndexOf(Visible, tab));
                string N(int n) => n > 1 ? " ×" + n : "";
                windowFallback = key + N(repeat) + " — внутри тренажёра открыть «" + tab.Title + "»";
                return (index > 1 && index == windowOrder.Count - 1 ? "Alt+Shift+Tab" : "Alt+Tab" + N(index)) +
                    " — открыть «" + ViewTitle(Front(host)) + "»";
            }
            var shortcut = TabKey(tab);
            string count = shortcut.Repeat > 1 ? " ×" + shortcut.Repeat : "";
            return shortcut.Key + count + " — открыть «" + ViewTitle(tab) + "»";
        }
        if (copyingAddress)
        {
            if (Correct(clip)) return SwitchTo(Desk);
            if (input.Text != Page.Address) return "Esc — восстановить адрес";
            return BrowserSelection == Page.Address ? "Ctrl+C — скопировать ссылку" : "Ctrl+L — выделить адрес";
        }
        if (dismissed.Contains(g.Page) && !At(g.Page) || dismissed.Contains(Desk) && !At(Desk))
            return "Ctrl+Shift+T — вернуть «" + dismissed.Peek().Title + "»";
        if (g.Action == FieldOp.FindTab) return "Ctrl+Shift+A — поиск по вкладкам";
        if (g.Action == FieldOp.InHistory) return "Ctrl+H — найти страницу в истории";
        if (g.Action == FieldOp.Restore)
        {
            // Recover from a manually closed browser in a mixed mission.
            if (LastBrowserTab is { } last) return "Ctrl+Shift+T — вернуть «" + last.Title + "»";
            var browser = Visible.FirstOrDefault(p => p.Browser);
            return IsSite || browser == null ? "Ctrl+Shift+T — вернуть последнюю закрытую вкладку" :
                SwitchTo(browser);
        }
        if (g.Action == FieldOp.Address)
        {
            if (g.Page.Files && ForAddress(Page)) return "Ctrl+L — введите путь и нажмите Enter";
            return g.Page.Files && windows ? "Ctrl+N — новое окно" : "Ctrl+T — новая вкладка";
        }
        if (NotebookActive && NotebookHint(g) is { Length: > 0 } notebookHint)
            return notebookHint;
        if (pending != null && At(Desk) && (pending == clip || !Correct(clip)))
            return app == "code" ? "Ctrl+Enter — выполнить ячейку" : "Enter — проверить вставку";
        if (practiced.Contains(g.Action) && !manualHint && mistakes < 2) return "";
        if (g.Action == FieldOp.VerifyLink)
            return CopiedFromDraft ? (IsSite ? "Ctrl+T — открыть новую вкладку" : SwitchTo(Desk)) :
                At(Desk) ? UrlSelected ? "Ctrl+C — скопировать ссылку из письма" : SelectUrlHint : SwitchTo(Desk);
        if (EditingChangeDraft)
        {
            if (ChangeDraftProblem() != "") return manualHint
                ? $"Ctrl+A — выделить строку письма. Сверьте «{plan.DraftChange.Lookup}» в {plan.DraftChange.Source.Title}."
                : "Исправьте строку и нажмите Ctrl+S.";
            return g.Action == FieldOp.Save ? "Ctrl+S — сохранить черновик" : manualHint
                ? "Ctrl+Enter — отправить  ·  Home — исправить строку" : "Ctrl+Enter — отправить";
        }
        if (g.Action == FieldOp.ReviseLink && At(Desk) && Correct(clip) && !UrlSelected) return SelectUrlHint;
        if (Correct(clip) && At(Desk) && Desk.Editor && !AtAppendPoint)
            return "Ctrl+End — перейти в конец документа";
        if (Correct(ClipboardProof))
            return At(Desk) ? "Ctrl+V — вставить" : SwitchTo(Desk);
        if (g.Action == FieldOp.Back) return windows ? "Alt+← — вернуться к вызову" : "Ctrl+Alt+− — вернуться к вызову";
        if (g.Action == FieldOp.InsertMark && AtMark) return g.Diagnostic.Hint;
        if (g.Diagnostic != null && Page.Editor)
        {
            var (chord, presses) = IssueRoute(g);
            string repeat = presses == 2 ? "дважды, " : "";
            return $"{chord} — {repeat}до {g.Page.Title}:{g.Index + 1}";
        }
        if (g.Page.Hidden && g.Page.Editor) return "Ctrl+P — открыть " + g.Page.Title;
        if (!At(g.Page))
            return g.Page.Editor && app == "code" ? "Ctrl+P — открыть по имени  ·  " + SwitchTo(g.Page) : SwitchTo(g.Page);
        if (Page.Detail && g.Row != null && g.Index != Page.Cursor)
        {
            var route = DirectoryRoute();
            return (route.Key == "Alt+Left" ? "Alt+←" : route.Key) + " — " + route.Label;
        }
        if (g.Row != null && !AtTarget())
        {
            if (g.FileOrder is { } order) return FileOrderHint(order);
            if (TracksEditorSearch)
                return Page.First == g.Index && Page.Count < g.Count
                    ? $"Ctrl+L — выделить {g.Count} строки по очереди"
                    : $"Ctrl+F — найти «{g.EditorSearch}»";
            if (g.Batch != null && !g.Batch.SequenceEqual(Page.Rows.Skip(g.Index).Take(g.Count)))
                return "Ctrl+стрелки — перейти  ·  Ctrl+Пробел — изменить выбор";
            if (g.Count > 1 && Page.First == g.Index && Page.Count < g.Count && Page.Editor && Page.Anchor < 0)
                return "Ctrl+L — выделить первую строку";
            if (g.Count > 1 && Page.First == g.Index && Page.Count < g.Count)
                return (grid && Page.Files ? "Shift+→" : "Shift+↓") + $" — выделите {g.Count} " +
                    (Page.Files ? "файла" : "строки");
            if (Page.Source.Browser && g.Row.Length >= 3)
                return $"Ctrl+F — найти «{BrowserFindText(g)}»  ·  F3 — следующее совпадение";
            if (manualHint || mistakes >= 2)
                return Page.Editor ? $"Ctrl+G — перейти к строке {g.Index + 1}" :
                    Page.Files && grid ? $"Выберите файл {g.Index + 1} стрелками ← и →" :
                    $"Выберите строку {g.Index + 1} стрелками ↑ и ↓";
            if (Page.Editor) return "Ctrl+F — найти фрагмент  ·  Ctrl+G — к строке";
            return grid && Page.Files ? "Ctrl+F — поиск  ·  ← и → — выбор файла" :
                "Ctrl+F — поиск  ·  ↑ и ↓ — выбор строки";
        }
        return g.Action switch
        {
            FieldOp.LineUp => "Alt+↑ — поднять строку",
            FieldOp.LineDown => "Alt+↓ — опустить строку",
            FieldOp.Close => "Ctrl+W — закрыть эту вкладку",
            FieldOp.Folder => "Ctrl+Shift+N — создать папку",
            FieldOp.OpenFolder => "Enter — открыть папку",
            FieldOp.Rename => "F2 — изменить имя  ·  расширение можно не вводить",
            FieldOp.Discard => "Delete — переместить в корзину",
            FieldOp.Undo => "Ctrl+Z — отменить удаление",
            FieldOp.Bookmark when Page.Detail => "Ctrl+D — добавить в закладки",
            FieldOp.Link or FieldOp.ReviseLink when Page.Detail => "Ctrl+L — выделить адрес  ·  Ctrl+C — скопировать",
            FieldOp.Link or FieldOp.ReviseLink or FieldOp.Bookmark => "Enter — открыть страницу этой записи",
            FieldOp.Send => "Ctrl+Enter — отправить",
            FieldOp.Run => app == "code" ? "Ctrl+Enter — выполнить ячейку" : "Enter — подтвердить",
            FieldOp.Copy when Page.Source.Browser && Page.Detail => Page.WebLink == 1
                ? "Enter — скопировать запись" : "Tab — к команде «Скопировать запись»",
            FieldOp.Copy when Page.Source.Browser && Page.WebSelection != null => "Enter — открыть запись для копирования",
            FieldOp.Move => "Ctrl+X — вырезать",
            FieldOp.Copy when TracksEditorSearch && !EditorRowsSelected(g) => "Ctrl+L — выделить строку  ·  Ctrl+C — скопировать",
            FieldOp.Save => "Ctrl+S — сохранить изменения",
            FieldOp.Definition when !OnCallee() => "End · Ctrl+← ×2 — на имя " + g.Value,
            FieldOp.Definition => "F12 — перейти к определению",
            FieldOp.DeleteLine => "Ctrl+Shift+K — удалить строку",
            FieldOp.Comment or FieldOp.Uncomment => "Ctrl+/ — переключить комментарий",
            _ => Page.Editor && (Page.Anchor < 0 || clip is { Partial:true }) ? "Ctrl+L — выделить строку  ·  Ctrl+C — скопировать" : "Ctrl+C — скопировать"
        };
    }

    private bool EditorRowsSelected(FieldGoal goal)
    {
        string expected = string.Join('\n', Page.Rows.Skip(goal.Index).Take(goal.Count).Select(row => row[0]));
        string selected = Page.Document.Selected;
        return selected == expected || selected == expected + "\n";
    }

    private (string[], System.Collections.Generic.List<string[]>, int, int) Content(FieldPage page)
    {
        if (page.Source == Desk && !page.Files && !page.Editor)
        {
            var rows = log.ToList();
            if (!Finished)
            {
                string value = pending == null ? "—" : pending.Partial ? pending.Text : pending.Link ? pending.Rows[0][0] :
                    pending.Rows.Length == 1 ? pending.Rows[0][0].Trim() : $"{pending.Rows.Length} строки";
                rows.Add([Goal.Label, value, pending != null ? "Проверить" : "В работе"]);
                foreach (var later in plan.Goals.Skip(Solved + 1))
                    rows.Add([later.Label, "—", "Ожидает"]);
            }
            return (Desk.Columns, rows, Finished ? -1 : Solved, -1);
        }
        if (page.Detail && page.Current != null)
            return (page.Source.Columns, [page.Current], 0, -1);
        return (page.Source.Columns, page.Rows, page.Rows.Count > 0 && page.WebSelection is not { Row: < 0 } ? page.Cursor : -1, page.Anchor);
    }

    protected override FieldFrame Frame()
    {
        var (columns, rows, cursor, anchor) = Content(Page);
        string task = Finished ? plan.Title + "  ·  Готово" :
            Goal.Action == FieldOp.InsertMark && !AtMark ? $"Вернитесь к пропуску в {Goal.Output}." : Goal.Task;
        string heading = Page.Detail && Page.Current != null
            ? ViewTitle(Page) + " · " + (Page.Current.ElementAtOrDefault(1) ?? Page.Current[0]) : Page.Source.Heading;
        var choices = preview < 0 ? null : SwitchChoices();
        return new(task, feedback, Hint(), failed,
            Visible.Select(p => new FieldTab(ViewTitle(p) + (p.Dirty ? " •" : ""),
                p.Files ? FolderAddress(p) : p.Address, p.Source.Kind)).ToArray(),
            Active, heading, columns, rows, cursor, anchor, field, input.Text, input.Caret,
            ClipboardText, choices?.Select(i => ViewTitle(recent[i])).ToArray(),
            choices == null ? -1 : Array.IndexOf(choices, preview),
            InputAnchor: input.Anchor, Detail: Page.Detail, Bookmarked: Page.Detail && bookmarks.Contains(Page.Address),
            Notebook: UsesNotebook && Page == Desk ? NotebookView() : null);
    }
}
