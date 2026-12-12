using System;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class FieldBoard
{
    private bool CodeKey(EditorKey k)
    {
        if (!Page.Editor && Goal.Action != FieldOp.Back) return false;
        var g = Goal;
        if (k.Bare && k.Key == "F12")
        {
            if (g.Action != FieldOp.Definition) Notice("На этой строке переход к определению не нужен");
            else if (!AtTarget()) Reject("Поставьте курсор на строку вызова: " + g.Key);
            else
            {
                var target = plan.Pages.First(p => p.Editor && p.Rows.Any(r => r[0].StartsWith("def " + g.Value + "(")));
                origin = (Page, Page.Cursor);
                OpenDocument(target);
                Page.Seek(Page.Rows.FindIndex(r => r[0].StartsWith("def " + g.Value + "(")));
                Accept();
            }
            return true;
        }
        if (k.Alt && (k.Key == "Left" || k.Ctrl && k.Key == "-"))
        {
            if (g.Action == FieldOp.Back && origin.HasValue)
            {
                var where = origin.Value;
                OpenDocument(where.Page);
                Page.Seek(where.Position);
                origin = null;
                Accept();
            }
            else Notice("Нет предыдущего перехода");
            return true;
        }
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
        Page.Dirty = true;
        revision++;
        Accept();
        return true;
    }

    private (string Key, int Repeat) DirectWindowKey(int index)
    {
        int delta = (index - Active + Visible.Length) % Visible.Length;
        return delta > Visible.Length / 2 ? ("Ctrl+PageUp", Visible.Length - delta) : ("Ctrl+PageDown", delta);
    }

    private string windowFallback = "";
    protected override string WindowFallback => windowFallback;
    private string Hint()
    {
        windowFallback = "";
        if (Finished) return "Enter — ещё раз  ·  Esc — в каталог";
        if (fileMenu == "properties") return "Esc — закрыть свойства";
        if (ContextOpen) return "↑ и ↓ — выбрать  ·  Enter — выполнить  ·  Esc — закрыть меню";
        if (fileMenu != "") return windows ? "← → — вкладки  ·  ↑ ↓ — команды  ·  Esc — закрыть" :
            "↑ и ↓ — выбрать  ·  Enter — открыть  ·  Esc — закрыть меню";
        if (Page.Files && Visit(Page).Location != null && field.Length == 0) return "Esc — вернуться к заданию";
        if (preview >= 0) return previewAlt ? "Отпустите Alt, чтобы перейти" : "Отпустите Ctrl, чтобы перейти";
        if (field == "confirm") return cancelSelected ? "Enter — отменить  ·  Tab — другая кнопка" :
            "Enter — подтвердить  ·  Esc — отменить";
        if (field == "find" && Page.Files) return "↓ — к результатам  ·  Esc — закрыть поиск";
        if (field == "results") return "↑ и ↓ — выбрать  ·  Tab — к поиску  ·  Esc — закрыть поиск";
        if (field == "find") return "F3 — следующее совпадение  ·  Esc — закрыть поиск";
        if (field == "address" && Page.Detail && Goal.Action == FieldOp.Link)
            return "Ctrl+C — скопировать ссылку";
        if (field != "") return "Enter — подтвердить  ·  Esc — отменить";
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
                windowFallback = key + N(repeat) + " — открыть «" + tab.Title + "»";
                return (index > 1 && index == windowOrder.Count - 1 ? "Alt+Shift+Tab" : "Alt+Tab" + N(index)) +
                    " — открыть «" + ViewTitle(Front(host)) + "»";
            }
            int number = Array.IndexOf(Hosted(host), tab) + 1;
            return (tab.Browser || tab.Kind == "workday" ? "Ctrl+" : "Alt+") + number + " — открыть «" + ViewTitle(tab) + "»";
        }
        if (dismissed.Contains(g.Page) && !At(g.Page) || dismissed.Contains(Desk) && !At(Desk))
            return "Ctrl+Shift+T — вернуть «" + dismissed.Peek().Title + "»";
        if (g.Action == FieldOp.Restore)
        {
            // Recover from a manually closed browser in a mixed mission.
            if (LastBrowserTab is { } last) return "Ctrl+Shift+T — вернуть «" + last.Title + "»";
            var browser = Visible.FirstOrDefault(p => p.Browser);
            return Page.Browser || browser == null ? "Ctrl+Shift+T — вернуть последнюю закрытую вкладку" :
                SwitchTo(browser);
        }
        if (g.Action == FieldOp.Address)
        {
            if (g.Page.Files && ForAddress(Page)) return "Ctrl+L — введите путь и нажмите Enter";
            return g.Page.Files && windows ? "Ctrl+N — новое окно" : "Ctrl+T — новая вкладка";
        }
        if (app == "code" && Page == Desk && selectedCell < CurrentCell)
            return "↓ — перейти к следующей ячейке";
        if (pending != null && At(Desk) && (pending == clip || !Correct(clip)))
            return app == "code" ? "Ctrl+Enter — выполнить ячейку" : "Enter — проверить вставку";
        if (practiced.Contains(g.Action) && !manualHint && mistakes < 2) return "";
        if (Correct(clip))
            return At(Desk) ? "Ctrl+V — вставить" : SwitchTo(Desk);
        if (g.Action == FieldOp.Back) return windows ? "Alt+← — вернуться к вызову" : "Ctrl+Alt+− — вернуться к вызову";
        if (!At(g.Page))
            return g.Page.Editor && app == "code" ? "Ctrl+P — открыть по имени  ·  " + SwitchTo(g.Page) : SwitchTo(g.Page);
        if (Page.Detail && g.Row != null && g.Index != Page.Cursor) return "Alt+← — вернуться к списку";
        if (g.Row != null && !AtTarget())
        {
            if (g.Batch != null && !g.Batch.SequenceEqual(Page.Rows.Skip(g.Index).Take(g.Count)))
                return "Ctrl+стрелки — перейти  ·  Ctrl+Пробел — изменить выбор";
            if (g.Count > 1 && Page.First == g.Index && Page.Count < g.Count && Page.Editor && Page.Anchor < 0)
                return "Ctrl+L — выделить первую строку";
            if (g.Count > 1 && Page.First == g.Index && Page.Count < g.Count)
                return (grid && Page.Files ? "Shift+→" : "Shift+↓") + $" — выделите {g.Count} " +
                    (Page.Files ? "файла" : "строки");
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
            FieldOp.Close => "Ctrl+W — закрыть эту вкладку",
            FieldOp.Folder => "Ctrl+Shift+N — создать папку",
            FieldOp.OpenFolder => "Enter — открыть папку",
            FieldOp.Rename => "F2 — изменить имя  ·  расширение можно не вводить",
            FieldOp.Discard => "Delete — переместить в корзину",
            FieldOp.Undo => "Ctrl+Z — отменить удаление",
            FieldOp.Bookmark when Page.Detail => "Ctrl+D — добавить в закладки",
            FieldOp.Link when Page.Detail => "Ctrl+L — выделить адрес  ·  Ctrl+C — скопировать",
            FieldOp.Link or FieldOp.Bookmark => "Enter — открыть страницу этой записи",
            FieldOp.Send => "Ctrl+Enter — отправить",
            FieldOp.Run => app == "code" ? "Ctrl+Enter — выполнить итоговую ячейку" : "Enter — подтвердить",
            FieldOp.Move => "Ctrl+X — вырезать",
            FieldOp.Save => "Ctrl+S — сохранить изменения",
            FieldOp.Definition => "F12 — перейти к определению",
            FieldOp.DeleteLine => "Ctrl+Shift+K — удалить строку",
            FieldOp.Comment or FieldOp.Uncomment => "Ctrl+/ — переключить комментарий",
            _ => Page.Editor && (Page.Anchor < 0 || clip is { Partial:true }) ? "Ctrl+L — выделить строку  ·  Ctrl+C — скопировать" : "Ctrl+C — скопировать"
        };
    }

    private (string[], System.Collections.Generic.List<string[]>, int, int) Content(FieldPage page)
    {
        if (page.Source == Desk && !page.Files)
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
        return (page.Source.Columns, page.Rows, page.Rows.Count > 0 ? page.Cursor : -1, page.Anchor);
    }

    protected override FieldFrame Frame()
    {
        var (columns, rows, cursor, anchor) = Content(Page);
        string task = Finished ? plan.Title + "  ·  Готово" : Goal.Task;
        string heading = Page.Detail && Page.Current != null
            ? ViewTitle(Page) + " · " + (Page.Current.ElementAtOrDefault(1) ?? Page.Current[0]) : Page.Source.Heading;
        var choices = preview < 0 ? null : SwitchChoices();
        return new(task, feedback, Hint(), failed,
            Visible.Select(p => new FieldTab(ViewTitle(p) + (p.Dirty ? " •" : ""),
                p.Files ? FolderAddress(p) : p.Address, p.Source.Kind)).ToArray(),
            Active, heading, columns, rows, cursor, anchor, field, input.Text, input.Caret,
            clip?.Text ?? "", choices?.Select(i => ViewTitle(recent[i])).ToArray(),
            choices == null ? -1 : Array.IndexOf(choices, preview),
            InputAnchor: input.Anchor, Detail: Page.Detail, Bookmarked: Page.Detail && bookmarks.Contains(Page.Address),
            Notebook: app == "code" && Page == Desk ? NotebookView() : null);
    }
}
