using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// A single manifest supplies both the files and their validation. No external
// file, Python kernel or system clipboard is involved in the simulation.
internal sealed record ExpressFreight(ExpressFreight.Dispatch First, ExpressFreight.Dispatch Second,
    string[] Orders, string[] Warehouse, ExpressFreight.Train[] Trains)
{
    internal sealed record Train(int Number, string City, string Time, int Seats)
    {
        public override string ToString() => $"{Number},{City},{Time},{Seats}";
    }

    internal sealed record Dispatch(int Order, string City, int Quantity, string Shelf, string Goods)
    {
        internal string OrderRow => $"{Order},{City},{Quantity},{Shelf}";
    }

    internal Dispatch Shipment(int step) => step < 4 ? First : Second;
    internal string[] Cargo(Dispatch batch) => Warehouse.Where(row =>
        row.StartsWith(batch.Shelf + ",", StringComparison.Ordinal)).ToArray();

    internal AssemblyDocument[] Documents() =>
    [
        new("dispatch.ipynb", ""),
        new("orders.csv", "заказ,город,посылки,ячейка\n" + string.Join('\n', Orders)),
        new("warehouse.csv", "ячейка,коробка,посылки\n" + string.Join('\n', Warehouse)),
        new("trains.csv", "поезд,город,отправление,места\n" + string.Join('\n', Trains.Select(t => t.ToString())))
    ];

    private static readonly string[] Cities = ["Детройт", "Гэри", "Чемпейн", "Мэдисон", "Рокфорд", "Чикаго",
        "Спрингфилд", "Элгин", "Джолиет", "Олтон", "Пеория", "Индианаполис", "Кливленд", "Сентралья", "Толидо", "Милуоки"];

    private static readonly string[] Goods = ["канцелярия", "книги для библиотеки", "запчасти для мастерской",
        "образцы ткани", "материалы для выставки", "папки с документами", "этикетки", "расходники для офиса"];

    internal static ExpressFreight Create(int? seed, int previous, bool next = false)
    {
        // Verification clients can reopen the same manifest. A continuation
        // deals a fresh order even when the previous exercise used the reference.
        bool reference = seed == 417 && !next;
        Random rng = seed.HasValue ? new Random(seed.Value) : Random.Shared;
        int order = reference ? 417 : rng.Next(150, 950);
        if ((!seed.HasValue || next) && order == previous) order = order == 949 ? 150 : order + 1;
        string city = reference ? "Чикаго" : Cities[rng.Next(Cities.Length)];
        string[] others = Cities.Where(c => c != city).ToArray();
        string secondCity = reference ? "Аврора" : others[rng.Next(others.Length)];
        others = others.Where(c => c != secondCity).ToArray();
        string OtherCity() => others[rng.Next(others.Length)];

        string[] shelves = Enumerable.Range(0, 60).Select(i => $"{(char)('A' + i / 20)}-{i % 20 + 1:00}").ToArray();
        int slot = reference ? 33 : rng.Next(10, 50);
        int[] boxes = reference ? [5, 4, 3] : [rng.Next(3, 10), rng.Next(3, 10), rng.Next(3, 10)];
        int quantity = boxes.Sum();
        // Each destination has its own set of warehouse rows. Selecting
        // the same number of rows for the second batch does not work.
        int secondSlot = reference ? 54 : (slot + rng.Next(8, 41)) % shelves.Length;
        int[] secondBoxes = reference ? [6, 4] :
            Enumerable.Range(0, rng.Next(2) == 0 ? 2 : 4).Select(_ => rng.Next(3, 10)).ToArray();
        var warehouse = new List<string>();
        int[] totals = new int[shelves.Length];
        for (int i = 0; i < shelves.Length; i++)
        {
            int rows = i == slot ? boxes.Length : i == secondSlot ? secondBoxes.Length : reference ?
                (i is 0 or 1 or 31 or 36 ? 3 : 2) : rng.Next(2, 5);
            for (int j = 0; j < rows; j++)
            {
                int count = i == slot ? boxes[j] : i == secondSlot ? secondBoxes[j] : rng.Next(1, 10);
                warehouse.Add($"{shelves[i]},BOX-{warehouse.Count + 2:000},{count}");
                totals[i] += count;
            }
        }

        const int orderCount = 48;
        int start = order - (reference ? 19 : rng.Next(11, 37));
        int nextIndex = reference ? 34 : (order - start + rng.Next(5, 43)) % orderCount;
        int firstGoods = reference ? 0 : rng.Next(Goods.Length);
        int secondGoods = reference ? 1 : (firstGoods + rng.Next(1, Goods.Length)) % Goods.Length;
        var first = new Dispatch(order, city, quantity, shelves[slot], Goods[firstGoods]);
        var second = new Dispatch(start + nextIndex, secondCity, secondBoxes.Sum(), shelves[secondSlot], Goods[secondGoods]);
        int[] otherSlots = Enumerable.Range(0, shelves.Length).Where(i => i != slot && i != secondSlot).ToArray();
        rng.Shuffle(otherSlots);
        int other = 0;
        string[] orders = Enumerable.Range(start, orderCount).Select(id =>
        {
            if (id == first.Order) return first.OrderRow;
            if (id == second.Order) return second.OrderRow;
            int shelf = otherSlots[other++];
            return $"{id},{OtherCity()},{totals[shelf]},{shelves[shelf]}";
        }).ToArray();

        Train[] trains;
        if (reference) trains = ReferenceTrains();
        else
        {
            // Either departure can work. The free cargo slots determine
            // which one can take the complete shipment.
            int early = rng.Next(2, 8), late = rng.Next(10, 18);
            int suitable = rng.Next(2) == 0 ? early : late;
            int minutes = rng.Next(248, 257) * 5;
            int number = rng.Next(10, 31);
            trains = new Train[19];
            for (int i = 0; i < trains.Length; i++)
            {
                bool match = i == early || i == late;
                int seats = i == suitable ? quantity + rng.Next(0, 7) :
                    match ? rng.Next(3, quantity) : rng.Next(4, 25);
                trains[i] = new(number, match ? city : OtherCity(), $"{minutes / 60 % 24:00}:{minutes % 60:00}", seats);
                minutes += rng.Next(1, 5) * 5;
                number += rng.Next(2, 5);
            }
        }

        // Two services per destination. Eligible trains never rely on position.
        int[] indices = Enumerable.Range(0, trains.Length).Where(i => trains[i].City != city).ToArray();
        if (!reference) rng.Shuffle(indices);
        int available = reference ? 16 : indices[0];
        int unavailable = reference ? 14 : indices[1];
        trains[available] = trains[available] with { City = secondCity, Seats = second.Quantity + (reference ? 2 : rng.Next(0, 5)) };
        trains[unavailable] = trains[unavailable] with { City = secondCity, Seats = second.Quantity - 1 };
        return new(first, second, orders, warehouse.ToArray(), trains);
    }

    private static Train[] ReferenceTrains() =>
    [
        new(42,"Детройт","21:10",8), new(46,"Пеория","21:25",10), new(48,"Чемпейн","21:40",12),
        new(52,"Спрингфилд","22:00",7), new(56,"Чикаго","22:10",8), new(58,"Джолиет","22:15",20),
        new(60,"Олтон","22:20",6), new(64,"Мэдисон","22:30",4), new(66,"Детройт","22:50",12),
        new(70,"Рокфорд","23:05",10), new(72,"Пеория","23:15",8), new(76,"Гэри","23:30",11),
        new(82,"Чикаго","23:40",14), new(84,"Чемпейн","23:45",18), new(88,"Элгин","23:50",6),
        new(90,"Детройт","00:05",10), new(92,"Джолиет","00:10",12), new(94,"Спрингфилд","00:20",9),
        new(96,"Мэдисон","00:30",15)
    ];
}
