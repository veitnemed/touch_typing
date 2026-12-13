using System;
using System.Linq;

namespace TouchTypingStudio;

// The visible notebook is a projection. Only validated CSV rows ever reach
// the two waybills. No code or expression from the clipboard is executed.
internal sealed class ExpressNotebook(ExpressFreight data)
{
    internal const int Total = 7;
    private readonly string[] values = new string[Total];
    private readonly string[] outputs = new string[Total];
    private readonly int[] runs = new int[Total];
    private int executions;
    private object invoice;
    private ExpressFreight.Train firstTrain;
    internal int Selected { get; private set; }
    internal int Solved { get; private set; }
    internal bool HasRejected(string value) => Failed && values[Solved] == value;
    internal bool Pending => Solved < Total && values[Solved] != null && runs[Solved] == 0;
    internal bool Failed => Solved < Total && runs[Solved] > 0;
    internal int Source => Solved == 0 || Solved == Total ? 0 : (Solved - 1) % 3 + 1;
    private ExpressFreight.Dispatch Batch => data.Shipment(Solved);
    internal int CargoLines => data.Cargo(Batch).Length;
    internal string Capacity => $"{Batch.Quantity} {Seats(Batch.Quantity)}";

    private ExpressFreight.Train Train(string row) => data.Trains.FirstOrDefault(train => train.ToString() == row);
    internal bool LacksRoom(string row) => Train(row) is { } train &&
        train.City == Batch.City && train.Seats < Batch.Quantity;
    internal string Target => Source switch
    {
        1 => Batch.Order.ToString(), 2 => Batch.Shelf, 3 => Batch.City, _ => ""
    };
    private static string Parcels(int count) => (count % 100 is >= 11 and <= 14 ? 0 : count % 10) switch
    {
        1 => "посылка", 2 or 3 or 4 => "посылки", _ => "посылок"
    };

    internal void Move(int direction) =>
        Selected = Math.Clamp(Selected + direction, 0, Math.Clamp(Solved, 2, Total - 1));

    internal void Paste(string text)
    {
        Selected = Solved;
        values[Selected] = text;
        outputs[Selected] = null;
        runs[Selected] = 0;
    }

    private string Code(int i)
    {
        if (i == 0) return "# Ночной экспресс · две заявки на отправку\nfrom railway import Dispatch\ndesk = Dispatch()\ndesk.next_order()";
        string text = values[i] ?? "";
        string quote = text.Contains('\n') ? "\"\"\"" : "\"";
        string name = ((i - 1) % 3) switch { 0 => "order", 1 => "cargo", _ => "train" };
        string method = name == "train" ? "dispatch" : "check_" + name;
        return $"{name} = {quote}{text}{quote}\ndesk.{method}({name})";
    }

    private static string Seats(int count) => (count % 100 is >= 11 and <= 14 ? 0 : count % 10) switch
    {
        1 => "место", 2 or 3 or 4 => "места", _ => "мест"
    };

    internal bool Run()
    {
        int i = Solved;
        runs[i] = ++executions;
        var batch = Batch;
        string text = values[i];
        switch (Source)
        {
            case 0:
                outputs[i] = $"Заказ №{batch.Order} · {batch.Goods}\nНайдите заказ в orders.csv";
                break;
            case 1:
                if (text != batch.OrderRow)
                    return Error($"Нужна полная строка заказа №{batch.Order} из orders.csv");
                outputs[i] = $"{batch.City}  ·  {batch.Quantity} {Parcels(batch.Quantity)}  ·  ячейка {batch.Shelf}\n" +
                    $"Найдите все строки {batch.Shelf} в warehouse.csv";
                break;
            case 2:
                if (text != string.Join('\n', data.Cargo(batch)))
                    return Error($"Ячейка {batch.Shelf}  ·  Партия — {batch.Quantity} {Parcels(batch.Quantity)}\nСкопируйте все строки {batch.Shelf} из warehouse.csv");
                outputs[i - 1] = $"Заказ №{batch.Order}  ·  {batch.City}  ·  {batch.Quantity} {Parcels(batch.Quantity)}";
                outputs[i] = $"✓ Ячейка {batch.Shelf}  ·  Собрано {batch.Quantity} из {batch.Quantity}";
                break;
            case 3:
                var train = Train(text);
                if (train == null) return Error($"Нужна строка поезда до станции {batch.City} из trains.csv");
                if (train.City != batch.City)
                    return Error($"Поезд №{train.Number}  ·  Нужное направление — {batch.City}\nВыберите другой поезд в trains.csv");
                if (train.Seats < batch.Quantity)
                    return Error($"Поезд №{train.Number}  ·  Свободно {train.Seats} {Seats(train.Seats)}, нужно {batch.Quantity}\nВыберите другой поезд в trains.csv");
                if (i == 3)
                {
                    firstTrain = train;
                    outputs[i] = $"✓ Поезд №{train.Number} · {train.City} · {train.Time}\n" +
                        $"Следующий заказ №{data.Second.Order} · {data.Second.Goods}\nНайдите его в orders.csv";
                    break;
                }
                invoice = new
                {
                    batch.Order, train = train.Number, batch.City, train.Time, batch.Quantity,
                    firstOrder = data.First.Order, firstCity = data.First.City, firstQuantity = data.First.Quantity,
                    firstTrain = firstTrain.Number, firstTime = firstTrain.Time
                };
                outputs[i] = $"✓ Накладные №{data.First.Order} и №{batch.Order}\n№{train.Number}  ·  {batch.City}  ·  {train.Time}  ·  {batch.Quantity} {Parcels(batch.Quantity)}\nОбе партии в пути.";
                break;
        }
        Solved++;
        return true;
    }

    private bool Error(string description)
    {
        outputs[Solved] = "✕ " + description;
        return false;
    }

    private string Output(int i) => Source == 3 && i == Solved - 1 && values[Solved] == null
        ? outputs[i] + $"\nНайдите поезд в trains.csv  ·  {Batch.City}, нужно {Capacity}"
        : outputs[i] ?? "";

    internal object View => new
    {
        Selected, count = Total, invoice,
        QuantityLabel = Parcels(Batch.Quantity), firstQuantityLabel = Parcels(data.First.Quantity),
        cells = Enumerable.Range(0, Total).Select(i => new
        {
            code = Code(i), execution = runs[i], output = Output(i),
            status = i < Solved ? "success" : runs[i] == 0 ? "idle" : "error",
            pasted = values[i] != null
        })
    };
}
