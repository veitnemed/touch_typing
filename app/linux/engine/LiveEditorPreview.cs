using System;

namespace TouchTypingStudio;

internal sealed partial class SelectionTraining
{
    internal override void Demonstrate(LivePreview demo, int progress)
    {
        // Recreate completed steps on the duplicate deck. Do not copy the
        // learner's typed input, mistakes, partial selections or timer.
        while (!Finished && PreviewIndex < progress)
        {
            int before = PreviewIndex;
            if (Project.Complete) demo.Tap("Enter");
            else ShowPart(demo);
            if (PreviewIndex == before) return;
        }
        if (Finished) return;
        if (Project.Complete)
        {
            demo.Start(Project.Title, "Проект готов. Результат останется в отчёте.");
            demo.Tap("Enter", "Перейдите к следующему проекту.");
            demo.Frame("", Project.Task);
            return;
        }
        string focus = Project switch
        {
            SelectionEditor when Project.Active == 1 => "Пропуск заполнен. Следующий фрагмент ждёт в source.py.",
            SelectionEditor => "В source.py отмечен нужный фрагмент. В main.py его ждёт пустое место.",
            CellProject => "Файлы .ipynb — это блокноты. Считайте вкладки вверху слева направо.",
            DefinitionProject when Project.Active == 1 => "Значение после return попадёт на табло. Вернитесь к месту вызова.",
            DefinitionProject => "Перейдите от вызова к функции, которая даёт текст для афиши.",
            CommentProject => "Знак # в начале строки отключает её. Смените черновик на новое объявление.",
            DiagnosticProject => "Редактор отмечает пропуск между названием и числом. Верните запятую.",
            FileSearchProject search => $"Посмотрите на имя нужного файла — {search.Target}.",
            _ => Project.Task
        };
        demo.Start(Project.Title, focus);
        bool showPair = Project is not SelectionEditor && Project.Solved % 2 == 0;
        ShowPart(demo);
        if (showPair && !Project.Complete) ShowPart(demo);
        if (demo.Count < 3)
            demo.Frame("", Project.Complete ? "Проект готов. Повторите последний шаг самостоятельно." : Project.Task);
    }

    private void ShowPart(LivePreview demo)
    {
        bool first = Project.Solved < 2;
        bool start = Project.Solved % 2 == 0;
        switch (Project)
        {
            case SelectionEditor:
                ShowFragment(demo);
                break;
            case CellProject cell:
                if (start)
                    demo.Tap("Alt+" + (cell.Target + 1), $"Откройте {cell.Files[cell.Target].Name}. В рамке находится ячейка с кодом.");
                else
                    demo.Tap("Ctrl+Enter", first ? "Выполните ячейку. На графике появятся первые пять точек."
                        : "Выполните вторую ячейку, чтобы добавить оставшиеся точки.");
                break;
            case DefinitionProject definition:
                if (start)
                {
                    if (!first) demo.Tap("Down", "Поставьте курсор на имя следующей функции.");
                    demo.Tap("F12", "Откройте определение функции. Её результат записан после return.");
                }
                else demo.Tap(definition.Windows ? "Alt+Left" : "Ctrl+Alt+-", "Вернитесь в card.py к месту вызова.");
                break;
            case CommentProject:
                if (start)
                {
                    var file = Project.Files[Project.Active];
                    int count = file.Text.AsSpan(file.FocusStart, file.FocusEnd - file.FocusStart).Count('\n') + 1;
                    demo.Tap("Ctrl+L", "Выделите отмеченный блок. Каждое нажатие добавляет строку.", count);
                }
                else demo.Tap("Ctrl+/", first ? "В начале каждой строки появится #. Черновик выключен."
                    : "Уберите знак # с новых строк, чтобы сменить объявление.");
                break;
            case DiagnosticProject:
                if (start) demo.Tap("F8", "Перейдите к пропущенному знаку в подсвеченной строке.");
                else demo.Text(",", first ? "Вставьте запятую. Следующее нажатие F8 найдёт второй пропуск."
                    : "Вставьте вторую запятую, чтобы закончить правку.");
                break;
            case FileSearchProject search:
                if (start) demo.Tap("Ctrl+P", "Откройте быстрый поиск по именам файлов.");
                else
                {
                    demo.Text(search.Target[..3], $"Начните вводить имя. Когда {search.Target} наверху, можно остановиться.");
                    demo.Tap("Enter", "Откройте выбранный файл.");
                }
                break;
        }
    }

    private void ShowFragment(LivePreview demo)
    {
        var source = Project.Files[0];
        int left = source.FocusStart, right = source.FocusEnd;
        if (Project.Active != 0) demo.Tap("Ctrl+Tab", "Вернитесь за отмеченным фрагментом в source.py.");
        if (source.Caret != left || source.Anchor != left)
        {
            demo.Tap("Ctrl+Home", "Снимите прежнее выделение и перейдите к началу файла.");
            int line = source.Text.AsSpan(0, left).Count('\n');
            int column = left - source.Text[..left].LastIndexOf('\n') - 1;
            if (line > 0) demo.Tap("Down", $"Дойдите до строки {line + 1} с подсветкой.", line);
            if (column > 0) demo.Tap("Right", "Поставьте курсор перед первым выделенным символом.", column);
        }
        if ((left == 0 || source.Text[left - 1] == '\n') &&
            (right == source.Text.Length || source.Text[right] == '\n'))
        {
            int lines = source.Text.AsSpan(left, right - left).Count('\n') + 1;
            demo.Tap("Ctrl+L", "Выделите отмеченный текст целиком, включая отступы.", lines);
        }
        else demo.Tap("Shift+Right", "Зажмите Shift и выделите только отмеченные символы.", right - left);
        demo.Tap("Ctrl+C", "Скопируйте выделенное. Оригинал останется в source.py.");
        demo.Tap("Ctrl+Tab", "Отпустите Ctrl. В main.py уже выделено место для вставки.");
        demo.Tap("Ctrl+V", "Вставьте фрагмент в пропуск.");
    }
}

internal sealed partial class NightExpressSession
{
    internal override void Demonstrate(LivePreview demo, int progress)
    {
        if (progress == 0)
            demo.Start(Mission.Description, "КОНТУР закрыл эфир. Отправьте альбом поездом. Начните в dispatch.ipynb.");
        demo.Tap("Ctrl+Enter", "Запустите ячейку. Номер нужного заказа появится прямо под ней.");
        while (Solved > 0 && Solved <= Math.Max(1, progress))
        {
            int before = Solved;
            if (progress == before)
                demo.Start(Mission.Description, $"Под ячейкой указан ориентир — {book.Target}. Перейдите к файлу с таблицей.");
            demo.Tap("Alt+" + (before + 1), $"Откройте вкладку {files[before].Name}. Считайте вкладки слева.");
            demo.Tap("Ctrl+F", "Откройте поиск по текущей таблице.");
            demo.Text(book.Target, "Введите значение из блокнота. Подсветка укажет на совпадение.");
            if (before == 3 && Document.Selected.Length > 0)
            {
                string first = Document.Text.Split('\n')[Document.Text.AsSpan(0, Document.Caret).Count('\n')];
                if (first.Split(',') is [_, _, _, var seats] && int.TryParse(seats, out int capacity) && capacity < freight.Quantity)
                    demo.Tap("F3", "Мест мало. Перейдите к другому рейсу в этот город.");
            }
            demo.Tap("Ctrl+L", before == 2 ? "Для этого склада нужны три соседние строки." : "Выделите всю найденную строку.", before == 2 ? 3 : 1);
            demo.Tap("Ctrl+C", "Скопируйте выделение из таблицы.");
            demo.Tap("Alt+1", "Вернитесь на первую вкладку к блокноту.");
            demo.Tap("Ctrl+V", "Вставьте данные в ячейку. Чтобы проверить их, нажмите Ctrl + Enter.");
            if (demo.Recording) break;
            demo.Tap("Ctrl+Enter");
            if (before == Solved) break;
        }
    }
}
