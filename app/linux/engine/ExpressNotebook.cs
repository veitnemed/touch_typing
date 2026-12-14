using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// The exercise has its own manifest. Executing a cell validates its displayed source against it.
internal sealed record ExpressCopy(int File, bool Selected, bool Found);

internal sealed class ExpressNotebook
{
    internal const int Total = 7;
    private const string Prelude = "# Ночной экспресс · две заявки на отправку\nfrom railway import Dispatch\ndesk = Dispatch()\ndesk.next_order()";
    private readonly ExpressFreight data;
    private readonly Action<bool, ExpressCopy> grade;
    private readonly HashSet<int> loaded = [];
    private object invoice;
    private ExpressFreight.Train firstTrain;

    internal ExpressNotebook(ExpressFreight data, NotebookClipboard clipboard, Action<bool, ExpressCopy> grade)
    {
        this.data = data;
        this.grade = grade;
        Editor = new(Enumerable.Range(0, Total).Select(i => new NotebookCellSource(Id(i), "code", Template(i))),
            clipboard, Evaluate, restart: loaded.Clear);
    }

    internal LiveNotebook Editor { get; }
    internal int Solved { get; private set; }
    internal int CurrentCell => Solved < Total ? Editor.IndexOf(Id(Solved)) : -1;
    internal int Source => Solved < Total ? SourceAt(Solved) : 0;
    internal bool NeedsTemplate
    {
        get
        {
            if (CurrentCell < 0) return false;
            string text = Editor.Source(CurrentCell);
            if (Solved == 0) return text != Prelude;
            string start = Start(Solved) + "\n", end = "\n" + End(Solved);
            return text.Length < start.Length + end.Length || !text.StartsWith(start, StringComparison.Ordinal) ||
                !text.EndsWith(end, StringComparison.Ordinal);
        }
    }
    internal bool Pending => CurrentCell >= 0 && Solved > 0 && Editor.Source(CurrentCell) != Template(Solved) && !Failed;
    internal string PasteHint()
    {
        if (!Editor.Editing) return "Enter — редактировать выбранную ячейку";
        int first = Start(Solved).Length + 1;
        string text = Editor.Source(CurrentCell);
        int last = text.Length - End(Solved).Length - 1;
        if (Editor.Anchor == first && Editor.Caret == last || Editor.Anchor == last && Editor.Caret == first)
            return "Ctrl+V — вставить данные";
        if (Editor.Anchor != first || Editor.Caret < first || Editor.Caret > last)
            return Editor.Caret == 0 && Editor.Anchor == 0 ? "↓ — к строке данных" : "Ctrl+Home — к началу кода";
        return text.AsSpan(Editor.Caret, last - Editor.Caret).Contains('\n')
            ? "Shift+↓ — выделить прежнюю строку" : "Shift+End — выделить прежние данные";
    }

    private bool FromCsv(int step, string value)
    {
        var paste = Editor.Document.Transfer(Id(step));
        return paste?.Origin is ExpressCopy copy && copy.File == SourceAt(step) && paste.Text.Trim('\n') == value;
    }
    internal bool Failed => CurrentCell >= 0 && Editor.Document.Failed(CurrentCell) && !Editor.Document.LiveOutputStale(CurrentCell);
    internal bool HasRejected(string value) => Failed && ReadData(Solved, Editor.Source(CurrentCell)) == value.Trim('\n');
    internal int Prerequisite => Enumerable.Range(0, Solved).FirstOrDefault(index => !loaded.Contains(index), -1);
    private ExpressFreight.Dispatch Batch => data.Shipment(Solved);
    internal int CargoLines => data.Cargo(Batch).Length;
    internal string Capacity => $"{Batch.Quantity} {Seats(Batch.Quantity)}";

    private static string Id(int index) => "dispatch-" + index;
    private static int SourceAt(int step) => step == 0 ? 0 : (step - 1) % 3 + 1;
    private static string Name(int step) => SourceAt(step) switch { 1 => "order", 2 => "cargo", _ => "train" };
    private static string Method(int step) => SourceAt(step) == 3 ? "dispatch" : "check_" + Name(step);
    private static string Start(int step) => Name(step) + " = \"\"\"";
    private static string End(int step) => "\"\"\"\ndesk." + Method(step) + "(" + Name(step) + ")";
    private static string Template(int step) => step == 0 ? Prelude : Start(step) + "\n\n" + End(step);
    private static string ReadData(int step, string source)
    {
        string start = Start(step), end = End(step);
        if (!source.StartsWith(start, StringComparison.Ordinal) || !source.EndsWith(end, StringComparison.Ordinal) ||
            source.Length < start.Length + end.Length) return null;
        return source[start.Length..^end.Length].Trim('\n');
    }

    private static bool IsOrder(ExpressFreight.Dispatch batch, string row) => row == batch.OrderRow;
    private bool IsCargo(ExpressFreight.Dispatch batch, string rows) => rows == string.Join('\n', data.Cargo(batch));
    internal bool AcceptsClipboardRows(string text)
    {
        string rows = text.Trim('\n');
        return Source switch
        {
            1 => IsOrder(Batch, rows),
            2 => IsCargo(Batch, rows),
            3 => Train(rows) is { } train && train.City == Batch.City && train.Seats >= Batch.Quantity,
            _ => false
        };
    }

    private ExpressFreight.Train Train(string row) => data.Trains.FirstOrDefault(train => train.ToString() == row);
    internal bool LacksRoom(string row) => Train(row) is { } train && train.City == Batch.City && train.Seats < Batch.Quantity;
    internal string Target => Source switch { 1 => Batch.Order.ToString(), 2 => Batch.Shelf, 3 => Batch.City, _ => "" };

    private static string Parcels(int count) => (count % 100 is >= 11 and <= 14 ? 0 : count % 10) switch
    {
        1 => "посылка", 2 or 3 or 4 => "посылки", _ => "посылок"
    };

    private static string Seats(int count) => (count % 100 is >= 11 and <= 14 ? 0 : count % 10) switch
    {
        1 => "место", 2 or 3 or 4 => "места", _ => "мест"
    };

    private NotebookEvaluation? Evaluate(NotebookCellSource cell)
    {
        int step = Enumerable.Range(0, Total).FirstOrDefault(i => cell.Id == Id(i), -1);
        if (step < 0) return null;
        if (step > Solved || step > 0 && !loaded.Contains(step - 1))
            return Error("Сначала запустите предыдущую ячейку", false);
        var batch = data.Shipment(step);
        string value = step == 0 ? "" : ReadData(step, cell.Source);
        if (value == null) return Error("Сверьте код с шаблоном. Строки CSV должны быть между тройными кавычками", step == Solved);
        if (step > 0 && step == Solved && !string.IsNullOrEmpty(value) && !FromCsv(step, value))
            return Error("Скопируйте полные строки из таблицы и вставьте их между тройными кавычками", true);
        switch (SourceAt(step))
        {
            case 0:
                if (cell.Source != Prelude) return Error("Восстановите исходный код первой ячейки", step == Solved);
                return Correct($"Заказ №{batch.Order} · {batch.Goods}\nНайдите заказ в orders.csv", step);
            case 1:
                if (!IsOrder(batch, value)) return Error($"Нужна полная строка заказа №{batch.Order} из orders.csv", step == Solved);
                return Correct($"{batch.City}  ·  {batch.Quantity} {Parcels(batch.Quantity)}  ·  ячейка {batch.Shelf}\n" +
                    $"Найдите все строки {batch.Shelf} в warehouse.csv", step);
            case 2:
                if (!IsCargo(batch, value))
                    return Error($"Ячейка {batch.Shelf}  ·  Партия — {batch.Quantity} {Parcels(batch.Quantity)}\nСкопируйте все строки {batch.Shelf} из warehouse.csv", step == Solved);
                return Correct($"✓ Ячейка {batch.Shelf}  ·  Собрано {batch.Quantity} из {batch.Quantity}\n" +
                    $"Найдите поезд в trains.csv  ·  {batch.City}, нужно {batch.Quantity} {Seats(batch.Quantity)}", step);
        }
        var train = Train(value);
        if (train == null) return Error($"Нужна строка поезда до станции {batch.City} из trains.csv", step == Solved);
        if (train.City != batch.City)
            return Error($"Поезд №{train.Number}  ·  Нужное направление — {batch.City}\nВыберите другой поезд в trains.csv", step == Solved);
        if (train.Seats < batch.Quantity)
            return Error($"Поезд №{train.Number}  ·  Свободно {train.Seats} {Seats(train.Seats)}, нужно {batch.Quantity}\nВыберите другой поезд в trains.csv", step == Solved);
        if (step == 3)
            return Correct($"✓ Поезд №{train.Number} · {train.City} · {train.Time}\n" +
                $"Следующий заказ №{data.Second.Order} · {data.Second.Goods}\nНайдите его в orders.csv", step,
                () => firstTrain = train);
        return Correct($"✓ Накладные №{data.First.Order} и №{batch.Order}\n" +
            $"№{train.Number}  ·  {batch.City}  ·  {train.Time}  ·  {batch.Quantity} {Parcels(batch.Quantity)}\nОбе партии в пути.", step,
            () => invoice = new
            {
                batch.Order, train = train.Number, batch.City, train.Time, batch.Quantity,
                firstOrder = data.First.Order, firstCity = data.First.City, firstQuantity = data.First.Quantity,
                firstTrain = firstTrain.Number, firstTime = firstTrain.Time
            });
    }

    private NotebookEvaluation Correct(string output, int step, Action effect = null) => new(new(output), () =>
    {
        loaded.Add(step);
        effect?.Invoke();
        if (step != Solved) return;
        var accepted = step == 0 ? null : Editor.Document.Transfer(Id(step))?.Origin as ExpressCopy;
        Solved++;
        grade(true, accepted);
    });

    private NotebookEvaluation Error(string output, bool score) => new(new("✕ " + output, true),
        score ? () => grade(false, null) : null);

    internal object View => Editor.Snapshot(invoice, Parcels(Batch.Quantity), Parcels(data.First.Quantity), CurrentCell,
        invoice == null ? "" : Id(Total - 1));
}
