using System;

namespace TouchTypingStudio;

internal sealed partial class DiagnosticProject
{
    internal void CopyWorkspace(DiagnosticProject live)
    {
        Active = live.Active;
        open = live.open;
        selected = live.selected;
        ProblemsFocused = live.ProblemsFocused;
        live.expanded.CopyTo(expanded, 0);
        for (int i = 0; i < Files.Length; i++)
        {
            var original = live.Files[i];
            var document = new AssemblyDocument(original.Name, original.Text);
            document.Place(original.Anchor);
            document.Place(original.Caret, true);
            document.Mark(original.FocusStart, original.FocusEnd);
            Files[i] = document;
        }
        CopyConfirmedSteps(live);
    }

    internal void Demonstrate(LivePreview demo)
    {
        if (Complete) return;
        var issue = TargetIssue;
        demo.Start(Task, ProblemsFocused ? "Стрелки сейчас перемещают выбор в списке."
            : Seeking ? "В панели «Проблемы» ошибки сгруппированы по файлам."
            : issue.File.Damage.Length == 0 ? "Знак пропущен перед отмеченным фрагментом."
            : "Неверная скобка отмечена в строке.");
        if (Seeking || ProblemsFocused || !AtRepair(issue) && Active != TargetFile)
            ShowProblemRow(demo);
        if (!AtRepair(issue) && issue.File.Damage.Length == 0)
        {
            if (Current.Anchor != Current.Caret && Math.Min(Current.Caret, Current.Anchor) == issue.Offset)
                demo.Tap("Left", "Стрелка ← ставит курсор перед выделением.");
            else
            {
                demo.Tap("Ctrl+Home", "Курсор в начале файла.");
                demo.Tap("F8", "F8 поставил курсор перед отмеченным фрагментом.");
            }
        }
        else if (!AtRepair(issue) && Current.Anchor == Current.Caret && Current.Caret == issue.Offset)
            demo.Tap("Shift+Right", "Справа выделена одна скобка.");
        else if (!AtRepair(issue) && Current.Anchor == Current.Caret && Current.Caret == issue.End)
            demo.Tap("Shift+Left", "Слева выделена одна скобка.");
        if (!AtRepair(issue)) ShowProblemRow(demo);
        if (AtRepair(issue))
            demo.Text(issue.Sign.ToString(), open ? "Знак исправлен. Ошибка исчезла из списка." : "Знак исправлен. В этой строке ошибок нет.");
        if (demo.Count < 3) demo.Frame("", Complete ? "Оба файла прошли проверку." : "Редактор обновил список проблем.");
    }

    private void ShowProblemRow(LivePreview demo)
    {
        if (!ProblemsFocused) demo.Tap("Ctrl+Shift+M", "Фокус в панели «Проблемы».");
        if (!expanded[TargetFile])
        {
            ShowSelection(demo, FileId(TargetFile));
            demo.Tap("Right", $"Под {TargetIssue.File.Name} появилась строка ошибки.");
        }
        ShowSelection(demo, ProblemId(TargetFile));
        demo.Tap("Enter", "Фокус снова в редакторе. Выделено место ошибки.");
    }

    private void ShowSelection(LivePreview demo, string id)
    {
        var rows = Rows();
        int current = Array.FindIndex(rows, row => row.Id == selected);
        int target = Array.FindIndex(rows, row => row.Id == id);
        int delta = target - current;
        if (delta != 0)
            demo.Tap(delta > 0 ? "Down" : "Up", rows[target].Kind == "file" ? "Выбран файл с ошибкой."
                : "Строка с ошибкой уже видна. Стрелки по-прежнему управляют списком.", Math.Abs(delta));
    }
}
