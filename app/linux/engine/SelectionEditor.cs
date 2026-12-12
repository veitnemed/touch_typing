using System;

namespace TouchTypingStudio;

// The source is stable throughout a project. A paste is the only operation
// that can edit a file. There is deliberately no sequence of expected keys.
internal sealed class SelectionEditor
{
    internal const int ScriptCount = 5, Parts = 4, Total = ScriptCount * Parts;
    private const string Marker = "░░░░░";
    private readonly AssemblyScript[] scripts;
    private AssemblyDocument source, main;
    private int index;
    private AssemblyScript Project => scripts[index];

    internal SelectionEditor(AssemblyScript[] scripts)
    {
        this.scripts = scripts;
        OpenProject();
    }

    internal int Active { get; private set; }
    internal AssemblyDocument Current => Active == 0 ? source : main;
    internal object[] Files => [source.View, main.View];
    internal int Solved { get; private set; }
    internal int ScriptNumber => index + 1;
    internal int Part => Math.Min(Parts, Solved - index * Parts + 1);
    internal string ScriptTitle => Project.Title;
    internal bool StageComplete => Solved == ScriptNumber * Parts;
    internal bool Finished => Solved == Total;
    internal string Output => StageComplete ? Project.Output : "";
    internal string Clipboard { get; private set; } = "";
    internal string Feedback { get; private set; } = "";
    internal bool Wrong { get; private set; }
    internal int Attempts { get; private set; }
    internal bool ClipboardReady => !StageComplete && Matches(Clipboard);
    private string Target => source.Text[source.FocusStart..source.FocusEnd];
    private bool WholeLines => (source.FocusStart == 0 || source.Text[source.FocusStart - 1] == '\n') &&
        (source.FocusEnd == source.Text.Length || source.Text[source.FocusEnd] == '\n');
    private bool Matches(string value) => value == Target || WholeLines && value == Target + "\n";

    internal string Task
    {
        get
        {
            if (StageComplete) return "Скрипт собран";
            int line = source.Text.AsSpan(0, source.FocusStart).Count('\n') + 1;
            string what = WholeLines ? (Target.Contains('\n') ? $"строки {line}–{line + 1}" : $"строку {line}") :
                $"фрагмент строки {line}";
            return $"Скопируйте {what} из source.py в пропуск main.py";
        }
    }

    internal string PracticeTip => WholeLines
        ? Target.Contains('\n')
            ? "Чтобы захватить две строки с отступами, поставьте курсор на первую и нажмите Ctrl + L дважды."
            : "Для целой строки используйте Ctrl + L. Тогда в выделение попадут и отступы."
        : "Проверьте края выделения. Ctrl + Shift + → захватит слово, а Shift + ← уберёт лишний символ.";

    private string Mismatch()
    {
        if (Clipboard.Trim() == Target.Trim()) return "Проверьте пробелы и отступы по краям выделения";
        if (Clipboard.Contains(Target, StringComparison.Ordinal)) return "Захвачен лишний текст. Сузьте выделение в source.py";
        if (Target.Contains(Clipboard, StringComparison.Ordinal)) return "Скопирована только часть. Расширьте выделение в source.py";
        return "Нужен фрагмент с янтарной подсветкой в source.py";
    }

    private void OpenProject()
    {
        Active = 0;
        source = new("source.py", Project.Source);
        main = new("main.py", Project.Template.Replace("░", Marker, StringComparison.Ordinal));
        Clipboard = "";
        Feedback = "";
        FocusNext();
        source.Place(source.FocusStart);
    }

    internal void Continue()
    {
        if (!StageComplete || Finished) return;
        index++;
        OpenProject();
    }

    private void FocusNext()
    {
        Attempts = 0;
        Wrong = false;
        if (StageComplete)
        {
            source.Mark(-1, -1);
            main.Mark(-1, -1);
            return;
        }
        AssemblyPiece piece = Project.Pieces[Part - 1];
        source.Mark(piece.Start, piece.Start + piece.Length);
        int slot = main.Text.IndexOf(Marker, StringComparison.Ordinal);
        main.Mark(slot, slot + Marker.Length);
        main.FocusSlot();
    }

    internal void Navigate()
    {
        Feedback = "";
        Wrong = false;
    }

    internal void Switch()
    {
        Navigate();
        Active = 1 - Active;
    }

    private void Explain(string message)
    {
        Wrong = false;
        Feedback = message;
        Attempts++;
    }

    internal bool Copy()
    {
        if (Active != 0)
        {
            Explain("Фрагменты для сборки находятся в source.py");
            return false;
        }
        if (source.Anchor == source.Caret)
        {
            Explain("Сначала выделите подсвеченный текст");
            return false;
        }
        Clipboard = source.Selected;
        Navigate();
        if (!ClipboardReady)
            Feedback = Mismatch();
        return true;
    }

    internal bool Paste()
    {
        if (Active == 0) Explain("Исходник защищён. Вставляйте в main.py");
        else if (!main.AtSlot)
        {
            main.FocusSlot();
            Explain("Вернули курсор в пропуск. Повторите вставку");
        }
        else if (Clipboard.Length == 0) Explain("Буфер пуст. Скопируйте фрагмент из source.py");
        else if (!ClipboardReady)
        {
            Explain(Mismatch());
            Wrong = true;
        }
        else
        {
            // Ctrl+L includes the line ending. The template supplies its own.
            main.Insert(Target);
            Clipboard = "";
            Solved++;
            FocusNext();
            Feedback = StageComplete ? "" : "Готово! Следующий фрагмент подсвечен в source.py";
            return true;
        }
        return false;
    }

    internal string Guidance()
    {
        if (StageComplete) return "Enter — следующий проект";
        if (ClipboardReady)
            return Active == 0 ? "Ctrl + Tab → отпустите Ctrl, чтобы открыть main.py" : "Ctrl + V — заполнить пропуск";
        if (Active == 1) return "Ctrl + Tab → отпустите Ctrl, чтобы вернуться в source.py";
        if (Matches(source.Selected)) return "Ctrl + C — скопировать выделение";
        if (WholeLines && Target.Contains('\n') && source.Selected == Target[..(Target.IndexOf('\n') + 1)])
            return "Ещё раз Ctrl + L — добавить вторую строку";
        if (WholeLines)
            return Target.Contains('\n') ? "На первой подсвеченной строке нажмите Ctrl + L дважды" :
                "Стрелки ↑ ↓ — к подсветке, Ctrl + L — выделить строку";
        return "Стрелки — к фрагменту. Shift + ← или → — выделить, Ctrl + Shift + → — до конца слова";
    }
}
