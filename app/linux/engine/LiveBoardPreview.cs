using System;
using System.Linq;
using static TouchTypingStudio.FieldOp;

namespace TouchTypingStudio;

// Run the normal input handlers on a disposable board. The chooser works from
// actual window order, shuffled rows and file identities, not preset positions.
internal sealed partial class FieldBoard
{
    private sealed record DraftFrame(ChangeEdit Edit, bool Editing, int Active);
    private DraftFrame draftFrame;

    internal void MatchDraftPreview(FieldBoard live)
    {
        if (plan.DraftChange == null || live.changeDraft is not { } field) return;
        draftFrame = new(new(field.Text, field.Anchor, field.Caret), live.changeReviewEditing, live.Active);
    }

    private void RestoreDraftPreview()
    {
        if (draftFrame is not { } frame || changeDraft == null) return;
        // Restore only the editable fragment after the ordered handoff has
        // rebuilt the attachments. Never expose the live clipboard or undo list.
        changeDraft = new(ChangeLineLimit, frame.Edit.Text);
        changeDraft.Select(frame.Edit.Anchor, frame.Edit.Caret);
        messageLines[ChangeLine] = changeDraft.Text;
        changeReviewEditing = frame.Editing;
        if (frame.Active >= 0 && frame.Active < Visible.Length) Activate(Visible[frame.Active]);
    }

    internal override void Demonstrate(LivePreview demo, int progress)
    {
        while (!Finished && Solved < progress)
        {
            int before = Solved;
            ShowGoal(demo, Goal);
            if (before == Solved) break;
        }
        if (Finished) return;
        if (Goal.Action is FieldOp.Save or FieldOp.Send) RestoreDraftPreview();
        var goal = Goal;
        demo.Start(plan.Description, goal.Task);
        ShowGoal(demo, goal);
        if (demo.Count < 3) demo.Frame("", goal.Output, 1650);
    }

    private void ShowGoal(LivePreview demo, FieldGoal g)
    {
        if (g.Action == FieldOp.Address)
        {
            bool separate = windows && g.Page.Files;
            demo.Tap(separate ? "Ctrl+N" : "Ctrl+T", separate ? "Откройте новое окно проводника." : "Откройте пустую вкладку.");
            if (g.Page.Files) demo.Tap("Ctrl+L", "Перейдите в строку пути.");
            demo.Text(g.Value, "Введите адрес из задания полностью.");
            demo.Tap("Enter", "Откройте адрес и убедитесь, что видите нужное название.");
            return;
        }
        if (g.Action is FieldOp.FindTab or FieldOp.InHistory)
        {
            bool history = g.Action == FieldOp.InHistory;
            demo.Tap(history ? "Ctrl+H" : "Ctrl+Shift+A", history ?
                "Откройте историю посещений." : "Все открытые вкладки собраны в одном списке.");
            demo.Text(g.Value, history ? "Введите часть адреса сохранённой страницы." : "Отфильтруйте вкладки по адресу.");
            if (history)
            {
                demo.Tap("Tab", "Дойдите до флажка рядом с найденной записью.", repeat: HistoryFiltered.Length - 3);
                demo.Tap("Tab", "Теперь в фокусе сама ссылка.");
            }
            demo.Tap("Enter", history ? "Вернитесь к записи из истории." : "Выбранная вкладка станет активной без открытия копии.");
            return;
        }
        if (g.Action == FieldOp.Restore)
        {
            if (!IsSite && Visible.FirstOrDefault(p => p.Browser) is { } browser)
                ShowTab(demo, browser);
            demo.Tap("Ctrl+Shift+T", $"Так возвращают закрытую вкладку «{g.Page.Title}».");
            return;
        }
        if (g.Action == FieldOp.Back)
        {
            demo.Tap(windows ? "Alt+Left" : "Ctrl+Alt+-", "Вернитесь туда, откуда открыли определение.");
            return;
        }

        if (plan.DraftChange is { } change && g.Page == Desk && g.Action is FieldOp.Save or FieldOp.Send)
        {
            bool correct = ChangeDraftProblem().Length == 0;
            if (!correct)
            {
                ShowTab(demo, change.Source);
                demo.Tap("Ctrl+F", "Найдите запись по номеру поручения.");
                demo.Text(change.Lookup, "Ищите номер из письма.");
                demo.Tap("Esc", "Сверьте действующее и прежнее значения.");
            }
            ShowTab(demo, Desk);
            if (!correct)
            {
                if (changeDraft.Text.Length > 0) demo.Tap("Ctrl+A", "Выделится только строка, которую нужно исправить.");
                demo.Text(change.Value, "Впишите действующее значение. Остальной текст письма сохранится.");
            }
            if (g.Action == FieldOp.Save || !correct) demo.Tap("Ctrl+S", "Сохраните исправленный черновик.");
            if (g.Action == FieldOp.Send) demo.Tap("Ctrl+Enter", "Отправьте письмо с проверенным уточнением.");
            return;
        }
        if (g.Action == FieldOp.VerifyLink)
        {
            ShowTab(demo, Desk);
            demo.Tap("Shift+Home", "От конца адреса выделите его до начала строки.");
            demo.Tap("Ctrl+C", "Возьмите адрес именно из исправленного письма.");
            demo.Tap("Ctrl+T", "Проверьте ссылку в чистой вкладке.");
            demo.Tap("Ctrl+V", "Вставьте адрес в пустую адресную строку.");
            demo.Tap("Enter", "Сверьте название открытой инструкции.");
            return;
        }
        if (g.Diagnostic == null)
        {
            ShowTab(demo, g.Page);
            if (g.Row != null) ShowTarget(demo, g);
        }
        else if (!AtMark || g.Action == FieldOp.FindIssue)
        {
            var (chord, presses) = IssueRoute(g);
            demo.Tap(chord, $"Перейдите к пропуску в {g.Page.Title}, строка {g.Index + 1}.", presses);
        }
        switch (g.Action)
        {
            case FieldOp.LineUp:
            case FieldOp.LineDown:
                demo.Tap(g.Action == FieldOp.LineUp ? "Alt+Up" : "Alt+Down", "Строка меняется местами с соседней. Курсор движется вместе с ней.");
                break;
            case FieldOp.FindIssue:
                break;
            case FieldOp.InsertMark:
                demo.Text(g.Diagnostic.Mark.ToString(), g.Diagnostic.Fix);
                break;
            case FieldOp.Folder:
                demo.Tap("Ctrl+Shift+N", "Появится поле для имени новой папки.");
                demo.Text(g.Value, "Введите имя из задания вместе с номером.");
                demo.Tap("Enter", "Подтвердите имя. Новая папка останется выделенной.");
                break;
            case FieldOp.OpenFolder:
                demo.Tap("Enter", "Откройте выделенную папку. Её имя появится в строке пути.");
                break;
            case FieldOp.Rename:
                demo.Tap("F2", "Включите редактирование имени выделенного файла.");
                demo.Tap("Ctrl+A", "Выделите имя вместе с расширением.");
                demo.Text(g.Value, "Впишите новое имя целиком.");
                demo.Tap("Enter", "Подтвердите переименование.");
                break;
            case FieldOp.Discard:
                demo.Tap("Delete", "Проверьте имя файла, который отправится в учебную корзину.");
                if (field == "confirm") demo.Tap("Enter", "Подтвердите действие только для выбранного файла.");
                break;
            case FieldOp.Undo:
                demo.Tap("Ctrl+Z", "Отмените последний шаг. Файл появится на прежнем месте.");
                break;
            case FieldOp.Close:
                demo.Tap("Ctrl+W", "Закройте активную вкладку. Остальные останутся открытыми.");
                break;
            case FieldOp.Bookmark:
                if (!Page.Detail) demo.Tap("Enter", "Откройте найденную страницу.");
                demo.Tap("Ctrl+D", "Проверьте заголовок новой закладки.");
                if (field == "confirm") demo.Tap("Enter", "Сохраните закладку.");
                break;
            case FieldOp.Comment:
            case FieldOp.Uncomment:
                demo.Tap("Ctrl+/", g.Action == FieldOp.Comment ? "Знак # отключает выбранные строки." : "Уберите знак #, чтобы включить строки.");
                break;
            case FieldOp.Save:
                demo.Tap("Ctrl+S", "Сохраните файл. Точка рядом с именем исчезнет.");
                break;
            case FieldOp.DeleteLine:
                demo.Tap("Ctrl+Shift+K", "Уберите отмеченную строку вместе с переносом.");
                break;
            case FieldOp.Definition:
                demo.Tap("End", "Перейдите в конец строки вызова.");
                demo.Tap("Ctrl+Left", "Пройдите через скобки в начало имени.", 2);
                demo.Tap("F12", "Откройте место, где задана отмеченная функция.");
                break;
            case FieldOp.Send:
            case FieldOp.Run:
                ShowCommit(demo, g.Action == FieldOp.Send);
                break;
            case FieldOp.Copy:
            case FieldOp.Link:
            case FieldOp.ReviseLink:
            case FieldOp.Move:
                if (g.Action is FieldOp.Link or FieldOp.ReviseLink)
                {
                    if (!Page.Detail) demo.Tap("Enter", "Откройте страницу записи, чтобы получить её собственную ссылку.");
                    demo.Tap("Ctrl+L", "Выделите адрес этой страницы вверху.");
                }
                if (g.Action == FieldOp.Copy && Page.Source.Browser)
                {
                    if (!Page.Detail) demo.Tap("Enter", "Откройте запись. В списке выделена только часть названия.");
                    if (DocumentFor(Page) is { } document)
                    {
                        int button = Array.FindIndex(document.Links, link => link.Copy);
                        int tabs = (button - Page.WebLink + document.Links.Length) % document.Links.Length;
                        if (tabs > 0) demo.Tap("Tab", "Перейдите к команде «Скопировать запись».", tabs);
                    }
                    demo.Tap("Enter", "Скопируйте всю строку вместе с номером и отметкой.");
                }
                else
                {
                    bool move = g.Action == FieldOp.Move;
                    demo.Tap(move ? "Ctrl+X" : "Ctrl+C", move ? "Вырежьте выбранное для переноса." :
                        g.Action is FieldOp.Link or FieldOp.ReviseLink ? "Скопируйте выделенную ссылку." : "Скопируйте выделенное. Оригинал останется на месте.");
                }
                ShowTab(demo, Desk);
                if (g.Action == FieldOp.ReviseLink)
                {
                    demo.Tap("Shift+End", "В письме выделите старый адрес до конца строки.");
                    demo.Tap("Ctrl+V", "Проверьте, что заменилась только ссылка.");
                    break;
                }
                if (UsesNotebook)
                {
                    ShowNotebookCell(demo);
                    demo.Tap("Enter", "Откройте выбранную ячейку для редактирования.");
                }
                demo.Tap("Ctrl+V", "Вставьте содержимое буфера в «" + Desk.Title + "».");
                if (UsesNotebook && g.Row[0][0] is ' ' or '\t')
                {
                    if (g.Count > 1) demo.Tap("Ctrl+A", "Выделите все вставленные строки в ячейке.");
                    else demo.Tap("Ctrl+Home", "Перейдите на вставленную строку.");
                    demo.Tap("Shift+Tab", "Уберите отступ функции. Вставка сохранила его.");
                }
                if (!Desk.Files && !Desk.Editor) ShowCommit(demo, false);
                break;
        }
    }

    private void ShowCommit(LivePreview demo, bool send)
    {
        if (UsesNotebook) ShowNotebookCell(demo);
        demo.Tap(app == "code" || send ? "Ctrl+Enter" : "Enter", send ? "Отправьте собранный пакет в симуляторе." :
            app == "code" ? "Выполните ячейку. Под ней появится результат." : "Подтвердите действие и проверьте результат.");
    }

    private void ShowNotebookCell(LivePreview demo)
    {
        if (SelectedCell == CurrentCell || CurrentCell < 0) return;
        int distance = CurrentCell - SelectedCell;
        demo.Tap(distance > 0 ? "Down" : "Up", "Выберите ячейку задания.", Math.Abs(distance));
    }

    private void ShowTab(LivePreview demo, FieldPage target)
    {
        if (At(target)) return;
        var host = Host(target);
        if (InDesktop && host != Host(Page))
        {
            int targetIndex = Array.IndexOf(Visible, target);
            // Reconstruct earlier steps with identical focus history in both previews.
            if (demo.Recording && demo.WindowFallback && targetIndex >= 0)
            {
                var (key, repeat) = DirectWindowKey(targetIndex);
                demo.Tap(key, $"Перейдите в «{ViewTitle(target)}» внутри тренажёра.", repeat);
                return;
            }
            int n = recent.Select(Host).Distinct().ToList().IndexOf(host);
            if (n > 0) demo.Tap("Alt+Tab", n == 1
                ? $"Переключитесь в «{ViewTitle(Front(host))}» и отпустите Alt."
                : $"Удерживая Alt, нажимайте Tab до окна «{ViewTitle(Front(host))}».", n);
            if (At(target)) return;
        }
        if (target.Editor && app == "code")
        {
            demo.Tap("Ctrl+P", "Откройте быстрый поиск по проекту.");
            demo.Text(target.Title, "Введите имя файла из задания.");
            demo.Tap("Enter", $"Откройте {target.Title}. Смотрите на активную вкладку.");
            return;
        }
        var shortcut = TabKey(target);
        string cue = shortcut.Key == "Ctrl+9" && (target.Browser || target.Kind == "workday")
            ? "Перейдите на последнюю вкладку."
            : shortcut.Key.Contains("Page") ? "Смотрите на активную вкладку." : "Вкладки считаются слева.";
        demo.Tap(shortcut.Key, $"Откройте «{ViewTitle(target)}». {cue}", shortcut.Repeat);
    }

    private void ShowTarget(LivePreview demo, FieldGoal goal)
    {
        int row = goal.Index;
        if (Page.Detail && Page.Cursor != row)
        {
            var route = DirectoryRoute();
            demo.Tap(route.Key, route.Key == "Tab" ? "Выберите ссылку на раздел." : "Вернитесь к списку.", route.Times);
            if (route.Key == "Tab") demo.Tap("Enter", "Откройте весь раздел.");
        }
        if (Page.Source.Browser && goal.Row.Length >= 3 && !Page.Detail)
        {
            // Search the identifying title, not a row number. On each new
            // deal its near match may come first or second in the results.
            string query = BrowserFindText(goal);
            demo.Tap("Ctrl+F", "Откройте поиск по странице. У двух версий название может совпадать.");
            demo.Text(query, "Введите часть названия и сверьте найденную запись.");
            int match = DocumentFor(Page) is { } website
                ? Array.FindIndex(website.Find(query), m => m.Row == row)
                : Array.IndexOf(Hits(query), row);
            if (match > 0) demo.Tap("F3", $"Перейдите к совпадению с отметкой «{goal.Row[2]}».", match);
            demo.Tap("Esc", "Закройте поиск. Найденный фрагмент останется выделенным.");
        }
        else if (TracksEditorSearch)
        {
            demo.Tap("Ctrl+F", "Откройте поиск по текущему документу.");
            demo.Text(goal.EditorSearch, "Введите отличительный фрагмент из задачи.");
            if (Page.Cursor != row)
            {
                var document = Page.Document;
                int[] matches = EditorMatches(document, goal.EditorSearch);
                int current = Array.IndexOf(matches, Math.Min(document.Anchor, document.Caret));
                int target = Array.FindIndex(matches, offset => document.Text.AsSpan(0, offset).Count('\n') == row);
                if (current >= 0 && target >= 0)
                    demo.Tap("F3", "Выберите совпадение в нужной строке.", (target - current + matches.Length) % matches.Length);
            }
            demo.Tap("Esc", "Закройте поиск. Совпадение останется выделенным.");
            demo.Tap("Ctrl+L", "Выделите строку целиком. Повтор добавит следующую.", goal.Count);
        }
        else if (Page.Editor)
        {
            demo.Tap("Ctrl+G", "Вызовите переход к строке по номеру.");
            demo.Text((row + 1).ToString(), $"Введите номер строки — {row + 1}.");
            demo.Tap("Enter", "Перейдите на указанную строку.");
            if (goal.Count > 1 || goal.Action == FieldOp.Copy)
                demo.Tap("Ctrl+L", "Выделите строку целиком. Повтор добавит следующую.", goal.Count);
        }
        else
        {
            if (goal.FileOrder is { } order)
            {
                if (ShowFileOrder(demo, order)) return;
                row = goal.Index;
            }
            if (Page.Cursor != row || Page.Count != 1)
            {
                if (Page.Cursor != 0 || Page.Count != 1)
                    demo.Tap("Home", "Перейдите к началу списка.");
                if (row > 0) demo.Tap("Down", $"Дойдите стрелкой до «{goal.Key}». Номер строки может меняться.", row);
            }
            if (goal.Count > 1)
                demo.Tap("Shift+Down", "Удерживайте Shift, чтобы добавить соседние файлы.", goal.Count - 1);
        }
    }

    private bool ShowFileOrder(LivePreview demo, FieldFileOrder order)
    {
        if (!Page.Files || Visit(Page).Location != null) return false;
        if (Visit(Page.Source).Sort != order.Column)
        {
            if (windows) demo.Tap("Alt+V", "Откройте команды вида.");
            else
            {
                demo.Tap("F10", "Откройте меню текущей папки.");
                demo.Tap("Esc", "Закройте меню. Рамка останется на его кнопке.");
                demo.Tap("Tab", "Перейдите к поиску.");
                demo.Tap("Tab", "Дальше — переключатель списка и сетки.");
                demo.Tap("Tab", "Перейдите на стрелку параметров вида.");
                demo.Tap("Space", "Откройте выбор сортировки.");
            }
            var (action, label) = SortOption(order);
            int choice = Array.FindIndex(Commands(), row => row.Action == action);
            if (choice < 0) return false;
            if (choice > menuIndex) demo.Tap("Down", $"Выберите «{label}».", choice - menuIndex);
            demo.Tap("Enter", "Примените сортировку.");
            if (!windows) demo.Tap("Tab", "Вернитесь к списку файлов.");
        }
        if (Visit(Page.Source).Sort != order.Column) return false;
        bool first = FirstInFileOrder(order);
        string compare = $"Сравните {FileComparison(order)}. Нужный файл {(first ? "в начале" : "в конце")} списка.";
        if (AtTarget()) demo.Frame("", compare);
        else demo.Tap(first ? "Home" : "End", compare);
        return AtTarget();
    }
}
