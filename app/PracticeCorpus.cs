using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TouchTypingStudio
{
    internal static class PracticeCorpus
    {
        private static readonly string[][] Russian =
        {
            new[]
            {
                "Утром окна запотели, и я включил свет.", "В конверте лежала карта нашего района.",
                "Лёд растаял, а на реке появилась рябь.", "Маша закрыла книгу и посмотрела на часы.",
                "На столе осталась чашка горячего чая.", "Где начинается тропа к озеру?",
                "В саду расцвели белые яблони.", "У окна спал кот, свернувшись клубком.",
                "Вера повесила снимок рядом с дверью.", "Наконец-то выглянуло солнце!",
                "Мы вернулись домой до начала дождя.", "Дежурный принёс ключи от зала."
            },
            new[]
            {
                "Поезд подъехал тихо, хотя перрон был почти пуст.", "Если успеешь, захвати фонарь и запасные батарейки.",
                "Когда закроется выставка и где можно взять каталог?", "Утром ветер стих, зато к вечеру опять поднялись волны.",
                "Назови удобный день, и мы перенесём встречу.", "Через десять минут занавес поднялся, и оркестр заиграл.",
                "Кто-то оставил у входа зонтик, перчатки и блокнот.", "Неужели этот снимок сделан возле нашего дома?",
                "Я вышел чуть раньше, чтобы пройтись вдоль набережной.", "Вот и первый снег, а на дорожке уже появились следы!",
                "Рядом с хлебом лежали яблоки, орехи и горсть изюма.", "Пока вода грелась, мы раскладывали карточки на столе."
            },
            new[]
            {
                "На наклейке было написано: \"Открывать с этой стороны\".", "Три детали уже готовы; четвёртую проверим после обеда.",
                "Запиши адрес: улица Полевая, дом 7, подъезд 2.", "Завтра у нас две встречи: в 10:30 и в 14:00.",
                "В зале (слева от входа) установили новый экран.", "Билет № 14 оказался просрочен: дата на нём была вчерашняя.",
                "Проверь цифры: на второй странице указано 35%, а на первой - 53%.", "Он спросил: \"У нас есть запасной ключ?\"",
                "Мы взяли воду, бинт и карту; дорога петляла между холмами.", "В расписании (его обновили в четверг) поменялись два пункта.",
                "Раздел 3: вопросы, ответы и несколько примеров.", "Путь занял 2 часа, хотя мы планировали уложиться в 90 минут."
            }
        };

        private static readonly string[][] English =
        {
            new[]
            {
                "The garden was quiet in the morning.", "A red bicycle stood by the gate.",
                "Nora packed a notebook and a pencil.", "Where did you leave the keys?",
                "Rain tapped against the kitchen window.", "Please bring a cup of tea.",
                "The clouds broke, and the sun appeared.", "A small boat crossed the lake.",
                "Daniel made a map of the old town.", "We found the last missing piece!",
                "Lucy opened the letter after lunch.", "The train arrived at the far platform."
            },
            new[]
            {
                "When the bell rang, we folded the map and went outside.", "Maya checked the address, then slipped the letter into her bag.",
                "If the trail is muddy, take the longer path across the field.", "Would you like to stop for coffee before we head home?",
                "The shelves held old records, loose photographs, and a blue vase.", "We missed the first bus, but the next one came within minutes.",
                "I couldn't hear the announcement over the sound of the rain.", "Wait until both lights turn green!",
                "After dinner, we took turns reading from the same book.", "The box looked empty, yet something rattled inside it.",
                "Sam walked back to the bridge, where we had left the canoe.", "Don't forget your scarf; the wind is getting colder."
            },
            new[]
            {
                "The sign read: \"Please close the gate behind you.\"", "Our meeting starts at 10:30; bring the latest draft.",
                "Check the last page: the total should be $32.50, including tax.", "At 7:15, the room was still empty (except for two folding chairs).",
                "I had four options: walk, wait, call a friend, or turn back.", "She asked, \"Can you meet me at the west entrance?\"",
                "We expected a 5% increase, but sales rose by 8% in July.", "Write the route on the label: Market Street -> River Road.",
                "That was a close call - the gate shut just as we reached it!", "Package B contains 12 brackets, 24 screws, and a spare label.",
                "The notes (pages 4-6) list the sources; the appendix explains the method.", "Reply with \"yes\" or \"no\" before Friday, and include room #204."
            }
        };

        private static readonly string[] Symbols =
        {
            "!", "?", ".", ",", "+", "-", "=", "()", "[]", "{}", "'", "\"", ":", ";", "*", "&", "%",
            "+=", "-=", "==", "!=", ">=", "<=", ":=", "//", "**", "->", "&&", "||", "_", "\\", "@", "#", "$", "^", "~", "`", "0", "9"
        };

        private static readonly Func<Random, string>[][] AdvancedPython =
        {
            new Func<Random, string>[]
            {
                r => Repair("values = [" + Number(r) + ", 8, 1]\npairs = {f'n_{item}': item**2 for item in values if item % 2 != 0}", "{", "]"),
                r => Repair("rows = [('a', " + Number(r) + "), ('b', 2)]\nresult = sorted(rows, key=lambda row: row[1], reverse=True)", "[1]", "}"),
                r => Repair("config = {'start': " + Number(r) + ", 'step': 2, 'stop': 20}\nindices = list(range(config['start'], config['stop'], config['step']))", "['stop']", ","),
                r => Repair("vector = [-1, " + Number(r) + ", 5]\nfiltered = [value**2 if value >= 0 else 0 for value in vector]", ">=", "_"),
                r => Repair("pages = {'first': [" + Number(r) + ", 8], 'last': [2, 7]}\nprint('last=%r' % (pages['last'][::-1],))", "[::-1]", ")")
            },
            new Func<Random, string>[]
            {
                r => Repair("record = {'ready': True, 'points': (" + Number(r) + ", 5)}\nassert record['ready'] and (record['points'][0] >= 1), f'{record!r}'", ">=", "<="),
                r => Repair("data = {'items': [[1, " + Number(r) + "], [3, 4]], 'flags': {'on', 'off'}}\nresult = {f'row_{i}': row[::-1] for i, row in enumerate(data['items']) if set(row) & {1, 3}}", "[::-1]", "]]"),
                r => Repair("slots: dict[str, tuple[int, int]] = {'east': (" + Number(r) + ", 7), 'west': (2, 9)}\nfor zone, (x, y) in slots.items():\n    print(f'{zone}: {x * y:04d}', end='; ')", ":04d", "::"),
                r => Repair("base = {'user': {'roles': ['reader'], 'active': False}, 'time': " + Number(r) + "}\npatch = {'time': base['time'] // 2}\nprint({**base, **patch}['time'] != 0, sep=' | ')", "**patch", "(("),
                r => Repair("samples = [(x, (x << 2) | 1) for x in range(" + Number(r) + ")]\nsummary = [f'{n:02d}={v:#06b}' for n, v in samples if v & 0b100]\nprint(' / '.join(summary))", ":#06b", "#:")
            }
        };

        public static Func<Random, string>[] Python(int level)
        {
            return level < 3 ? PythonDrills.CodeLevels[level].Blocks : AdvancedPython[level - 3];
        }

        // One extra entry in the ordinary rotation. Full alphabet drills have
        // a separate coverage rule. A single sentence does not have a quota.
        private static readonly string[][] RussianNotes =
        {
            new[] { "У подъезда расцвела сирень.", "Поезд въехал в тоннель.", "Съёмка началась утром.", "Мы съели весь пирог." },
            new[] { "Мы съехали с шоссе, чтобы купить мёда.", "Кто объяснит, как добраться до причала?",
                "Когда поезд подъехал к станции, уже светало.", "На доске висит объявление о наборе в хор." },
            new[] { "На въезде в город стоял указатель: \"До центра 5 км\".",
                "В 17:30 диктор объявил посадку на рейс 206.", "В среду съёмка начнётся в 9:15, сразу после репетиции.",
                "Объём бака уменьшили с 40 до 35 литров, чтобы освободить место." }
        };

        private static readonly string[][] EnglishNotes =
        {
            new[] { "The lake froze overnight.", "The pizza is ready.", "A bee buzzed past me.", "The zip on my coat broke." },
            new[] { "When the fog lifted, we saw the horizon.", "Could you put the berries in the freezer?",
                "We solved the puzzle before the train arrived.", "A jazz trio played while we waited for dinner." },
            new[] { "The quiz starts at 18:30, and each team gets 12 questions.",
                "At 7:15 the first rays of sunlight reached the frozen lake.", "A sign by the lift read: \"Jazz tonight at 8.\"",
                "We ordered 3 pizzas for 9 people, so everyone had a second slice." }
        };

        // One scene per rotation. Alternatives within a scene share the same
        // grammatical form. Longer versions add context, then a date or quantity.
        private static Func<Random, string> Scene(int level, string starts, string actions,
            string objects, string details, string figures)
        {
            string[] subjects = starts.Split('|'), verbs = actions.Split('|'), nouns = objects.Split('|');
            string[] endings = (level == 1 ? details : figures).Split('|');
            return random =>
            {
                int subject = random.Next(subjects.Length);
                // The two Russian singular forms agree with Я or a third-person subject.
                string verb = verbs.Length == 2 ? verbs[subjects[subject] == "Я" ? 0 : 1] : verbs[random.Next(verbs.Length)];
                string sentence = subjects[subject] + " " + verb + " " + nouns[random.Next(nouns.Length)];
                if (level == 0) return sentence + ".";
                string ending = endings[random.Next(endings.Length)];
                if (level == 2)
                    ending = string.Format(CultureInfo.InvariantCulture, ending, random.Next(1970, 2000),
                        random.Next(10, 21), TypingPassageTheme.Clock(random));
                return sentence + (ending.StartsWith(",", StringComparison.Ordinal) ? "" : " ") + ending + ".";
            };
        }

        private static IEnumerable<Func<Random, string>> EverydayScenes(bool ru, int level)
        {
            if (ru)
            {
                yield return Scene(level,
                    "Я|Моя сестра|Мой сосед|Мой брат|Моя подруга|Мой друг|Наша семья|Моя тётя",
                    "живу|живёт",
                    "в Казани|в небольшом городе|в новом доме|в деревне|на юге страны|в Ярославле|в старом районе|на берегу озера",
                    "недалеко от леса|в пяти минутах от станции|рядом с библиотекой|в тихом месте",
                    "с {0} года|уже {1} лет");
                yield return Scene(level,
                    "На ковре|На балконе|На диване|На скамейке|Под деревом|У двери|На лестнице|На веранде",
                    "сидит|спит|лежит|дремлет|свернулся клубком|зевает|отдыхает|вытянулся",
                    "наш кот|наш щенок|рыжий кот|серый котёнок|соседский пёс|маленький котёнок|старый пёс|белый кот",
                    ", а я читаю книгу|, а мы тихо беседуем|, хотя на улице шумно|, как и вчера",
                    ", а на часах {2}|, а я жду звонка в {2}");
                yield return Scene(level,
                    "У меня|У нас|У Лены|У Ивана|У моего брата|У моей сестры|У моих друзей|У соседей",
                    "дома есть|дома стоит|в комнате есть|у окна стоит|в кабинете стоит|в гостиной стоит|у стены стоит|в доме есть",
                    "стол|шкаф|диван|книжный шкаф|стеллаж|обеденный стол|буфет|комод",
                    "из светлого дерева|из тёмного дуба|ручной работы|из сосны",
                    ", который сделали в {0} году|, которому уже {1} лет");
                yield return Scene(level,
                    "Сегодня|Завтра|В пятницу|В субботу|В воскресенье|В среду|В понедельник|Во вторник",
                    "мы идём|я иду|мы с мамой идём|мы с детьми идём|мы с друзьями идём|мы с отцом идём|мы с братом идём|мы все идём",
                    "в кино|на выставку|в музей|в театр|на балет|на концерт|в галерею|в цирк",
                    "вместо обычной прогулки|сразу после обеда|вместо того чтобы сидеть дома|после занятий",
                    ", билеты у нас на {2}|, встречаемся у входа в {2}");
                yield return Scene(level,
                    "Я|Мама|Брат|Моя сестра|Мой сосед|Мой друг|Бабушка|Мой дед",
                    "люблю|любит",
                    "запах хлеба|утреннюю тишину|шум волн|вид на озеро|звон колоколов|пение птиц|вечерний свет|запах сена",
                    "в нашей деревне|в начале лета|, когда мы живём за городом|, как и вся наша семья",
                    "на даче, где мы живём с {0} года|на даче, где уже {1} лет собирается вся семья");
                yield return Scene(level,
                    "Вчера|В субботу|В начале недели|В пятницу|На днях|В тот день|В среду|В воскресенье",
                    "я видел|я заметил|мы видели|мы заметили|я увидел|мы увидели|дети увидели|друзья заметили",
                    "оленя|белку|двух ежей|зайца|лису|лося|синицу|дятла",
                    "на краю леса|недалеко от дома|у старой мельницы|во время прогулки",
                    "во время прогулки, около {2}|у озера, когда часы показывали {2}");
                yield return Scene(level,
                    "Мы|Они|Оба брата|Мы с братом|Мы с сестрой|Мои сёстры|Мои родители|Мы с отцом",
                    "давно хотели|давно собирались|собирались|решили|наконец смогли|любили|начали|пытались",
                    "играть в теннис|танцевать|заниматься музыкой|снимать кино|рисовать с натуры|ходить в горы|изучать языки|петь в хоре",
                    "в свободное время|вместе с друзьями из школы|во время каникул|в выходные",
                    "ещё {1} лет назад|во время летних каникул {1} лет назад");
                yield return Scene(level,
                    "В нашем городе|В соседнем селе|В этом районе|На нашей улице|В центре города|В новой части города|В старом квартале|У нас в посёлке",
                    "недавно открыли|откроют|начали строить|решили открыть|хотят открыть|будут строить|планируют открыть|открыли",
                    "школу|библиотеку|музей|больницу|кинотеатр|спортивный зал|детский сад|почтовое отделение",
                    "рядом с парком|на месте старого рынка|у автобусной остановки|недалеко от станции",
                    "на месте дома, снесённого в {0} году|на улице, которая появилась {1} лет назад");
                yield break;
            }
            yield return Scene(level,
                "My friends|My cousins|Two students|My neighbours|My sisters|My sons|My parents|My children",
                "enjoy|love|like|miss|really enjoy|especially like|prefer|have taken up",
                "swimming|singing|dancing|sailing|painting|hiking|running|fishing",
                "in the summer|on Sunday mornings|in their spare time|at weekends",
                "with a group of {1} friends|with a club founded in {0}");
            yield return Scene(level,
                "I|We|My friends and I|My cousins|Our neighbours|My sisters|My parents|My friends",
                "found|saw|noticed|spotted|discovered|came across|stopped to look at|took a picture of",
                "a tiny nest|an unusual stone|a silver coin|a sign|an old building|a little bird|a wooden bench|a small boat",
                "on a walk by the river|during a visit to the island|on our way home|near the canal",
                "during a visit to the island in {0}|on a trip to the coast in {0}");
            yield return Scene(level,
                "My sister|My son|My cousin|My neighbour|My friend|My aunt|My uncle|My brother",
                "lives|studies|works|runs a small business|owns a flat|has a job|teaches music|is looking for a flat",
                "in Dublin|in London|in Sydney|in Boston|in Chicago|in Bristol|in New York|in San Diego",
                "near a university|in a quiet neighbourhood|close to the city centre|near a train station",
                "in a building dating from {0}|about {1} minutes from the station");
            yield return Scene(level,
                "On Sundays|In summer|On Fridays|On sunny days|In winter|On Mondays|On Saturdays|In autumn",
                "I like to|we like to|I often|we sometimes|my friends and I|my cousins|my friends|my sisters",
                "go for a walk|visit a museum|visit an art gallery|go shopping|go cycling|play tennis|go for a run|go swimming",
                "in the city|on the other side of town|before dinner|near my home",
                "with a group of {1} people|with {1} other people");
            yield return Scene(level,
                "Our class|Our college|My team|Our group|My company|Our club|Our school|Our choir",
                "is planning|is organising|is discussing|is considering|has announced|is arranging|is preparing for|has planned",
                "a visit to London|a music festival|a fundraising event|a picnic|a trip to Italy|a film night|a charity walk|a concert",
                "in the coming months|next year|in the spring|in June",
                "for {1} guests|for a group of {1} students");
            yield return Scene(level,
                "In June|Last summer|In May|Last winter|In April|In July|In August|In September",
                "I joined|we found|my sister joined|my friends joined|I discovered|my cousin joined|we joined|my friend joined",
                "a swimming club|a sailing club|a singing group|a running club|a writing group|a film society|a hiking club|a dance group",
                "in my town|for beginners|at a local university|near the city centre",
                "with {1} members|with about {1} active members");
            yield return Scene(level,
                "I|We|My sister and I|My friends|Our students|My cousins|My sons|My sisters",
                "made|bought|ordered|chose|brought|prepared|picked up|packed",
                "some sandwiches|a fruit salad|a spinach pie|some biscuits|some pancakes|some muffins|some bread|a chocolate cake",
                "for lunch|for the journey|for a picnic|on Sunday",
                "for a group of {1} people|for a picnic with {1} friends");
            yield return Scene(level,
                "My cousin|My friend|My sister|My father|My aunt|My brother|My son|My neighbour",
                "is reading|is writing|has written|is editing|is working on|is discussing|has just finished|is translating",
                "a book|an article|a short story|an essay|a report|a series of articles|a column|a new book",
                "about island life|about life in a small town|about music and society|about travelling in India",
                "about life in India in {0}|about a journey of {1} miles");
        }

        public static Func<Random, string>[] Prose(ContinuousKind kind, int level)
        {
            bool ru = kind == ContinuousKind.Russian;
            var notes = (ru ? RussianNotes : EnglishNotes)[level];
            return TypingPassageTheme.All.Select(scene => (Func<Random, string>)(r => scene.Sentence(r, ru, level)))
                .Concat(new Func<Random, string>[] { r => notes[r.Next(notes.Length)] })
                .Concat(EverydayScenes(ru, level))
                .ToArray();
        }

        public static string[] Words(bool ru, int level)
        {
            return (ru ? Russian : English).Take(level + 1).SelectMany(group => group)
                .SelectMany(line => line.ToLowerInvariant().Split(' '))
                .Select(token => new string(token.Where(char.IsLetter).ToArray()))
                .Where(word => word.Length >= (level == 2 ? 4 : 2)).Distinct().ToArray();
        }

        public static Func<Random, string>[] AsBlocks(IEnumerable<string> snippets)
        {
            return snippets.Select(line => (Func<Random, string>)(_ => line)).ToArray();
        }

        public static Func<Random, string>[] SymbolBlocks(int level, string[] custom)
        {
            var bank = custom.Length > 0 ? custom : Symbols.Take(level == 0 ? 17 : level == 1 ? 29 : Symbols.Length).ToArray();
            return new Func<Random, string>[] { random => SymbolLine(random, bank, level) };
        }

        private static string SymbolLine(Random random, string[] bank, int level)
        {
            int tokenCount = 10 + level * 5;
            var parts = new List<string>();
            int size = 0;
            while (parts.Count < tokenCount && size < 160)
            {
                string token = bank[random.Next(bank.Length)];
                if (bank.Length > 1 && parts.Count > 0 && parts.Last() == token)
                {
                    int next = (Array.IndexOf(bank, token) + 1) % bank.Length;
                    token = bank[next];
                }
                parts.Add(token);
                size += token.Length + 1;
            }
            return string.Join(level == 2 ? "" : " ", parts);
        }

        private static string Number(Random random)
        {
            return random.Next(1, 10).ToString(CultureInfo.InvariantCulture);
        }

        private static string Repair(string code, string before, string extra)
        {
            int index = code.IndexOf(before, StringComparison.Ordinal);
            return code.Insert(index, extra + new string(CodeText.Erase, extra.Length));
        }
    }
}
