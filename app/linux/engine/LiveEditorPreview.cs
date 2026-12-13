using System;

namespace TouchTypingStudio;

internal sealed partial class SelectionTraining
{
    internal void MatchDiagnosticPreview(SelectionTraining live)
    {
        if (live.Project is DiagnosticProject original && deck[live.index] is DiagnosticProject preview)
            preview.MatchPreviewStart(original);
    }

    internal override void Demonstrate(LivePreview demo, int progress)
    {
        // Recreate completed steps on the duplicate deck. Do not copy the
        // learner's typed input, mistakes, partial selections or timer.
        while (!Finished && PreviewIndex < progress)
        {
            int before = PreviewIndex;
            ShowPart(demo);
            if (PreviewIndex == before) return;
        }
        if (Finished) return;
        string focus = Project switch
        {
            SelectionEditor when Project.Active == 1 => "Пропуск заполнен. Следующий фрагмент ждёт в source.py.",
            SelectionEditor => "В source.py отмечен нужный фрагмент. В main.py его ждёт пустое место.",
            CellProject => "Файлы .ipynb — это блокноты. Считайте вкладки вверху слева направо.",
            DefinitionProject when Project.Active == 1 => "Здесь функция формирует результат. Вернитесь к месту вызова.",
            DefinitionProject => "Найдите в исходном модуле значение, которое получает этот вызов.",
            CommentProject => "Знак # в начале строки отключает её, сохраняя текст в файле.",
            DiagnosticProject => "F8 переходит к следующей проблеме, Shift+F8 — к предыдущей. Сверьте подсвеченное место.",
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
                    demo.Tap("F12", "Откройте определение функции. Строка return задаёт результат вызова.");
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
                else demo.Tap("Ctrl+/", first ? "В начале каждой строки появится #. Временный блок выключен."
                    : "Уберите знак # с рабочих строк, чтобы они снова выполнялись.");
                break;
            case DiagnosticProject:
                if (start) demo.Tap("F8", "Откройте следующую проблему от текущего положения курсора.");
                else demo.Text(",", first ? "Вставьте запятую. F8 найдёт оставшийся пропуск."
                    : "Вставьте запятую и проверьте готовый файл.");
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
        {
            demo.Start(Mission.Description, "Первая ячейка запрашивает заказ.");
            demo.Tap("Ctrl+Enter", "Номер заказа появился под ячейкой.");
            demo.Tap("Alt+2", $"В таблице заказов понадобится номер {book.Target}.");
            return;
        }
        demo.Tap("Ctrl+Enter");
        while (Solved > 0 && Solved <= progress)
        {
            int before = Solved, tab = book.Source;
            if (progress == before)
                demo.Start(Mission.Description, tab switch
                {
                    1 => $"Найдите заказ №{book.Target}.",
                    2 => $"Для отправки нужны все строки склада с отметкой {book.Target}.",
                    _ => $"{book.Target} · в поезде нужно {book.Capacity}."
                });
            demo.Tap("Alt+" + (tab + 1), $"Откройте вкладку {files[tab].Name}. Считайте вкладки слева.");
            demo.Tap("Ctrl+F", "Откройте поиск по текущей таблице.");
            demo.Text(book.Target, "Введите значение из блокнота. Подсветка укажет на совпадение.");
            if (tab == 3 && book.LacksRoom(CurrentRow()))
                demo.Tap("F3", "Мест мало. Сравните с другим поездом в этот город.");
            demo.Tap("Esc", "Закройте поле поиска. Найденная строка остаётся в редакторе.");
            demo.Tap("Ctrl+L", tab == 2 ? $"Выделите подряд все строки склада. Их здесь {book.CargoLines}." : "Выделите всю найденную строку.", tab == 2 ? book.CargoLines : 1);
            demo.Tap("Ctrl+C", "Скопируйте выделение из таблицы.");
            demo.Tap("Alt+1", "Вернитесь на первую вкладку к блокноту.");
            int distance = book.CurrentCell - book.Editor.Selected;
            if (distance != 0) demo.Tap(distance > 0 ? "Down" : "Up", "Выберите следующую ячейку задания.", Math.Abs(distance));
            demo.Tap("Enter", "Откройте выбранную ячейку для редактирования.");
            demo.Tap("Down", "Поставьте курсор на пустую строку между тройными кавычками.");
            demo.Tap("Ctrl+V", "Строки оказались внутри кавычек.");
            demo.Tap("Ctrl+Enter", tab switch
            {
                1 => "Под заказом появилась ячейка склада.",
                2 => "Партия собрана. Теперь известны станция и число мест.",
                _ => before + 1 == Total ? "Обе партии отправлены. Ниже — накладная." : "Первый заказ отправлен. Под ним виден следующий."
            });
            if (demo.Recording || before == Solved) break;
        }
    }
}
