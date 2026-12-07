using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace TouchTypingStudio;

internal static class TypingExamMaterial
{
    private const string RussianWords =
        "бы вы да до за из ли мы на не но ну об он от по ты уж ум ус яд луг рак жук вол бык ёж шов шум час хор дух " +
        "кит сом кот пёс пыл дым рис сыр чай сок суп бор мох лес сад дом пол зал куб кол мел пир тир рот лоб нос ухо " +
        "луч суд ход шут пух дар жар лёд лён мёд йод юла ель оса ива эхо ура мир миг мак лак бак шар ключ " +
        "дверь стул стол плащ пояс шаль шарф свод щит щука щель ёлка ёжик овёс орех хмель лоза ветка лист ствол " +
        "ручей река вода волна берег море озеро пруд судно парус весло бухта плот суша дождь гроза ветер туман " +
        "снег иней град утро вечер ночь день весна лето осень зима месяц закат луна небо туча звено " +
        "шмель гусь утка чиж грач клюв дрозд сова орёл лиса волк рысь мышь заяц барс тигр зебра коза овца " +
        "сено корм поле корка мука крупа хлеб тост каша лапша рыба икра мята банан слива груша айва репа лук " +
        "тыква лимон укроп перец зёрна масло соус салат вилка нож ложка чашка миска банка ковш " +
        "сумка билет карта касса вагон поезд кран корт каток лыжи конёк склон тропа цепь лента нить клей кисть " +
        "книга том глава текст буква почта адрес цирк сцена пьеса актёр музей вход " +
        "выход съезд съём съел объём изъян едет идёт бежит несёт берёт даёт поёт ждёт спит " +
        "сидит стоит лежит дует течёт шьёт врёт моет видит знает пишет ищет хочет может любит цапля хвоя";

    private const string EnglishWords =
        "an as at be by do go he if in is it me my no of on or so to up us we am can had has her him his may let " +
        "not now one our out put say she see set the too two use was way who why yes yet you all any and are but " +
        "for new old few very many much well more less most only just even still there here these those both same " +
        "each other every never often again after until while under over along near above about from into with " +
        "when where what which then than them they this that take bring carry leave stay stand keep tell speak " +
        "think learn read write make draw move climb jump float swim walk run ride turn watch show look meet " +
        "open close click press start stop save print copy paste phone paper book page check card ink pen note " +
        "line title task plan list name clock time date month week day night dawn dusk noon rain cloud storm snow " +
        "wind sun moon star sky light frost ice calm warm cold cool fresh dark clear fire flame smoke water sea " +
        "lake pond brook pool river coast beach shore bay dune wave tide foam boat ship raft dock port sail oar " +
        "field farm grass leaf tree oak elm pine plant root stem moss fern reed seed grain wheat corn bread cake " +
        "peach pear plum fruit grape apple honey milk cream rice soup stew toast eggs meat beans roast salt " +
        "sweet spice lemon lime mint dish bowl glass cup mug jar plate fork knife spoon tray box fox wax axe next " +
        "text mix six taxi quiz quick quilt quail queen quiet equal zebra zero zone zest zinc jazz buzz maze prize " +
        "cat dog duck owl goose hare mouse deer bear wolf sheep goat calf horse tiger crane raven crow eagle " +
        "wing tail tooth paw claw nest shell hive wool yarn cloth patch dress shirt skirt socks shoes " +
        "train track trail path lane road route bus van cart truck bike wheel brake bell door gate lock " +
        "keys wall brick floor roof attic house room hall porch desk chair shelf couch yard park store " +
        "shop shade tall short small large wide thin thick deep sharp soft rough clean muddy gray green " +
        "blue black white pink red brown tan gold shy bold kind brave glad happy proud smile laugh";

    private static readonly string[] RussianShort = WordBank(RussianWords, false);
    private static readonly string[] EnglishShort = WordBank(EnglishWords, true);

    private static string[] WordBank(string words, bool english) => words.Split(' ')
        .Concat(TypingCurriculum.ReviewWords(english))
        .Where(word => word.Length is >= 2 and <= 5).Distinct(StringComparer.Ordinal).ToArray();

    internal static string Draw(Random random, int stage, bool russian, int minimumLength)
    {
        if (stage == 1) return ShortWords(random, russian, minimumLength);

        var topics = TypingPassageTheme.All.ToArray();
        random.Shuffle(topics);
        int[] forms = [0, 1, 2, 3, 4, 5, 6, 7];
        random.Shuffle(forms);
        var text = new StringBuilder(minimumLength);
        for (int i = 0; text.Length < minimumLength; i++)
        {
            var topic = topics[i % topics.Length];
            int form = forms[i % forms.Length];
            if (i > 0) text.Append(' ');
            text.Append(stage switch
            {
                2 => CapitalizedPhrases(random, russian, topic, form),
                3 => Punctuation(random, russian, topic, form),
                4 => Numbers(random, russian, topic, form),
                _ => Symbols(random, russian, topic, form)
            });
        }
        return text.ToString();
    }

    private static string ShortWords(Random random, bool russian, int minimumLength)
    {
        var bank = (russian ? RussianShort : EnglishShort).ToArray();
        random.Shuffle(bank);
        var missing = (russian ? "абвгдеёжзийклмнопрстуфхцчшщъыьэюя" : "abcdefghijklmnopqrstuvwxyz").ToHashSet();
        var selected = new HashSet<string>(StringComparer.Ordinal);
        int length = -1;
        foreach (var word in bank)
        {
            if (missing.Count == 0) break;
            if (!word.Any(missing.Contains)) continue;
            missing.ExceptWith(word);
            selected.Add(word);
            length += word.Length + 1;
        }
        foreach (var word in bank)
        {
            if (length >= minimumLength) break;
            if (selected.Add(word)) length += word.Length + 1;
        }
        // The coverage words should be distributed throughout the attempt.
        var ordered = selected.Order(StringComparer.Ordinal).ToArray();
        random.Shuffle(ordered);
        return string.Join(' ', ordered);
    }

    private static string CapitalizedPhrases(Random r, bool ru, TypingPassageTheme topic, int form)
    {
        string name = TypingPassageTheme.Name(r, ru);
        var action = topic.Instructions(r);
        string what = action[ru ? 2 : 1], when = action[ru ? 3 : 4];
        return form switch
        {
            0 => ru ? $"{name} обещает {what} {when}" : $"{name} promises to {what} {when}",
            1 => ru ? $"Сегодня {name} сможет {what} {when}" : $"Today {name} can {what} {when}",
            2 => ru ? $"{name} вспоминает как в прошлый раз удалось {what} {when}" :
                $"{name} remembers how we managed to {what} {when} last time",
            3 => ru ? $"Теперь {name} предлагает {what} {when}" : $"Now {name} offers to {what} {when}",
            4 => ru ? $"По плану {name} успеет {what} {when}" :
                $"The plan leaves {name} time to {what} {when}",
            5 => ru ? $"До конца смены {name} планирует {what} {when}" : $"While there is time {name} will try to {what} {when}",
            6 => ru ? $"Вместе с командой {name} сможет {what} {when}" : $"With the team {name} can {what} {when}",
            _ => ru ? $"{name} берётся {what} {when} и сообщит о готовности" :
                $"{name} will {what} {when} and let everyone know"
        };
    }

    private static string Punctuation(Random r, bool ru, TypingPassageTheme topic, int form)
    {
        string name = TypingPassageTheme.Name(r, ru);
        var action = topic.Instructions(r);
        string what = action[ru ? 0 : 1], when = action[ru ? 3 : 4];
        string instruction = TypingPassageTheme.Capital(what);
        return form switch
        {
            0 => ru ? $"Успеем ли мы? {name} отвечает: \"Да, конечно!\" Тогда {what} {when}." :
                $"Will we finish in time? {name} says, \"Yes, there's time!\" Please {what} {when}.",
            1 => ru ? $"{name}, передаю просьбу: \"{instruction} {when}!\" Поможешь?" :
                $"{name}, here's the message: \"Please {what} {when}!\" Can you help?",
            2 => ru ? $"Для встречи нужны папка, блокнот и ручка; ещё {what} {when}." :
                $"Bring a folder, a notebook, and a pen; don't forget to {what} {when}.",
            3 => ru ? $"В заметке есть просьба ({what} {when}). {name}, всё понятно?" :
                $"There's a note on the desk ({what} {when}). {name}, is that clear?",
            4 => ru ? $"План уточнили, и {name} уже в курсе. {instruction} {when}; отчёт подождёт." :
                $"{name} brought it up, and we've agreed on a plan. {instruction} {when}; the report can wait.",
            5 => ru ? $"{name}, у команды два дела: разложи материалы и {what} {when}. Спасибо!" :
                $"{name}, we've got two things to do: lay out the materials and {what} {when}. Thanks!",
            6 => ru ? $"Сначала разберёмся с планом, затем приступим к делу. {name}, {what} {when}." :
                $"First we'll settle the plan, then we'll get to work. {name}, {what} {when}.",
            _ => ru ? $"{instruction} {when}, пожалуйста. {name} в списке, а кто ещё придёт?" :
                $"{instruction} {when}, please. {name}'s on the list, but who's coming too?"
        };
    }

    private static string Numbers(Random r, bool ru, TypingPassageTheme topic, int form)
    {
        string date = TypingPassageTheme.Date(r), time = TypingPassageTheme.Clock(r);
        string name = TypingPassageTheme.Name(r, ru);
        string subject = topic.Topic(ru);
        int id = r.Next(101, 999), number = r.Next(2, 21), room = r.Next(10, 120), sum = r.Next(30, 210);
        int fraction = 5 * r.Next(20);
        if (!ru) date = date.Replace('.', '/');
        return form switch
        {
            0 => ru ? $"{name}, бронь {id} на {date} подтверждена. Встреча у платформы {number} в {time}, затем в зал {room}." :
                $"{name}, booking {id} for {date} is confirmed. Meet at platform {number} at {time}, then go to room {room}.",
            1 => ru ? $"В накладной {id} количество коробок: {number}. Партию заберут {date} в {time} со склада {room}." :
                $"Invoice {id} lists {number} boxes. Collect them on {date} at {time} from depot {room}.",
            2 => ru ? $"Тема: {subject}. Группа {number} собирается {date} в {time}. Код для входа: {id}." :
                $"Subject: {subject}. Group {number} meets on {date} at {time}. Use entry code {id}.",
            3 => ru ? $"{name}, сумма по заказу {id}: {sum},{fraction:00} руб. Чек от {date} появится в кабинете {room} после {time}." :
                $"{name}, order {id} totals {sum}.{fraction:00} dollars. Pick up the receipt for {date} in room {room} after {time}.",
            4 => ru ? $"В заявке {id} на {date} оставили места {number}-{number + 3}. Регистрация перед началом в {time}." :
                $"Booking {id} holds seats {number}-{number + 3} for {date}. Please check in before the {time} start.",
            5 => ru ? $"{date} в {time} запишите итог замера: {number},{fraction:00} см. Строка {room}, карточка {id}." :
                $"On {date} at {time}, log the measurement of {number}.{fraction:00} cm. Use row {room} on card {id}.",
            6 => ru ? $"После {time} проверьте страницы {number}-{number + 5}. Это отчёт {id} от {date}, папка {room}." :
                $"After {time}, check pages {number}-{number + 5}. Use report {id} from {date} in folder {room}.",
            _ => ru ? $"{name}, поезд {id} на {date} отправится в {time}. Путь {number}, место {room}; билет сохранён в телефоне." :
                $"{name}, train {id} on {date} leaves at {time}. Track {number}, seat {room}; the ticket is on your phone."
        };
    }

    private static string Symbols(Random r, bool ru, TypingPassageTheme topic, int form)
    {
        int units = r.Next(3, 15), price = r.Next(units, 28), mark = r.Next(120, 900), percent = r.Next(1, 10) * 5;
        string file = topic.Folder + "_" + mark + ".txt";
        string percentNote = $"+{percent}%";
        string subject = topic.Topic(ru);
        string what = topic.Instructions(r)[ru ? 0 : 1];
        return form switch
        {
            0 => ru ? $"Заказ №{mark} ({subject}): {units}*{price}={units * price}. Пометка: резерв {percentNote}." :
                $"Order #{mark} ({subject}): {units}*{price}=${units * price}. Set reserve to {percentNote}.",
            1 => ru ? $"Запись №{mark} ({subject}): добавь поле (было + пришло). Итог: {units}+{price}={units + price}. Метка: список_{mark}." :
                $"In record #{mark} ({subject}), set new_total = {units}+{price}. Save [{file}] and send a copy to desk@example.test.",
            2 => ru ? $"Архив №{mark}: тема ({subject}), метка итог_{mark}. Цена за единицу: {units * price}/{units}={price}." :
                $"Archive #{mark} ({subject}): use {{total: {units * price}, per_unit: {price}}}. Check [{file}] and compare {units * price}/{units}.",
            3 => ru ? $"Бланк №{mark} ({subject}): (получено {price}) - (выдано {units}) = {price - units}. Резерв: {percentNote}." :
                $"Form #{mark} ({subject}): (received {price}) - (released {units}) = {price - units}. Use the label stock_{mark}.",
            4 => ru ? $"Проверка №{mark}: {what}. Поле (ставка) = {percent}%. Сравни метки чек_{mark} и резерв_{mark}." :
                $"Check #{mark}: {what}. Use >{units} and <= {units + price}. Send [{file}] to accounts@example.test.",
            5 => ru ? $"В журнале (строка №{mark}) отметь тему: {subject}. Путь: отчёты/смена_{mark}. Доля резерва: {percent}%." :
                $"Log entry #{mark} ({subject}): set tag = '{topic.Folder}' & send the result to team@example.test. Path: logs/{file}.",
            6 => ru ? $"Таблица №{mark} ({subject}): проверь строку (группа {units}). Формат (номер/партия) = {mark}/{price}; сохрани отчёт_{mark}." :
                $"Sheet #{mark} ({subject}): check row {units}, column {price}. Keep tag [batch_{mark}] and set change = -{percent}%.",
            _ => ru ? $"Копия акта №{mark}: {what}. Количество = {units}*{price}. В поле (резерв) поставь {percentNote}; метка копия_{mark}." :
                $"Copy of form #{mark}: {what}. Qty = {units}*{price}. Compare [old_{mark}] -> [new_{mark}]; keep reserve {percentNote}."
        };
    }
}
