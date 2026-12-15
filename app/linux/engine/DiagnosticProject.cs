using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TouchTypingStudio;

internal sealed partial class DiagnosticProject : EditorProject
{
    private sealed record ProblemRow(string Id, string Kind, string File, int FileIndex, int Line,
                                     int Column, string Message, string Severity, bool Expanded);

    // The JSON provider marks the following token for a missing separator.
    // The whole token is selected on Enter. F8 leaves a collapsed caret.
    private sealed class Diagnostic
    {
        internal readonly RepairFile File;
        internal readonly int Slot, Offset, End;
        internal readonly char Sign;
        internal readonly string Broken;

        internal Diagnostic(RepairFile file)
        {
            File = file;
            Slot = file.Slot;
            Sign = file.Sign;
            Broken = file.Template[..Slot] + file.Damage + file.Template[(Slot + 2)..];
            Offset = Slot;
            if (file.Damage.Length != 0)
            {
                End = Slot + file.Damage.Length;
                return;
            }

            while (Offset < Broken.Length && Broken[Offset] == ' ') Offset++;
            // All our repair cases have a valid next JSON value or property
            // name. Read exactly one token, including escapes and quotes.
            var bytes = System.Text.Encoding.UTF8.GetBytes(Broken[Offset..]);
            var reader = new Utf8JsonReader(bytes);
            if (!reader.Read()) throw new InvalidOperationException(file.Name);
            End = Offset + System.Text.Encoding.UTF8.GetCharCount(bytes, 0, (int)reader.BytesConsumed);
        }
    }

    private readonly Diagnostic[] diagnostics;
    private readonly bool[] expanded = [true, true];
    private readonly int first;
    private readonly int series, material;
    private readonly bool requirePanelFirst;
    private readonly bool requirePanelSecond;
    private bool open;
    private string selected;
    internal bool ProblemsFocused { get; private set; }
    internal int Activity { get; private set; }
    private int TargetFile => Solved < 2 ? first : 1 - first;
    private Diagnostic TargetIssue => diagnostics[TargetFile];
    private bool Seeking => Solved % 2 == 0;
    private bool NeedsPanel => Solved == 0 ? requirePanelFirst : requirePanelSecond;
    internal string TargetName => TargetIssue.File.Name;
    private bool Pending(int file) => Files[file].Text == diagnostics[file].Broken;
    internal override bool AllowRepeat => true;

    private static string RepairAbility(char sign) => $"repair-{(int)sign}";

    // Only the repair itself is evidence about the sign. Reaching a problem,
    // changing tabs or asking about navigation must not choose the next sign.
    internal LiveOpportunity? RepairOpportunity => Seeking || Complete ? null :
        new(RepairAbility(TargetIssue.Sign), (Solved < 2 ? requirePanelFirst : requirePanelSecond) ? "panel" : "editor",
            series * Parts + Solved, Material: material);

    internal static (int Slot, char? Sign) PlanReview(int[] hand, LiveAdaptation adaptation)
    {
        adaptation.Enter(hand[0]);
        foreach (var (ability, condition, prior) in adaptation.ReadyAfter(Parts))
        {
            // After F8, practise with a selection from Problems. After the
            // panel, find the marker backwards from the end of the document.
            // Keep the first and last projects fixed across deck boundaries.
            int slot = condition == "panel" ? 2 : 1;
            for (int i = slot; i < hand.Length - 1; i++)
            {
                if (hand[i] == prior) continue;
                var pair = Bank[hand[i]];
                var target = RepairAbility(pair.First.Sign) == ability ? pair.First :
                             RepairAbility(pair.Second.Sign) == ability ? pair.Second : null;
                if (target == null) continue;
                // Stable rotation: a retry never displaces another project.
                int chosen = hand[i];
                Array.Copy(hand, slot, hand, slot + 1, i - slot);
                hand[slot] = chosen;
                return (slot, target.Sign);
            }
        }
        return default;
    }

    internal DiagnosticProject(int source, int index, Random random, int? openingFile, char? review)
        : base(Bank[source].Title, Bank[source].Objective)
    {
        material = source;
        var deal = Bank[source];
        series = index;
        var pair = new[] { deal.First, deal.Second };
        if (index != 0 && random.Next(2) == 1) Array.Reverse(pair);
        if (index == 0 && openingFile == null) pair = pair.Select(StarterComma).ToArray();
        diagnostics = pair.Select(item => new Diagnostic(item)).ToArray();
        Files = diagnostics.Select(issue => new AssemblyDocument(issue.File.Name, issue.Broken)).ToArray();
        first = index == 0 ? openingFile ?? 0 : random.Next(2);
        if (review.HasValue) first = Array.FindIndex(pair, file => file.Sign == review.Value);
        requirePanelFirst = index is 1 or 3 || index == 4 && first == 1;
        requirePanelSecond = index == 2 || index == 4 && !requirePanelFirst;
        Active = index is 1 or 3 ? 1 - first : first;
        if (index is 2 or 4) Current.Place(Current.Text.Length);
        if (index is 2 or 3)
        {
            open = true;
            selected = FileId(1 - first);
        }
        if (index == 3)
        {
            expanded[first] = false;
            ProblemsFocused = true;
        }
    }

    private static RepairFile StarterComma(RepairFile file)
    {
        // Keep the actual data in the opening pair. A complete row break
        // separates two top-level fields, never two entries inside an array.
        string template = file.Template.Replace("░", "", StringComparison.Ordinal);
        int boundary = template.IndexOf(",\n  \"", StringComparison.Ordinal);
        return Comma(file.Name, file.Label, template.Insert(boundary, "░"), file.SummaryKey);
    }

    private static string FileId(int file) => $"file-{file}";
    private static string ProblemId(int file) => $"problem-{file}";

    private ProblemRow[] Rows()
    {
        var rows = new List<ProblemRow>();
        for (int file = 0; file < Files.Length; file++)
        {
            if (!Pending(file)) continue;
            var doc = Files[file];
            var issue = diagnostics[file];
            rows.Add(new(FileId(file), "file", doc.Name, file, 0, 0, "", "", expanded[file]));
            if (expanded[file])
            {
                int line = doc.Text.AsSpan(0, issue.Offset).Count('\n') + 1;
                int column = issue.Offset - doc.Text[..issue.Offset].LastIndexOf('\n');
                rows.Add(new(ProblemId(file), "problem", doc.Name, file, line, column, issue.File.Message, "error", false));
            }
        }
        return rows.ToArray();
    }

    internal object Problems => new
    {
        open, focus = ProblemsFocused ? "problems" : "editor", selected,
        errors = Enumerable.Range(0, Files.Length).Count(Pending), rows = Rows()
    };

    internal override string Task => Seeking
        ? NeedsPanel ? $"В панели «Проблемы» откройте ошибку в «{TargetName}»."
            : $"Перейдите к ошибке в «{TargetName}»."
        : RepairTask(TargetIssue);

    private static string RepairTask(Diagnostic issue)
    {
        if (issue.File.Damage.Length > 0) return $"Замените {issue.File.Damage} на {issue.Sign} в «{issue.File.Name}».";
        string before = issue.Broken[issue.Offset..issue.End].Trim('"');
        string sign = issue.Sign == ',' ? "запятую" : "двоеточие";
        return $"Вставьте {sign} перед «{before}» в «{issue.File.Name}».";
    }

    internal override string Guidance()
    {
        if (Complete) return "";
        if (ProblemsFocused || Seeking && NeedsPanel)
        {
            if (!ProblemsFocused) return "Ctrl+Shift+M откроет панель «Проблемы».";
            if (!expanded[TargetFile]) return "Выберите нужный файл стрелками и раскройте его клавишей →.";
            return "Выберите строку со значком ошибки ↑ ↓ и нажмите Enter.";
        }
        if (Seeking && open && Active != TargetFile)
            return "Ctrl+Shift+M вернёт в панель «Проблемы». Выберите ошибку и нажмите Enter.";
        if (Seeking) return series == 0
            ? "F8 перейдёт к следующей ошибке. По имени файла ищите в панели «Проблемы»."
            : "F8 перейдёт к следующей ошибке, Shift+F8 — к предыдущей.";
        if (Active != TargetFile) return "Вернитесь к нужному файлу через панель «Проблемы».";
        if (TargetIssue.File.Damage.Length != 0)
        {
            if (AtRepair(TargetIssue)) return "Введите ] в английской раскладке. Она заменит выделенную скобку.";
            if (Current.Anchor == Current.Caret && Current.Caret == TargetIssue.Offset)
                return "Shift+→ выделит скобку справа. Замените её на ].";
            if (Current.Anchor == Current.Caret && Current.Caret == TargetIssue.End)
                return "Shift+← выделит скобку слева. Замените её на ].";
            return "В панели «Проблемы» откройте ошибку. Скобка будет выделена.";
        }
        if (!AtRepair(TargetIssue) && (Current.Anchor == Current.Caret || Math.Min(Current.Anchor, Current.Caret) != TargetIssue.Offset))
            return $"Нужен знак «{TargetIssue.Sign}» перед отметкой. Ctrl+Home, затем F8 вернут к её началу.";
        if (Current.Anchor != Current.Caret) return $"Стрелка ← поставит курсор перед выделением. Введите «{TargetIssue.Sign}».";
        return TargetIssue.Sign switch
        {
            ',' => "Вставьте запятую. EN — справа от M, RU — Shift + клавиша с точкой.",
            ':' => "Вставьте двоеточие. EN — Shift + клавиша справа от L, RU — Shift + 6.",
            _ => $"Вставьте «{TargetIssue.Sign}» в отмеченном месте."
        };
    }

    internal override ProjectArtifact Artifact => Preview("receipt", "ПРОВЕРКА НАСТРОЕК",
        "Два файла ждут проверки", $"Найдена ошибка · {diagnostics[first].File.Name}",
        $"Исправлено · {diagnostics[first].File.Name}", $"Найдена ошибка · {diagnostics[1 - first].File.Name}");

    internal override string Output => Complete ? string.Join(" · ", diagnostics.Select((issue, file) =>
    {
        using var json = JsonDocument.Parse(Files[file].Text);
        var value = json.RootElement.GetProperty(issue.File.SummaryKey);
        string text = value.ValueKind == JsonValueKind.Array ? string.Join(", ", value.EnumerateArray()) : value.ToString();
        return $"{issue.File.Label}: {text}";
    })) : "";

    internal override string FileName => string.Join(" + ", Files.Select(file => file.Name));
    internal override string Code
    {
        get
        {
            var bundle = new JsonObject();
            foreach (var file in Files) bundle.Add(file.Name, JsonNode.Parse(file.Text));
            return bundle.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }
    }

    private void Reveal(int file, bool selectRange)
    {
        var issue = diagnostics[file];
        bool crossFile = Active != file;
        Active = file;
        // A cross-file F8 lands after the range in the JSON editor. A fresh
        // in-file navigation lands at its start, without selecting text.
        bool keepEnd = !selectRange && !crossFile && Current.Caret == issue.End &&
            Current.Anchor == Current.Caret && Current.FocusStart == issue.Offset;
        Current.Place(!selectRange && (crossFile || keepEnd) ? issue.End : issue.Offset);
        if (selectRange) Current.Place(issue.End, true);
        Current.Mark(issue.Offset, issue.End);
    }

    private void FocusProblems()
    {
        if (ProblemsFocused)
        {
            open = false;
            ProblemsFocused = false;
        }
        else
        {
            open = true;
            ProblemsFocused = true;
            selected ??= Rows().FirstOrDefault()?.Id;
        }
        Activity++;
        ClearFeedback();
    }

    private void ChangeSelection(ProblemRow row)
    {
        if (selected == row.Id) return;
        selected = row.Id;
        if (row.Kind == "problem") Reveal(row.FileIndex, selectRange: true);
        Activity++;
        ClearFeedback();
    }

    private EditorAction OpenProblem(int file, bool panel, bool backwards = false)
    {
        var before = (Active, Current.Caret, Current.Anchor, Current.FocusStart);
        Reveal(file, selectRange: panel);
        ProblemsFocused = false;
        bool moved = before != (Active, Current.Caret, Current.Anchor, Current.FocusStart);
        if (panel || moved) Activity++;
        ClearFeedback();
        string shortcut = panel ? "Enter" : backwards ? "Shift + F8" : "F8";
        if (!Seeking || !panel && !moved) return default;
        if (file != TargetFile)
            return panel ? Miss(shortcut, "Строка в панели «Проблемы»", "Открыт другой файл. Вернитесь в панель «Проблемы».") : default;
        if (NeedsPanel && !panel)
        {
            Feedback = "Место найдено. Для этого задания откройте запись из панели «Проблемы».";
            return default;
        }
        int line = Current.Text.AsSpan(0, diagnostics[file].Offset).Count('\n') + 1;
        return Credit(shortcut, panel ? "Строка в панели «Проблемы»" : "Переход к ошибке", $"Строка {line} · {Current.Name}");
    }

    private EditorAction PanelKey(EditorKey key)
    {
        if (!key.Bare) return default;
        var rows = Rows();
        int position = Array.FindIndex(rows, row => row.Id == selected);
        if (position < 0) return default;
        var row = rows[position];
        if (key.Key is "Up" or "Down" or "Home" or "End")
        {
            int next = key.Key switch
            {
                "Home" => 0, "End" => rows.Length - 1,
                "Up" => Math.Max(position - 1, 0), _ => Math.Min(position + 1, rows.Length - 1)
            };
            ChangeSelection(rows[next]);
        }
        else if (row.Kind == "file" && (key.Enter || key.Key is "Left" or "Right"))
        {
            bool unfold = key.Enter ? !row.Expanded : key.Key == "Right";
            if (row.Expanded != unfold)
            {
                expanded[row.FileIndex] = unfold;
                Activity++;
                ClearFeedback();
            }
            else if (unfold) ChangeSelection(rows[position + 1]);
        }
        else if (row.Kind == "problem" && key.Key == "Left")
            ChangeSelection(rows[position - 1]);
        else if (row.Kind == "problem" && key.Enter)
            return OpenProblem(row.FileIndex, panel: true);
        return default;
    }

    private EditorAction WalkMarkers(bool backwards)
    {
        int[] files = Enumerable.Range(0, Files.Length).Where(Pending)
            .OrderBy(file => Files[file].Name, StringComparer.OrdinalIgnoreCase).ToArray();
        int Compare(int file)
        {
            if (file != Active) return StringComparer.OrdinalIgnoreCase.Compare(Files[file].Name, Current.Name);
            var issue = diagnostics[file];
            if (Current.FocusStart == issue.Offset && Current.Caret >= issue.Offset && Current.Caret <= issue.End)
                return 0;
            return issue.Offset.CompareTo(Current.Caret);
        }
        int next = backwards ? files.LastOrDefault(file => Compare(file) < 0, files[^1]) :
            files.FirstOrDefault(file => Compare(file) > 0, files[0]);
        return OpenProblem(next, panel: false, backwards);
    }

    private bool AtRepair(Diagnostic issue)
    {
        if (Active != TargetFile) return false;
        int start = Math.Min(Current.Anchor, Current.Caret);
        int end = Math.Max(Current.Anchor, Current.Caret);
        return issue.File.Damage.Length == 0
            ? start == end && start >= issue.Slot && start <= issue.Offset
            : start == issue.Offset && end == issue.End;
    }

    internal override EditorAction Press(EditorKey key)
    {
        if (key.Key == "M" && key.Ctrl && key.Shift && !key.Alt)
        {
            FocusProblems();
            return default;
        }
        if (ProblemsFocused) return PanelKey(key);
        if (key.Key == "F8" && !key.Ctrl && !key.Alt) return WalkMarkers(key.Shift);
        if (key.Motion)
        {
            if (!key.Alt && !(key.Ctrl && key.Key is "Up" or "Down"))
            {
                var before = (Current.Caret, Current.Anchor);
                Current.Move(key.Key, key.Ctrl, key.Shift);
                if (before != (Current.Caret, Current.Anchor)) { Activity++; ClearFeedback(); }
            }
            return default;
        }
        if (key.Printable is not char typed) return default;
        if (Seeking) return Miss("Диагностика", "Переход к ошибке", "Сначала перейдите к ошибке.");
        var issue = TargetIssue;
        if (!AtRepair(issue)) return Miss(issue.Sign.ToString(), "Исправление знака",
            Active != TargetFile ? "Открыт другой файл." :
            issue.File.Damage.Length > 0 ? "Сначала выделите скобку." : "Поставьте курсор перед отмеченным фрагментом.");
        if (typed != issue.Sign)
            return Miss(issue.Sign.ToString(), "Исправление знака",
                issue.Sign == ']' && typed is 'ъ' or 'Ъ' ? "Сейчас введена буква «ъ». Для ] переключитесь на EN." :
                issue.Sign == ':' && typed is 'ж' or 'Ж' ? "В русской раскладке двоеточие набирается через Shift+6." :
                issue.Sign == ',' && typed is 'б' or 'Б' ? "В русской раскладке запятая набирается через Shift и точку." :
                $"Здесь нужен знак «{issue.Sign}».");
        Current.Mark(Math.Min(Current.Anchor, Current.Caret), Math.Max(Current.Anchor, Current.Caret));
        Current.Insert(issue.Sign.ToString());
        Current.Mark(-1, -1);
        using var valid = JsonDocument.Parse(Current.Text);
        var visible = Rows();
        if (selected != null && !visible.Any(row => row.Id == selected)) selected = visible.FirstOrDefault()?.Id;
        return Credit(issue.Sign.ToString(), "Исправление знака", $"Исправлено · {Current.Name}");
    }
}
