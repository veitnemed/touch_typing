using System.Collections.Generic;
using static TouchTypingStudio.FieldOp;

namespace TouchTypingStudio;

// A destination only knows what the user pasted into it. In particular,
// restoring a tab or making a bookmark cannot fill somebody else's form.
internal sealed record WebDossier(string Kind, string Brand, string Issue, string Title,
    string Note, string Submit, string Image = "")
{
    internal static WebDossier Application(int index, int number, string home, int choice)
    {
        string Line(string first, string second, string third) => choice == 0 ? first : choice == 1 ? second : third;
        return index switch
        {
            0 => new("cinema", "Киноклуб на Литейной", $"Бронь {number}", home,
                Line("Оставляем места рядом для всей группы. Гостей встречаем у главного входа.",
                     "После показа останемся в зале. Обсуждение ведёт переводчик фильма.",
                     "Последний ряд оставляем свободным для опоздавших с вечерней смены."), "Подтвердить бронь", "cinema"),
            1 => new("trip", "Мои поездки", $"Билет {number}", home,
                Line("Попутчики получат копию маршрута. Личные данные останутся в заказе.",
                     "Билеты куплены на всю семью. К месту отправления лучше прийти заранее.",
                     "Утром поеду налегке. Чемодан уже в камере хранения у входа."), "Сохранить маршрут", "lake"),
            2 => new("purchase", "Стол заказов", $"Счёт {number}", home,
                Line("Курьер заберёт заказ после обеда. Новый прайс уже у бухгалтерии.",
                     "Закупаем на два офиса. Оригинал счёта нужен при получении.",
                     "Заберём со склада сами. Доставку отдельной строкой не включать."), "Сохранить заказ"),
            3 => new("offers", "Общие заметки", $"Для Веры · {number}", home,
                Line("Смена работает допоздна. Посмотри, когда у них отвечает поддержка.",
                     "Вера, проверь условия оплаты до встречи с поставщиком.",
                     "Оставим здесь условия и ссылку на счёт. Договор подпишем в пятницу."), "Поделиться с Верой"),
            4 => new("expenses", "Командировки", $"Отчёт {number}", home,
                Line("Встреча с партнёрами. За питание рассчитались отдельно.",
                     "Из поездки в филиал. Жильё и дорога оплачены одной картой.",
                     "Монтаж выставки. Возвращаем только расходы на дорогу и гостиницу."), "Сохранить отчёт"),
            5 => new("guide", "Первые дни в команде", $"Выпуск {number}", home,
                Line("Лида, вот пример заявки и форма для твоей первой рабочей недели.",
                     "Новым сотрудникам понадобится доступ. Форму можно открыть с рабочего адреса.",
                     "В примере оставили только обязательные поля. Контакты добавите в самой форме."), "Разместить справочник"),
            6 => new("reminder", "Календарь", $"Запись {number}", home,
                Line("Напомнить вечером накануне. Если не успеваю, позвонить с утра.",
                     "Сверить время до выхода и оставить номер под рукой.",
                     "Днём буду без связи. Сохранить данные записи на телефоне."), "Добавить в календарь"),
            7 => new("event", "Выходной за городом", $"Приглашение {number}", home,
                Line("Собираемся всей группой. Время обратной поездки решим на месте.",
                     "Два человека присоединятся по дороге. Они ждут нас у конечной.",
                     "Организатор встретит первую группу. На финише сделаем общее фото."), "Сохранить приглашение"),
            8 => new("agenda", "Ежедневник", $"Лист {number}", home,
                Line("После утренней встречи открыть документы и передать утверждённые правки.",
                     "На планёрке сверим сроки. Всем нужна одна и та же версия документов.",
                     "Перед звонком перечитать план и подготовить файлы для коллег."), "Сохранить план"),
            _ => new("handoff", "Следующая смена", $"Заявка {number}", home,
                Line("Операторы ждут номер активной заявки и имя дежурного.",
                     "Коллеги перезвонят клиенту после пересменки. Пожалуйста, оставьте контакт.",
                     "До конца дня нужен ответ. Сменщик продолжит работу по этой заявке."), "Отправить заявку")
        };
    }

    internal static WebDossier Night(BroadcastDeal story) =>
        new("night", "Север  /  Ночная смена", $"{story.Time}  ·  WP-{story.Ticket}", story.Source.Name,
            $"В эфире в 21:00  ·  «{story.Source.Report.TrimEnd('.')}»", "Подшить обращение", "night");
}

internal sealed partial class FieldBoard
{
    private static string DocumentLabel(FieldGoal goal) => goal.Page.Path switch
    {
        "https://calls.test" => "Звонок",
        "https://north.test" => "Выпуск",
        "https://proof.test" => "Расписка",
        "https://stops.test" => goal.Row[2],
        "https://orders.test" => "Заказ",
        "https://price.test" => "Прайс",
        "https://pickup.test" => "Выдача",
        _ => goal.Page.Title
    };

    private object DossierView(WebDossier form)
    {
        var items = new List<object>();
        for (int i = 0; i < plan.Goals.Count; i++)
        {
            var g = plan.Goals[i];
            if (g.Action is not (Link or FieldOp.Copy)) continue;
            bool saved = i < Solved, focused = i == Solved;
            var draft = focused ? pending : null;
            string state = saved ? "saved" : draft != null ? "pending" : focused ? "ready" : "empty";
            string primary = "", detail = "";
            if (draft != null && (draft.Partial || draft.Rows.Length != 1))
            {
                primary = draft.Text;
            }
            else if (saved || draft != null)
            {
                // In the preview use the *actual* row, even when it is wrong.
                var record = saved ? g.Row : draft.Rows[0];
                bool url = saved ? g.Action == Link : draft.Link;
                primary = record.Length >= 3 ? record[1] + " · " + record[2] : record[0];
                detail = url ? saved ? g.Page.RowAddress(record) : draft.Text : record[0];
            }
            items.Add(new { label = DocumentLabel(g), type = g.Action == Link ? "link" : "text",
                state, primary, detail, focused });
        }
        string action = pending != null ? "Принять" : Goal?.Action == Run ? form.Submit : "";
        return new { form.Kind, form.Brand, form.Issue, form.Title, form.Image, form.Note,
                     items, action, done = Finished };
    }
}
