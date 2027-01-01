using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// One fixed anchor per passage. A target may take several keystrokes to reach.
// Recreate the intermediate selection from the saved route, never from UI state.
internal sealed record SelectionLeg(string Direction, int Count = 1);
internal sealed record SelectionScene(int Stage, string[] Lines, int Row, int Column, SelectionLeg[] Legs)
{
    private static readonly string[][] NotesRu =
    [
        ["Поезд прибыл на вокзал.", "Посадка у пятого пути."],
        ["Ключ лежит под ковриком.", "Дверь откройте тихо."],
        ["Встреча у главного входа.", "Карту пришлю утром."],
        ["Письмо ушло в пятницу.", "Ответ пришёл вчера."],
        ["Срок сдачи перенесли.", "Смету ждут в июле."],
        ["Оплата прошла успешно.", "Чек придёт на почту."],
        ["Гость забыл свой зонт.", "Зонт остался у стойки."],
        ["Трамвай свернул к рынку.", "Дальше идём пешком."],
        ["Текст готов к печати.", "Фото пришлют вечером."],
        ["Принтер зажевал лист.", "Запас бумаги в шкафу."],
        ["Смена начнётся в восемь.", "Дежурный выдаст ключ."],
        ["Зал откроют в субботу.", "Билеты уже в продаже."],
        ["Коробки привезут завтра.", "Лифт работает до ночи."],
        ["Файл лежит в архиве.", "Ссылка есть в письме."],
        ["Сбор команды у реки.", "Берите тёплые вещи."],
        ["Место у окна свободно.", "Стол уже накрыт."],
        ["Курьер ждёт у подъезда.", "Код есть в сообщении."],
        ["Полив начнём на закате.", "Шланг висит у ворот."],
        ["Телефон сел в дороге.", "Зарядка лежит в сумке."],
        ["Бронь действует сутки.", "Номер выходит на море."],
        ["Посылка прибыла на склад.", "Выдача после обеда."],
        ["Кафе закрыто на ремонт.", "Кофе продают напротив."],
        ["Рейс задержали на час.", "Выход остался прежним."],
        ["Прогон назначили на утро.", "Звук проверим заранее."]
    ];
    private static readonly string[][] NotesEn =
    [
        ["The train has arrived.", "Board on track five."],
        ["Look under the mat.", "Open the door quietly."],
        ["Meet at the main gate.", "Bring a paper map."],
        ["Mail left on Friday.", "Their reply came today."],
        ["The deadline has moved.", "Send the quote in July."],
        ["Payment went through.", "Check your email."],
        ["Someone left a scarf.", "Ask at the front desk."],
        ["Take the tram downtown.", "Walk from the market."],
        ["The draft is ready.", "Photos arrive tonight."],
        ["The printer jammed.", "Load a fresh sheet."],
        ["Work starts at eight.", "Sign in at the desk."],
        ["Doors open on Saturday.", "Tickets are on sale."],
        ["Boxes arrive tomorrow.", "Use the freight lift."],
        ["Look in the archive.", "The link is in the mail."],
        ["Meet by the river.", "Wear a warm coat."],
        ["The window seat is free.", "Lunch is ready."],
        ["The courier is outside.", "Bring the parcel slip."],
        ["Water the beds at dusk.", "Hang up the hose."],
        ["The phone needs power.", "Check the side pocket."],
        ["We booked a room.", "It overlooks the bay."],
        ["The package arrived.", "Pick it up after lunch."],
        ["The cafe is closed.", "Try the bakery next door."],
        ["Our flight is late.", "The gate is unchanged."],
        ["Rehearsal starts early.", "Test the sound first."]
    ];

    internal static IEnumerable<string[]> RevisionPassages(string layout) =>
        (layout == "RU" ? NotesRu : NotesEn).Where(pair => pair.All(line =>
            line.IndexOf(' ') >= 3 && line.IndexOf(' ') != line.LastIndexOf(' ')));

    internal static List<TypingAtom> Cycle(string layout, int level, Random random)
    {
        string[][] passages = [.. NavigationScene.Passages(layout), .. layout == "RU" ? NotesRu : NotesEn];
        random.Shuffle(passages);
        int next = 0;
        var atoms = new List<TypingAtom>();
        void Add(int stage, int kind, bool reverse)
        {
            if (next == passages.Length)
            {
                var previous = passages[^1];
                random.Shuffle(passages);
                if (previous == passages[0]) (passages[0], passages[1]) = (passages[1], passages[0]);
                next = 0;
            }
            string[] lines = passages[next++];
            int row = random.Next(lines.Length);
            string line = lines[row];
            int start;
            SelectionLeg[] legs;
            switch (kind)
            {
                case 1: // Select a word. Exclude the space and final punctuation.
                    // On an unprompted leftward selection, keep the target away from
                    // column zero so Shift+Home is not an equally valid solution.
                    var words = line.TrimEnd('.').Split(' ');
                    int[] choices = Enumerable.Range(0, words.Length)
                        .Where(i => words[i].Length >= 3 && (!reverse || i != 0)).ToArray();
                    int index = choices[random.Next(choices.Length)];
                    int length = words[index].Length;
                    start = words.Take(index).Sum(w => w.Length + 1) + (reverse ? length : 0);
                    legs = [new(reverse ? "Left" : "Right", length)];
                    break;
                case 2: // Select to a line boundary, then exclude the quotation mark.
                    lines = lines.Select(s => layout == "RU" ? "«" + s + "»" : "“" + s + "”").ToArray();
                    start = 1 + (reverse ? line.LastIndexOf(' ') : line.IndexOf(' ') + 1);
                    legs = reverse ? [new("Home"), new("Right")] : [new("End"), new("Left")];
                    break;
                case 3: // Cross the line break, then take the whole adjacent line.
                    row = reverse ? 1 : 0;
                    start = reverse ? lines[row].IndexOf(' ') : lines[row].IndexOf(' ') + 1;
                    legs = reverse ? [new("Up"), new("Home")] : [new("Down"), new("End")];
                    break;
                default: // Refine an existing selection while the anchor stays put.
                    if (reverse)
                    {
                        start = line.Length - 1;
                        legs = [new("Home"), new("Right", line.IndexOf(' ') + 1)];
                    }
                    else
                    {
                        start = 0;
                        legs = [new("End"), new("Left", line.Length - line.LastIndexOf(' '))];
                    }
                    break;
            }
            atoms.AddRange(new SelectionScene(stage, lines, row, start, legs).Render(layout));
        }

        for (int stage = 1; stage <= 5; stage++)
        {
            // Early drills use shorter blocks at the advanced levels. The remaining
            // practice mixes operations without revealing the next key.
            int count = stage <= 2 ? 9 - level : stage == 5 ? 8 - level : 10;
            bool reverse = random.Next(2) == 0;
            for (int i = 0; i < count; i++)
            {
                Add(stage, Math.Max(1, stage - 1), stage <= 2 ? stage == 2 : reverse);
                reverse = !reverse;
            }
        }
        int goal = 350 + 35 * level;
        while (atoms.Count < goal)
        {
            int[] tasks = [1, -1, 2, -2, 3, -3, 4, -4];
            random.Shuffle(tasks);
            foreach (int task in tasks) Add(6, Math.Abs(task), task < 0);
        }
        return atoms;
    }

    private List<TypingAtom> Render(string layout)
    {
        if (Stage is < 1 or > 6 || Lines is not { Length: 2 } ||
            Lines.Any(s => s is not { Length: >= 1 and <= 42 } || s.Any(char.IsControl)) ||
            Row is < 0 or > 1 || Column < 0 || Column > Lines[Row].Length || Legs is not { Length: 1 or 2 })
            throw new ArgumentException("Неверный документ выделения.");
        var atoms = new List<TypingAtom>();
        int row = Row, col = Column;
        foreach (var leg in Legs)
        {
            if (leg == null || !NavigationPractice.IsMotion(leg.Direction) ||
                leg.Count is < 1 or > 42 || leg.Count > 1 && leg.Direction is not ("Left" or "Right"))
                throw new ArgumentException("Неверная команда выделения.");
            int targetRow = leg.Direction switch { "Up" => row - 1, "Down" => row + 1, _ => row };
            if (targetRow < 0 || targetRow >= Lines.Length) throw new ArgumentException("Нет соседней строки.");
            int targetColumn = leg.Direction switch
            {
                "Left" => col - leg.Count, "Right" => col + leg.Count,
                "Home" => 0, "End" => Lines[row].Length, _ => Math.Min(col, Lines[targetRow].Length)
            };
            if (targetColumn < 0 || targetColumn > Lines[targetRow].Length ||
                (targetRow, targetColumn) == (row, col) || (targetRow, targetColumn) == (Row, Column))
                throw new ArgumentException("Недоступная граница выделения.");
            for (int i = 0; i < leg.Count; i++)
            {
                atoms.Add(new("command", "Shift+" + leg.Direction, layout)
                {
                    Frame = new(Lines, row, col, targetRow, targetColumn, "", Stage, Row, Column, atoms.Count == 0),
                    Selection = atoms.Count == 0 ? this : null
                });
                row = targetRow;
                col = i + 1 == leg.Count ? targetColumn : col + Math.Sign(targetColumn - col);
            }
        }
        return atoms;
    }

    internal static bool Restore(TypingAtom[] plan, string layout)
    {
        for (int at = 0; at < plan.Length;)
        {
            if (plan[at].Selection is not { } scene) return false;
            foreach (var actual in scene.Render(layout))
            {
                if (at >= plan.Length || plan[at].Kind != actual.Kind || plan[at].Layout != layout ||
                    plan[at].Value != actual.Value || plan[at].Navigation != null || plan[at].Scene != null ||
                    plan[at].Selection != actual.Selection) return false;
                plan[at++] = actual;
            }
        }
        return true;
    }
}
