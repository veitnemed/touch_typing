using System;

namespace TouchTypingStudio;

internal sealed partial class TerminalCourse
{
    private static Lesson DailyPlan(int index, bool windows, int variant, string number, string time, string pickupTime)
    {
        var shell = new DailyShell(windows);
        return index switch
        {
            1 => DailyFolders(shell, variant, time),
            2 => DailyQuotedPaths(shell, variant, time),
            4 => DailyCopies(shell, variant, time),
            5 => DailyMoves(shell, variant, time),
            9 => DailyDelivery(shell, variant, number, pickupTime),
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };
    }

    private sealed class DailyShell(bool windows)
    {
        private string ListVerb => windows ? "dir" : "ls";
        private string ReadVerb => windows ? "type" : "cat";
        private string CopyVerb => windows ? "copy" : "cp";
        private string MoveVerb => windows ? "move" : "mv";
        internal string FindVerb => windows ? "Select-String" : "grep";
        internal string Path(string path) => windows ? path.Replace('/', '\\') : path;
        private string Arg(string path) => path.Contains(' ') ? $"\"{Path(path)}\"" : Path(path);
        private static string Name(string path) => path[(path.LastIndexOf('/') + 1)..];

        internal string Reading(string file) => $"{ReadVerb} {Arg(file)}";
        internal string PathKeys(string file) => $"{Reading(file)}  ·  Tab — дополнить";
        internal string LocationKeys => $"cd — перейти  ·  cd .. — подняться  ·  {ListVerb} — сверить";
        internal string CopyKeys => $"{CopyVerb} — источник и назначение  ·  {ListVerb} — проверка копии";
        internal string MoveKeys => windows ? "ren — переименовать  ·  move — перенести" :
            "mv файл имя — переименовать  ·  mv файл папка/ — перенести";
        internal string KitKeys => $"{ListVerb}  ·  mkdir  ·  {CopyVerb}  ·  cd  ·  {(windows ? "ren" : "mv")}  ·  {ReadVerb}  ·  {FindVerb}";

        internal Step Locate(string task, string result) => new(task, "pwd",
            "Путь над ответом показывает, откуда будут отсчитываться имена файлов.",
            "Наберите pwd без аргументов.", result, "Рабочая папка");

        internal Step Open(string folder, string task, string why, string result, bool recall = true) =>
            new(task, $"cd {Arg(folder)}", why, $"После cd укажите {Arg(folder)}.", result, folder, Recall: recall);

        internal Step List(string folder, string task, string why, string result, bool recall = true) =>
            new(task, folder.Length == 0 ? ListVerb : $"{ListVerb} {Arg(folder)}", why,
                folder.Length == 0 ? $"Команда {ListVerb} без пути проверяет текущую папку." :
                $"После {ListVerb} укажите путь папки, которую хотите проверить.",
                result, folder.Length == 0 ? "Рабочая папка" : folder, Recall: recall);

        internal Step Read(string file, string task, string why, string result, bool recall = true,
            ExampleKind example = ExampleKind.Command) => new(task, Reading(file), why,
                file.Contains(' ') ? "Заключите весь путь в кавычки. Tab может дополнить начало имени." :
                $"После {ReadVerb} укажите путь к файлу. Стрелка ↑ возвращает недавнюю команду.",
                result, Name(file), Recall: recall, Example: example);

        internal Step Folder(string folder, string task, string why) => new(task, $"mkdir {Arg(folder)}", why,
            "После mkdir укажите путь новой папки.", "Папка создана. Текущая папка не изменилась.", Name(folder), Recall: true);

        internal Step Copy(string source, string destination, string task, string why, string result, bool recall = true) =>
            new(task, $"{CopyVerb} {Arg(source)} {Arg(destination)}", why,
                $"После {CopyVerb} укажите источник и назначение, отделив их пробелом.",
                result, Name(source), Recall: recall);

        internal Step Move(string source, string destination, string task, string why, string result, bool recall = true) =>
            new(task, $"{MoveVerb} {Arg(source)} {Arg(destination)}", why,
                $"После {MoveVerb} укажите прежний путь, затем назначение.", result, Name(source), Recall: recall);

        internal Step Rename(string source, string name, string task, string why, string result) =>
            new(task, windows ? $"ren {Arg(source)} {Arg(name)}" :
                $"mv {Arg(source)} {Arg(source[..(source.LastIndexOf('/') + 1)] + name)}", why,
                windows ? "Укажите путь исходника, затем новое имя без папки." :
                "Укажите прежний и новый путь. Для переименования оба ведут в одну папку.",
                result, name, Recall: true);

        internal Step Find(string word, string file, string task, string why, string result) =>
            new(task, windows ? $"Select-String -Path {Arg(file)} -Pattern {word}" : $"grep {word} {Arg(file)}", why,
                windows ? "После -Path укажите файл, после -Pattern — слово из задания." :
                "После grep укажите слово, затем путь к файлу.", result, Name(file), Recall: true);
    }

    private static Lesson DailyFolders(DailyShell sh, int variant, string time)
    {
        const string title = "Перейти в нужную папку";
        return variant switch
        {
            1 => new(title, "Записка у стойки указывает на ведомость в загрузках. Перейдите туда и сверьте журнал.",
                sh.LocationKeys, $"В ведомости из загрузок вы сверили время выдачи {time}.",
                new() { ["Documents/counter.txt"] = "Ведомость лежит в Downloads. Имя начинается с ready-, расширение .txt.\n",
                    ["Downloads/ready-orders.txt"] = $"Заказы готовы. Выдача начинается в {time}.\n",
                    ["Downloads/ready-guide.log"] = "Старая памятка о закрытии стойки.\n" },
                [
                    sh.Read("counter.txt", "Прочитайте указание в counter.txt", "Терминал уже открыт в папке записок.",
                        "Ведомость лежит в соседней папке Downloads.", recall: false),
                    sh.Open("../Downloads", "Перейдите из Documents в Downloads по соседнему пути",
                        "Две точки ведут на уровень выше, где лежат обе папки.", "Открыты загрузки.", recall: false),
                    sh.List("", "Найдите ведомость ready- в списке загрузок", "У действующей ведомости расширение .txt.",
                        "Рабочая ведомость — ready-orders.txt."),
                    sh.Read("ready-orders.txt", "Прочитайте рабочую ведомость", "Оставаясь в Downloads, укажите короткое имя файла.",
                        $"Выдача начинается в {time}."),
                    sh.Open("..", "Вернитесь в папку, где видны и загрузки, и документы",
                        "Из Downloads достаточно подняться на один уровень.", "Открыта домашняя папка.")
                ], "По соседнему пути", "Сверка ведомости", 2, StartFolder: "Documents"),
            2 => new(title, "Откройте записку из вложенной папки, затем сверьте общий план рядом с ней.",
                sh.LocationKeys, $"Записка на месте. Общая сверка назначена на {time}.",
                new() { ["Documents/desk/dispatch.txt"] = "План общей сверки лежит на уровень выше, в review.txt.\n",
                    ["Documents/review.txt"] = $"Сверка у стола приёма в {time}.\n" },
                [
                    sh.Open("Documents/desk", "Откройте папку desk внутри Documents",
                        "В cd можно указать весь относительный путь к вложенной папке.", "Открыта рабочая папка desk.", recall: false),
                    sh.List("", "Посмотрите, какая записка лежит в desk", "Список относится к папке из приглашения.",
                        "Записка называется dispatch.txt.", recall: false),
                    sh.Read("dispatch.txt", "Прочитайте dispatch.txt из рабочей папки", "Проверьте, где искать общий план.",
                        "План review.txt находится в родительской папке."),
                    sh.Open("..", "Поднимитесь из desk в родительскую папку", "На одном уровне с desk лежит общий план.",
                        "Открыта папка Documents."),
                    sh.Read("review.txt", "Прочитайте review.txt рядом с папкой desk", "После перехода достаточно имени файла.",
                        $"Общая сверка пройдёт в {time}.")
                ], "Вложенная папка", "Общий план", 2),
            3 => new(title, "Терминал открыт внутри рабочей папки. Найдите план и перейдите к списку возврата.",
                sh.LocationKeys, $"Список возврата открыт. Сверка назначена на {time}.",
                new() { ["Documents/returns/notes.txt"] = "Здесь хранятся старые описи, актуальный план лежит выше.\n",
                    ["Documents/route.txt"] = "Актуальный список — Downloads/return-list.txt.\n",
                    ["Downloads/return-list.txt"] = $"Сверьте сданные папки в {time}.\n" },
                [
                    sh.Locate("Проверьте, в какой папке открыли терминал", "Вы в returns внутри Documents."),
                    sh.Open("..", "Поднимитесь из returns в Documents", "К общему плану ведёт одна папка вверх.",
                        "Открыта папка Documents.", recall: false),
                    sh.Read("route.txt", "Прочитайте route.txt из Documents", "В плане указан файл для следующей сверки.",
                        "Список возврата лежит в Downloads."),
                    sh.Open("../Downloads", "Перейдите в папку, указанную в плане", "Из Documents путь в соседнюю папку начинается с двух точек.",
                        "Открыты загрузки."),
                    sh.Read("return-list.txt", "Прочитайте return-list.txt по имени", "Список уже лежит в рабочей папке.",
                        $"Сданные папки сверят в {time}.")
                ], "Текущее место", "Возврат к работе", 2, StartFolder: "Documents/returns"),
            4 => new(title, "Найдите новое поручение в загрузках и откройте папку, в которой лежит расписание.",
                sh.LocationKeys, $"Поручение и расписание найдены. Совещание в {time}.",
                new() { ["Downloads/lead.txt"] = "Расписание находится в Documents/team. Откройте meeting.txt.\n",
                    ["Downloads/closed.txt"] = "Прошлое поручение уже выполнено.\n",
                    ["Documents/team/meeting.txt"] = $"Соберите деловые бумаги. Совещание в {time}.\n" },
                [
                    sh.List("", "Посмотрите список в текущей папке Downloads", "Ищите новое поручение lead.txt.",
                        "Поручение найдено.", recall: false),
                    sh.Read("lead.txt", "Прочитайте lead.txt из загрузок", "Запомните имя рабочей папки и файла.",
                        "Расписание лежит в Documents/team.", recall: false),
                    sh.Open("..", "Поднимитесь из загрузок в домашнюю папку", "Отсюда можно указать путь из поручения целиком.",
                        "Открыта домашняя папка."),
                    sh.Open("Documents/team", "Откройте рабочую папку из поручения", "Запишите оба имени папок в одном пути.",
                        "Открыта папка команды."),
                    sh.Read("meeting.txt", "Прочитайте meeting.txt из рабочей папки", "Путь к папке в команде больше не нужен.",
                        $"Совещание назначено на {time}.")
                ], "Поручение в загрузках", "Рабочее расписание", 2, StartFolder: "Downloads"),
            5 => new(title, "Посмотрите соседнюю папку с материалами, прочитайте подпись и вернитесь к общей записке.",
                sh.LocationKeys, $"Подпись и время печати {time} сверены.",
                new() { ["Documents/draft.txt"] = "Рабочая копия подписи находится в Pictures.\n",
                    ["Pictures/caption.txt"] = "Готово к печати. Время передачи указано в notice.txt в домашней папке.\n",
                    ["notice.txt"] = $"Печатник заберёт лист в {time}.\n" },
                [
                    sh.List("../Pictures", "Посмотрите соседнюю папку Pictures из Documents", "Список можно посмотреть, не меняя рабочую папку.",
                        "Подпись называется caption.txt.", recall: false),
                    sh.Open("../Pictures", "Перейдите в Pictures по тому же пути", "Можно вернуть предыдущую команду стрелкой ↑ и заменить только её название.",
                        "Открыта папка Pictures.", recall: false),
                    sh.Read("caption.txt", "Прочитайте caption.txt", "Теперь подпись лежит прямо в рабочей папке.",
                        "Время печати уточняется в общей записке."),
                    sh.Open("..", "Поднимитесь из Pictures к общей записке", "Две точки возвращают на уровень выше.",
                        "Открыта домашняя папка."),
                    sh.Read("notice.txt", "Прочитайте общую записку notice.txt", "Проверьте, когда заберут лист.",
                        $"Печатник заберёт лист в {time}.")
                ], "Список без перехода", "Подпись и срок", 2, StartFolder: "Documents"),
            _ => throw new ArgumentOutOfRangeException(nameof(variant))
        };
    }

    private static Lesson DailyQuotedPaths(DailyShell sh, int variant, string time)
    {
        const string title = "Открыть файл с пробелом";
        return variant switch
        {
            2 => new(title, "Сверьте запись в папке с пробелом и уточните время у дежурного.",
                sh.PathKeys("Downloads/entry files/index.txt"), $"Запись найдена. Дежурный будет у входа в {time}.",
                new() { ["Downloads/entry files/index.txt"] = "На входе проверят список. Время записано в check time.txt рядом.\n",
                    ["Downloads/entry files/check time.txt"] = $"Дежурный будет у входа в {time}.\n" },
                [
                    sh.List("Downloads/entry files", "Посмотрите папку entry files внутри Downloads", "Пробел есть в одном из имён папок. Заключите весь путь в кавычки.",
                        "В папке есть index.txt и check time.txt.", recall: false),
                    sh.Read("Downloads/entry files/index.txt", "Прочитайте index.txt из entry files", "Имя файла короткое, но в его пути всё ещё есть пробел в имени папки.",
                        "Время есть в соседней записке.", recall: false),
                    sh.Open("Downloads/entry files", "Перейдите в entry files", "При переходе пробел в имени папки также требует кавычек.",
                        "Теперь вы внутри entry files."),
                    sh.Read("check time.txt", "Прочитайте check time.txt из рабочей папки", "Укажите только имя записки. Пробел в имени всё ещё нужно заключить в кавычки.",
                        $"Дежурный будет у входа в {time}.")
                ], "Пробел в имени папки", "Пробел в имени файла", 2),
            3 => new(title, "Проверьте заметку в загрузках и найдите время сверки в соседней папке.",
                sh.PathKeys("delivery note.txt"), $"Записка и время сверки {time} найдены.",
                new() { ["Downloads/delivery note.txt"] = "Выдача у служебного входа. За временем обратитесь к check time.txt в Documents.\n",
                    ["Documents/check time.txt"] = $"Сверка у служебного входа в {time}.\n",
                    ["Documents/old-time.txt"] = "Время прошлой смены уже не действует.\n" },
                [
                    sh.List("", "Посмотрите содержимое Downloads", "Посмотрите, как называется заметка о выдаче.",
                        "Заметка называется delivery note.txt.", recall: false),
                    sh.Read("delivery note.txt", "Прочитайте delivery note.txt из загрузок", "Двойные кавычки передают имя с пробелом целиком.",
                        "Время лежит в Documents.", recall: false),
                    sh.List("../Documents", "Посмотрите список в соседней папке Documents", "Путь с двумя точками позволяет остаться в загрузках.",
                        "Действующее время указано в check time.txt."),
                    sh.Read("../Documents/check time.txt", "Прочитайте check time.txt, оставаясь в Downloads", "Заключите весь относительный путь с пробелом в кавычки.",
                        $"Сверка пройдёт в {time}.", example: ExampleKind.CompletePath)
                ], "Имя рядом с вами", "Записка из соседней папки", 2, StartFolder: "Downloads"),
            4 => new(title, "Найдите план стойки и время проверки. Третья запись лежит в загрузках.",
                sh.PathKeys("counter plan.txt"), $"Стойка, время {time} и отметка курьера сверены.",
                new() { ["Documents/counter plan.txt"] = "Проверяем стойку у окна. Время записано в schedule.txt.\n",
                    ["Documents/schedule.txt"] = $"Проверка у окна в {time}. Дальше нужен pickup queue.txt из Downloads.\n",
                    ["Downloads/pickup queue.txt"] = "Курьер заберёт бумаги сразу после проверки.\n" },
                [
                    sh.List("", "Посмотрите список в открытой папке Documents", "Ищите план стойки среди документов.",
                        "План называется counter plan.txt.", recall: false),
                    sh.Read("counter plan.txt", "Прочитайте counter plan.txt", "Имя с пробелом передаётся в кавычках даже без имени папки.",
                        "Стойку проверят у окна.", recall: false),
                    sh.Read("schedule.txt", "Прочитайте schedule.txt из той же папки", "В этом имени нет пробелов. Можно вернуть предыдущую команду и заменить имя.",
                        $"Проверка в {time}. Осталась отметка курьера."),
                    sh.Read("../Downloads/pickup queue.txt", "Прочитайте pickup queue.txt из Downloads", "Имя папки и имя файла образуют один путь. Кавычки охватывают его целиком.",
                        "Курьер заберёт бумаги сразу после проверки.", example: ExampleKind.CompletePath)
                ], "Имена в одной папке", "Отметка курьера", 2, StartFolder: "Documents"),
            5 => new(title, "Подберите два листа маршрута из папки front desk. Первый лист указывает, какой второй нужен.",
                sh.PathKeys("route list.txt"), $"Маршрут сверён. Старт в {time}.",
                new() { ["Documents/front desk/route list.txt"] = "К делу приложите route slip.txt. В route draft.txt осталась пробная версия.\n",
                    ["Documents/front desk/route slip.txt"] = $"Старт маршрута в {time}. Вход со двора.\n",
                    ["Documents/front desk/route draft.txt"] = "Старый маршрут через боковую дверь.\n" },
                [
                    sh.Open("front desk", "Откройте front desk из Documents", "Пробел в имени папки нужно сохранить кавычками.",
                        "Открыта папка с листами маршрута.", recall: false),
                    sh.List("", "Посмотрите листы маршрута", "Начните с route list.txt. Он укажет рабочую версию.",
                        "В папке есть список и два листа.", recall: false),
                    sh.Read("route list.txt", "Прочитайте указатель route list.txt", "Откройте список, прежде чем выбирать между похожими именами.",
                        "Действующий лист — route slip.txt."),
                    sh.Read("route slip.txt", "Прочитайте лист, указанный в списке", "У файлов одинаковое начало имени. Если Tab остановился, введите ещё пару букв или допишите имя.",
                        $"Маршрут начинается в {time} у входа со двора.")
                ], "Войти в рабочую папку", "Выбрать нужный лист", 2, StartFolder: "Documents"),
            _ => throw new ArgumentOutOfRangeException(nameof(variant))
        };
    }

    private static Lesson DailyCopies(DailyShell sh, int variant, string time)
    {
        const string title = "Проверить копию файла";
        return variant switch
        {
            1 => new(title, "Подготовьте экземпляр пропуска для отправки. Оригинал в документах должен остаться.",
                sh.CopyKeys, "Копия пропуска готова в Downloads, оригинал сохранился в Documents.",
                new() { ["Documents/staff pass.txt"] = $"ПРОПУСК ДЕЖУРНОГО\nПолучение в {time}.\n",
                    ["Documents/old-pass.txt"] = "Прошлый пропуск уже закрыт.\n" },
                [
                    sh.List("", "Найдите действующий пропуск в Documents", "Терминал уже находится в папке исходников. Старый пропуск отметили словом old.",
                        "Рабочий пропуск — staff pass.txt.", recall: false),
                    sh.Copy("staff pass.txt", "../Downloads/pass-copy.txt", "Сделайте копию staff pass.txt в Downloads под именем pass-copy.txt",
                        "У источника в имени есть пробел. В назначении укажите и папку, и имя копии.", "Копия получила имя pass-copy.txt.", recall: false),
                    sh.List("../Downloads", "Проверьте имя новой копии в Downloads", "Посмотрите соседнюю папку, оставаясь в Documents.",
                        "В загрузках есть pass-copy.txt."),
                    sh.Read("../Downloads/pass-copy.txt", "Сверьте время получения в pass-copy.txt", "Откройте файл из соседней папки по относительному пути.",
                        $"Пропуск выдадут в {time}."),
                    sh.List("", "Проверьте по списку, что staff pass.txt остался на месте", "Список текущей папки относится к оригиналам.",
                        "Оригинал сохранён в Documents.")
                ], "Копия для отправки", "Проверка двух папок", 2, StartFolder: "Documents"),
            2 => new(title, "В архиве нужна копия утверждённого листа. Найдите его среди загрузок.",
                sh.CopyKeys, "В архиве есть утверждённый лист. Черновик и оригинал остались в загрузках.",
                new() { ["Downloads/layout-final.txt"] = $"МАКЕТ УТВЕРЖДЁН\nСверен в {time}.\n",
                    ["Downloads/layout-draft.txt"] = "Черновик только для просмотра.\n",
                    ["Documents/archive/yesterday.txt"] = "Лист прошлой смены.\n" },
                [
                    sh.List("../../Downloads", "Найдите утверждённый лист в Downloads", "Из archive нужно подняться на два уровня, прежде чем обратиться к загрузкам.",
                        "Готовый лист — layout-final.txt.", recall: false),
                    sh.Copy("../../Downloads/layout-final.txt", ".", "Скопируйте layout-final.txt в текущую папку archive",
                        "Точка означает текущую папку. Копия сохранит имя исходника.", "Копия появилась в archive.", recall: false),
                    sh.List("", "Проверьте список файлов в archive", "В списке должен появиться layout-final.txt рядом со старым листом.",
                        "Готовый лист добавлен, вчерашний на месте."),
                    sh.Read("layout-final.txt", "Прочитайте отметку на утверждённом листе", "Проверьте состояние и время сверки.",
                        $"Макет утверждён в {time}."),
                    sh.List("../../Downloads", "Убедитесь, что оба листа остались в Downloads", "После копирования источники остаются на месте.",
                        "Утверждённый лист и черновик есть в загрузках.")
                ], "Источник на два уровня выше", "Копия в текущей папке", 2, StartFolder: "Documents/archive"),
            3 => new(title, "Перед обновлением сменной записки положите её копию в папку Backups.",
                sh.CopyKeys, "В Backups появилась копия текущей записки. Рабочий экземпляр остался рядом.",
                new() { ["Documents/handover.txt"] = "Перед правкой сохраните shift note.txt в Backups под прежним именем.\n",
                    ["Documents/shift note.txt"] = $"СМЕНА ПРИНЯТА\nЗаписка сверена в {time}.\n",
                    ["Documents/Backups/previous.txt"] = "Записка предыдущей смены.\n" },
                [
                    sh.Read("handover.txt", "Прочитайте порядок передачи в handover.txt", "В записке указано, что сохранить и в какую папку.",
                        "Нужна отдельная копия shift note.txt.", recall: false),
                    sh.Copy("shift note.txt", "Backups", "Скопируйте shift note.txt в Backups, сохранив имя",
                        "Копия в существующей папке унаследует исходное имя, включая пробел.", "Текущая записка скопирована в Backups.", recall: false),
                    sh.List("Backups", "Посмотрите, какие записки теперь есть в Backups", "Проверьте, что предыдущая записка сохранилась и появилась новая.",
                        "В Backups есть previous.txt и shift note.txt."),
                    sh.Read("Backups/shift note.txt", "Прочитайте отметку на новой копии", "В кавычках указываются и папка, и имя копии.",
                        $"Сохранена отметка {time}."),
                    sh.List("", "Сверьте список рабочей папки перед правкой оригинала", "Исходную записку редактируют отдельно от резервной папки.",
                        "Исходная shift note.txt осталась под прежним именем.")
                ], "Резервная папка", "Проверка копии", 2, StartFolder: "Documents"),
            4 => new(title, "Вместо пробной копии положите в Documents утверждённую подпись для печати.",
                sh.CopyKeys, "Рабочая копия содержит утверждённую подпись. Оригиналы остались в Pictures.",
                new() { ["Documents/copy check.txt"] = "Замените только пробную desk-copy.txt. Рабочая подпись new proof.txt лежит в Pictures/press sheets.\n",
                    ["Documents/desk-copy.txt"] = "ПРОБНАЯ ПОДПИСЬ\n",
                    ["Pictures/press sheets/new proof.txt"] = $"ПОДПИСЬ УТВЕРЖДЕНА\nПередать в печать в {time}.\n",
                    ["Pictures/press sheets/draft.txt"] = "Черновик подписи для сверки.\n" },
                [
                    sh.Read("Documents/copy check.txt", "Прочитайте указание в copy check.txt из Documents", "Записка называет пробную копию и место утверждённой подписи.",
                        "Заменить можно только desk-copy.txt.", recall: false),
                    sh.List("Pictures/press sheets", "Посмотрите папку press sheets в Pictures", "Кавычки удерживают название папки с пробелом.",
                        "Рабочая подпись — new proof.txt."),
                    sh.Copy("Pictures/press sheets/new proof.txt", "Documents/desk-copy.txt", "Замените пробную desk-copy.txt утверждённой подписью",
                        "Явное имя назначения заменяет только указанную учебную копию.", "Утверждённая подпись записана в desk-copy.txt."),
                    sh.Read("Documents/desk-copy.txt", "Проверьте отметку в desk-copy.txt", "Пробная подпись должна уступить место утверждённой.",
                        $"На копии есть отметка печати в {time}."),
                    sh.List("Pictures/press sheets", "Проверьте, что утверждённый исходник остался в press sheets", "Можно повторить предыдущий просмотр этой папки.",
                        "В Pictures по-прежнему лежат new proof.txt и draft.txt.")
                ], "Выбор годного оригинала", "Замена пробной копии", 2),
            5 => new(title, "Передайте действующий талон и его лист сверки из загрузок в Documents.",
                sh.CopyKeys, "Оба материала готовы в Documents. Исходники остались в receipts.",
                new() { ["Downloads/receipts/walk-in.txt"] = $"ТАЛОН НА СВЕРКУ\nПринят в {time}. В Documents нужны этот талон и shift-check.txt.\n",
                    ["Downloads/receipts/shift-check.txt"] = "Проверено дежурным и принято к выдаче.\n",
                    ["Downloads/receipts/cancelled.txt"] = "Талон аннулирован.\n" },
                [
                    sh.List("", "Посмотрите, какие материалы лежат в receipts", "Отличите действующий талон walk-in.txt от аннулированного.",
                        "Нужен walk-in.txt.", recall: false),
                    sh.Read("walk-in.txt", "Прочитайте walk-in.txt", "Узнайте, какой лист нужен вместе с талоном.",
                        "К талону нужен shift-check.txt.", recall: false),
                    sh.Copy("walk-in.txt", "../../Documents", "Скопируйте walk-in.txt в Documents, оставаясь в receipts",
                        "Два перехода на уровень выше ведут домой. Documents примет копию с тем же именем.", "Копия талона готова в Documents."),
                    sh.Copy("shift-check.txt", "../../Documents/counter-check.txt", "Скопируйте лист сверки в Documents под именем counter-check.txt",
                        "Сохраните путь к папке, а для листа добавьте имя копии.", "Лист сверки готов рядом с талоном."),
                    sh.List("../../Documents", "Проверьте оба документа в Documents", "Посмотрите папку назначения без перехода.",
                        "Талон и counter-check.txt на месте.")
                ], "Действующий талон", "Две копии из receipts", 2, StartFolder: "Downloads/receipts"),
            _ => throw new ArgumentOutOfRangeException(nameof(variant))
        };
    }

    private static Lesson DailyMoves(DailyShell sh, int variant, string time)
    {
        const string title = "Переименовать и перенести";
        return variant switch
        {
            1 => new(title, "Перенесите и переименуйте записку одним действием, затем сверьте обе папки.",
                sh.MoveKeys, "Документ готов в Documents под именем desk-note.txt.",
                new() { ["Downloads/desk note.txt"] = $"СТОЙКА ВЫДАЧИ\nГотово в {time}.\n",
                    ["Downloads/desk.log"] = "Журнал выдачи остаётся в загрузках.\n" },
                [
                    sh.List("Downloads", "Найдите временную записку в Downloads", "Посмотрите загрузки, оставаясь в домашней папке.",
                        "Записка называется desk note.txt.", recall: false),
                    sh.Move("Downloads/desk note.txt", "Documents/desk-note.txt",
                        "Перенесите desk note.txt в Documents под именем desk-note.txt",
                        "Путь назначения задаёт и новую папку, и новое имя.", "Записка перенесена и переименована."),
                    sh.List("Downloads", "Проверьте, что desk note.txt исчез из Downloads", "Можно вернуть просмотр исходной папки из истории.",
                        "В загрузках остался desk.log."),
                    sh.Open("Documents", "Перейдите в Documents из домашней папки", "Проверьте результат рядом с остальными документами.",
                        "Открыта папка назначения."),
                    sh.Read("desk-note.txt", "Прочитайте перенесённую desk-note.txt", "Сверьте отметку выдачи по новому имени.",
                        $"Записка готова в {time}.")
                ], "Перенос и новое имя", "Сверка обеих папок", 2),
            2 => new(title, "Уберите временную записку из загрузок. Дайте ей рабочее имя уже в Documents.",
                sh.MoveKeys, "Рабочая записка называется box-ready.txt и лежит в Documents.",
                new() { ["Downloads/box note.txt"] = $"КОРОБКА ПРИНЯТА\nСверка в {time}.\n",
                    ["Downloads/log.txt"] = "Журнал загрузок остаётся на месте.\n" },
                [
                    sh.List("", "Найдите временную записку box note.txt в загрузках", "Окно уже открыто рядом с исходником.",
                        "Исходная записка найдена.", recall: false),
                    sh.Move("box note.txt", "../Documents", "Перенесите box note.txt в Documents под прежним именем",
                        "Если назначение — существующая папка, имя файла сохраняется.", "В Documents перенесена box note.txt."),
                    sh.Open("../Documents", "Перейдите в Documents по тому же пути", "Переименование дальше проще начать оттуда, где файл уже лежит.",
                        "Открыта папка назначения."),
                    sh.Rename("box note.txt", "box-ready.txt", "Дайте перенесённой записке имя box-ready.txt",
                        "Файл остаётся в той же папке. Обратите внимание на пробел в прежнем имени.", "Записка получила рабочее имя."),
                    sh.Read("box-ready.txt", "Прочитайте box-ready.txt и проверьте время сверки", "Теперь для чтения достаточно нового имени.",
                        $"Коробка принята. Сверка в {time}.")
                ], "Сначала перенести", "Назвать на новом месте", 2, StartFolder: "Downloads"),
            3 => new(title, "Подпись к снимку нужно сохранить под понятным именем и убрать из временной папки.",
                sh.MoveKeys, "Подпись к снимку перенесена в папку ready, исходная папка очищена от черновика.",
                new() { ["Pictures/camera/scan draft.txt"] = $"ОПИСЬ СНИМКА\nПодпись сверена в {time}.\n",
                    ["Pictures/camera/notes.log"] = "Заметки к другим снимкам.\n",
                    ["Documents/ready/previous.txt"] = "Предыдущий комплект сохранён.\n" },
                [
                    sh.List("", "Найдите черновик подписи в camera", "Оставьте журнал других снимков на месте.",
                        "Рабочий исходник — scan draft.txt.", recall: false),
                    sh.Rename("scan draft.txt", "scan-index.txt", "Переименуйте scan draft.txt в scan-index.txt",
                        "Новое имя указывает, что это подпись для описи.", "Подпись готова к переносу."),
                    sh.Move("scan-index.txt", "../../Documents/ready", "Перенесите scan-index.txt в Documents/ready",
                        "Из camera путь в Documents начинается на два уровня выше.", "Подпись перенесена в ready."),
                    sh.List("", "Проверьте, что подписи больше нет в camera", "Текущая папка не изменилась после переноса.",
                        "В camera остался notes.log."),
                    sh.Read("../../Documents/ready/scan-index.txt", "Сверьте опись из Documents/ready, оставаясь в camera",
                        "Укажите путь к готовому результату.", $"Подпись сверена в {time}.")
                ], "Имя подписи", "Из вложенной папки", 2, StartFolder: "Pictures/camera"),
            4 => new(title, "В записке указан файл для приёма. Подготовьте его имя в загрузках и перенесите в открытую папку.",
                sh.MoveKeys, "Готовая записка intake-ready.txt находится в Documents.",
                new() { ["Documents/desk-route.txt"] = "Переименуйте front intake.txt из Downloads в intake-ready.txt. Затем перенесите её сюда.\n",
                    ["Downloads/front intake.txt"] = $"ПРИЁМ ГОТОВ\nСтойка открыта до {time}.\n" },
                [
                    sh.Read("desk-route.txt", "Прочитайте порядок приёма в desk-route.txt", "В записке указаны временное и рабочее имена файла.",
                        "Записка находится в соседних загрузках.", recall: false),
                    sh.Rename("../Downloads/front intake.txt", "intake-ready.txt", "Дайте front intake.txt рабочее имя в Downloads",
                        "Переименовать файл можно по пути, не переходя в его папку.", "В загрузках появилась intake-ready.txt."),
                    sh.List("../Downloads", "Проверьте новое имя в списке Downloads", "Сверьте точное имя перед следующим переносом.",
                        "Записка называется intake-ready.txt."),
                    sh.Move("../Downloads/intake-ready.txt", ".", "Перенесите intake-ready.txt в текущую папку Documents",
                        "Точка означает место, где вы уже работаете.", "Записка перенесена в Documents."),
                    sh.Read("intake-ready.txt", "Сверьте время приёма по новому имени", "За перенесённым файлом больше не надо обращаться в загрузки.",
                        $"Стойка работает до {time}.")
                ], "Порядок из записки", "Назначение — текущая папка", 2, StartFolder: "Documents"),
            5 => new(title, "Перенесите временную памятку в папку ready notes и приготовьте её к выдаче.",
                sh.MoveKeys, "Готовая памятка находится в ready notes под именем notice.txt.",
                new() { ["Downloads/draft.txt"] = $"ПАМЯТКА ДЛЯ ВЫДАЧИ\nВстреча в {time}.\n",
                    ["Documents/ready notes/previous.txt"] = "Памятка прошлой выдачи.\n" },
                [
                    sh.Move("draft.txt", "../Documents/ready notes", "Перенесите draft.txt в папку ready notes внутри Documents",
                        "У папки назначения есть пробел в имени. Путь начинается в загрузках.", "Памятка перенесена в ready notes.", recall: false),
                    sh.Open("../Documents/ready notes", "Перейдите в ready notes по тому же пути", "Для перехода снова используйте путь в кавычках.",
                        "Открыта папка готовых памяток.", recall: false),
                    sh.Rename("draft.txt", "notice.txt", "Переименуйте draft.txt в notice.txt", "В рабочей папке для обоих файлов достаточно коротких имён.",
                        "Памятка получила имя notice.txt."),
                    sh.List("", "Проверьте готовую памятку в списке", "Старая памятка previous.txt находится рядом, её не меняли.",
                        "Обе памятки на месте."),
                    sh.Read("notice.txt", "Прочитайте notice.txt и сверьте время встречи", "Для выдачи нужна новая памятка.",
                        $"Встреча назначена на {time}.")
                ], "Назначение с пробелом", "Сверка после переноса", 2, StartFolder: "Downloads"),
            _ => throw new ArgumentOutOfRangeException(nameof(variant))
        };
    }

    private static Lesson DailyDelivery(DailyShell sh, int variant, string number, string pickupTime)
    {
        const string title = "Выдать комплект файлов";
        return variant switch
        {
            1 => new(title, "Подготовьте именованную копию для стойки пропусков. Оставьте загруженный оригинал.",
                sh.KitKeys, $"Копия пропуска подготовлена. Получение в {pickupTime}.",
                new() { [$"Downloads/pass-{number}.txt"] = $"PASS {number}\nDESK ENTRY\nPICKUP {pickupTime}\n",
                    ["Downloads/previous.txt"] = "Пропуск прошлой смены закрыт.\n" },
                [
                    sh.List("", "Найдите файл действующего пропуска в Downloads", "Вы уже рядом с загрузками. Ищите имя с началом pass-.",
                        $"Для выдачи нужен pass-{number}.txt."),
                    sh.Folder("../Documents/pass desk", "Создайте папку pass desk внутри Documents", "Загрузки и документы лежат на одном уровне. Имя новой папки заключите в кавычки."),
                    sh.Copy($"pass-{number}.txt", "../Documents/pass desk/desk-copy.txt", "Положите копию пропуска в pass desk под именем desk-copy.txt",
                        "Можно сразу задать имя копии, оставив загрузку на месте.", "Копия получила имя desk-copy.txt."),
                    sh.Open("../Documents/pass desk", "Перейдите в папку pass desk", "Теперь короткое имя будет ссылаться на рабочую копию.",
                        "Открыта папка выдачи."),
                    sh.Read("desk-copy.txt", "Прочитайте данные рабочего экземпляра desk-copy.txt", "Сверьте номер пропуска и пункт выдачи.",
                        $"Пропуск {number} получат у входа."),
                    sh.Find("PICKUP", "desk-copy.txt", "Покажите только время PICKUP в desk-copy.txt", "По одному слову останется строка с временем получения.",
                        $"Пропуск выдадут в {pickupTime}."),
                    sh.List("../../Downloads", "Проверьте, что загруженный пропуск остался в Downloads", "Вернуться к списку можно по относительному пути, не покидая папку выдачи.",
                        $"Оригинал pass-{number}.txt остался в загрузках.")
                ], "Копия с новым именем", "Проверка комплекта", 3, StartFolder: "Downloads"),
            2 => new(title, "Подготовьте лист для входной стойки. В поручении указан точный путь к оригиналу.",
                sh.KitKeys, $"Лист для входной стойки готов. Проверка в {pickupTime}.",
                new() { ["Documents/order.txt"] = "Рабочий лист лежит в Downloads/route cards/gate note.txt. Оставьте его на месте.\n",
                    ["Downloads/route cards/gate note.txt"] = $"GATE {number}\nCHECK {pickupTime}\nKEEP ORIGINAL\n",
                    ["Downloads/route cards/test.txt"] = "Пробный лист для разметки рамок.\n" },
                [
                    sh.Read("order.txt", "Прочитайте рабочее поручение order.txt", "Проверьте путь к листу, прежде чем создавать комплект.",
                        "Нужен оригинал gate note.txt из route cards."),
                    sh.Folder("release", "Создайте папку release внутри открытой папки Documents", "Комплект будет отделён от поручения."),
                    sh.Copy("../Downloads/route cards/gate note.txt", "release", "Скопируйте указанный лист в release под прежним именем",
                        "Путь к листу содержит два пробела. Удержите его одним аргументом, а папку назначения укажите отдельно.",
                        "В release появилась gate note.txt."),
                    sh.Open("release", "Перейдите в release", "Вы будете переименовывать копию внутри комплекта.", "Открыта папка release."),
                    sh.Rename("gate note.txt", "desk.txt", "Дайте копии короткое имя desk.txt", "Копию готовят для стойки, оригинал в route cards не меняется.",
                        "Готовый лист называется desk.txt."),
                    sh.List("", "Проверьте имя готового листа в release", "В рабочем комплекте должен остаться desk.txt.", "Лист desk.txt на месте."),
                    sh.Find("CHECK", "desk.txt", "Найдите точное время CHECK в desk.txt", "Для передачи нужна только строка проверки.",
                        $"Стойку проверят в {pickupTime}.")
                ], "Путь из поручения", "Сверка рабочего листа", 3, StartFolder: "Documents"),
            3 => new(title, "Соберите материал для печати из Pictures. Проверьте копию по пути из исходной папки.",
                sh.KitKeys, $"Сводка для печати готова. Передача в {pickupTime}.",
                new() { ["Pictures/room plan.txt"] = $"ROOM {number}\nPRINT {pickupTime}\nORIGINAL\n",
                    ["Pictures/draft.txt"] = "Черновой план комнаты.\n" },
                [
                    sh.List("Pictures", "Посмотрите список файлов в Pictures", "Готовый план — room plan.txt. Черновик в комплект не входит.",
                        "План для печати найден."),
                    sh.Open("Pictures", "Перейдите в Pictures", "Отсюда искать исходник можно по короткому имени.", "Открыта папка исходников."),
                    sh.Folder("../Documents/screen-print", "Создайте screen-print в соседней папке Documents",
                        "Создание папки не переносит вас из Pictures."),
                    sh.Copy("room plan.txt", "../Documents/screen-print/receipt.txt", "Скопируйте room plan.txt в screen-print под именем receipt.txt",
                        "Дайте рабочей копии собственное имя. Оригинал останется в Pictures.", "Сводка для печати записана в receipt.txt."),
                    sh.List("", "Проверьте, что оригинал плана ещё в Pictures", "Текущая папка по-прежнему содержит исходники.", "План и черновик остались на месте."),
                    sh.Read("../Documents/screen-print/receipt.txt", "Сверьте, какой план записан в receipt.txt", "Прочитайте копию по относительному пути, не меняя рабочую папку.",
                        $"В сводке указан план {number}."),
                    sh.Find("PRINT", "../Documents/screen-print/receipt.txt", "Покажите строку PRINT из той же копии", "Из предыдущей команды можно взять уже набранный путь.",
                        $"Передача в печать назначена на {pickupTime}.")
                ], "Исходники для печати", "Копия из соседней папки", 3),
            4 => new(title, "Подготовьте опись и памятку выдачи. Поручение указывает имена обеих загрузок.",
                sh.KitKeys, $"Опись и памятка лежат в packet. Выдача в {pickupTime}.",
                new() { ["Documents/desk/covering.txt"] = "Для комплекта нужны pack-list.txt и pickup note.txt из Downloads.\n",
                    ["Downloads/pack-list.txt"] = $"PACK {number}\nTWO SHEETS\n",
                    ["Downloads/pickup note.txt"] = $"DESK FRONT\nPICKUP {pickupTime}\n" },
                [
                    sh.Read("covering.txt", "Прочитайте covering.txt из рабочей папки desk", "В поручении названы оба документа для комплекта.",
                        "В загрузках нужны опись и памятка выдачи."),
                    sh.Folder("packet", "Создайте папку packet в desk", "Соберите комплект отдельно от поручения."),
                    sh.Copy("../../Downloads/pack-list.txt", "packet", "Скопируйте pack-list.txt из Downloads в packet",
                        "Из desk к загрузкам ведут два перехода на уровень выше.", "Опись уже в packet."),
                    sh.Open("packet", "Перейдите в packet", "Для следующего файла назначением станет текущая папка.", "Открыта папка комплекта."),
                    sh.Copy("../../../Downloads/pickup note.txt", ".", "Скопируйте pickup note.txt из Downloads в открытую папку packet",
                        "Точка означает папку назначения. После перехода в packet путь к загрузкам стал на уровень длиннее.", "В комплекте появилась памятка выдачи."),
                    sh.List("", "Проверьте по списку, что в packet есть оба файла", "Для выдачи нужны и опись, и памятка.", "Оба документа в комплекте."),
                    sh.Find("PICKUP", "pickup note.txt", "Найдите строку PICKUP в памятке", "Имя содержит пробел и требует кавычек, даже когда папка не указана.",
                        $"Комплект выдадут в {pickupTime}.")
                ], "Опись для комплекта", "Памятка и проверка", 3, StartFolder: "Documents/desk"),
            5 => new(title, "Назовите рабочую копию талона для дежурного, не выходя из загрузок после копирования.",
                sh.KitKeys, $"Талон с номером стойки и временем {pickupTime} готов в desk-out.",
                new() { ["Downloads/desk incoming/morning ticket.txt"] = $"TICKET {number}\nDESK FRONT\nPICKUP {pickupTime}\n",
                    ["Downloads/desk incoming/test.txt"] = "Старый пробный талон.\n" },
                [
                    sh.List("", "Найдите талон текущей смены в desk incoming", "Ищите morning ticket.txt, а не пробный файл.",
                        "Нужен талон morning ticket.txt."),
                    sh.Open("..", "Поднимитесь из desk incoming в Downloads", "Теперь путь к талону начинается с имени папки desk incoming.",
                        "Открыты загрузки."),
                    sh.Folder("../Documents/desk-out", "Создайте папку desk-out в соседней Documents", "Талон для дежурного будет храниться отдельно."),
                    sh.Copy("desk incoming/morning ticket.txt", "../Documents/desk-out", "Скопируйте morning ticket.txt в desk-out",
                        "Два имени в исходном пути содержат пробелы. Заключите путь целиком в кавычки.", "Талон скопирован, оригинал остаётся в desk incoming."),
                    sh.Rename("../Documents/desk-out/morning ticket.txt", "pickup.txt", "Переименуйте копию в desk-out в pickup.txt",
                        "Рабочая папка не меняется. Проверьте, что старый путь ведёт к копии.", "Копия получила имя pickup.txt."),
                    sh.Read("../Documents/desk-out/pickup.txt", "Прочитайте рабочую копию pickup.txt из desk-out", "Сверьте номер талона и найдите строку со стойкой.",
                        $"В комплекте талон {number}."),
                    sh.Find("DESK", "../Documents/desk-out/pickup.txt", "Покажите только строку DESK из pickup.txt", "Повторно используйте путь к копии.",
                        "Талон выдадут у передней стойки.")
                ], "От загрузок к комплекту", "Проверка по пути", 3, StartFolder: "Downloads/desk incoming"),
            _ => throw new ArgumentOutOfRangeException(nameof(variant))
        };
    }
}
