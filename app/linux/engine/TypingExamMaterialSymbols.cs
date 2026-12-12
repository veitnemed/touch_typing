using System;

namespace TouchTypingStudio;

internal static partial class TypingExamMaterial
{
    private static readonly ExamNote[][] SymbolNotes =
    [
        // Numbered forms, adjustments and percentages.
        [
            new("Ведомость №{id}: в графе (резерв) поставьте +{percent}%. План выдачи уже согласован.",
                "On sheet #{id}, set reserve to +{percent}%. The disbursement plan has been approved."),
            new("Для пирожков из партии №{id} снизьте вес порции (-{percent}%). Пробную партию взвесьте отдельно.",
                "For batch #{id}, reduce the pastry portion by {percent}%. Mark the trial tray with -{percent}%."),
            new("Линия №{id}: при обработке ткани учтите усадку ({percent}%). Добавьте припуск к выкройке.",
                "Line #{id}: shrinkage ({percent}%) applies to this fabric. Add an allowance to the pattern."),
            new("У стенда №{id} уменьшите яркость (-{percent}%), чтобы убрать блики со стекла.",
                "At booth #{id}, turn the brightness down (-{percent}%) to reduce the glare on the glass."),
            new("Объявление №{id} у кассы неверно: скидка на вечерний показ ({percent}%) действует со среды.",
                "Notice #{id} beside the till needs updating: the evening discount ({percent}%) starts on Wednesday."),
            new("Заказ №{id}: подпишите мешок (влажность {percent}%). Открытые мешки оставьте на поддоне.",
                "For order #{id}, label the bag (moisture {percent}%). Leave any open bags on the pallet."),
            new("Образец №{id} покройте эмалью (разведение {percent}%). Готовую деталь оставьте на просушку.",
                "Coat sample #{id} with enamel (dilution {percent}%). Leave the piece to air dry."),
            new("В счёте №{id} появилась надбавка (+{percent}%). Уточните у проката, за что доплата.",
                "Invoice #{id} shows a surcharge (+{percent}%). Ask the rental desk what it covers."),
            new("Отчёт №{id}: траты на доставку выросли (+{percent}%). Приложите новые тарифы перевозчика.",
                "Report #{id} shows a rise in delivery costs (+{percent}%). Attach the carrier's new rates."),
            new("В журнале №{id} отметьте показание (заряд {percent}%) и верните аккумулятор на базу.",
                "Record the battery level ({percent}%) in log #{id}, then return the pack to the charging station."),
        ],
        // Formulas and comparisons.
        [
            new("На поддон ставят {units} рядов по {price} ящиков. В листе отгрузки укажите {units}*{price}={total}.",
                "The pallet takes {units} rows of {price} crates. Enter {units}*{price}={total} on the dispatch sheet."),
            new("Вернули {units} ключей, у вахтёра оставалось {price}. Новый остаток: {price}+{units}={sum}.",
                "The desk took back {units} keys and already had {price}. Update the stock: {price}+{units}={sum}."),
            new("Чертёж рассчитан на {price} см, а отпилили {units} см. Остаток: {price}-{units}={difference} см.",
                "The full length was {price} cm and {units} cm came off. The remainder is {price}-{units}={difference} cm."),
            new("Отделите поровну пробники на {units} стендов. На каждый уйдёт {total}/{units}={price} шт.",
                "Share the samples equally between {units} tables. Each table gets {total}/{units}={price}."),
            new("Общая ширина двух деталей равна {sum} мм ({units}+{price}={sum}). Сверьте с чертежом.",
                "The two pieces span {sum} mm ({units}+{price}={sum}). Check that against the drawing."),
            new("Цена чехла {price} руб. За {units} шт. касса должна посчитать {units}*{price}={total} руб.",
                "Each cover costs ${price}. The till should show {units}*{price}=${total} for {units} of them."),
            new("Из списка исключили {units} заявок. Число мест теперь равно {price}-{units}={difference}.",
                "We removed {units} bookings. Set remaining_bookings = {price}-{units} on the event sheet."),
            new("В цехе взвесили {units} одинаковых втулок. Масса одной: ({total}/{units})={price} г.",
                "The workshop weighed {units} identical bushings. One weighs ({total}/{units})={price} g."),
            new("Для печати осталось {price} листов; заявку на {units} листов можно принять ({price}-{units}={difference}).",
                "The print request fits: {units} < {price}. Enter the balance as {price}-{units}={difference} sheets."),
            new("Раздали по пачке двум сменам: {units}+{price}={sum} перчаток. Запишите итог в журнал.",
                "Two shifts each took a pack: {units}+{price}={sum} gloves in all. Log the count."),
        ],
        // Paths, filenames and identifiers.
        [
            new("Сканы договоров храните в папке архив/договора. Последний файл называется акт_{id}.",
                "Keep the contract scans under archive/contracts. Save the latest as [agreement_{id}.pdf]."),
            new("В папке смена/сметы замените черновик на файл расчёт_{id}; его подписал мастер.",
                "Replace the draft in shift/estimates with budget_{id}.csv. The supervisor signed it off."),
            new("Скопируйте кадр_{id} в папку фото/до и найдите снимок, сделанный после ремонта.",
                "Copy frame_{id}.jpg to photos/before and find the shot taken after the repair."),
            new("Перед выпуском буклета откройте эскизы/обложки и сравните макет_{id} с образцом.",
                "Before printing the booklet, open art/covers and compare mockup_{id}.png with the proof."),
            new("Закройте доступ к папке отчёты/черновики. Для рассылки берите сводку из файла итог_{id}.",
                "Restrict access to reports/drafts. Use summary_{id}.txt for the mailing."),
            new("Для переплётчика сохраните список_{id} в печать/очередь. Оригиналы останутся у редактора.",
                "Save list_{id}.txt in print/queue for the binder. The editor will keep the originals."),
            new("Таблица замеров лежит в папке пробы/вода. Откройте запись с именем вес_{id}.",
                "The measurements are in samples/water. Open [weight_{id}.csv]."),
            new("Из папки учебники/карты приложите к письму схему реки. Имя вложения: схема_{id}.",
                "Attach river_{id}.png from books/maps and send it to mapdesk@example.test."),
            new("Найдите запись поле_{id} в каталоге проекты/съёмка и сверяйте задания по ней.",
                "Find plot_{id}.txt in projects/survey and use it to check the work list."),
            new("Резервная папка смены: копии/склад. Проверьте, что туда попал файл учёт_{id}.",
                "The shift has a backup under copies/stock. Check that ledger_{id}.csv is there."),
        ],
        // Structured notes, filters and handovers.
        [
            new("К пропуску №{id} добавьте запись (смена = вечер). Отдельно укажите фамилию дежурного.",
                "Update pass #{id} with {shift: 'evening', desk: {units}}. Add the guard's name on the next line."),
            new("Ящик №{id} подписан так: (отдел/ряд) = {units}/{price}. Поставьте его на нижнюю полку.",
                "Crate #{id} is tagged [aisle_{units}/shelf_{price}]. Put it on the lower shelf."),
            new("В заказе №{id} поставьте метку (коробка + прокладка). Внутри лежит стекло.",
                "Tag order #{id} with 'box' & 'padding'. The contents are glass."),
            new("На выезд №{id} подготовьте (лопата + щётка) и бумажные мешки для сухой листвы.",
                "For trip #{id}, mark tools = [shovel, broom] and pack paper bags for the dry leaves."),
            new("Копию заявки №{id} внесите в каталог (возвраты/сегодня), не меняя метку исходника.",
                "Copy request #{id} to returns/today without changing its [original] tag."),
            new("Пробы №{id} пометьте как (после промывки); полевую этикетку смените на вода_{id}.",
                "For sample #{id}, change [field_{id}] -> [washed_{id}] after rinsing the vial."),
            new("У заказа №{id} исправьте поле (цвет = серый). Старый образец ткани отправьте в архив.",
                "For order #{id}, set {colour: 'grey'}. Send the old fabric swatch to the archive."),
            new("Для партии №{id} нужны две отметки: (все ярлыки) - (брак). Хорошие ярлыки оставьте у станка.",
                "For batch #{id}, filter labels with quality != 'reject'. Leave the usable ones by the machine."),
            new("В описи №{id} найдите карточки с пометкой (осталось = 0). Сдайте их начальнику смены.",
                "In inventory #{id}, find entries where remaining <= 0. Hand them to the shift lead."),
            new("Для дежурства №{id} запишите (калитка = открыта). Сменщику оставьте ключ на стойке.",
                "For watch #{id}, enter [gate=open] & email the handover to night@example.test."),
        ],
        // Forwarding, filing and handoff messages.
        [
            new("Если ключ от зала не вернули, передайте карточку №{id} в папку дежурные/ключи.",
                "If the hall key is missing, email access@example.test with [Key {id}] in the subject."),
            new("Афишу с пометкой (без цены) пришлите до обеда. Для внутренней копии используйте афиша_{id}.",
                "Send the poster to print@example.test before lunch. Put [No prices] in the subject and attach poster_{id}.pdf."),
            new("По записи №{id} поставщик прислал новый чертёж. Сохраните оба: схема_{id} и схема_{id}_копия.",
                "The supplier revised drawing #{id}. Send both versions to plans@example.test under [Drawing {id}]."),
            new("На конверте с пробами укажите (обратный адрес) и код участка №{id}. Сдайте его на почту.",
                "Email samples@example.test with [Plot {id}] in the subject and your return address in the message."),
            new("Из дела №{id} пришлите лист (итоги), оставив вложения в папке встреча/отчёт.",
                "Send the [Summary] page of case #{id} to minutes@example.test. Keep its attachments in meeting/report."),
            new("Запись дежурство_{id} требуется распечатать для сменщика; копию оставьте в папке пост/журнал.",
                "Forward handoff_{id}.txt to reception@example.test. Label the message [Next shift]."),
            new("Заказ №{id} не поместился в ячейку. Уточните адрес выдачи и обновите поле (пункт/склад).",
                "Order #{id} didn't fit in the locker. Ask dispatch@example.test about [Collection point]."),
            new("Снимок экрана приложите к карточке №{id}. В строке (место сбоя) укажите номер киоска.",
                "Email support@example.test about [Kiosk #{id}] and attach a screenshot of the message."),
            new("Нужно сверить сумму в счёте №{id}; полученный ответ сохраните в заявка_{id}.",
                "Ask billing@example.test to check the amount on invoice #{id}. File the reply under [Accounts]."),
            new("Список занятых мест вышлите с пометкой (для ведущего). Копия хранится в залы/схемы_{id}.",
                "Send the seat list to host@example.test with [Hall #{id}] in the subject. Keep a copy with the floor plan."),
        ],
    ];

    private static string FillSymbols(Random random, bool russian, string sample)
    {
        int units = random.Next(3, 10), price = random.Next(units + 2, 30);
        return sample.Replace("{id}", Number(random.Next(120, 900)))
            .Replace("{percent}", Number(5 * random.Next(1, 10)))
            .Replace("{units}", Number(units))
            .Replace("{price}", Number(price))
            .Replace("{total}", Number(units * price))
            .Replace("{sum}", Number(units + price))
            .Replace("{difference}", Number(price - units));
    }
}
