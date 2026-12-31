using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed record NavigationFrame(string[] Lines, int Row, int Column, int TargetRow,
    int TargetColumn, string Fragment, int Stage, int? AnchorRow = null, int? AnchorColumn = null, bool SceneStart = false);

// Each scene is a complete short passage. Only insertions are needed to turn its
// opening into the finished text. Rows are never replaced during the exercise.
internal sealed record NavigationScene(int Stage, string[] Lines, bool Reverse, bool Adaptive, int Route)
{
    private static readonly string[][] Ru =
    [
        ["Ночь легла на город.", "Снег укрыл все крыши."],
        ["Вода уходит в песок.", "Чайки ищут ракушки."],
        ["Заря разбудила лес.", "Дятел стучит по сосне."],
        ["Ветер надул паруса.", "Яхта миновала маяк."],
        ["Туча закрыла солнце.", "Дождь застучал по крыше."],
        ["Мост дрожит под поездом.", "Река блестит внизу."],
        ["Лето пахнет мятой.", "Пчёлы гудят над лугом."],
        ["Утро началось рано.", "Папа напёк блинов."],
        ["Луна взошла над мысом.", "Волны уносят пену."],
        ["Свет погас в зале.", "Скрипка запела тихо."],
        ["Звонок прервал тишину.", "Класс ожил за минуту."],
        ["Осень пришла в сад.", "Лист упал на скамью."],
        ["Туман лёг на озеро.", "Лодка скрылась из виду."],
        ["Кот уснул у печки.", "Усы дрожат во сне."],
        ["Лёд тронулся ночью.", "Утки плывут вдоль берега."],
        ["Снег искрится на солнце.", "Лыжи летят по склону."]
    ];
    private static readonly string[][] En =
    [
        ["Night falls over town.", "Snow covers the roofs."],
        ["Waves wash the sand.", "Gulls hunt for shells."],
        ["Dawn wakes the woods.", "Birds sing in the trees."],
        ["Wind fills the sails.", "Boats leave the bay."],
        ["Clouds hide the sun.", "Rain taps on the roof."],
        ["Trains cross the river.", "Fish swim far below."],
        ["Summer smells of mint.", "Bees hover over clover."],
        ["Dad wakes up early.", "Pancakes fill the pan."],
        ["Moonlight hits the pier.", "Waves carry the foam."],
        ["Lights dim on stage.", "Music fills the hall."],
        ["Bells break the silence.", "Kids race to class."],
        ["Autumn paints the park.", "Leaves cover the bench."],
        ["Fog rolls over the lake.", "Boats fade from view."],
        ["Kittens nap by the fire.", "Paws twitch in dreams."],
        ["Ice melts at dawn.", "Ducks cross the pond."],
        ["Snow glows in the sun.", "Skis glide downhill."]
    ];
    private static readonly string[][] RuNames =
    [
        ["Ира режет сыр.", "Лена печёт хлеб.", "Оля моет груши.", "Кира ставит чай."],
        ["Юра рисует море.", "Илья добавил волны.", "Лида рисует чаек.", "Олег добавил яхту."],
        ["Коля принёс мяч.", "Лёва встал в ворота.", "Игорь бьёт по мячу.", "Анна ловит отскок."]
    ];
    private static readonly string[][] EnNames =
    [
        ["Ivy slices cheese.", "Liam bakes bread.", "June washes pears.", "Kate makes tea."],
        ["Oscar paints the sea.", "Jack adds waves.", "Lucy paints birds.", "Una adds a sail."],
        ["Luis brings a ball.", "Ivan guards the goal.", "Kate takes a shot.", "Joan gets the rebound."]
    ];

    internal static string[][] Passages(string layout) => (string[][])(layout == "RU" ? Ru : En).Clone();

    internal static List<TypingAtom> Cycle(string layout, int level, Random random, bool adaptive)
    {
        bool ru = layout == "RU";
        string[][] warmup = ru
            ? [["Море шумит.", "Пена летит.", "Яхта плывёт."], ["День угас.", "Ночь близка.", "Луна взошла."]]
            : [["Fire glows.", "Logs crackle.", "Snow falls."], ["Rain falls.", "Wind blows.", "Owls hide."]];
        var stories = Passages(layout);
        var names = (string[][])(ru ? RuNames : EnNames).Clone();
        random.Shuffle(stories);
        random.Shuffle(names);
        random.Shuffle(warmup);
        bool reverse = random.Next(2) != 0;
        var atoms = new List<TypingAtom>();
        void Scene(int stage, string[] lines, int route = 0)
        {
            atoms.AddRange(new NavigationScene(stage, lines, reverse, adaptive, route).Render(layout));
            reverse = !reverse;
        }
        Scene(1, warmup[0]);
        Scene(1, warmup[1], 1);
        Scene(2, stories[^1]);
        Scene(2, stories[^2], 1);
        int next = 0;
        foreach (int stage in new[] { 3, 4, 5, 6 })
        {
            if (stage == 4)
            {
                Scene(stage, names[0]);
                Scene(stage, names[1]);
                continue;
            }
            int count = stage == 3 ? 3 - level : stage == 6 ? 3 + level : 4;
            int[] routes = [0, 1, 2, 3];
            random.Shuffle(routes);
            for (int i = 0; i < count; i++) Scene(stage, stories[next++], routes[i % routes.Length]);
        }
        // A draw of especially short passages still gets a complete final scene.
        if (atoms.Count < 350) Scene(6, stories[next], random.Next(4));
        return atoms;
    }

    private List<TypingAtom> Render(string layout)
    {
        var atoms = new List<TypingAtom>();
        int row = Reverse ? Lines.Length - 1 : 0, column = 0;
        string next = Reverse ? "Up" : "Down", back = Reverse ? "Down" : "Up";
        string[] lines = (string[])Lines.Clone();
        void Move(string command)
        {
            int toRow = command switch { "Up" => row - 1, "Down" => row + 1, _ => row };
            int toColumn = command switch {
                "Home" => 0, "End" => lines[row].Length, "Left" => column - 1, "Right" => column + 1,
                _ => Math.Min(column, lines[toRow].Length)
            };
            if (toColumn < 0 || toColumn > lines[toRow].Length || row == toRow && column == toColumn)
                throw new ArgumentException("Недоступная позиция курсора.");
            atoms.Add(new("command", command, layout) {
                Frame = new(lines, row, column, toRow, toColumn, "", Stage)
            });
            (row, column) = (toRow, toColumn);
        }
        void Type(string fragment)
        {
            for (int i = 0; i < fragment.Length; i++)
            {
                string letter = fragment[i].ToString();
                atoms.Add(new("text", letter, layout) {
                    Frame = new(lines, row, column, row, column, fragment[i..], Stage)
                });
                lines = (string[])lines.Clone();
                lines[row] = lines[row].Insert(column++, letter);
            }
        }
        // After repeated Shift/Caps mixups, interleave one capital with a
        // movement across a prefilled letter. The cycle length stays fixed.
        string Initial(int index) => Adaptive ? Lines[index][1..2] : "";
        void FirstWord()
        {
            string word = Lines[row][..Lines[row].IndexOf(' ')];
            if (Adaptive) { Type(word[..1]); Move("Right"); Type(word[2..]); }
            else Type(word);
        }
        switch (Stage)
        {
            case 1:
                // Follow the aligned boundaries on either side of the spaces.
                column = lines[row].IndexOf(' ') + Route;
                Move(Route == 0 ? "Right" : "Left"); Move(next); Move(next);
                Move(Route == 0 ? "Left" : "Right"); Move(back);
                break;
            case 2:
                // Trace both ends of a two-line passage.
                column = lines[row].IndexOf(' ');
                Move(Route == 0 ? "Home" : "End"); Move(next);
                if (Route == 0) { Move("End"); Move(back); Move("Home"); }
                else { Move("Home"); Move(back); Move("End"); }
                break;
            case 4:
                for (int i = 0; i < lines.Length; i++)
                    lines[i] = Initial(i) + Lines[i][Lines[i].IndexOf(' ')..];
                column = lines[row].Length;
                for (int i = 0; i < lines.Length; i++)
                {
                    if (i > 0) Move(next);
                    Move("Home");
                    FirstWord();
                }
                break;
            default:
                int other = 1 - row;
                string first = Lines[row], second = Lines[other];
                int left = first.IndexOf(' '), right = first.LastIndexOf(' ');
                int split = second.IndexOf(' '), last = second.LastIndexOf(' ');
                if (Route == 0)
                {
                    lines[row] = Initial(row) + first[right..^1];
                    lines[other] = second[..split] + ".";
                    column = lines[row].Length;
                    Move("Home"); FirstWord();
                    Move("Right"); // Cross the space before the last word.
                    Type(first[(left + 1)..(right + 1)]);
                    Move("End"); Type(".");
                    Move(next); Move("Left"); // Insert before a full stop.
                    Type(second[split..^1]);
                }
                else if (Route == 2)
                {
                    // Finish the first line before returning to its beginning.
                    lines[row] = Initial(row) + first[left..right];
                    lines[other] = Initial(other) + second[last..];
                    Move("End"); Type(first[right..]);
                    Move("Home"); FirstWord();
                    Move(next); Move("Home"); FirstWord();
                    Move("Right"); Type(second[(split + 1)..(last + 1)]);
                }
                else
                {
                    lines[row] = first[..left] + ".";
                    lines[other] = Initial(other) + (Route == 1 ? second[last..^1] : second[split..last]);
                    column = lines[row].Length;
                    Move("Left"); Type(first[left..^1]);
                    Move(next);
                    if (Route == 1)
                    {
                        Type(".");
                        Move("Home"); FirstWord();
                        Move("Right"); Type(second[(split + 1)..(last + 1)]);
                    }
                    else
                    {
                        Move("Home"); FirstWord();
                        Move("End"); Type(second[last..]);
                    }
                }
                break;
        }
        if (!lines.SequenceEqual(Lines)) throw new ArgumentException("Неверный текст упражнения.");
        atoms[0] = atoms[0] with { Scene = this };
        return atoms;
    }

    // Store only the finished passage once per scene, not hundreds of copies
    // of the document in the shared checkpoint. Verify every restored action.
    internal static bool Restore(TypingAtom[] plan, string layout)
    {
        for (int at = 0; at < plan.Length;)
        {
            var scene = plan[at].Scene;
            if (scene is not { Stage: >= 1 and <= 6, Route: >= 0 and <= 3 } ||
                scene.Lines?.Length != (scene.Stage switch { 1 => 3, 4 => 4, _ => 2 }) ||
                scene.Lines.Any(s => s is not { Length: >= 5 and <= 42 } || s.IndexOf(' ') < 2 ||
                    !s.EndsWith('.') || s.Any(char.IsControl) ||
                    scene.Stage is 3 or 5 or 6 && s.IndexOf(' ') == s.LastIndexOf(' '))) return false;
            foreach (var actual in scene.Render(layout))
            {
                if (at >= plan.Length || plan[at].Value != actual.Value || plan[at].Kind != actual.Kind ||
                    plan[at].Layout != actual.Layout) return false;
                plan[at++] = actual;
            }
        }
        return true;
    }

    internal static void Adapt(List<TypingAtom> plan, int position)
    {
        for (int i = position + 1; i < plan.Count; i++)
        {
            if (plan[i].Scene is not { Stage: >= 3, Adaptive: false } scene) continue;
            var adapted = (scene with { Adaptive = true }).Render(plan[i].Layout);
            for (int j = 0; j < adapted.Count; j++) plan[i + j] = adapted[j];
        }
    }
}

internal sealed partial class MixedTypingRun
{
    internal NavigationFlowStats NavigationStats { get; private set; }
    private double toMotionTotal, toTextTotal;

    private static NavigationFlowStats NewNavigationStats(bool adaptive) => new()
    {
        Adaptive = adaptive, Weakest = "",
        Directions = new[] { "Left", "Down", "Right", "Up", "Home", "End" }
            .Select(key => new NavigationDirectionStats { Key = key }).ToArray()
    };

    private void NavigationAttempt(bool correct, bool mixup, double activeMs = 0)
    {
        var stats = NavigationStats;
        if (stats == null) return;
        var target = Expected;
        stats.LastMixup = mixup;
        if (mixup) stats.Mixups++;
        if (Mode == NavigationPractice.FlowMode && stats.Mixups >= 2 && !stats.Adaptive)
        {
            stats.Adaptive = true;
            NavigationScene.Adapt(plan, Position - absoluteOffset);
        }
        if (target.Command)
        {
            var direction = stats.Directions.First(d => d.Key == target.Chord.Trigger);
            if (correct) direction.Correct++; else direction.Errors++;
            stats.Weakest = stats.Directions.Where(d => d.Errors != 0)
                .OrderByDescending(d => (double)d.Errors / (d.Correct + d.Errors)).ThenByDescending(d => d.Errors)
                .FirstOrDefault()?.Key ?? "";
        }
        // A scene change, a paused period or the first key is not a switch.
        int at = Position - absoluteOffset;
        if (!correct || skipNextInterval || at == 0 || target.Scene != null || plan[at - 1].Command == target.Command) return;
        double interval = Math.Clamp(activeMs - lastAcceptedActiveMs, 0, int.MaxValue);
        if (target.Command)
        {
            toMotionTotal += interval;
            stats.ToMotionMs = (int)Math.Round(toMotionTotal / ++stats.ToMotionCount);
        }
        else
        {
            toTextTotal += interval;
            stats.ToTextMs = (int)Math.Round(toTextTotal / ++stats.ToTextCount);
        }
    }
}
