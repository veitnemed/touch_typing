using System;

namespace TouchTypingStudio;

// A real selection, a private clipboard and a protected template. Pasting
// matching text is the only scored operation. The route there is up to you.
internal sealed class SelectionEditor : EditorProject
{
    private const string Marker = "░░░░░";
    private readonly AssemblyScript script;
    private readonly AssemblyDocument source, main;
    private string clipboard = "";
    private int? switchTo;

    internal SelectionEditor(AssemblyScript project) : base(project.Title, project.Objective)
    {
        script = project;
        source = new("source.py", project.Source);
        main = new("main.py", project.Template.Replace("░", Marker, StringComparison.Ordinal));
        Files = [source, main];
        FocusNext();
        source.Place(source.FocusStart);
    }

    internal override bool AllowRepeat => true;
    internal override string Output => script.Output;
    internal override ProjectArtifact Artifact
    {
        get
        {
            var card = script.Preview;
            return Preview(card.Kind, card.Caption, card.Start, card.First, card.Second, card.Third);
        }
    }
    internal override string Clipboard => clipboard;
    internal override bool ClipboardReady => !Complete && Matches(clipboard);
    internal override object Switcher => switchTo.HasValue ?
        new { order = new[] { Active, 1 - Active }, selected = switchTo.Value } : null;
    internal override void CancelSwitch() => switchTo = null;
    private string Target => source.Text[source.FocusStart..source.FocusEnd];
    private bool WholeLines => (source.FocusStart == 0 || source.Text[source.FocusStart - 1] == '\n') &&
        (source.FocusEnd == source.Text.Length || source.Text[source.FocusEnd] == '\n');
    private bool Matches(string value) => value == Target || WholeLines && value == Target + "\n";

    internal override string Task
    {
        get
        {
            if (Complete) return "Рабочий файл готов";
            if (ClipboardReady)
                return Active == 0 ? "Перейдите в main.py с готовым фрагментом" : "Вставьте фрагмент в подсвеченный пропуск";
            if (Active == 1) return "Вернитесь в source.py за подсвеченным фрагментом";
            if (Matches(source.Selected)) return "Скопируйте выделенный фрагмент";
            int line = source.Text.AsSpan(0, source.FocusStart).Count('\n') + 1;
            string what = WholeLines ? (Target.Contains('\n') ? $"строки {line}–{line + 1}" : $"строку {line}") :
                $"фрагмент строки {line}";
            return $"Выделите {what} в source.py";
        }
    }

    private string PracticeTip => WholeLines
        ? Target.Contains('\n')
            ? "Чтобы захватить две строки с отступами, поставьте курсор на первую и нажмите Ctrl + L дважды."
            : "Для целой строки используйте Ctrl + L. Тогда в выделение попадут и отступы."
        : "Проверьте края выделения. Ctrl + Shift + → захватит слово, а Shift + ← уберёт лишний символ.";

    private string Mismatch()
    {
        if (clipboard is "\n" or "\r\n" or "\r") return "Только перенос строки ↵. Выделите текст";
        if (clipboard.Trim() == Target.Trim()) return "Проверьте пробелы и отступы по краям выделения";
        if (clipboard.Contains(Target, StringComparison.Ordinal)) return "Захвачен лишний текст. Сузьте выделение в source.py";
        if (Target.Contains(clipboard, StringComparison.Ordinal)) return "Скопирована только часть. Расширьте выделение в source.py";
        return "Нужен фрагмент с янтарной подсветкой в source.py";
    }

    private void FocusNext()
    {
        AssemblyPiece piece = script.Pieces[Solved];
        source.Mark(piece.Start, piece.Start + piece.Length);
        int slot = main.Text.IndexOf(Marker, StringComparison.Ordinal);
        main.Mark(slot, slot + Marker.Length);
        main.FocusSlot();
    }

    private EditorAction Switch(string shortcut)
    {
        ClearFeedback();
        Active = 1 - Active;
        return new(shortcut, "Сменить файл");
    }

    internal override EditorAction ReleaseControl()
    {
        bool change = switchTo.HasValue && switchTo.Value != Active;
        CancelSwitch();
        return change ? Switch("Ctrl + Tab") : default;
    }

    internal override EditorAction Press(EditorKey key)
    {
        if (key.Alt) return default;
        if (key.Ctrl && key.Key == "Tab")
        {
            switchTo = 1 - (switchTo ?? Active);
            return default;
        }
        if (switchTo.HasValue)
        {
            if (key.Key == "Esc") CancelSwitch();
            return default;
        }
        if (key.Motion || key.Control && key.Key == "L") return Move(key);
        if (!key.Control) return default;
        switch (key.Key)
        {
            case "PageUp": case "PageDown": return Switch(key.Label);
            case "C":
                if (Active != 0) return Explain("Фрагменты для сборки находятся в source.py");
                if (source.Anchor == source.Caret) return Explain("Сначала выделите подсвеченный текст");
                clipboard = source.Selected;
                ClearFeedback();
                if (!ClipboardReady)
                {
                    // Let the learner correct the selection before submitting with Paste.
                    // A tentative copy is neither a success nor a second penalty.
                    Feedback = Mismatch();
                    return default;
                }
                return new("Ctrl + C", "Скопировать");
            case "V":
                if (Active == 0) return Explain("Исходник защищён. Вставляйте в main.py");
                if (!main.AtSlot)
                {
                    main.FocusSlot();
                    return Explain("Вернули курсор в пропуск. Повторите вставку");
                }
                if (clipboard.Length == 0) return Explain("Буфер пуст. Скопируйте фрагмент из source.py");
                if (!ClipboardReady) return Miss("Ctrl + V", "Вставить", Mismatch(), PracticeTip);
                // Ctrl+L includes the line ending. The template supplies its own.
                main.Insert(Target);
                clipboard = "";
                var result = Credit("Ctrl + V", "Вставить", Solved + 1 == Parts ?
                    "Рабочий файл готов" : $"Заполнено {Solved + 1} из {Parts} пропусков");
                if (!Complete) FocusNext();
                return result;
            default: return default;
        }
    }

    internal override string Guidance()
    {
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
