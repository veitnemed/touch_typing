using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace TouchTypingStudio;

internal enum TypingExamWordSet { None, Short, Capitalized }

internal static class TypingExamMaterial
{
    internal static string Draw(Random random, int stage, bool russian, int minimumLength,
        TypingExamWordSet wordSet = TypingExamWordSet.None)
    {
        if (stage == 1 || wordSet == TypingExamWordSet.Short) return ExamWords(random, russian, minimumLength);
        if (wordSet == TypingExamWordSet.Capitalized) return ExamWords(random, russian, minimumLength, capitalized: true);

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

    private static string ExamWords(Random random, bool russian, int minimumLength, bool capitalized = false)
    {
        var bank = TypingWordBank.Words(!russian, 2, capitalized ? 10 : 5);
        var alphabet = russian ? TypingWordBank.RussianAlphabet : TypingWordBank.EnglishAlphabet;
        var words = TypingWordBank.CoveredTokens(bank, alphabet, random);
        return TypingWordBank.Text(capitalized ? words.Select(word => TypingPassageTheme.Capital(word)) : words, minimumLength);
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
