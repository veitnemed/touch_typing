using System;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class FieldBoard
{
    private QuickInput input = new(96);
    private string field = "";
    private FieldOp confirmation;
    private bool cancelSelected;
    private int quickIndex;

    private FieldPage[] ProjectFiles => plan.Pages.Where(p => p.Kind == "code").ToArray();

    private FieldPage[] QuickMatches()
    {
        if (Page.Kind != "code") return [];
        return ProjectFiles.Where(p => p.Title.Contains(input.Text, StringComparison.OrdinalIgnoreCase) ||
            p.Title.Contains(ExpressFind.OtherLayout(input.Text), StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    private void SelectQuick(FieldPage next, bool fromPicker = false)
    {
        string query = input.Text.Trim();
        if (Practice != null && fromPicker && query.Length > 0 && next != Page && next == Goal?.Page)
        {
            string extension = System.IO.Path.GetExtension(next.Title);
            string name = System.IO.Path.GetFileNameWithoutExtension(next.Title);
            bool Named(string text) => text.Length > 0 && (name.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                !extension.Contains(text, StringComparison.OrdinalIgnoreCase) && next.Title.Contains(text, StringComparison.OrdinalIgnoreCase));
            int files = ProjectFiles.Length;
            if ((Named(query) || Named(ExpressFind.OtherLayout(query))) && (files == 1 || QuickMatches().Length < files))
                Practice.Used(LiveSkillMap.QuickFile);
        }
        EndInput();
        OpenDocument(next);
        Notice("");
    }

    private void EndInput()
    {
        fileMenu = "";
        fileControl = FileControl.List;
        field = "";
        LeaveHistoryControl();
        input = new(96);
        ResetBrowserEdits();
    }

    private static QuickInput BuildInput(string initial)
    {
        var result = new QuickInput(96);
        foreach (char c in initial) result.Edit(new("", false, false, false, c.ToString()));
        return result;
    }

    private void BeginInput(string kind, string initial = "")
    {
        ResetBrowserEdits();
        LeaveHistoryControl();
        field = kind;
        quickIndex = 0;
        input = BuildInput(initial);
        if (initial.Length > 0) input.Edit(new("A", true, false, false));
        Notice("");
        if (kind == "find" && TracksEditorSearch) editorFindEvidence.Begin(Page.Document);
        if (kind == "find" && Page.Files)
        {
            // Esc keeps the last query. A later selection in the unfiltered
            // folder must never leak into a new search or its context menu.
            Page.Query = input.Text;
            ClearFileSearchSelection();
            if (Page.Query.Length > 0) Find(0);
            else if (Visit(Page).Location == null) Page.Seek(Page.Cursor);
        }
    }

    private void Confirm(FieldOp op, string message)
    {
        BeginInput("confirm", message);
        confirmation = op;
        cancelSelected = false;
        Notice("");
    }

    private object Confirmation(FieldPage p)
    {
        if (p != Page || field != "confirm" || p.Current == null) return null;
        bool file = confirmation == FieldOp.Discard;
        return new
        {
            kind = file ? "delete" : "bookmark",
            name = file ? p.Current[0] : p.Current[1] + " · " + p.Source.Title,
            detail = file ? string.Join(" · ", p.Current.Skip(1)) : p.Address,
            cancel = cancelSelected
        };
    }

    private bool ChooseConfirmation(bool cancel)
    {
        if (field != "confirm") return false;
        EndInput();
        if (cancel) Notice("");
        else CompleteConfirmation();
        return true;
    }

    private int[] Hits(string text)
    {
        if (text.Length == 0) return [];
        var folders = Page.Files && Visit(Page).Location is { } location ? DirectoryRows(location) : null;
        int[] Matches(string q) => Enumerable.Range(0, folders?.Length ?? Page.Rows.Count).Where(i =>
            Page.Files ? (folders == null ? Page.Rows[i][0] : folders[i].Title)
                .Contains(q, StringComparison.OrdinalIgnoreCase)
                : Page.Rows[i].Any(v => v.Contains(q, StringComparison.OrdinalIgnoreCase))).ToArray();
        var rows = Matches(text);
        return rows.Length > 0 || Page.Source.Browser ? rows : Matches(ExpressFind.OtherLayout(text));
    }

    private readonly DocumentFindEvidence editorFindEvidence = new();
    private bool TracksEditorSearch => Goal is { EditorSearch.Length: > 0 } goal && goal.Page == Page.Source;

    private bool MoveEditor(EditorKey key)
    {
        if (!TracksEditorSearch) return Page.MoveEditor(key);
        var document = Page.Document;
        bool extends = key.Control && key.Key == "L" || key.Shift && (key.Motion || key.Key is "PageUp" or "PageDown");
        bool adjustsLine = key.Bare && key.Key is "Left" or "Right" or "Home" or "End";
        bool keepsMatch = (extends || adjustsLine) && editorFindEvidence.Follows(document);
        if (!Page.MoveEditor(key)) return false;
        editorFindEvidence.SelectionChanged(document, keepsMatch, adjustsLine);
        return true;
    }

    private static int[] EditorMatches(AssemblyDocument document, string query)
    {
        if (query.Length == 0) return [];
        if (!document.Text.Contains(query, StringComparison.OrdinalIgnoreCase)) query = ExpressFind.OtherLayout(query);
        var offsets = new System.Collections.Generic.List<int>();
        for (int i = 0; i < document.Text.Length;)
        {
            i = document.Text.IndexOf(query, i, StringComparison.OrdinalIgnoreCase);
            if (i < 0) break;
            offsets.Add(i);
            i += query.Length;
        }
        return offsets.ToArray();
    }

    private static string EditorFindStatus(AssemblyDocument document, string query)
    {
        // The editor keeps its last selection after a miss. Report this query
        // independently of transient lesson feedback, even after F1 or a tick.
        var matches = EditorMatches(document, query);
        if (matches.Length == 0) return "Совпадений нет";
        int index = Array.IndexOf(matches, Math.Min(document.Anchor, document.Caret));
        return index >= 0 && Math.Abs(document.Anchor - document.Caret) == query.Length
            ? $"Совпадение {index + 1} из {matches.Length}" : "";
    }

    private bool FindInEditor(int delta)
    {
        if (!Page.Editor) return false;
        // Esc leaves the actual substring selection in the editor. Ctrl+L
        // may widen it before a clipboard transfer without losing its origin.
        var document = Page.Document;
        int[] offsets = EditorMatches(document, Page.Query);
        if (offsets.Length == 0)
        {
            if (TracksEditorSearch) editorFindEvidence.Invalidate();
            Notice("Совпадений нет");
            return true;
        }
        int offset = Math.Min(document.Caret, document.Anchor);
        int index = delta < 0 ? Array.FindLastIndex(offsets, n => n < offset) :
                                Array.FindIndex(offsets, n => n >= offset + (delta > 0 ? 1 : 0));
        if (index < 0) index = delta < 0 ? offsets.Length - 1 : 0;
        int from = offsets[index], end = from + Page.Query.Length;
        Page.SelectText(from, end);
        if (TracksEditorSearch) editorFindEvidence.Selected(document, from, end, offsets.Length, delta == 0 ? null : offset);
        else if (Goal?.Page == Page.Source && Goal.Index == Page.Cursor) Practice?.Used(LiveSkillMap.Search);
        Notice($"Совпадение {index + 1} из {offsets.Length}");
        return true;
    }

    private bool JumpToLine(string value)
    {
        var parts = value.Split(':');
        bool Parse(string number, out int position) => int.TryParse(number.Trim(),
            System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out position);
        if (parts.Length > 2 || !Parse(parts[0], out int line) || line < 1 || line > Page.Rows.Count) return false;
        int column = 1;
        if (parts.Length == 2 && (!Parse(parts[1], out column) || column < 1 ||
                                 column > Page.Rows[line - 1][0].Length + 1)) return false;
        int position = Page.Offset(line - 1) + column - 1;
        bool moved = Page.Document.Caret != position;
        Page.Seek(line - 1);
        Page.Document.Place(position);
        if (moved && Goal?.Page == Page.Source && Goal.Index == line - 1) Practice?.Used(LiveSkillMap.GoToLine);
        EndInput();
        Notice("Строка " + line);
        return true;
    }

    private void Find(int delta)
    {
        if (Page.Query.Length == 0) { BeginInput("find"); return; }
        if (FindInEditor(delta)) return;
        if (DocumentFor(Page) is { } website)
        {
            FindInSite(website, delta);
            return;
        }
        if (Page.Source.Browser && Page.Detail)
        {
            bool found = Page.Current != null && Page.Current.Any(value => value.Contains(Page.Query, StringComparison.OrdinalIgnoreCase));
            Notice(found ? "На открытой странице есть совпадение" : "Совпадений нет");
            return;
        }
        var rows = Hits(Page.Query);
        if (rows.Length == 0)
        {
            if (Page.Files) ClearFileSearchSelection();
            ClearBrowserFind();
            Notice("Совпадений нет");
            return;
        }
        bool insideDirectory = Page.Files && Visit(Page).Location != null;
        int i = Array.IndexOf(rows, insideDirectory ? Visit(Page).Index : Page.Cursor);
        int next = delta == 0 || i < 0 ? 0 : (i + delta + rows.Length) % rows.Length;
        Page.Detail = false;
        if (insideDirectory) Visit(Page).Index = rows[next];
        else Page.Seek(rows[next]);
        if (Page.Files && !insideDirectory) Visit(Page).SearchSelection = true;
        else if (!insideDirectory && !Page.Source.Browser && Goal?.Page == Page.Source && rows[next] == Goal.Index)
            Practice?.Used(LiveSkillMap.Search);
        RememberBrowserFind();
        Notice($"Совпадение {next + 1} из {rows.Length}");
    }

    private void Edit(EditorKey key)
    {
        if (field == "confirm")
        {
            if (key.Key == "Tab" && !key.Ctrl && !key.Alt || key.Bare && key.Key is "Left" or "Right")
                cancelSelected = !cancelSelected;
            else if (key.Bare && (key.Enter || key.Key == "Space")) ChooseConfirmation(cancelSelected);
            return;
        }
        // A newly focused Go to Line picker can receive physical digit keys
        // without translated text. Keep IME and real text authoritative elsewhere.
        if (field == "line" && key.Bare && string.IsNullOrEmpty(key.Character) &&
            key.Key.Length == 1 && key.Key[0] is >= '0' and <= '9')
            key = key with { Character = key.Key };
        // File commands retain their existing handling of physical ASCII keys.
        if (field is ("quick" or "folder" or "rename") &&
            key.Printable is > (char)127 &&
            (key with { Character = null }).Printable is char physical)
            key = key with { Character = physical.ToString() };
        if (field == "quick" && key.Bare && (key.Enter || key.Key is "Up" or "Down"))
        {
            var tabs = QuickMatches();
            if (tabs.Length == 0) { Notice("Файл не найден"); return; }
            quickIndex = Math.Clamp(quickIndex, 0, tabs.Length - 1);
            if (key.Enter) SelectQuick(tabs[quickIndex], fromPicker: true);
            else quickIndex = (quickIndex + (key.Key == "Up" ? -1 : 1) + tabs.Length) % tabs.Length;
            return;
        }
        if (field == "find" && key.Enter && !key.Ctrl && !key.Alt)
        {
            if (Page.Files && Visit(Page).Location != null && !key.Shift && Hits(input.Text) is [var match])
            {
                Visit(Page).Index = match;
                EndInput();
                DirectoryKey(Press("Enter"));
            }
            else Find(key.Shift ? -1 : 1);
            return;
        }
        if (key.Enter && key.Bare)
        {
            string value = input.Text.Trim();
            if (value.Length == 0) { Notice("Пустое поле. Введите значение или нажмите Esc"); return; }
            switch (field)
            {
                case "line":
                    if (!JumpToLine(value)) Notice($"Номер строки от 1 до {Page.Rows.Count} или строка и столбец через двоеточие");
                    return;
                case "address":
                    Location(value);
                    return;
                case "folder": case "rename":
                    ApplyName(value);
                    return;
            }
        }
        if (IsSite && field is ("address" or "find"))
        {
            EditBrowserInput(key);
            return;
        }
        string before = input.Text;
        bool copiedOrPasted = UsesNotebook && field is ("find" or "quick") && input.ClipboardKey(key, notebookClipboard);
        if (!copiedOrPasted)
        {
            if (key.Control && key.Key == "V" && clip != null)
            {
                foreach (char c in clip.Text.Take(96))
                    if (!char.IsControl(c)) input.Edit(key with { Key = "", Ctrl = false, Character = c.ToString() });
            }
            else input.Edit(key);
        }
        if (before == input.Text) return;
        Notice("");
        if (field == "find")
        {
            Page.Query = input.Text;
            if (Page.Files) ClearFileSearchSelection();
            if (Page.Query.Length > 0) Find(0);
            else if (TracksEditorSearch) editorFindEvidence.Invalidate();
        }
        else if (field == "quick")
        {
            quickIndex = 0;
            Notice(QuickMatches().FirstOrDefault()?.Title ?? "Нет такого файла");
        }
    }

    private bool MatchesAddress(string value, FieldGoal goal)
    {
        if (goal.Page.Browser) return SameBrowserAddress(value, goal.Value);
        bool IsAddress(string address)
        {
            string Normalize(string s)
            {
                if (goal.Page.Files && Page.Files) return TypedPath(s);
                return s.TrimEnd('/');
            }
            return string.Equals(Normalize(address), Normalize(goal.Value), goal.Page.Kind == "ubuntu"
                ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
        }
        return IsAddress(value) || IsAddress(ExpressFind.OtherLayout(value));
    }

    private void Location(string value)
    {
        var g = Goal;
        if (field == "address" && g.Action == FieldOp.VerifyLink && VerifiedAddressPaste)
        {
            VerifyDraftAddress(value);
            return;
        }
        if (field == "address" && g.Action == FieldOp.Address && MatchesAddress(value, g))
        {
            if (!temporary.ContainsKey(Page) || g.Page.Files != Page.Files ||
                Page.Files && !ForAddress(Page) || g.Page.Browser && !NewBrowserTab)
            {
                Notice(Page.Files && windows ? "Сначала откройте новое окно: Ctrl+N" :
                    "Сначала откройте новую вкладку: Ctrl+T");
                return;
            }
            EndInput();
            ResolveAddress(g.Page);
            Accept();
            return;
        }
        if (Page.Files)
        {
            if (Travel(TypedPath(value)) || Travel(TypedPath(ExpressFind.OtherLayout(value)))) return;
            Notice("Адреса нет в учебном пространстве");
            return;
        }
        if (IsSite && FollowAddress(value)) return;
        Notice("Адреса нет в учебном пространстве");
    }

    private bool BrowserKey(EditorKey k)
    {
        if (!IsSite) return false;
        if (k.Ctrl && k.Shift && !k.Alt && k.Key == "T")
        {
            if (!RestoreBrowserTab()) Notice("Нет закрытых страниц для восстановления");
            return true;
        }
        if (WebLinkKey(k)) return true;
        if (!Page.Detail && k.Bare && k.Enter && Page.WebSelection is { Row: < 0 })
        {
            Notice("Tab — к первой записи");
            return true;
        }
        if (k.Control && k.Key == "D")
        {
            if (Page.Detail) Confirm(FieldOp.Bookmark, "Добавить в закладки · " + Page.Current[0]);
            else Notice("Чтобы сохранить запись, сначала откройте её клавишей Enter");
            return true;
        }
        if (k.Bare && k.Enter && !At(Desk) && !Page.Detail && Page.Current != null)
        {
            NavigateSite(Page.Source, Page.Cursor, true, followSelection: true);
            Notice("Страница открыта  ·  Alt+← — к списку");
            return true;
        }
        return false;
    }

    private bool FilesKey(EditorKey k)
    {
        if (!Page.Files) return false;
        var g = Goal;
        if (k.Control && (k.Key == "N" || !windows && k.Key == "T"))
        {
            NewFolderView(k.Key == "N");
            return true;
        }
        if (k.Bare && k.Enter && At(Desk) && g.Action == FieldOp.OpenFolder)
        {
            if (Page.Selected is [var i] && Page.Rows[i][0] == g.Value) return EnterDeliveryFolder();
            Notice("Выберите папку «" + g.Value + "»");
            return true;
        }
        if (k.Ctrl && k.Shift && !k.Alt && k.Key == "N")
        {
            if (At(Desk) && g.Action == FieldOp.Folder) BeginInput("folder");
            else Notice("Сейчас новая папка не нужна");
            return true;
        }
        if (k.Bare && k.Key is "Delete" or "F2")
        {
            // Ctrl+arrow moves the focus rectangle while leaving the original
            // selection intact. Rename and Delete act on the selected item.
            int[] selected = Page.Selected;
            if (selected.Length != 1)
            {
                Notice("Выберите один файл");
                return true;
            }
            if (Page.Cursor != selected[0]) Page.Seek(selected[0]);
        }
        if (k.Bare && k.Key == "F2")
        {
            if (g.Action != FieldOp.Rename || !At(g.Page) || Page.Current == null)
                Notice("Выберите нужный файл перед переименованием");
            else
            {
                string name = Page.Current[0];
                int dot = name.LastIndexOf('.');
                BeginInput("rename", name);
                if (dot > 0) input.Select(0, dot);
            }
            return true;
        }
        if (k.Bare && k.Key == "Delete")
        {
            if (g.Action == FieldOp.Discard && Page.Current != null)
                Confirm(FieldOp.Discard, "В корзину · " + Page.Current[0]);
            else Notice("Здесь ничего удалять не нужно");
            return true;
        }
        if (k.Control && k.Key == "Z") return UndoFileOperation();
        return false;
    }

    private void CompleteConfirmation()
    {
        var g = Goal;
        if (confirmation != g.Action || !AtTarget())
        {
            Reject(g.Problem.Length > 0 ? g.Problem : "Проверьте выбранную запись");
            return;
        }
        if (confirmation == FieldOp.Discard)
        {
            var file = Page.Current;
            if (FoundInFileSearch([file])) Practice?.Used(LiveSkillMap.Search);
            discarded = (Page.Source, file);
            ChangeFolder(Page.Source, () => Page.Rows.Remove(file));
            revision++;
        }
        Accept();
    }

    private void ApplyName(string value)
    {
        var g = Goal;
        if (g.Action == FieldOp.Rename && !AtTarget())
        {
            Reject("Выберите файл " + g.Key);
            EndInput();
            return;
        }
        if (field == "rename")
        {
            int dot = Page.Current[0].LastIndexOf('.');
            if (dot > 0 && !value.Contains('.')) value += Page.Current[0][dot..];
        }
        if (value != g.Value && ExpressFind.OtherLayout(value) != g.Value)
        {
            Reject("Нужно имя «" + g.Value + "»");
            input.Edit(new("A", true, false, false));
            return;
        }
        if (field == "folder")
        {
            string[] folder = [g.Value, "Сейчас", "Папка"];
            ChangeFolder(Desk, () => Desk.StoredRows.Add(folder));
            SelectFiles([folder]);
        }
        else
        {
            var file = Page.Current;
            if (FoundInFileSearch([file])) Practice?.Used(LiveSkillMap.Search);
            string path = FolderPath(Page) + "/";
            if (starred.Remove(path + file[0])) starred.Add(path + g.Value);
            ChangeFolder(Page.Source, () => file[0] = g.Value);
        }
        revision++;
        EndInput();
        Accept();
    }

    private bool AtTarget() => At(Goal.Page) && Goal.Index >= 0 && (Page.Detail || Page.WebSelection is not { Row: < 0 }) &&
        Page.Count == Goal.Count && (Goal.Batch != null
            ? Goal.Batch.All(row => Page.Selected.Contains(Page.Rows.IndexOf(row)))
            : (Page.Marked != null ? Page.Marked.Contains(Goal.Row) : Page.First == Goal.Index));
}
