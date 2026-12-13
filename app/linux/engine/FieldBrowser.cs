using System;
using System.Linq;
using static TouchTypingStudio.FieldOp;

namespace TouchTypingStudio;

internal static partial class FieldCatalog
{
    private static FieldPage Site(string title, string domain, string heading, params string[] columns) =>
        new(title, "https://" + domain + ".test", "chrome", heading, columns);

    // Every source contains a plausible near miss. A search gets the learner to
    // a pair of rows; the brief specifies how to choose between them.
    private static string[] Listings(FieldPage page, Random rng, int ticket, string prefix,
        string name, string good, string miss, string[] others, Func<int,string> detail)
    {
        // Preserve at least one alternative, but don't teach a fixed row count.
        int count = Math.Min(others.Length, 10 + ticket % 7);
        int start = ticket - rng.Next(1, count);
        var selected = page.Add(prefix + ticket, name, good);
        page.Add(prefix + start, name, miss);
        for (int i = 1; i < count; i++)
            if (start + i != ticket) page.Add(prefix + (start + i), others[i - 1], detail(i));
        page.Shuffle(rng);
        return selected;
    }

    // The chosen material changes the work, not just its reference number.
    // URLs, titles, duplicates and labels are also visible through the ordinary
    // history, find bar and tab-search overlays of the simulation.
    private static FieldPlan Browser(int index, Random rng, int id, int material)
    {
        string Choose(string first, string second, string third) => material switch { 0 => first, 1 => second, _ => third };
        var shows = Mix(["Дорога к озеру", "Четыре стены", "Синий час", "Соседи", "Переправа", "За рекой", "Воскресенье",
            "Метро", "Тихий двор", "Остановка", "Вечер пятницы", "Новоселье", "Времена года", "Расписание", "Горизонт", "Трамвай"], rng);
        var cities = Mix(["Сосновск", "Яровое", "Лесное", "Мостовая", "Заречье", "Озёрный", "Вишнёвое", "Зелёный мыс",
            "Ладожская", "Луговая", "Речное", "Северный", "Новый город", "Ясное", "Петрово", "Речной вокзал"], rng);
        var firms = Mix(index switch
        {
            0 => ["Орбита", "Дальний свет", "Кинодом", "Панорама", "Луч", "Полдень", "Вега", "Высота",
                "Салют", "Октябрь", "Факел", "Юность", "Атлас", "Пионер", "Маяк", "Звезда"],
            2 => ["Ясень", "Два винта", "Чистый лист", "Шпунт", "Лоток", "Альбом", "Чертёж", "Опора",
                "Город мастеров", "Кисть", "Переплёт", "Ватман", "Бук", "Матрица", "Полка", "Сосна"],
            3 => ["Свод", "Картотека", "Папка", "День за днём", "Блокнот", "Листок", "Оттиск", "Верста",
                "Поток", "Строка", "Почтамт", "Стол заказов", "Резерв", "Выборка", "Доска", "Пульс"],
            4 => ["Светлова", "Рощин", "Белов", "Ким", "Волков", "Титова", "Котова", "Громова",
                "Васильев", "Мельник", "Самойлова", "Соколов", "Макарова", "Павлов", "Ли", "Новикова"],
            6 => ["Речной", "Северный", "На площади", "Южный", "У парка", "Озерки", "Горки", "Центр",
                "Лесной", "Вокзальный", "Порт", "Старый город", "Западный", "Нагорный", "Солнечный", "Заводской"],
            _ => ["Касса", "Редакция", "Медиатека", "Галерея", "Архив", "Фотостудия", "Сцена", "Лекторий",
                "Снабжение", "Реквизит", "Свет", "Гардероб", "Прокат", "Навигация", "Афиша", "Мастерская"]
        }, rng);
        int n = rng.Next(5, 10), hour = rng.Next(17, 21);
        string time = $"{hour+1}:{rng.Next(0, 4) * 15:00}", due = $"{rng.Next(10, 25)} мая";
        var desk = Site("Черновики", "desk", "", "Источник", "Выбор", "Состояние");
        FieldPlan plan = null;

        void Start(string title, string description, string skill, string keys, string home, string result, string first)
        {
            desk.Title = home;
            desk.Heading = $"{home}  ·  №{id}";
            plan = new(title, description, keys, desk, result)
            {
                Skill = skill, Dossier = WebDossier.Application(index, id, home, material)
            };
            plan.Stage(first);
        }

        FieldPage Register(string title, string domain, string facet, string[] pool = null)
        {
            var page = Site(title, domain, title, "Код",
                pool == cities ? "Направление" : pool == shows ? "Фильм" : index switch
                {
                    0 => "Кинотеатр", 2 => "Поставщик", 3 => "Сервис", 4 => "Сотрудник", 6 => "Филиал", _ => "Отдел"
                }, facet);
            plan.Pages.Add(page);
            return page;
        }

        string[] Entries(FieldPage page, string[] pool, string good, string miss, Func<int,string> detail = null)
        {
            string prefix = ((char)('S' - plan.Pages.IndexOf(page) + 1)).ToString();
            string Other(int position)
            {
                if (detail != null) return detail(position);
                int number = id + position * 7;
                if (good.EndsWith(" мая", StringComparison.Ordinal)) return $"{1 + number % 28} мая";
                if (TimeSpan.TryParseExact(good, @"hh\:mm", null, out _))
                    return $"{8 + number % 12:00}:{15 * (position % 4):00}";
                return position % 2 == 0 ? good : miss;
            }
            return Listings(page, rng, id + (plan.Pages.IndexOf(page) - 1) * 16, prefix, pool[^1], good, miss, pool, Other);
        }

        void Need(FieldPage page, FieldOp op, string[] row, string rule = null)
        {
            string choice = $"«{row[1]}»{rule ?? ", " + row[2]}";
            string action = op == Bookmark ? $"Добавьте закладку на вкладке «{page.Title}»" :
                $"В «{desk.Title}» нужна {(op == Link ? "ссылка" : "строка")} из вкладки «{page.Title}»";
            plan.Step(op, page, $"{action} · {choice}",
                page.Title, row[0] + " · " + row[1] + " · " + row[2], row,
                problem: $"Сверьте запись в «{page.Title}» · {choice}");
        }

        void Pick(FieldPage p, FieldOp op, string[] pool, string good, string miss, string rule = null,
                  Func<int, string> detail = null) => Need(p, op, Entries(p, pool, good, miss, detail), rule);

        void RestorePage(FieldPage p)
        {
            p.Hidden = true;
            plan.Step(Restore, p, $"Верните закрытую вкладку «{p.Title}».", "Вкладка", p.Title);
        }
        void NewPage(FieldPage p)
        {
            p.Hidden = true;
            string host = p.Path["https://".Length..];
            plan.Step(Address, p, $"Откройте в новой вкладке {host}", "Адрес", host, value: host);
        }
        void ClosePage(FieldPage p) =>
            plan.Step(Close, p, $"Закройте вкладку «{p.Title}».", "Закрыта", p.Title);
        void SearchTab(FieldPage p)
        {
            string domain = p.Path["https://".Length..];
            plan.Step(FindTab, p, $"Найдите «{p.Title}» в поиске вкладок по адресу {domain}.", "Вкладка", p.Title,
                value: domain);
        }
        void HistoryPage(FieldPage p, string[] row)
        {
            string refNo = p.RowAddress(row)["https://".Length..];
            plan.Step(InHistory, p, $"В истории откройте {refNo}.", "Посещённая страница", row[1], row, value: refNo);
        }
        void Two(Action first, Action second)
        {
            if (material == 1) { second(); first(); }
            else { first(); second(); }
        }
        void Submit(string text) => plan.Step(Run, desk, $"В «{desk.Title}» {text}.", "Готово", plan.Result);

        switch (index)
        {
            case 0:
            {
                string kind = Choose("Стандарт", "Большой зал", "Субтитры");
                Start("Подобрать сеанс", "Найдите подходящее время и площадку. В заявку нужна ссылка на сеанс, а не адрес всего расписания.",
                    "Поиск на странице и адрес записи", "Ctrl+F · F3 · Ctrl+L", "Вечерний сеанс",
                    $"«{shows[^1]}» · {time} · {firms[^1]} · {kind}", "Время и площадка");
                var listing = Register("Расписание", "airtime", "Начало", shows);
                Pick(listing, Link, shows, time, "15:30", $" после {hour}:00", i => $"{10 + i % 12}:{15 * (i % 4):00}");
                if (material == 1) listing.Rows.Sort((a, b) => string.CompareOrdinal(a[2], b[2]));
                var halls = Register("Площадки", "screens", "Доступно", firms);
                Pick(halls, Copy, firms, $"Экранов: {n+1}", $"Экранов: {n-1}", $", минимум {n} экранов", i => $"Экранов: {i}");
                plan.Stage("Бронирование");
                var order = Register("Билеты", "tickets", "Сеанс", shows);
                var rules = Register("Правила", "visit", "Условия");
                Two(() => { NewPage(order); Pick(order, Link, shows, kind, "Предпоказ"); },
                    () => Pick(rules, material == 2 ? Bookmark : Copy, firms, "Возврат до сеанса", "Без возврата"));
                plan.Stage("Маршрут");
                Pick(Register("Как добраться", "halls", "Вход"), Link, firms, "Для гостей", "Служебный");
                Submit("подтвердите бронь");
                break;
            }
            case 1:
            {
                string ticket = Choose("Поезд", "Автобус", "Паром");
                Start("Вернуть бронирование", "Восстановите закрытую бронь и сохраните условия поездки.",
                    "Закрытая вкладка и закладки", "Ctrl+Shift+T · F3 · Ctrl+D", "Маршрут",
                    $"{ticket} · {cities[^1]} · {time}. Условия и билеты сохранены.", "Бронь");
                var booking = Register("Мои поездки", "booking", "Отправление", cities);
                RestorePage(booking);
                Pick(booking, Bookmark, cities, time, "11:00");
                plan.Stage("Билеты");
                var passes = Register("Посадка", "trip", "Билет", cities);
                Two(() => Pick(passes, Link, cities, ticket, "Экскурсия"),
                    () => Pick(Register("Условия тарифа", "fares", "Тариф", cities), Bookmark, cities,
                        "С багажом", "Без багажа"));
                plan.Stage("К месту отправления");
                var platform = Register("Платформы", "gate", "Путь", cities);
                if (material == 0) SearchTab(platform);
                else NewPage(platform);
                Pick(platform, Copy, cities, $"Путь {n}", "Отменён");
                Submit("сохраните маршрут");
                break;
            }
            case 2:
            {
                string objectName = Choose("Мебель", "Бумага", "Инструменты");
                Start("Найти вкладку поставщика", "Среди похожих вкладок найдите заказ, прайс и адрес склада.",
                    "Поиск открытых вкладок", "Ctrl+Shift+A · Enter · Ctrl+L", "Закупка",
                    $"«{firms[^1]}» · {objectName} · цена от {due}", "Заказ и цена");
                var orders = Register("Заказы · в работе", "orders", "Товар");
                var prices = Register("Цены · для офиса", "price", "Дата");
                var warehouse = Register("Склад · выдача", "pickup", "Статус");
                foreach (var (title, domain) in new[]{("Заказы · архив","previous"), ("Цены · черновик","rates"), ("Склад · возврат","returns")})
                    Entries(Register(title, domain, "Данные"), firms, "Черновик", "Архив");
                Two(() => { SearchTab(orders); Pick(orders, Link, firms, objectName, "Доставка"); },
                    () => { SearchTab(prices); Pick(prices, Copy, firms, due, "1 мая"); });
                plan.Stage("Склад");
                SearchTab(warehouse);
                Pick(warehouse, material == 2 ? Bookmark : Link, firms, "Выдача", "Приём");
                Submit("сохраните заказ");
                break;
            }
            case 3:
            {
                Start("Сравнить два предложения", "Сопоставьте две версии одного предложения. Вернитесь к списку, сохранив первую страницу.",
                    "Назад и повторный поиск", "Alt+← · F3 · Ctrl+D", "Сравнение", $"Оба тарифа {firms[^1]} в закладках", "Два тарифа");
                var offer = Register("Тарифы", "rates", "Оплата");
                var year = Entries(offer, firms, "За год", "За месяц");
                var month = offer.Rows.Single(r => r[1] == firms[^1] && r[2] == "За месяц");
                Two(() => Need(offer, Bookmark, month), () => Need(offer, Bookmark, year));
                plan.Stage("Условия");
                var service = Register("Поддержка", "support", "Время");
                var billing = Register("Счета", "pricing", "Расчёт");
                Pick(service, Copy, firms, Choose("Круглосуточно", "Выходные", "Будни"), "Не входит");
                Pick(billing, Link, firms, "После оплаты", "Черновик");
                ClosePage(material == 2 ? service : offer);
                Submit("сохраните выбор для коллеги");
                break;
            }
            case 4:
            {
                Start("Разобрать счета", "Соберите чеки, сверяясь с датами. Закрывайте проверенные вкладки, чтобы освободить место.",
                    "Перенос и закрытие вкладок", "Ctrl+PageDown · Ctrl+V · Ctrl+W", "Расходы",
                    $"К заявке №{id} приложены чеки и итог", "Чеки");
                var accommodation = Register("Гостиница", "stay", "Состояние");
                var road = Register("Проезд", "ride", "Дата");
                Two(() => { Pick(accommodation, Link, firms, "Оплачено", "Забронировано"); ClosePage(accommodation); },
                    () => { Pick(road, Link, firms, due, "8 мая"); ClosePage(road); });
                plan.Stage("Итог");
                var totals = Register("Итого", "costs", "Сумма");
                Pick(totals, material == 2 ? Link : Copy, firms, TripReceipts.Total(id), TripReceipts.Total(id, false),
                    detail: position => TripReceipts.Total(id + position));
                Submit("сохраните отчёт");
                break;
            }
            case 5:
            {
                Start("Собрать справочник", "Верните закрытую подборку, оставьте нужные закладки и передайте ссылку на форму.",
                    "Закладки и возврат к списку", "Ctrl+Shift+T · Ctrl+D · Alt+←", "Инструкции",
                    $"Отдел «{firms[^1]}» получит две инструкции и форму", "Справка");
                var help = Register("Шаблоны", "double", "Вид");
                RestorePage(help);
                Pick(help, Bookmark, firms, "Текст", "Пример", ", текст");
                var refpage = Register("Примеры", "guides", "Редакция");
                var online = Register("Анкета", "submit", "Заполнение");
                plan.Stage("Примеры");
                Two(() => Pick(refpage, Bookmark, firms, "Рабочая", "Пробная"),
                    () => Need(help, Copy, help.Rows.Single(r => r[1] == firms[^1] && r[2] == "Пример")));
                plan.Stage("Форма");
                if (material == 1) SearchTab(online);
                else NewPage(online);
                Pick(online, Link, firms, "Для команды", "Образец");
                Submit("разместите справочник");
                break;
            }
            case 6:
            {
                string topic = Choose("Запись к врачу", "Заказ из магазина", "Номер заявки");
                Start("Найти забытый адрес", "Вернитесь к посещённым страницам через историю и передайте точные ссылки.",
                    "История посещённых страниц", "Ctrl+H · Enter · Ctrl+L", "Напоминание",
                    $"{topic} · подтверждение и контакты собраны", "Подтверждение");
                var record = Register(topic, "account", "Дата");
                var address = Register("Контакты", "contacts", "Приём");
                var current = Entries(record, firms, due, "5 мая");
                var info = Entries(address, firms, time, "08:00");
                Two(() => { HistoryPage(record, current); Need(record, Link, current); },
                    () => { HistoryPage(address, info); Need(address, Copy, info); });
                plan.Stage("Возврат");
                Pick(Register("Перенос записи", "change", "Форма"), material == 2 ? Link : Bookmark,
                    firms, "Текущий месяц", "Прошлый месяц");
                Submit("запишите напоминание");
                break;
            }
            case 7:
            {
                Start("Два адреса одной встречи", "Сохраните обе точки маршрута с одной страницы и уточните время у организатора.",
                    "Поиск среди совпадений", "Ctrl+F · F3 · Alt+←", "Встреча",
                    $"Точки сбора и финиша · {time} · {cities[^1]}", "Маршрут");
                var stops = Register("Остановки", "stops", "Точка", cities);
                var first = Entries(stops, cities, "Старт", "Финиш");
                var last = stops.Rows.Single(r => r[1] == cities[^1] && r[2] == "Финиш");
                Two(() => Need(stops, Link, first), () => Need(stops, Link, last));
                plan.Stage("Организатор");
                var info = Register("Организаторы", "meetup", "Время", cities);
                if (material == 0) SearchTab(info);
                else RestorePage(info);
                Pick(info, Copy, cities, time, "08:00");
                Pick(Register("Памятки", "outdoors", "Тема", cities), Bookmark, cities,
                    Choose("Пешком", "На велосипеде", "На автобусе"), "На машине");
                Submit("сохраните приглашение");
                break;
            }
            case 8:
            {
                Start("Открыть рабочие адреса", "Постройте план дня из трёх адресов, сохранив исходную вкладку.",
                    "Новые вкладки и ввод адреса", "Ctrl+T · Ctrl+L · Ctrl+1", "План дня",
                    $"План отдела «{firms[^1]}» готов · {due}", "План");
                void Visit(string name, string host, string field, string good, string miss, FieldOp action)
                {
                    var p = Register(name, host, field);
                    NewPage(p);
                    Pick(p, action, firms, good, miss);
                }
                Visit("Планы", Choose("start","agenda","today"), "Дата", due, "1 мая", Link);
                plan.Stage("Документы");
                Two(() => Visit("Файлы", "drive", "Версия", "Утверждено", "Архив", Link),
                    () => Visit("Встречи", "rooms", "Время", time, "11:30", material == 2 ? Bookmark : Copy));
                Submit("завершите подготовку");
                break;
            }
            default:
            {
                Start("Передать заявку коллегам", "Соберите заявку из истории, действующего расписания и закрытой вкладки.",
                    "Поиск и перенос между сайтами", "Ctrl+H · Ctrl+Shift+T · Ctrl+Shift+A", "Передача",
                    $"Заявка {firms[^1]} · получатель и согласование подтверждены", "Получатель");
                var team = Register("Команда", "team", "Роль");
                var order = Register("Заявки", "requests", "Состояние");
                var files = Register("Согласование", "approved", "Статус");
                var contact = Entries(team, firms, "Дежурный", "Архив");
                Two(() => { HistoryPage(team, contact); Need(team, Copy, contact); },
                    () => { RestorePage(order); Pick(order, Link, firms, "Активна", "Закрыта"); });
                plan.Stage("Согласование");
                SearchTab(files);
                Pick(files, material == 2 ? Link : Bookmark, firms, "Согласовано", "На проверке");
                Submit("отправьте заявку");
                break;
            }
        }
        // Keep the first scenario's two source slots predictable for the first
        // contact with tab numbers. Elsewhere locate tabs by what they contain.
        int fixedSlots = index == 0 ? 3 : 1;
        if (plan.Pages.Count > fixedSlots + 1)
            rng.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(plan.Pages)[fixedSlots..]);
        return plan;
    }
}
