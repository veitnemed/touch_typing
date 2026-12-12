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
        int start = ticket - rng.Next(1, 10);
        var selected = page.Add(prefix + ticket, name, good);
        page.Add(prefix + start, name, miss);
        for (int i = 1; i < 13; i++)
            if (start + i != ticket) page.Add(prefix + (start + i), others[i - 1], detail(i));
        page.Shuffle(rng);
        return selected;
    }

    private static FieldPlan Browser(int index, Random rng, int id)
    {
        var movies = Mix(["Пустое окно", "Город без вывесок", "Пыль на стекле", "Хор на крыше", "Обратный отсчёт",
            "Третья смена", "Конец рекламы", "Цвет после полуночи", "Тёмный лифт", "Выдох", "Звук дождя", "Последний свет",
            "Тень динамика", "После звонка", "Край афиши", "Свет внизу"], rng);
        var districts = Mix(Districts, rng);
        var names = Mix(Names, rng);
        string district = districts[^1], name = names[^1], movie = movies[^1];
        int n = rng.Next(3, 10), hour = rng.Next(14, 21), price = rng.Next(4, 17) * 100;
        string time = $"{hour}:30";
        var desk = Site("Монтажный стол", "desk", $"Монтажный стол №{id}", "Раздел", "Выбор", "Состояние");
        FieldPlan plan = null;
        void Start(string title, string description, string keys, string home, string result)
        {
            desk.Title = home;
            desk.Heading = $"{home}  ·  №{id}";
            plan = new(title, description, keys, desk, result);
        }

        FieldPage Add(string title, string domain, string label, string detail)
        {
            var page = Site(title, domain, title, "Код", label, detail);
            plan.Pages.Add(page);
            return page;
        }

        void Need(FieldPage page, FieldOp op, string[] row, string description, string failure)
        {
            string action = op == Bookmark ? "Добавьте в закладки" :
                $"Перенесите {(op == Link ? "ссылку" : "строку")} в «{desk.Title}»";
            plan.Step(op, page, $"{action} из «{page.Title}» · {description}",
                page.Title, row[0] + " · " + row[1], row, problem: failure);
        }
        void RestorePage(FieldPage page)
        {
            page.Hidden = true;
            plan.Step(Restore, page, $"Верните закрытую вкладку «{page.Title}».",
                "Из истории", page.Title);
        }
        void NewPage(FieldPage page)
        {
            page.Hidden = true;
            string host = page.Path["https://".Length..];
            plan.Step(Address, page, $"Откройте в новой вкладке {host}", "Адрес", host, value: host);
        }
        void ClosePage(FieldPage page) => plan.Step(Close, page, $"Закройте «{page.Title}», чтобы оставить только нужные вкладки.",
            "Закрыта", page.Title);
        void Submit(string text) => plan.Step(Run, desk, "Вернитесь в «" + desk.Title + "». " + text, "Итог", "Подтверждено");
        string Screens(int i) => $"Экранов: {i}";
        string Seats(int i) => $"Мест: {i}";
        string Cost(int i) => $"{i} ₽";

        switch (index)
        {
            case 0:
            {
                Start("Тридцать секунд тьмы", "До отключения экранов успеем показать запрещённый фильм. Найдите сеанс и группу экранов.",
                    "Ctrl+F · Ctrl+L · Ctrl+C", "Ночной эфир", $"«{movie}» начался в {time}. Фильм уже на {n+1} экранах группы «{name}».");
                var shows = Add("Окна эфира", "airtime", "Фильм", "Начало");
                var listing = Listings(shows, rng, id, "S", movie, time, $"{hour-1}:15", movies, i => $"{12 + i % 11}:00");
                Need(shows, Link, listing, $"«{movie}» после {hour}:00", "Проверьте название фильма и время начала");
                var screens = Add("Экраны", "screens", "Группа", "Доступно");
                var group = Listings(screens, rng, id + 50, "H", name, Screens(n+1), Screens(n-1), names, Screens);
                Need(screens, Copy, group, $"«{name}», минимум {n} экранов", "Сверьте название группы и число экранов");
                Submit("Запустите ночной сеанс.");
                break;
            }
            case 1:
            {
                Start("Мелодия для своих", "КОНТУР вымарал старый городской гимн. Найдите окно в сетке звонков и звуковую пробу до эфира.",
                    "Ctrl+Shift+T · F3 · Ctrl+D", "Сигнал с крыши", $"{district} · в {time} прохожие подхватили мелодию с крыши.");
                var bells = Add("Сетка сигналов", "bells", "Квартал", "Время показа");
                RestorePage(bells);
                var bell = Listings(bells, rng, id, "R", district, time, $"{hour-1}:45", districts, i => $"{10+i}:15");
                Need(bells, Bookmark, bell, $"«{district}» после {hour}:00", "Сверьте квартал и время показа");
                var rehearsals = Add("Звуковые пробы", "soundcheck", "Квартал", "Время пробы");
                var rehearsal = Listings(rehearsals, rng, id+16, "B", district, $"{hour-1}:50", $"{hour}:45", districts, i => $"{10+i}:50");
                Need(rehearsals, Link, rehearsal, $"«{district}» до {time}", "Проба должна состояться до показа");
                Submit("Подтвердите время сигнала.");
                break;
            }
            case 2:
            {
                Start("Вырезанная речь", "Монтажёр спрятал речь, после которой его выгнали из студии. Соберите полную запись и свежие титры.",
                    "Ctrl+T · Ctrl+F · Ctrl+Tab", "Монтаж выступления", $"«{name}» вышло с титрами v{n}. Город услышал и вырезанный финал.");
                var videos = Add("Выступления", "voices", "Выступление", "Запись");
                NewPage(videos);
                var talk = Listings(videos, rng, id, "V", name, "Полная", "Нарезка", names, i => i%2 == 0 ? "Полная" : "Краткая");
                Need(videos, Link, talk, $"«{name}», полная запись", "Выберите полную запись нужного выступления");
                var notes = Add("Титры", "captions", "Выступление", "Версия");
                var doc = Listings(notes, rng, id+10, "L", name, $"v{n}", $"v{n-1}", names, i => $"v{i}");
                Need(notes, Copy, doc, $"«{name}», версия {n}", "Сверьте версию титров");
                Submit("Выпустите полную запись.");
                break;
            }
            case 3:
            {
                Start("Сеанс без пропуска", "КОНТУР закрыл клубы, и проекторы разнесли по соседним залам. Отметьте два зала со свободным входом.",
                    "Ctrl+D · Alt+← · Ctrl+1", "Открытый маршрут", $"{district} · два зала открыты. Зрители идут на свет из окон.");
                foreach (var (title, domain) in new[]{("Залы внизу", "below"), ("Залы наверху", "above")})
                {
                    var p = Add(title, domain, "Квартал", "Вход");
                    var r = Listings(p, rng, plan.Pages.Count * 17 + id, "M", district, "Бесплатно", Cost(price), districts,
                        i => i % 3 == 0 ? "Бесплатно" : Cost(100*i));
                    Need(p, Bookmark, r, $"«{district}», вход свободный", "Сверьте квартал и цену входа");
                }
                Submit("Опубликуйте маршрут зрителей.");
                break;
            }
            case 4:
            {
                Start("Фантомная эмблема", "Пираты «Эхо-9» взяли символ эксплойта «Эхо». Найдите финальный рисунок и памятку к нему.",
                    "Ctrl+L · Ctrl+V · Ctrl+W", "Пакет эмблемы", $"Эмблема «{name}» v{n} вспыхнула на заставке. Знак «Эхо-9» узнали на улице.");
                var builds = Add("Эмблемы", "marks", "Эмблема", "Версия");
                var build = Listings(builds, rng, id, "V", name, $"v{n} stable", $"v{n} beta", names, i => $"v{i} stable");
                Need(builds, Link, build, $"«{name}» v{n} stable", "Выберите готовую версию stable");
                ClosePage(builds);
                var docs = Add("Памятки", "manuals", "Эмблема", "Редакция");
                var row = Listings(docs, rng, id+30, "D", name, $"v{n}", $"v{n-1}", names, i => $"v{i}");
                Need(docs, Link, row, $"«{name}» v{n}", "Версия памятки должна совпасть с версией эмблемы");
                Submit("Подтвердите ночную заставку.");
                break;
            }
            case 5:
            {
                Start("Город зачитывает запрет", "КОНТУР изъял речь ночной смены. Верните вкладку каталога и отметьте версии в EPUB и аудио.",
                    "Ctrl+Shift+T · Ctrl+D · F3", "Открытое обращение", $"«{movie}» вышло в двух версиях. Люди читают его вслух у ворот.");
                var books = Add("Обращения", "double", "Название", "Формат");
                RestorePage(books);
                var book = Listings(books, rng, id, "K", movie, "EPUB", "Аудио", movies, i => i%2 == 0 ? "EPUB" : "Аудио");
                Need(books, Bookmark, book, $"«{movie}» в EPUB", "Выберите текстовую версию в формате EPUB");
                Need(books, Bookmark, books.Rows.Single(r => r[1] == movie && r[2] == "Аудио"),
                    $"«{movie}», аудиоверсия", "Выберите аудиоверсию того же обращения");
                Submit("Выпустите обе версии обращения.");
                break;
            }
            case 6:
            {
                Start("Запретный саундчек", "Группа КОНТУРа ушла со сцены посреди гимна и больше там не играла. Найдите зал по карману и день для концерта.",
                    "Ctrl+T · Ctrl+F · Ctrl+L", "Афиша концерта", $"«{name}», {n+10} мая. Группа вернулась на сцену и доиграла гимн по-своему.");
                var venues = Add("Площадки", "venues", "Название", "Цена");
                var venue = Listings(venues, rng, id, "E", name, Cost(price-100), Cost(price+100), names, i => Cost(i*150));
                Need(venues, Link, venue, $"«{name}», до {price} ₽", "Площадка должна уложиться в бюджет");
                var schedule = Add("Календарь", "dates", "Площадка", "Свободно");
                NewPage(schedule);
                var date = Listings(schedule, rng, id+11, "D", name, $"{n+10} мая", $"{n+11} мая", names, i => $"{i+7} мая");
                Need(schedule, Copy, date, $"«{name}» на {n+10} мая", "Сверьте дату выступления");
                Submit("Внесите концерт в афишу.");
                break;
            }
            case 7:
            {
                Start("Микрофон за стеной", "Из замурованной студии пришла запись. Найдите готовый выпуск и свободное окно в эфире.",
                    "Ctrl+F · Ctrl+D · Ctrl+W", "Ночная передача", $"«{movie}» вышел в {time} из студии {n}. В конце записи кто-то постучал по стене.");
                var recordings = Add("Записи передач", "radio", "Передача", "Статус");
                var recording = Listings(recordings, rng, id, "G", movie, "Готово", "В монтаже", movies, i => i%3 == 1 ? "В монтаже" : "Готово");
                Need(recordings, Bookmark, recording, $"«{movie}», запись готова", "Выберите готовую запись нужной передачи");
                ClosePage(recordings);
                var rooms = Add("Студии", "studio", "Студия", "Слот");
                var room = Listings(rooms, rng, id+5, "T", $"Студия {n}", time, $"{hour+1}:30",
                    Enumerable.Range(11,12).Select(i => "Студия " + i).ToArray(), i => $"{11+i}:00");
                Need(rooms, Copy, room, $"студия {n}, {time}", "Проверьте студию и время начала");
                Submit("Поставьте запись в эфир.");
                break;
            }
            case 8:
            {
                Start("Невидимый квартал", "На карте КОНТУРа этот квартал давно пуст. Найдите снимки двора и крыши с лицензией CC0.",
                    "Ctrl+T · Ctrl+L · Ctrl+1", "Витрина квартала", $"{district} · два снимка на витрине. На каждом горят окна.");
                foreach (var (title, domain) in new[]{("Дворы", "yards"), ("Крыши", "roofs")})
                {
                    var photos = Add(title, domain, "Квартал", "Лицензия");
                    NewPage(photos);
                    var photo = Listings(photos, rng, id + plan.Pages.Count*12, "P", district, "CC0", "Закрытая", districts,
                        i => i%2 == 0 ? "CC0" : "Закрытая");
                    Need(photos, Link, photo, $"«{district}», лицензия CC0", "Сверьте квартал и лицензию");
                }
                Submit("Покажите снимки на витрине.");
                break;
            }
            default:
            {
                Start("Этаж без номера", "Старый лифт останавливается ниже подвала. Найдите открытый переход, зал и объявление для группы.",
                    "Ctrl+Shift+T · F3 · Ctrl+L", "Нулевой этаж", $"{district} · {n} зрителей на нулевом этаже. Последний уже закрыл дверь.");
                var maps = Add("Переходы", "passages", "Квартал", "Проход");
                var path = Listings(maps,rng,id,"R",district,"Открыт","Ремонт",districts,i=>i%2==0?"Открыт":"Ремонт");
                Need(maps, Bookmark, path, $"«{district}», проход открыт", "Выберите открытый переход");
                var halls = Add("Забытые залы", "underfloor", "Зал", "Вместимость");
                RestorePage(halls);
                var room = Listings(halls,rng,id+8,"B",name,Seats(n),Seats(n-1),names,Seats);
                Need(halls, Link, room, $"«{name}» на {n} человек", "Мест должно хватить всем зрителям");
                var notices = Add("Объявления", "notices", "Квартал", "Для кого");
                var notice = Listings(notices,rng,id+17,"T",district,"Для группы","Для одного",districts,i=>i%2==0?"Для группы":"Для одного");
                Need(notices, Copy, notice, $"«{district}», для группы", "Выберите объявление для всей группы");
                Submit("Опубликуйте маршрут на нулевой этаж.");
                break;
            }
        }
        return plan;
    }
}
