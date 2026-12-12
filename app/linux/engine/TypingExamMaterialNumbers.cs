using System;
using System.Globalization;

namespace TouchTypingStudio;

internal static partial class TypingExamMaterial
{
    private static readonly ExamNote[][] NumberNotes =
    [
        // Calendar dates.
        [
            new("Дежурство в читальном зале перенесли на {date}. Откройте обе двери к {time}.",
                "The reading room shift has moved to {date}. Unlock both doors by {time}."),
            new("На билете до Сортавалы стоит {date}. Поезд {id} уйдёт с пути {small}.",
                "The ticket to Whitby is dated {date}. Train {id} leaves from platform {small}."),
            new("Срок хранения истекает {date}. По коду {id} почта выдаст пакет с паспортом.",
                "Collection closes on {date}. Give the post office code {id} to claim the passport packet."),
            new("Афишу с датой {date} повесили у кассы; показ фильма перенесли в зал {small}.",
                "The poster at the box office gives {date} as the date. The screening has moved to room {small}."),
            new("К заседанию {date} подготовьте копии сметы. В протоколе ищите строку {id}.",
                "Run off copies of the estimate for the meeting on {date}. Look for line {id} in the minutes."),
            new("Приём заявок на экскурсию заканчивается {date}; свободные места в автобусе: {small} шт.",
                "The school trip sign-up closes on {date}. The bus has {small} seats left."),
            new("Пробу воды от {date} храните в отдельной стойке. На этикетке нужен код {id}.",
                "Keep the water sample dated {date} in a separate rack. Label it with code {id}."),
            new("Табель за {date} подписан. Исправление для бригады {small} уже внесли в журнал.",
                "The timesheet for {date} is signed. Crew {small}'s correction is already in the log."),
            new("Выставка продлится до {date}, а после закрытия раму заберут по акту {id}.",
                "The exhibition runs until {date}. After it closes, claim the frame with receipt {id}."),
            new("Аренда палатки начинается {date}. Забрать комплект можно по квитанции {id}.",
                "The tent hire starts on {date}. Bring receipt {id} to collect the kit."),
        ],
        // Clock times.
        [
            new("Пробный звонок назначен на {time}. Через {small} мин после него начнётся эфир.",
                "The test call is at {time}. The broadcast begins {small} minutes later."),
            new("Термостат переключится в {time}. Через {small} мин запишите показания с дисплея.",
                "The thermostat switches at {time}. Wait {small} minutes, then write down the reading."),
            new("Место за столом {small} держим до {time}. Позвоните в кафе, если задерживаетесь.",
                "We'll hold table {small} until {time}. Call the cafe if you're running late."),
            new("Смена на переправе заканчивается в {time}. Последний рейс отмечен в строке {id}.",
                "The ferry shift ends at {time}. The final crossing is listed on line {id}."),
            new("В {time} откроются двери на репетицию. Хор собирается в аудитории {small}.",
                "The rehearsal doors open at {time}. The choir is meeting in room {small}."),
            new("Хлеб вынули из печи в {time}. Дайте ему остыть {small} мин перед нарезкой.",
                "The bread came out of the oven at {time}. Let it cool for {small} minutes before slicing."),
            new("К {time} доставьте складные кресла на сцену. В накладной указан зал {small}.",
                "Bring the folding seats to the stage by {time}. The delivery note specifies hall {small}."),
            new("Время посадки: {time}. На маршрут {id} пускают через дальний турникет.",
                "Boarding starts at {time}. Use the far turnstile for route {id}."),
            new("На часах в мастерской {time}. Они спешат на {small} мин; поправьте их перед сменой.",
                "The workshop clock reads {time}. It's {small} minutes fast; reset it before the shift."),
            new("Пылесос вернули в прокат в {time}. Проверьте насадки, прежде чем закрыть заказ {id}.",
                "The vacuum came back at {time}. Check the attachments before closing rental {id}."),
        ],
        // Ranges.
        [
            new("Сканер пропустил страницы {range}. Отдельно проверьте рисунок на странице {end}.",
                "The scanner skipped pages {range}. Take a look at the illustration on page {end} too."),
            new("Ряды {range} закрыты на ремонт. Билеты переносим на аналогичные места через окно {small}.",
                "Rows {range} are closed for repairs. The clerk at window {small} can move you to equivalent seats."),
            new("Начните разбор анкет с номеров {range}; пакет {id} пока оставьте запечатанным.",
                "Start sorting forms {range}; leave packet {id} sealed for now."),
            new("На полках {range} стоят коробки с зимней обувью. Ищите пару по артикулу {id}.",
                "Shelves {range} hold the winter boots. Look for the pair with stock code {id}."),
            new("Для равномерной окраски мешайте состав {smallRange} мин. Пробу сделайте на обрезке доски.",
                "Stir the paint for {smallRange} minutes so the colour spreads evenly. Test it on a scrap of wood."),
            new("У грядок {range} заменили трубки полива. Откройте кран примерно на {small} мин.",
                "The irrigation lines at beds {range} are new. Open the valve for about {small} minutes."),
            new("Проход к домам {range} открыт со двора. Для разгрузки оставили ворота {small}.",
                "Houses {range} are accessible through the courtyard. Gate {small} is open for deliveries."),
            new("У витрины проверьте ячейки {range}: туда перенесли образцы из партии {id}.",
                "Check slots {range} in the display case. They now hold samples from batch {id}."),
            new("Для склейки прижмите детали на {smallRange} мин. Струбцины хранятся в ящике {small}.",
                "Clamp the glued pieces for {smallRange} minutes. The clamps are in drawer {small}."),
            new("В табеле за смену заполнены строки {range}. Пустую графу в строке {start} уточнит мастер.",
                "Lines {range} of the shift sheet are filled in. Ask the supervisor about the blank field on line {start}."),
        ],
        // Prices and ledger amounts.
        [
            new("В кассовой ведомости за {date} не сходится остаток: {amount} руб. Проверьте сдачу.",
                "The till sheet for {date} is out by {amount} dollars. Check the change given."),
            new("За замену каблука мастер взял {amount} руб. Квитанция {id} лежит в коробке.",
                "The new heel cost {amount} dollars. Receipt {id} is in the box."),
            new("Сбор на поездку: {amount} руб. с человека. На переводе укажите код группы {id}.",
                "The trip costs {amount} dollars per person. Attach group reference {id} to your transfer."),
            new("Сумму {amount} руб. по счёту {id} выплатили дважды. Один платёж вернётся на карту.",
                "The amount on invoice {id}, {amount} dollars, was paid twice. One payment will go back to the card."),
            new("Аванс за ремонт зонта составил {amount} руб. Остаток внесём при получении {date}.",
                "The deposit for the umbrella repair was {amount} dollars. We'll pay the balance on collection on {date}."),
            new("Выписка по карте показывает {amount} руб. за билеты. Сохраните чек в папке {id}.",
                "The card statement shows a charge of {amount} dollars for the tickets. Save the receipt in folder {id}."),
            new("Почтовый тариф в {amount} руб. действует до {date}. Продавец уже исправил ценник.",
                "Postage costs {amount} dollars until {date}. The clerk has corrected the price label."),
            new("На доставку пробных образцов выделили {amount} руб. Запишите расход по заявке {id}.",
                "The sample deliveries have a budget of {amount} dollars. Log the expense against request {id}."),
            new("Пекарня вернула {amount} руб. за отменённый заказ {id}; письмо о возврате пришло утром.",
                "The bakery refunded {amount} dollars for cancelled order {id}; the confirmation arrived this morning."),
            new("В счёте за печать афиш должно быть {amount} руб. Проверьте новый тираж: {large} шт.",
                "The poster printing invoice should read {amount} dollars. Check the revised print run: {large} copies."),
        ],
        // Decimal, dimensional and volume measurements.
        [
            new("Длина перемычки: {measure} см. Отметьте место разреза со стороны детали {small}.",
                "The brace is {measure} cm long. Mark the cut on the side that faces part {small}."),
            new("На весах {measure} кг. В карточке посылки {id} укажите массу вместе с упаковкой.",
                "The scale reads {measure} kg. Record the weight with packaging on parcel label {id}."),
            new("Утренний замер показал {measure} мм осадков. Опорожните мерный стакан к {time}.",
                "The morning reading showed {measure} mm of rain. Empty the measuring tube by {time}."),
            new("Для смеси отмерьте {measure} л воды, затем добавьте содержимое пакета {small}.",
                "Measure out {measure} litres of water for the mix, then add the contents of bag {small}."),
            new("Ширина ниши {measure} см; эскиз с этим размером вложите в заказ {id}.",
                "The alcove is {measure} cm wide; include the drawing with this measurement in order {id}."),
            new("На первом отрезке прошли {measure} км. Запасную воду взяли по пути у столба {large}.",
                "We covered {measure} km on the first leg. We refilled our water bottles at marker {large}."),
            new("Мастер обжал кольцо до диаметра {measure} мм. Проверьте по шаблону {small}.",
                "The machinist crimped the ring to {measure} mm in diameter. Check it with gauge {small}."),
            new("Толщина слоя штукатурки: {measure} мм. Сделайте замеры ещё в {small} точках у окна.",
                "The plaster is {measure} mm thick. Take {small} more readings near the window."),
            new("Первая доска весит {measure} кг. Маркером нанесите код заготовки {id} на торец.",
                "The first board weighs {measure} kg. Mark blank {id} on its end with a felt-tip pen."),
            new("До берега осталось {measure} м. Запишите глубину после поворота у буя {small}.",
                "There are {measure} m to the shore. Record the depth after turning at buoy {small}."),
        ],
        // Identifiers and counts.
        [
            new("В акте {id} числится {large} шт. Проверьте ящик с запасными петлями на верхней полке.",
                "Sheet {id} lists {large} pieces. Check the box of spare hinges on the top shelf."),
            new("Стеллаж {small} освободили под возвраты. На нижней полке уже лежит коробка {id}.",
                "Rack {small} is clear for returns. Box {id} is already on the bottom shelf."),
            new("Заявку {id} закрыли после осмотра. Мастер заменил уплотнитель в окне {small}.",
                "Job {id} was closed after inspection. The technician replaced the seal on window {small}."),
            new("Число участников сегодня: {large}. Список для входа передали дежурному поста {small}.",
                "The group has {large} members today. We gave the admission list to the guard at post {small}."),
            new("Новый маршрут {id} идёт через больницу. Выходите после остановки {small} у рынка.",
                "New route {id} goes past the hospital. Alight just after stop {small}, by the market."),
            new("Партия {id} поступила без ярлыков. На принтере у склада сделайте этикетки ({large} шт.).",
                "Batch {id} arrived without labels. Run off {large} labels at the warehouse printer."),
            new("Из тиража в {large} экз. отложите {small} шт. для выставки. Остальные заберёт курьер.",
                "Set aside {small} from the print run of {large} for the exhibition. The courier will take the rest."),
            new("Держатель с кодом {id} сломан. Переставьте табличку на стойку {small}.",
                "Holder {id} is broken. Move the sign to display stand {small}."),
            new("На участке {small} нашли саженцы без бирок ({large} шт.). Сверьте сорт с питомником.",
                "Plot {small} has {large} unlabelled saplings. Ask the nursery to confirm the variety."),
            new("В шкафу {small} перепутаны кассеты. Сверьте маркировку по каталожной карточке {id}.",
                "The cassettes in cabinet {small} are in the wrong order. Check the labels against catalogue card {id}."),
        ],
    ];

    private static string FillNumbers(Random random, bool russian, string sample)
    {
        string date = TypingPassageTheme.Date(random);
        if (!russian) date = date.Replace('.', '/');
        int start = random.Next(12, 72), end = start + random.Next(3, 10);
        int small = random.Next(3, 10), smallEnd = small + random.Next(2, 6);
        string separator = russian ? "," : ".";
        string amount = string.Create(CultureInfo.InvariantCulture, $"{random.Next(30, 1900)}{separator}{5 * random.Next(20):00}");
        string measure = string.Create(CultureInfo.InvariantCulture, $"{random.Next(2, 31)}{separator}{random.Next(1, 10)}");
        return sample.Replace("{date}", date)
            .Replace("{time}", TypingPassageTheme.Clock(random))
            .Replace("{id}", Number(random.Next(101, 999)))
            .Replace("{start}", Number(start))
            .Replace("{end}", Number(end))
            .Replace("{range}", $"{Number(start)}-{Number(end)}")
            .Replace("{smallRange}", $"{Number(small)}-{Number(smallEnd)}")
            .Replace("{small}", Number(small))
            .Replace("{large}", Number(random.Next(16, 95)))
            .Replace("{amount}", amount)
            .Replace("{measure}", measure);
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
