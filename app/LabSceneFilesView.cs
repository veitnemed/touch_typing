using System;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        private const string FilesHome = "/home/student";

        private static bool FilesListHasFocus(Data window)
        {
            string focus = window.S("focus"); var page = window.D("fieldPage");
            if (!page.Exists) return window.B("active") && focus != "file-search" && focus != "file-name";
            return window.B("active") && (focus == "body" || focus == "file-results") &&
                page.S("fileToolbar").Length == 0 && !page.D("fileMenu").Exists && !page.D("properties").Exists;
        }

        private static bool HasFilesSearch(Data window)
        {
            string focus = window.S("focus");
            return window.S("app") == "files" && (focus == "file-search" || focus == "file-results");
        }

        private static string FilesSearchDescription(Data window)
        {
            bool editing = window.S("focus") == "file-search";
            var entries = window.Items("entries").ToArray();
            int index = window.I("item", -1);
            string scope = window.S("windowsPath");
            if (scope.Length == 0) scope = window.S("folder");
            return (editing ? "Поле поиска" : "Результаты поиска") + " в «" + scope + "». Запрос «" +
                window.S(editing ? "input" : "query") + "». Найдено: " + entries.Length + "." +
                (index >= 0 && index < entries.Length ? " Выбран «" + entries[index].S("title") + "»." : "") +
                (entries.Length > 0 ? " Первые результаты: " + string.Join("; ", entries.Take(5)
                    .Select(entry => entry.S("title") + " («" + entry.S("path") + "»)")) + "." : "");
        }

        private static string FilesLocationDescription(Data window)
        {
            string folder = window.S("windowsPath");
            if (window.D("fileManager").B("recent")) folder = "Недавние файлы";
            else if (folder.Length == 0) folder = window.S("folder", FilesHome);
            var selected = window.Items("entries").ElementAtOrDefault(Math.Max(-1, window.I("item", -1)));
            return "Папка «" + folder + "»." + (selected == null ? "" : " Выбран объект «" + selected.S("title") + "».");
        }

        private static string FilesCaption(Data window, bool windows)
        {
            if (window.S("focus") == "image-preview") return windows ? "Просмотр фотографий" : "Просмотр изображения";
            if (window.D("fileManager").B("recent")) return windows ? "Быстрый доступ" : "Недавние файлы";
            string folder = window.S("folder", FilesHome);
            if (folder == FilesHome) return windows ? "Student" : "Домашняя папка";
            if (folder == FilesHome + "/.Trash") return "Корзина";
            if (folder == "/") return windows ? "Учебный диск" : "Файловая система";
            return folder.Split('/').Last();
        }

        private void DrawFilesCaption(Data window, double width)
        {
            var label = new FormattedText(FilesCaption(window, false), CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, LiveUiFont.Typeface(FontWeights.Bold), 12, Ui.Brush("#252525"),
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            double captionWidth = Math.Max(1, width - 170);
            label.MaxTextWidth = captionWidth;
            label.MaxLineCount = 1;
            label.Trimming = TextTrimming.CharacterEllipsis;
            label.TextAlignment = TextAlignment.Center;
            context.DrawText(label, new Point((width - captionWidth) / 2, 7));
        }

        private void DrawFiles(Data window, double width, double height)
        {
            var fieldTabs = window.D("fieldPage").Items("tabs").ToArray();
            bool showFieldTabs = scene.S("desktopStyle") != "win10" && fieldTabs.Length > 1;
            double top = 29 + (showFieldTabs ? 28 : 0);
            if (showFieldTabs)
            {
                Rectangle(0, 29, width, 28, "#EDEBE9");
                double tabWidth = Math.Min(190, Math.Max(75, (width - 10) / fieldTabs.Length));
                for (int i = 0; i < fieldTabs.Length; i++)
                {
                    var tab = fieldTabs[i]; double x = 5 + i * tabWidth;
                    if (tab.B("active")) Rounded(x, 32, tabWidth - 3, 25, "#FFFFFF", 4);
                    Text(tab.S("title"), x + 10, 36, 12, "#353535", tabWidth - 20);
                    if (ExplorerCommand != null && window.B("active")) AddNotebookHit(new Rect(x, 31, tabWidth - 3, 26), ExplorerPrefix + "manager-tab", "Открыть " + tab.S("title"), path: tab.I("index").ToString(CultureInfo.InvariantCulture));
                }
            }
            if (window.S("focus") == "image-preview" && window.S("imagePreview").StartsWith("data:image/png;base64,"))
            {
                Rectangle(0, top, width, height - top, "#242427");
                var bytes = Convert.FromBase64String(window.S("imagePreview").Substring("data:image/png;base64,".Length));
                using (var stream = new MemoryStream(bytes))
                {
                    var bitmap = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    double scale = Math.Max(0, Math.Min((width - 20) / bitmap.PixelWidth, (height - 48) / bitmap.PixelHeight));
                    double iw = bitmap.PixelWidth * scale, ih = bitmap.PixelHeight * scale;
                    context.DrawImage(bitmap, new Rect((width - iw) / 2, (height + top - ih) / 2, iw, ih));
                }
                return;
            }

            bool windows = scene.S("desktopStyle") == "win10";
            var fieldPage = window.D("fieldPage");
            var windowsMenu = fieldPage.D("fileMenu"); string windowsMenuKind = windowsMenu.S("kind");
            bool windowsRibbon = windows && fieldPage.Exists && (windowsMenuKind == "win-home" || windowsMenuKind == "win-share" || windowsMenuKind == "win-view");
            double ribbonHeight = windowsRibbon ? Math.Min(96, Math.Max(0, height - top - 160)) : 0;
            const string home = FilesHome;
            string folder = window.S("folder", home);
            string leaf = FilesCaption(window, windows);
            string focus = window.S("focus");
            var manager = window.D("fileManager");
            bool recent = manager.B("recent");
            bool search = focus == "file-search" || focus == "file-results";
            string query = window.S(focus == "file-search" ? "input" : "query");
            bool inlineSearch = windows && width > 650 && !recent;
            string ink = windows ? "#222222" : "#252525";
            string muted = windows ? "#5B6470" : "#5D5C59";
            string edge = windows ? "#DEDFE2" : "#DDD9D5";
            string highlight = windows ? "#CCE8FF" : "#F4E0D4";
            double bar = windows ? top + 27 + ribbonHeight : top;
            double searchTop = bar + (windows ? 39 : 46);
            double listTop = searchTop + (search && !inlineSearch ? 37 : 0);
            double side = windows && fieldPage.Exists && !fieldPage.B("navigation", true) ? 0 : Math.Min(182, width * .29);
            double addressX = windows ? 82 : 81;
            double addressRight = width - (inlineSearch ? Math.Max(184, Math.Min(229, width * .27)) : recent ? 12 : 45);
            var entries = window.Items("entries").ToArray();
            int selected = fieldPage.Exists ? fieldPage.I("cursor", -1) : window.I("item", -1);
            int selectionAnchor = fieldPage.Exists ? fieldPage.I("anchor", -1) : -1;
            var fieldSelected = fieldPage.D("selected").Exists ? new System.Collections.Generic.HashSet<int>(fieldPage.Items("selected").Select(x => x.Integer(-1))) : null;

            Rectangle(0, top, width, height - top, "#FFFFFF");
            Rectangle(0, top, width, listTop - top, windows ? "#FCFCFC" : "#F5F3F1");
            if (windows && !fieldPage.Exists)
            {
                Rectangle(0, top, 56, 25, "#0067B8");
                Text("Файл", 13, top + 4, 12, "#FFFFFF");
                Text("Главная", 69, top + 4, 12, ink);
                Text("Поделиться", 139, top + 4, 12, ink);
                Text("Вид", 232, top + 4, 12, ink);
                Rectangle(56, top + 25, width - 56, 1, edge);
            }
            FilesNav("←", 10, bar + 3, window.B("folderCanBack"), ink);
            FilesNav("→", 34, bar + 3, window.B("folderCanForward"), ink);
            FilesNav(windows ? "↑" : "⌃", 58, bar + 3, manager.B("canGoUp"), ink);
            if (window.B("folderCanBack")) FilesHit(window, new Rect(6, bar + 6, 23, 28), "back", "Назад");
            if (window.B("folderCanForward")) FilesHit(window, new Rect(30, bar + 6, 23, 28), "forward", "Вперёд");
            if (manager.B("canGoUp")) FilesHit(window, new Rect(54, bar + 6, 23, 28), "up", "На уровень выше");

            Rectangle(addressX, bar + 6, addressRight - addressX, 28, edge);
            Rectangle(addressX + 1, bar + 7, addressRight - addressX - 2, 26, "#FFFFFF");
            FilesGlyph(windows ? "folder" : "home", addressX + 7, bar + 13, windows);
            string location = recent ? leaf : windows
                ? window.S("windowsPath", folder).Replace(@"\", "   ›   ")
                : folder == "/" ? "Файловая система"
                : folder == home || folder.StartsWith(home + "/", StringComparison.Ordinal)
                    ? "Домашняя папка" + folder.Substring(home.Length).Replace("/", "   ›   ")
                    : "Файловая система   ›   " + folder.Trim('/').Replace("/", "   ›   ");
            if (focus == "file-address" && window.B("active"))
            {
                Field(window.S("input"), window, addressX + 27, bar + 10, addressRight - addressX - (fieldPage.Exists ? 55 : 35), 12, ink, 0, true, scrollKey: "file-address:" + window.S("id"), face: regular);
                if (fieldPage.Exists) { Text("×", addressRight - 20, bar + 9, 14, muted, 16); FilesHit(window, new Rect(addressRight - 25, bar + 6, 24, 28), "address-cancel", "Отменить ввод адреса"); }
            }
            else
            {
                if (fieldPage.Exists) FilesHit(window, new Rect(addressX + 24, bar + 6, Math.Max(1, addressRight - addressX - 24), 28), "address", "Ввести адрес папки");
                if (fieldPage.Items("breadcrumbs").Any()) DrawFieldBreadcrumbs(window, addressX + 27, bar + 11, Math.Max(1, addressRight - addressX - 35), 12, ink);
                else Text(location, addressX + 27, bar + 11, 12, ink, addressRight - addressX - 35);
            }
            if (inlineSearch || search)
            {
                bool editing = focus == "file-search";
                double x = inlineSearch ? addressRight + 8 : 12, y = inlineSearch ? bar + 6 : searchTop + 1;
                double fieldWidth = width - x - 12, fieldHeight = inlineSearch ? 28 : 29;
                Rounded(x, y, fieldWidth, fieldHeight, editing ? (windows ? "#0067B8" : "#A34F23") : edge, windows ? 0 : 5);
                Rounded(x + 1, y + 1, fieldWidth - 2, fieldHeight - 2, "#FFFFFF", windows ? 0 : 4);
                if (search)
                {
                    int prefix = inlineSearch ? 57 : 121;
                    Text(inlineSearch ? "Поиск" : "Поиск по имени", x + 10, y + 6, 12, muted, prefix - 14);
                    Field(query, window, x + prefix, y + 5, Math.Max(1, fieldWidth - prefix - (fieldPage.Exists ? 34 : 10)), 13, ink, 0, editing, face: regular);
                }
                else Text("Поиск: " + leaf, x + 9, y + 5, 11, muted, fieldWidth - 18);
                if (!editing) FilesHit(window, new Rect(x, y, fieldWidth, fieldHeight), "search", "Поиск по имени");
                if (fieldPage.Exists && search) { Text("×", x + fieldWidth - 23, y + 4, 14, muted, 17); FilesHit(window, new Rect(x + fieldWidth - 28, y, 27, fieldHeight), "search-clear", "Очистить поиск"); }
            }
            if (!inlineSearch && !recent)
            {
                double x = width - 41;
                Rounded(x, bar + 6, 29, 28, edge, 4);
                Rounded(x + 1, bar + 7, 27, 26, "#FFFFFF", 3);
                DrawChromeMark("search", x + 6, bar + 12, 16, muted, "#FFFFFF");
                FilesHit(window, new Rect(x, bar + 6, 29, 28), "search", "Поиск по имени");
            }

            const double bottom = 23;
            double panelHeight = Math.Max(0, height - listTop - bottom);
            Rectangle(0, listTop, side, panelHeight, windows ? "#FAFAFA" : "#F5F3F1");
            Rectangle(side, listTop, 1, panelHeight, edge);
            Rectangle(0, listTop, width, 1, edge);

            var places = side > 0 ? manager.Items("places").ToArray() : new Data[0];
            for (int i = 0; i < places.Length; i++)
            {
                double ty = listTop + 7 + i * 27 + (windows && i >= 5 ? 10 : 0);
                if (ty + 23 > height - bottom) break;
                if (windows && i == 5) Rectangle(10, ty - 5, side - 20, 1, edge);
                string path = places[i].S("path"), name = places[i].S("title");
                bool current = folder == path || (!windows && path != "/" && path != home && folder.StartsWith(path + "/", StringComparison.Ordinal));
                if (current) Rounded(5, ty - 1, side - 10, 24, windows ? "#E7E7E7" : highlight, windows ? 0 : 5);
                FilesGlyph(places[i].S("kind"), 13, ty + 5, windows);
                Text(name, 35, ty + 3, 12, ink, side - 41);
                FilesHit(window, new Rect(5, ty - 1, side - 10, 24), "place", "Открыть " + name, path);
            }

            double kindX = side + (width - side) * (search || recent ? .59 : .72);
            bool fieldColumns = fieldPage.Exists && !search && !recent;
            double listWidth = Math.Max(0, width - side - 10);
            bool showDate = fieldColumns && listWidth >= 320, showSize = fieldColumns && listWidth >= 220;
            bool showType = fieldColumns && listWidth >= 640;
            var columnNames = new System.Collections.Generic.List<string>();
            if (fieldColumns)
            {
                columnNames.Add("Имя");
                if (windows) { if (showDate) columnNames.Add("Дата изменения"); if (showType) columnNames.Add("Тип"); if (showSize) columnNames.Add("Размер"); }
                else { if (showSize) columnNames.Add("Размер"); if (showType) columnNames.Add("Тип"); if (showDate) columnNames.Add("Изменён"); }
            }
            var columnLeft = new System.Collections.Generic.List<double>();
            var columnWidths = new System.Collections.Generic.List<double>();
            if (fieldColumns)
            {
                double nameWidth = listWidth * (columnNames.Count == 1 ? 1 : columnNames.Count == 2 ? .68 : columnNames.Count == 3 ? .49 : .40);
                double remaining = Math.Max(0, listWidth - nameWidth), pos = side + 5;
                for (int i = 0; i < columnNames.Count; i++) {
                    double cw = i == 0 ? nameWidth : remaining / (columnNames.Count - 1);
                    columnLeft.Add(pos); columnWidths.Add(cw); pos += cw;
                }
                kindX = columnLeft[0] + columnWidths[0];
            }
            double start = listTop + 31;
            double available = Math.Max(0, height - bottom - start);
            double row = windows ? 27 : 30;
            int visible = Math.Max(0, (int)(available / row));
            int first = Math.Max(0, selected - visible + 1);
            if (fieldColumns)
            {
                for (int i = 0; i < columnNames.Count; i++) {
                    string sortKey = columnNames[i] == "Имя" ? "name" : columnNames[i] == "Размер" ? "size" : columnNames[i] == "Дата изменения" || columnNames[i] == "Изменён" ? "modified" : "type";
                    string arrow = fieldPage.S("sort", "name") == sortKey ? (fieldPage.B("descending") ? " ⌄" : " ⌃") : "";
                    Text(columnNames[i] + arrow, columnLeft[i] + 8, listTop + 7, 12, muted, Math.Max(1, columnWidths[i] - 14));
                    FilesHit(window, new Rect(columnLeft[i], listTop, Math.Max(1, columnWidths[i]), 27), "sort", "Сортировать: " + columnNames[i], sortKey);
                    if (i > 0) Rectangle(columnLeft[i], listTop + 3, 1, 23, edge);
                }
            }
            else {
                Text("Имя", side + 15, listTop + 7, 12, muted, kindX - side - 25);
                if (fieldPage.Exists) FilesHit(window, new Rect(side + 5, listTop, Math.Max(1, kindX - side - 5), 27), "sort", "Сортировать по имени", "name");
                Text(search || recent ? "Папка" : "Тип", kindX + 8, listTop + 7, 12, muted, width - kindX - 14);
                Rectangle(kindX, listTop + 3, 1, 23, edge);
            }
            Rectangle(side + 1, start - 3, width - side - 1, 1, edge);
            for (int i = first; i < Math.Min(first + visible, entries.Length); i++)
            {
                double y = start + (i - first) * row;
                bool directory = entries[i].S("kind") == "folder";
                string name = entries[i].S("title");
                string displayedName = name;
                if (windows && fieldPage.Exists && !fieldPage.B("extensions", true) && !directory)
                {
                    string extension = Path.GetExtension(name);
                    if (extension.Length > 0 && name.Length > extension.Length) displayedName = name.Substring(0, name.Length - extension.Length);
                }
                bool selectedRow = fieldSelected != null ? fieldSelected.Contains(i) : i == selected || (selected >= 0 && selectionAnchor >= 0 && i >= Math.Min(selected, selectionAnchor) && i <= Math.Max(selected, selectionAnchor));
                if (selectedRow)
                {
                    bool rowFocused = FilesListHasFocus(window);
                    if (windows && rowFocused)
                    {
                        Rectangle(side+5,y,width-side-10,row-1,"#7DB4DA");
                        Rectangle(side+6,y+1,width-side-12,row-3,highlight);
                    }
                    else Rounded(side+5,y,width-side-10,row-1,windows ? "#E7E7E7" : highlight,windows ? 0 : 5);
                }
                else if (!windows && (i - first) % 2 == 1) Rectangle(side + 1, y, width - side - 1, row - 1, "#FAF9F8");
                if (windows && fieldPage.Exists && i == selected && FilesListHasFocus(window))
                {
                    var cursorPen = new Pen(SceneInk("#256A9D"), 1) { DashStyle = DashStyles.Dot };
                    context.DrawRectangle(null, cursorPen, new Rect(side + 6.5, y + 1.5, Math.Max(1, width - side - 13), Math.Max(1, row - 4)));
                }
                FilesGlyph(directory ? "folder" : fieldColumns ? FieldFilesGlyph(name) : name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "picture" : "file",
                    side + 15, y + (row - 14) / 2, windows);
                if (i == selected && window.S("focus") == "file-name")
                {
                    Rounded(side + 34, y + 1, Math.Max(1, kindX - side - 39), row - 3, "#FFFFFF", 2);
                    Field(window.S("input"), window, side + 37, y + (row - 16)/2,
                        kindX - side - 46, 13, ink, 0, true, face: regular);
                }
                else Text(displayedName, side + 37, y + (row - 16) / 2, 13, ink, kindX - side - 46);
                string kind = FilesType(name, directory, windows);
                if (search)
                {
                    string prefix = folder.TrimEnd('/') + "/", relative = entries[i].S("path");
                    if (relative.StartsWith(prefix, StringComparison.Ordinal)) relative = relative.Substring(prefix.Length);
                    int separator = relative.LastIndexOf('/');
                    kind = separator >= 0 ? relative.Substring(0, separator) : "Здесь";
                }
                else if (recent) kind = entries[i].S("detail", kind);
                if (fieldColumns)
                {
                    string[] metadata = entries[i].S("detail").Split(new[] { " · " }, StringSplitOptions.None);
                    string date = metadata.Length > 0 ? metadata[0] : "", size = !directory && metadata.Length > 1 ? metadata[1] : "";
                    for (int c = 1; c < columnNames.Count; c++) {
                        string value = columnNames[c] == "Тип" ? kind : columnNames[c] == "Размер" ? size : date;
                        Text(value, columnLeft[c] + 8, y + (row - 15) / 2, 12, muted, Math.Max(1, columnWidths[c] - 14));
                    }
                }
                else Text(kind, kindX + 8, y + (row - 15) / 2, 12, muted, width - kindX - 14);
                var bounds = new Rect(side + 5, y, width - side - 10, row - 1);
                string path = entries[i].S("path");
                FilesHit(window, bounds, "select", "Выбрать " + name, path);
                FilesHit(window, bounds, "open", "Открыть " + name + " · двойной щелчок", path, 2);
            }
            if (entries.Length == 0 && available >= 26)
                Text(recent ? "Открытые в этом занятии файлы появятся здесь" :
                    !search ? "Папка пуста" : string.IsNullOrWhiteSpace(query) ? "Введите часть имени файла" : "Нет совпадений",
                    side + 15, start + 10, 13, muted, width - side - 25);

            Rectangle(0, height - bottom, width, bottom, windows ? "#F8F8F8" : "#F7F5F3");
            Rectangle(0, height - bottom, width, 1, edge);
            string status = (search ? "Найдено: " + entries.Length + "   |   В папке: " + leaf : "Объектов: " + entries.Length) +
                (selected >= 0 && selected < entries.Length ? "   |   Выбран: " + entries[selected].S("title") : "");
            bool multipleSelection = false;
            if (fieldPage.Exists)
            {
                int count = fieldSelected != null ? fieldSelected.Count(i => i >= 0 && i < entries.Length) : selected >= 0 && selected < entries.Length ? (selectionAnchor < 0 ? 1 : Math.Min(entries.Length - 1, Math.Max(selected, selectionAnchor)) - Math.Max(0, Math.Min(selected, selectionAnchor)) + 1) : 0;
                string countLabel = (search ? "Найдено: " : "Объектов: ") + entries.Length;
                if (count > 1) { multipleSelection = true; status = countLabel + "   |   Выбрано: " + count; }
                else if (count == 1 && fieldSelected != null) { int item = fieldSelected.Where(i => i >= 0 && i < entries.Length).First(); status = countLabel + "   |   Выбран: " + entries[item].S("title"); }
                else if (count == 0) status = countLabel;
            }
            string actionStatus = window.S("status");
            if (focus == "file-name") status = actionStatus;
            else if (!multipleSelection && (actionStatus.StartsWith("Создана копия:", StringComparison.Ordinal) ||
                actionStatus.StartsWith("К копированию:", StringComparison.Ordinal) || actionStatus.StartsWith("Перемещён:", StringComparison.Ordinal)))
                status = fieldPage.Exists ? status + "   |   " + actionStatus : actionStatus;
            Text(status, 12, height - bottom + 4, 11, muted, width - 24);
            if (windows && fieldPage.Exists) DrawFieldWindowsFileMenu(window, fieldPage, width, height, top, ribbonHeight);
            if (windows && fieldPage.Exists && fieldPage.D("properties").Exists)
                DrawFieldFileProperties(window, fieldPage, width, height, true);
            else if (windows && fieldPage.Exists && windowsMenuKind == "win-context")
                DrawFieldFileContext(window, fieldPage, width, height, side + 15, start + (Math.Max(0, selected) - first + 1) * row, true);
        }

        private void FilesNav(string glyph, double x, double y, bool available, string ink)
        { Text(glyph, x, y + 2, 17, available ? ink : "#9A9A9A", 23); }

        private void FilesHit(Data window, Rect bounds, string action, string label, string path = "", int clicks = 1)
        {
            if (ExplorerCommand != null && window.B("active") && window.S("focus") != "file-name")
                AddNotebookHit(bounds, ExplorerPrefix + "manager-" + action, label, clicks: clicks, path: path);
        }

        private static string FilesType(string name, bool folder, bool windows)
        {
            if (folder) return windows ? "Папка с файлами" : "Папка";
            string extension = Path.GetExtension(name).ToLowerInvariant();
            switch (extension)
            {
                case ".py": return "Файл Python";
                case ".txt": return "Текстовый документ";
                case ".md": return "Документ Markdown";
                case ".csv": return "Таблица CSV";
                case ".json": return "Файл JSON";
                case ".png": return "Изображение PNG";
                default: return extension.Length > 1 ? "Файл " + extension.Substring(1).ToUpperInvariant() : "Файл";
            }
        }

        private static string FieldFilesGlyph(string name)
        {
            switch (Path.GetExtension(name).ToLowerInvariant())
            {
                case ".png": case ".jpg": case ".jpeg": case ".gif": return "picture";
                case ".pdf": return "pdf";
                case ".csv": case ".xls": case ".xlsx": return "table";
                case ".zip": case ".gz": case ".tar": return "archive";
                case ".doc": case ".docx": return "document";
                default: return "file";
            }
        }

        private void FilesGlyph(string kind, double x, double y, bool windows)
        {
            string icon = windows ? "#337AAE" : "#67645F";
            if (windows && (kind=="download" || kind=="desktop"))
            {
                WindowsShellGlyph(kind=="download" ? 2 : 3,x-1,y-1,17);
                return;
            }
            switch (kind)
            {
                case "folder":
                    Rounded(x + 1, y, 7, 5, windows ? "#DCAE47" : "#967568", 1.5);
                    Rounded(x, y + 3, 16, 10, windows ? "#F3CA5E" : "#AF8A79", 1.5);
                    Rectangle(x + 1, y + 5, 14, 1, windows ? "#FFE391" : "#CCAA9A");
                    break;
                case "file": case "picture": case "pdf": case "table": case "archive": case "document":
                    if (kind == "pdf") icon = windows ? "#B65353" : "#8D5651";
                    else if (kind == "table") icon = windows ? "#38885D" : "#62806B";
                    else if (kind == "archive") icon = windows ? "#A4873F" : "#89775A";
                    Rounded(x + 2, y, 11, 14, icon, 1.5);
                    Rectangle(x + 3, y + 1, 9, 12, "#FFFFFF");
                    if (kind == "picture")
                    {
                        Rectangle(x + 4, y + 6, 7, 5, "#7BB29B");
                        Rounded(x + 9, y + 3, 2, 2, "#CB933F", 1);
                    }
                    else if (kind == "archive") { Rectangle(x + 7, y + 2, 2, 9, icon); }
                    else if (kind == "table") { Rectangle(x + 4, y + 5, 7, 1, icon); Rectangle(x + 4, y + 8, 7, 1, icon); Rectangle(x + 7, y + 3, 1, 8, icon); }
                    else
                    {
                        Rectangle(x + 5, y + 5, 5, 1, icon);
                        Rectangle(x + 5, y + 8, 5, 1, icon);
                    }
                    break;
                case "download":
                    DrawChromeMark("download", x, y - 1, 15, icon);
                    break;
                default:
                    Text(kind == "home" ? "⌂" : kind == "desktop" ? "▣" :
                        kind == "star" ? "★" : kind == "clock" ? "◷" : "▤", x, y - 3, 15, icon, 18);
                    break;
            }
        }
    }
}
