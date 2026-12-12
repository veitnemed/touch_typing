using System;
using System.Linq;
using static TouchTypingStudio.FieldOp;

namespace TouchTypingStudio;

// Run the normal input handlers on a disposable board. The chooser works from
// actual window order, shuffled rows and file identities, not preset positions.
internal sealed partial class FieldBoard
{
    internal override void Demonstrate(LivePreview demo, int progress)
    {
        while (!Finished && Solved < progress)
        {
            int before = Solved;
            ShowGoal(demo, Goal);
            if (before == Solved) break;
        }
        if (Finished) return;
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
        if (g.Action == FieldOp.Restore)
        {
            if (!Page.Browser && Visible.FirstOrDefault(p => p.Browser) is { } browser)
                ShowTab(demo, browser);
            demo.Tap("Ctrl+Shift+T", $"Так возвращают закрытую вкладку «{g.Page.Title}».");
            return;
        }
        if (g.Action == FieldOp.Back)
        {
            demo.Tap(windows ? "Alt+Left" : "Ctrl+Alt+-", "Вернитесь туда, откуда открыли определение.");
            return;
        }

        ShowTab(demo, g.Page);
        if (g.Row != null) ShowTarget(demo, g);
        switch (g.Action)
        {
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
                demo.Tap("F12", "Откройте место, где задана отмеченная функция.");
                break;
            case FieldOp.Send:
            case FieldOp.Run:
                ShowCommit(demo, g.Action == FieldOp.Send);
                break;
            case FieldOp.Copy:
            case FieldOp.Link:
            case FieldOp.Move:
                if (g.Action == FieldOp.Link)
                {
                    if (!Page.Detail) demo.Tap("Enter", "Откройте страницу записи, чтобы получить её собственную ссылку.");
                    demo.Tap("Ctrl+L", "Выделите адрес этой страницы вверху.");
                }
                bool move = g.Action == FieldOp.Move;
                demo.Tap(move ? "Ctrl+X" : "Ctrl+C", move ? "Вырежьте выбранное для переноса." :
                    g.Action == FieldOp.Link ? "Скопируйте выделенную ссылку." : "Скопируйте выделенное. Оригинал останется на месте.");
                ShowTab(demo, Desk);
                demo.Tap("Ctrl+V", "Вставьте содержимое буфера в «" + Desk.Title + "».");
                if (!Desk.Files) ShowCommit(demo, false);
                break;
        }
    }

    private void ShowCommit(LivePreview demo, bool send)
    {
        if (app == "code" && selectedCell < CurrentCell)
            demo.Tap("Down", "Перейдите к следующей ячейке.", CurrentCell - selectedCell);
        demo.Tap(app == "code" || send ? "Ctrl+Enter" : "Enter", send ? "Отправьте собранный пакет в симуляторе." :
            app == "code" ? "Выполните ячейку. Под ней появится результат." : "Подтвердите действие и проверьте результат.");
    }

    private void ShowTab(LivePreview demo, FieldPage target)
    {
        if (At(target)) return;
        var host = Host(target);
        if (InDesktop && host != Host(Page))
        {
            int targetIndex = Array.IndexOf(Visible, target);
            if (demo.WindowFallback && targetIndex >= 0)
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
        int number = Array.IndexOf(Hosted(host), target) + 1;
        string modifier = target.Browser || target.Kind == "workday" ? "Ctrl" : "Alt";
        demo.Tap(modifier + "+" + number, $"Откройте «{ViewTitle(target)}». Вкладки считаются слева.");
    }

    private void ShowTarget(LivePreview demo, FieldGoal goal)
    {
        int row = goal.Index;
        if (Page.Detail && Page.Cursor != row) demo.Tap("Alt+Left", "Вернитесь к списку.");
        if (Page.Editor)
        {
            demo.Tap("Ctrl+G", "Вызовите переход к строке по номеру.");
            demo.Text((row + 1).ToString(), $"Введите номер строки — {row + 1}.");
            demo.Tap("Enter", "Перейдите на указанную строку.");
            if (goal.Count > 1 || goal.Action == FieldOp.Copy)
                demo.Tap("Ctrl+L", "Выделите строку целиком. Повтор добавит следующую.", goal.Count);
        }
        else
        {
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
}
