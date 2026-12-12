using System;
using System.Linq;

namespace TouchTypingStudio;

// Cells show Python source, but only the three typed CSV submissions can
// change this model. Never interpret the contents of the virtual clipboard.
internal sealed class ExpressNotebook(ExpressFreight data)
{
    internal const int Total = 4;
    private readonly string[] values = new string[Total];
    private readonly string[] outputs = new string[Total];
    private readonly int[] runs = new int[Total];
    private int executions;
    private object invoice;
    internal int Selected { get; private set; }
    internal int Solved { get; private set; }
    internal bool HasRejected(string value) => Failed && values[Solved] == value;
    internal bool Pending => Solved < Total && values[Solved] != null && runs[Solved] == 0;
    internal bool Failed => Solved < Total && runs[Solved] > 0;
    internal string Target => Solved switch
    {
        1 => data.Order.ToString(), 2 => data.Shelf, 3 => data.City, _ => ""
    };
    private string QuantityLabel => (data.Quantity % 100 is >= 11 and <= 14 ? 0 : data.Quantity % 10) switch
    {
        1 => "комплект", 2 or 3 or 4 => "комплекта", _ => "комплектов"
    };

    internal void Move(int direction) => Selected = Math.Clamp(Selected + direction, 0, Solved < 3 ? 2 : 3);

    internal void Paste(string text)
    {
        Selected = Solved;
        values[Selected] = text;
        outputs[Selected] = null;
        runs[Selected] = 0;
    }

    private string Code(int i)
    {
        if (i == 0) return "# Ночной экспресс · последняя копия альбома Ники\nfrom railway import Dispatch\ndesk = Dispatch()\ndesk.next_order()";
        string text = values[i] ?? "";
        string quote = text.Contains('\n') ? "\"\"\"" : "\"";
        string name = i == 1 ? "order" : i == 2 ? "cargo" : "train";
        string method = i == 3 ? "dispatch" : "check_" + name;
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
        string text = values[i];
        switch (i)
        {
            case 0:
                outputs[i] = $"Заказ №{data.Order}  ·  музыка для свободного эфира\nНайдите заказ в orders.csv";
                break;
            case 1:
                if (text != data.OrderRow)
                    return Error($"Нужна полная строка заказа №{data.Order} из orders.csv");
                outputs[i] = $"{data.City}  ·  {data.Quantity} {QuantityLabel}  ·  склад {data.Shelf}\n" +
                    $"Найдите все строки {data.Shelf} в warehouse.csv";
                break;
            case 2:
                if (text != data.Cargo)
                    return Error($"Склад {data.Shelf}  ·  Нужно {data.Quantity} {QuantityLabel}\nСкопируйте все строки {data.Shelf} из warehouse.csv");
                outputs[1] = $"Заказ №{data.Order}  ·  {data.City}  ·  {data.Quantity} {QuantityLabel}";
                outputs[i] = $"✓ Склад {data.Shelf}  ·  Собрано {data.Quantity} из {data.Quantity}";
                break;
            case 3:
                var train = data.Trains.FirstOrDefault(t => t.ToString() == text);
                if (train == null) return Error($"Нужна строка поезда до станции {data.City} из trains.csv");
                if (train.City != data.City)
                    return Error($"Поезд №{train.Number}  ·  Нужное направление — {data.City}\nВыберите другой поезд в trains.csv");
                if (train.Seats < data.Quantity)
                    return Error($"Поезд №{train.Number}  ·  Свободно {train.Seats} {Seats(train.Seats)}, нужно {data.Quantity}\nВыберите другой поезд в trains.csv");
                invoice = new { data.Order, train = train.Number, data.City, train.Time, data.Quantity };
                outputs[i] = $"✓ Накладная №{data.Order}\n№{train.Number}  ·  {data.City}  ·  {train.Time}  ·  {data.Quantity} {QuantityLabel}\nАльбом Ники в пути. Следующая остановка — подпольное радио.";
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

    private string Output(int i) => i == 2 && Solved == 3 && values[3] == null
        ? outputs[i] + $"\nНайдите поезд в trains.csv  ·  {data.City}, минимум {data.Quantity} {Seats(data.Quantity)}"
        : outputs[i] ?? "";

    internal object View => new
    {
        Selected, count = Total, invoice, QuantityLabel,
        cells = Enumerable.Range(0, Total).Select(i => new
        {
            code = Code(i), execution = runs[i], output = Output(i),
            status = i < Solved ? "success" : runs[i] == 0 ? "idle" : "error",
            pasted = values[i] != null
        })
    };
}
