using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// A single manifest supplies both the files and their validation. No external
// file, Python kernel or system clipboard is involved in the simulation.
internal sealed record ExpressFreight(int Order, string City, int Quantity, string Shelf,
    string[] Orders, string[] Warehouse, ExpressFreight.Train[] Trains)
{
    internal sealed record Train(int Number, string City, string Time, int Seats)
    {
        public override string ToString() => $"{Number},{City},{Time},{Seats}";
    }

    internal string OrderRow => $"{Order},{City},{Quantity},{Shelf}";
    internal string Cargo => string.Join('\n', Warehouse.Where(row => row.StartsWith(Shelf + ",", StringComparison.Ordinal)));
    internal AssemblyDocument[] Documents() =>
    [
        new("dispatch.ipynb", ""),
        new("orders.csv", "заказ,город,комплекты,склад\n" + string.Join('\n', Orders)),
        new("warehouse.csv", "склад,коробка,количество\n" + string.Join('\n', Warehouse)),
        new("trains.csv", "поезд,город,отправление,места\n" + string.Join('\n', Trains.Select(t => t.ToString())))
    ];

    private static readonly string[] Cities = ["Самара", "Уфа", "Тула", "Москва", "Пермь", "Казань",
        "Вологда", "Тверь", "Сочи", "Киров", "Омск", "Ярославль", "Саратов", "Рязань", "Иркутск", "Тюмень"];

    internal static ExpressFreight Create(int? seed, int previous)
    {
        // Verification clients can replay the design reference. Regular starts
        // always deal a new consignment, including after a pause/restart.
        bool reference = seed == 417;
        Random rng = seed.HasValue ? new Random(seed.Value) : Random.Shared;
        int order = reference ? 417 : rng.Next(150, 950);
        if (!seed.HasValue && order == previous) order = order == 949 ? 150 : order + 1;
        string city = reference ? "Казань" : Cities[rng.Next(Cities.Length)];
        string[] others = Cities.Where(c => c != city).ToArray();
        string Other() => others[rng.Next(others.Length)];
        string[] shelves = Enumerable.Range(0, 60).Select(i => $"{(char)('A' + i / 20)}-{i % 20 + 1:00}").ToArray();
        int slot = reference ? 33 : rng.Next(10, 50);
        string shelf = shelves[slot];
        int[] boxes = reference ? [5, 4, 3] : [rng.Next(3, 10), rng.Next(3, 10), rng.Next(3, 10)];
        int quantity = boxes.Sum();
        var warehouse = new List<string>();
        for (int i = 0; i < shelves.Length; i++)
        {
            int rows = i == slot ? boxes.Length : reference ?
                (i is 0 or 1 or 31 or 36 ? 3 : 2) : rng.Next(2, 5);
            for (int j = 0; j < rows; j++)
            {
                int count = i == slot ? boxes[j] : rng.Next(1, 10);
                warehouse.Add($"{shelves[i]},BOX-{warehouse.Count + 2:000},{count}");
            }
        }
        int start = order - (reference ? 19 : rng.Next(11, 37));
        string[] orders = Enumerable.Range(start, 48).Select((id, i) => id == order
            ? $"{order},{city},{quantity},{shelf}"
            : $"{id},{Other()},{rng.Next(3, 21)},{shelves[(slot + i + 1) % shelves.Length]}").ToArray();
        Train[] trains;
        if (reference)
        {
            ReferenceRows(orders, warehouse);
            trains = ReferenceTrains();
        }
        else
        {
            // Either departure can work. Looking at the available seats is
            // the decision to learn, not always picking the second match.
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
                trains[i] = new(number, match ? city : Other(), $"{minutes / 60 % 24:00}:{minutes % 60:00}", seats);
                minutes += rng.Next(1, 5) * 5;
                number += rng.Next(2, 5);
            }
        }
        return new(order, city, quantity, shelf, orders, warehouse.ToArray(), trains);
    }

    // Published walkthrough, lines 12–31 and boxes 062–081. These go through
    // the very same find, selection and validation as generated manifests.
    private static void ReferenceRows(string[] orders, List<string> warehouse)
    {
        string[] lines = [
            "408,Самара,16,A-04", "409,Тула,6,C-01", "410,Омск,10,B-07", "411,Пермь,20,C-15",
            "412,Москва,8,A-12", "413,Уфа,4,C-02", "414,Сочи,14,B-10", "415,Тверь,7,A-08",
            "416,Киров,15,D-20", "417,Казань,12,B-14", "418,Омск,18,C-17", "419,Тула,3,D-11",
            "420,Самара,15,A-30", "421,Пермь,2,D-34", "422,Москва,5,A-21", "423,Уфа,4,B-18",
            "424,Вологда,17,C-20", "425,Тверь,6,A-27", "426,Сочи,14,C-16", "427,Киров,11,B-05"
        ];
        lines.CopyTo(orders, 10);
        int[] counts = [2,6,8,3,8,4,7,6,2,5,4,3,9,3,6,1,8,7,4,2];
        for (int i = 0; i < counts.Length; i++)
            warehouse[i + 60] = warehouse[i + 60][..^1] + counts[i];
    }

    private static Train[] ReferenceTrains() =>
    [
        new(42,"Самара","21:10",8), new(46,"Омск","21:25",10), new(48,"Тула","21:40",12),
        new(52,"Вологда","22:00",7), new(56,"Казань","22:10",8), new(58,"Сочи","22:15",20),
        new(60,"Киров","22:20",6), new(64,"Москва","22:30",4), new(66,"Самара","22:50",12),
        new(70,"Пермь","23:05",10), new(72,"Омск","23:15",8), new(76,"Уфа","23:30",11),
        new(82,"Казань","23:40",14), new(84,"Тула","23:45",18), new(88,"Тверь","23:50",6),
        new(90,"Самара","00:05",10), new(92,"Сочи","00:10",12), new(94,"Вологда","00:20",9),
        new(96,"Москва","00:30",15)
    ];
}
