using System;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        private static readonly bool FieldUbuntuLight = ReadFieldUbuntuLight();
        private static bool ReadFieldUbuntuLight()
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    var setting = key == null ? null : key.GetValue("AppsUseLightTheme");
                    return setting != null && Convert.ToInt32(setting, CultureInfo.InvariantCulture) != 0;
                }
            }
            catch { return false; }
        }
        private static string NautilusTone(string light, string dark) { return FieldUbuntuLight ? light : dark; }

        // Ubuntu Files uses a single header across the sidebar and content.
        // The data, selection, and all actions still belong to the session.
        private void DrawFieldNautilus(Data window, double width, double height, bool desktop)
        {
            var page = window.D("fieldPage"); var manager = window.D("fileManager");
            var entries = window.Items("entries").ToArray(); var tabs = page.Items("tabs").ToArray();
            var stars = page.Items("starred").Select(x => x.Value()).ToArray();
            string folder = window.S("folder", FilesHome), focus = window.S("focus");
            string ink = NautilusTone("#303035", "#F3F3F2"), muted = NautilusTone("#545456", "#D3D3D5"), sidebar = NautilusTone("#EAEAEA", "#343434");
            double side = Math.Min(240, Math.Max(142, width * .185));
            if (width < 560) side = Math.Min(125, width * .24);
            double head = 48, tabHeight = tabs.Length > 1 ? 42 : 0;
            bool searching = focus == "file-search" || focus == "file-results";
            double scopeY = head + tabHeight;
            double listTop = scopeY + (searching ? 28 : 0), headerHeight = 38;
            Rectangle(0, 0, width, height, NautilusTone("#FFFFFF", "#19191C"));
            Rectangle(0, 0, side, height, sidebar); Rectangle(side, 0, 1, height, NautilusTone("#D3D3D3", "#454547"));
            DrawChromeMark("search", 18, 15, 16, NautilusTone("#303035", "#F3F3F2"), sidebar);
            FilesHit(window, new Rect(8, 4, 38, 40), "search", "Поиск");
            Text("Файлы", Math.Max(52, side / 2 - 25), 14, 14, ink, Math.Max(36, side - 100));
            Text("☰", side - 32, 12, 16, ink, 24);
            FilesHit(window, new Rect(side - 40, 4, 36, 40), "menu", "Меню Файлов", "main");
            var places = manager.Items("places").ToArray();
            for (int i = 0; i < places.Length; i++)
            {
                double y = 55 + i * 38 + (i >= 5 ? 13 : 0); if (y + 30 > height) break;
                if (i == 5) Rectangle(9, y - 9, side - 18, 1, NautilusTone("#CDCDCD", "#505052"));
                string path = places[i].S("path"), title = places[i].S("title"), kind = places[i].S("kind");
                bool active = path == folder || path == "@starred" && folder == "@starred" || path == "@network" && folder == "@network";
                if (active) Rounded(8, y, side - 16, 32, NautilusTone("#D9D9D9", "#505052"), 7);
                DrawFieldNautilusPlaceGlyph(path, kind, 25, y + 9);
                Text(title, 50, y + 7, 13, ink, Math.Max(1, side - 65));
                FilesHit(window, new Rect(8, y, side - 16, 32), "place", "Открыть " + title, path);
            }
            // Top navigation and address use the same positions as the native window.
            FilesNav("‹", side + 16, 10, window.B("folderCanBack"), ink);
            FilesNav("›", side + 56, 10, window.B("folderCanForward"), ink);
            if (window.B("folderCanBack")) FilesHit(window, new Rect(side + 8, 4, 35, 40), "back", "Назад");
            if (window.B("folderCanForward")) FilesHit(window, new Rect(side + 48, 4, 35, 40), "forward", "Вперёд");
            double addressX = side + 87, controlsWidth = width < 670 ? 153 : 220;
            double addressWidth = Math.Max(30, width - addressX - controlsWidth);
            bool editing = focus == "file-address" || focus == "file-search";
            bool searchResults = focus == "file-results";
            Rounded(addressX, 7, addressWidth, 34, editing ? NautilusTone("#E9957B", "#A75336") : NautilusTone("#EBEBEB", "#303033"), 9);
            if (editing)
            {
                Rounded(addressX + 2, 9, Math.Max(1, addressWidth - 4), 30, NautilusTone("#F8F8F8", "#303033"), 7);
                if (focus == "file-search") DrawChromeMark("search", addressX + 12, 17, 15, NautilusTone("#66666A", "#B9B9BB"), NautilusTone("#F8F8F8", "#303033"));
                double inset = focus == "file-search" ? 39 : 10;
                Field(window.S("input"), window, addressX + inset, 15, Math.Max(1, addressWidth - inset - 28), 13, ink, 0, true, scrollKey: "file-address:" + window.S("id"), face: regular, selectionFill: NautilusTone("#EFC3B1", "#8F4E3D"));
                Rounded(addressX + addressWidth - 25, 16, 15, 13, NautilusTone("#96969A", "#818185"), 6); Text("×", addressX + addressWidth - 22, 14, 11, NautilusTone("#FFFFFF", "#F7F7F6"), 12);
                FilesHit(window, new Rect(addressX + addressWidth - 31, 7, 29, 34), focus == "file-search" ? "search-clear" : "address-cancel", focus == "file-search" ? "Очистить поиск" : "Отменить ввод адреса");
            }
            else if (searchResults)
            {
                DrawChromeMark("search", addressX + 12, 17, 15, NautilusTone("#66666A", "#B9B9BB"), NautilusTone("#EBEBEB", "#303033"));
                Text(window.S("query"), addressX + 39, 15, 13, ink, Math.Max(1, addressWidth - 67));
                FilesHit(window, new Rect(addressX, 7, Math.Max(1, addressWidth - 31), 34), "search", "Поиск по имени");
                Rounded(addressX + addressWidth - 25, 16, 15, 13, NautilusTone("#96969A", "#818185"), 6); Text("×", addressX + addressWidth - 22, 14, 11, NautilusTone("#FFFFFF", "#F7F7F6"), 12);
                FilesHit(window, new Rect(addressX + addressWidth - 31, 7, 29, 34), "search-clear", "Очистить поиск");
            }
            else
            {
                string path = folder == FilesHome ? "Домашняя папка" : folder.StartsWith(FilesHome + "/", StringComparison.Ordinal) ?
                    "Домашняя папка   /   " + folder.Substring(FilesHome.Length + 1).Replace("/", "   /   ") :
                    folder == "@starred" ? "Избранное" : folder == "@network" ? "Сеть" : folder == "/" ? "Локальный диск" : folder;
                bool compactAddress = addressWidth < 150;
                if (!compactAddress) DrawFieldNautilusPlaceGlyph(FilesHome, "home", addressX + 13, 17);
                FilesHit(window, new Rect(addressX, 7, Math.Max(1, addressWidth - 32), 34), "address", "Ввести адрес папки");
                double pathInset = compactAddress ? 10 : 34;
                if (page.Items("breadcrumbs").Any()) DrawFieldBreadcrumbs(window, addressX + pathInset, 15, Math.Max(1, addressWidth - pathInset - 29), 13, NautilusTone("#55555A", "#BEBEC0"));
                else Text(path, addressX + pathInset, 15, 13, NautilusTone("#55555A", "#BEBEC0"), Math.Max(1, addressWidth - pathInset - 29));
                Text("⋮", addressX + addressWidth - 24, 11, 17, NautilusTone("#55555A", "#BEBEC0"), 16);
                FilesHit(window, new Rect(addressX + addressWidth - 31, 7, 30, 34), "menu", "Меню папки", "folder");
            }
            if (width >= 670)
            {
                Text("⌕", width - 210, 10, 19, ink, 24); FilesHit(window, new Rect(width - 218, 4, 35, 40), "search", "Поиск");
                Text(page.B("grid") ? "☷  ⌄" : "▦  ⌄", width - 171, 13, 15, ink, 40);
                FilesHit(window, new Rect(width - 177, 4, 27, 40), "view", page.B("grid") ? "Список" : "Сетка");
                FilesHit(window, new Rect(width - 150, 4, 23, 40), "menu", "Параметры вида", "view");
            }
            if (width < 670)
            {
                Text(page.B("grid") ? "☷⌄" : "▦⌄", width - 148, 13, 14, ink, 38);
                FilesHit(window, new Rect(width - 153, 4, 21, 40), "view", page.B("grid") ? "Список" : "Сетка");
                FilesHit(window, new Rect(width - 132, 4, 17, 40), "menu", "Параметры вида", "view");
            }
            if (window.B("active") && !page.D("fileMenu").Exists && page.S("fileToolbar").Length > 0)
            {
                Rect bounds = Rect.Empty;
                switch (page.S("fileToolbar"))
                {
                    case "location": bounds = new Rect(addressX + addressWidth - 31, 7, 30, 34); break;
                    case "search": bounds = width >= 670 ? new Rect(width - 218, 5, 35, 38) : new Rect(8, 5, 38, 38); break;
                    case "layout": bounds = width >= 670 ? new Rect(width - 177, 5, 27, 38) : new Rect(width - 153, 5, 21, 38); break;
                    case "view": bounds = width >= 670 ? new Rect(width - 150, 5, 23, 38) : new Rect(width - 132, 5, 17, 38); break;
                }
                if (!bounds.IsEmpty)
                    context.DrawRoundedRectangle(null, new Pen(SceneInk(NautilusTone("#2166A5", "#78AEED")), 2), bounds, 4, 4);
            }
            for (int i = 0; i < 3; i++)
            {
                double x = width - 103 + i * 37;
                Rounded(x, 12, 24, 24, NautilusTone("#EBEBEB", "#303033"), 12);
                Text(i == 0 ? "−" : i == 1 ? "□" : "×", x + 7, 11, 14, ink, 15);
                if (desktop && window.S("id").Length > 0)
                    AddNotebookHit(new Rect(x - 4, 4, 34, 40), ExplorerPrefix + (i == 0 ? "gnome-minimize" : i == 1 ? "gnome-maximize" : "gnome-close"), i == 0 ? "Свернуть" : i == 1 ? "Развернуть" : "Закрыть", path: window.S("id"));
            }
            if (tabs.Length > 1)
            {
                int tabCount = Math.Min(tabs.Length, Math.Max(1, (int)((width - side - 12) / 85)));
                int currentTab = Math.Max(0, Array.FindIndex(tabs, tab => tab.B("active")));
                int firstTab = Math.Max(0, Math.Min(Math.Max(0, tabs.Length - tabCount), currentTab - tabCount + 1));
                double tabWidth = Math.Max(1, (width - side - 12) / tabCount);
                for (int i = firstTab; i < firstTab + tabCount; i++)
                {
                    double x = side + 6 + (i - firstTab) * tabWidth;
                    if (tabs[i].B("active")) Rounded(x, head + 3, Math.Max(1, tabWidth - 4), 35, NautilusTone("#EBEBEB", "#303033"), 9);
                    else if (i > 0) Rectangle(x, head + 7, 1, 25, NautilusTone("#E3E3E3", "#474749"));
                    string text = tabs[i].S("title"); Text(text, x + 16, head + 11, 13, NautilusTone("#444449", "#DEDEDC"), Math.Max(1, tabWidth - 38));
                    if (tabs[i].B("active")) Text("×", x + tabWidth - 23, head + 10, 14, NautilusTone("#444449", "#DEDEDC"), 16);
                    if (ExplorerCommand != null && window.B("active"))
                    {
                        string index = tabs[i].I("index").ToString(CultureInfo.InvariantCulture);
                        AddNotebookHit(new Rect(x, head + 2, Math.Max(1, tabWidth - 30), 37), ExplorerPrefix + "manager-tab", "Открыть " + text, path: index);
                        AddNotebookHit(new Rect(x + tabWidth - 29, head + 2, 25, 37), ExplorerPrefix + "manager-close-tab", "Закрыть " + text, path: index);
                    }
                }
            }
            double listX = side + 24, listWidth = Math.Max(1, width - listX - 18);
            if (searching)
            {
                string scope = FilesCaption(window, false);
                Text("Поиск в «" + scope + "»", listX + 5, scopeY + 6, 12, muted, Math.Max(1, listWidth - 10));
            }
            int zoom = Math.Max(-1, Math.Min(1, page.I("zoom")));
            double zoomScale = zoom < 0 ? .8 : zoom > 0 ? 1.2 : 1;
            string sort = page.S("sort", "name"), sortArrow = page.B("descending") ? " ⌄" : " ⌃";
            bool dateVisible = listWidth >= 320, sizeVisible = listWidth >= 220;
            double starWidth = 34, dateWidth = dateVisible ? Math.Min(155, listWidth * .26) : 0, sizeWidth = sizeVisible ? Math.Min(76, listWidth * .18) : 0;
            double nameWidth = Math.Max(40, listWidth - starWidth - dateWidth - sizeWidth);
            if (!page.B("grid"))
            {
                Text("Имя" + (sort == "name" ? sortArrow : ""), listX + 5, listTop + 10, 11, muted, nameWidth - 10);
                FilesHit(window, new Rect(listX, listTop, nameWidth, headerHeight), "sort", "Сортировать по имени", "name");
                if (sizeVisible) { Text("Размер" + (sort == "size" ? sortArrow : ""), listX + nameWidth, listTop + 10, 11, muted, sizeWidth - 4); FilesHit(window, new Rect(listX + nameWidth, listTop, sizeWidth, headerHeight), "sort", "Сортировать по размеру", "size"); }
                if (dateVisible) { Text("Последнее изменение" + (sort == "modified" ? sortArrow : ""), listX + nameWidth + sizeWidth, listTop + 10, 11, muted, dateWidth - 5); FilesHit(window, new Rect(listX + nameWidth + sizeWidth, listTop, dateWidth, headerHeight), "sort", "Сортировать по дате", "modified"); }
            }
            double rowHeight = 52 * zoomScale, rowsY = listTop + (page.B("grid") ? 10 : headerHeight);
            int selected = page.I("cursor", -1), anchor = page.I("anchor", -1);
            var selectedSet = page.D("selected").Exists ? new System.Collections.Generic.HashSet<int>(page.Items("selected").Select(x => x.Integer(-1))) : null;
            int selectedCount = selectedSet != null ? selectedSet.Count(i => i >= 0 && i < entries.Length) : selected >= 0 && selected < entries.Length ? (anchor < 0 ? 1 : Math.Min(entries.Length - 1, Math.Max(selected, anchor)) - Math.Max(0, Math.Min(selected, anchor)) + 1) : 0;
            double listBottom = selectedCount > 0 && height - rowsY > 85 ? height - 36 : height;
            int gridColumns = Math.Max(1, (int)(listWidth / (100 * zoomScale)));
            if (window.B("active")) FieldGridColumns = gridColumns;
            int listVisible = Math.Max(0, (int)Math.Floor(Math.Max(0, listBottom - rowsY) / rowHeight));
            int listFirst = Math.Max(0, selected - Math.Max(1, listVisible) + 1);
            int gridVisible = Math.Max(1, (int)Math.Floor(Math.Max(0, listBottom - rowsY) / (92 * zoomScale)));
            int gridFirst = Math.Max(0, selected / gridColumns - gridVisible + 1);
            double renameY = page.B("grid") ? rowsY + (selected / gridColumns - gridFirst + 1) * (92 * zoomScale) : rowsY + (selected - listFirst + 1) * rowHeight;
            double renameX = page.B("grid") ? listX + (Math.Max(0, selected) % gridColumns) * (listWidth / gridColumns) : listX + Math.Min(200, listWidth * .24);
            if (page.B("grid")) DrawFieldNautilusGrid(window, entries, stars, listX, rowsY, listWidth, listBottom, selected, anchor, selectedSet, zoomScale);
            else {
            int visible = listVisible;
            int first = listFirst;
            context.PushClip(new RectangleGeometry(new Rect(listX, rowsY, listWidth, Math.Max(0, listBottom - rowsY))));
            for (int i = first; i < Math.Min(entries.Length, first + visible); i++)
            {
                var entry = entries[i]; double y = rowsY + (i - first) * rowHeight;
                bool selectedRow = selectedSet != null ? selectedSet.Contains(i) : selected >= 0 && (anchor < 0 ? i == selected : i >= Math.Min(anchor, selected) && i <= Math.Max(anchor, selected));
                if (selectedRow) Rounded(listX, y + 3, listWidth, Math.Max(1, rowHeight - 8), NautilusTone("#E2E2E2", "#373739"), 9);
                if (i == selected && FilesListHasFocus(window)) context.DrawRoundedRectangle(null, new Pen(SceneInk(NautilusTone("#68686A", "#909092")), 1.5), new Rect(listX + .75, y + 3.75, Math.Max(1, listWidth - 1.5), Math.Max(1, rowHeight - 9.5)), 9, 9);
                string name = entry.S("title"), path = entry.S("path"); bool directory = entry.S("kind") == "folder";
                DrawFieldNautilusIcon(name, directory, listX + 10, y + Math.Max(5, (rowHeight - 27 * zoomScale) / 2), 1.35 * zoomScale);
                Text(name, listX + 44, y + (rowHeight - 16) / 2, 13, ink, Math.Max(1, nameWidth - 50));
                string[] metadata = entry.S("detail").Split(new[] { " · " }, StringSplitOptions.None);
                if (sizeVisible && !directory && metadata.Length > 1) Text(metadata[1], listX + nameWidth, y + (rowHeight - 15) / 2, 12, muted, Math.Max(1, sizeWidth - 4));
                if (dateVisible && metadata.Length > 0) Text(metadata[0], listX + nameWidth + sizeWidth, y + (rowHeight - 15) / 2, 12, muted, Math.Max(1, dateWidth - 5));
                bool starred = stars.Contains(path, StringComparer.Ordinal);
                if (starred) Text("★", listX + listWidth - 29, y + (rowHeight - 20) / 2, 17, NautilusTone("#8E8E92", "#A6A6A9"), 22);
                else DrawChromeMark("star", listX + listWidth - 29, y + (rowHeight - 15) / 2, 15, NautilusTone("#C5C5C8", "#66666A"), selectedRow ? NautilusTone("#E2E2E2", "#373739") : NautilusTone("#FFFFFF", "#19191C"));
                var bounds = new Rect(listX, y + 3, listWidth, Math.Max(1, rowHeight - 8));
                FilesHit(window, bounds, "select", "Выбрать " + name, path);
                FilesHit(window, bounds, "open", "Открыть " + name, path, 2);
                FilesHit(window, new Rect(listX + listWidth - 39, y + 4, 39, Math.Max(1, rowHeight - 10)), "star", starred ? "Убрать из избранного" : "Добавить в избранное", path);
            }
            context.Pop();
            if (entries.Length > visible && visible > 0)
            {
                double track = Math.Max(1, listBottom - rowsY - 4), thumb = Math.Max(20, track * Math.Min(1, (double)visible / entries.Length));
                double position = entries.Length <= visible ? 0 : (track - thumb) * first / (entries.Length - visible);
                Rounded(width - 7, rowsY + position, 3, thumb, NautilusTone("#D3D3D5", "#57575B"), 1.5);
            }
            }
            if (entries.Length == 0) Text(focus == "file-search" || focus == "file-results" ? "Нет совпадений" : "Папка пуста", listX + 10, rowsY + 18, 13, muted, listWidth - 20);
            if (selectedCount > 0)
            {
                int count = selectedCount;
                int single = selectedSet == null ? selected : selectedSet.Where(i => i >= 0 && i < entries.Length).OrderBy(i => i).First();
                int last = count % 10, lastTwo = count % 100;
                string noun = last == 1 && lastTwo != 11 ? "объект" : last >= 2 && last <= 4 && (lastTwo < 12 || lastTwo > 14) ? "объекта" : "объектов";
                string message = count == 1 ? "Выделен объект «" + entries[single].S("title") + "»" : "Выделено " + count + " " + noun;
                double pillWidth = Math.Max(1, Math.Min(listWidth - 12, Math.Max(125, MeasureSceneText(message, 12) + 24)));
                Rounded(width - pillWidth - 10, height - 33, pillWidth, 28, NautilusTone("#E9E9EB", "#303033"), 12);
                Text(message, width - pillWidth + 2, height - 26, 12, NautilusTone("#4A4A50", "#E0E0E0"), Math.Max(1, pillWidth - 20));
            }
            if (page.D("properties").Exists) DrawFieldFileProperties(window, page, width, height, false);
            else if (page.D("fileMenu").S("kind") == "context")
                DrawFieldFileContext(window, page, width, height, page.B("grid") ? renameX : listX + 8, renameY, false);
            else if (page.D("fileMenu").Exists) DrawFieldNautilusMenu(window, page, width, height, side, addressX, addressWidth);
            else if (page.S("field") == "folder") DrawFieldNautilusFolderDialog(window, width, height);
            else if (page.S("field") == "rename") DrawFieldNautilusRename(window, width, height, renameX, renameY);
        }

        private void DrawFieldNautilusGrid(Data window, Data[] entries, string[] stars, double x, double y,
            double width, double height, int selected, int anchor, System.Collections.Generic.HashSet<int> selectedSet, double zoomScale)
        {
            int columns = Math.Max(1, (int)(width / (100 * zoomScale))); double cellWidth = width / columns, cellHeight = 92 * zoomScale;
            int visibleRows = Math.Max(1, (int)Math.Floor(Math.Max(0, height - y) / cellHeight));
            int firstRow = Math.Max(0, selected / columns - visibleRows + 1);
            context.PushClip(new RectangleGeometry(new Rect(x, y, width, Math.Max(0, height - y))));
            for (int i = firstRow * columns; i < entries.Length && i < (firstRow + visibleRows) * columns; i++)
            {
                var entry = entries[i]; double left = x + (i % columns) * cellWidth, top = y + (i / columns - firstRow) * cellHeight;
                bool chosen = selectedSet != null ? selectedSet.Contains(i) : selected >= 0 && (anchor < 0 ? i == selected : i >= Math.Min(anchor, selected) && i <= Math.Max(anchor, selected));
                if (chosen) Rounded(left + 3, top + 3, cellWidth - 6, cellHeight - 8, NautilusTone("#E2E2E2", "#373739"), 9);
                if (i == selected && FilesListHasFocus(window)) context.DrawRoundedRectangle(null, new Pen(SceneInk(NautilusTone("#68686A", "#909092")), 1.5), new Rect(left + 4, top + 4, Math.Max(1, cellWidth - 8), cellHeight - 10), 8, 8);
                string name = entry.S("title"), path = entry.S("path");
                DrawFieldNautilusIcon(name, entry.S("kind") == "folder", left + cellWidth / 2 - 17 * zoomScale, top + 9 * zoomScale, 2.1 * zoomScale);
                Text(name, left + 8, top + 63 * zoomScale, 13, NautilusTone("#303035", "#F3F3F2"), Math.Max(1, cellWidth - 16), 2);
                FilesHit(window, new Rect(left + 3, top + 3, Math.Max(1, cellWidth - 6), cellHeight - 8), "select", "Выбрать " + name, path);
                FilesHit(window, new Rect(left + 3, top + 3, Math.Max(1, cellWidth - 6), cellHeight - 8), "open", "Открыть " + name, path, 2);
                bool starred = stars.Contains(path, StringComparer.Ordinal);
                if (starred) Text("★", left + cellWidth - 26, top + 6, 16, NautilusTone("#8E8E92", "#A6A6A9"), 18);
                FilesHit(window, new Rect(left + cellWidth - 34, top + 3, 29, 30), "star", starred ? "Убрать из избранного" : "Добавить в избранное", path);
            }
            context.Pop();
        }

        private void DrawFieldNautilusPlaceGlyph(string path, string kind, double x, double y)
        {
            if (path == "@starred") { Text("★", x, y - 3, 17, NautilusTone("#303035", "#F3F3F2"), 19); return; }
            if (path == "@network") { Rounded(x + 2, y + 1, 12, 9, NautilusTone("#303035", "#F3F3F2"), 2); Rectangle(x + 4, y + 3, 8, 5, NautilusTone("#EAEAEA", "#343434")); Rectangle(x + 7, y + 10, 2, 3, NautilusTone("#303035", "#F3F3F2")); Rectangle(x + 4, y + 13, 8, 1, NautilusTone("#303035", "#F3F3F2")); return; }
            if (path == "/") { Rounded(x + 2, y, 13, 15, NautilusTone("#303035", "#F3F3F2"), 2); Rounded(x + 4, y + 2, 9, 10, NautilusTone("#EAEAEA", "#343434"), 2); Rounded(x + 7, y + 5, 3, 4, NautilusTone("#303035", "#F3F3F2"), 2); return; }
            if (path.EndsWith("/.Trash", StringComparison.Ordinal)) { Rectangle(x + 2, y + 3, 12, 2, NautilusTone("#303035", "#F3F3F2")); Rectangle(x + 4, y + 6, 8, 9, NautilusTone("#303035", "#F3F3F2")); Rectangle(x + 6, y + 7, 4, 6, NautilusTone("#EAEAEA", "#343434")); return; }
            if (path.EndsWith("/Desktop", StringComparison.Ordinal)) { DrawChromeMark("folder", x, y, 16, NautilusTone("#303035", "#F3F3F2"), NautilusTone("#EAEAEA", "#343434")); return; }
            if (kind == "home") Text("⌂", x, y - 3, 16, NautilusTone("#303035", "#F3F3F2"), 18);
            else FilesGlyph(kind, x, y, false);
        }

        private void DrawFieldNautilusIcon(string name, bool directory, double x, double y, double scale)
        {
            context.PushTransform(new TranslateTransform(x, y)); context.PushTransform(new ScaleTransform(scale, scale));
            if (directory) FilesGlyph("folder", 0, 2, false);
            else
            {
                Rounded(1, 0, 16, 20, "#C9C9C9", 1.5); Rounded(2, 1, 14, 18, "#F8F8F8", 1);
                Rectangle(4, 3, 10, 1, "#D3D3D3"); Rectangle(4, 5, 10, 1, "#DDDDDD");
                string kind = FieldFilesGlyph(name);
                if (kind == "picture" || kind == "pdf") { Rectangle(4, 7, 9, 9, "#A1D4B7"); Rectangle(4, 11, 9, 5, "#72AED2"); }
                else if (kind == "table") { Rectangle(4, 7, 9, 9, "#9DD1A7"); Rectangle(8, 7, 1, 9, "#6BA77B"); }
                else { Rectangle(4, 8, 9, 1, "#B8B8B8"); Rectangle(4, 11, 9, 1, "#C9C9C9"); Rectangle(4, 14, 7, 1, "#C9C9C9"); }
            }
            context.Pop(); context.Pop();
        }

        private void DrawFieldNautilusRename(Data window, double width, double height, double anchorX, double anchorY)
        {
            double w = Math.Max(90, Math.Min(310, width - 20)), h = Math.Min(182, Math.Max(110, height - 20));
            double x = Math.Max(10, Math.Min(width - w - 10, anchorX)), y = anchorY;
            if (y + h > height - 5) y = Math.Max(5, anchorY - h - 52);
            if (ExplorerCommand != null && window.B("active")) AddNotebookHit(new Rect(0, 0, width, height), ExplorerPrefix + "manager-name-cancel", null);
            Rectangle(x, y, w, h, NautilusTone("#F9F9F9", "#3B3B3B"));
            context.DrawRectangle(null, new Pen(SceneInk(NautilusTone("#D8D8D8", "#555559")), 1), new Rect(x + .5, y + .5, w - 1, h - 1));
            Text("Переименовать файл", x + 24, y + 35, 18, NautilusTone("#303035", "#F3F3F2"), Math.Max(1, w - 48));
            double fieldY = y + Math.Min(77, h * .43);
            Rounded(x + 26, fieldY, Math.Max(1, w - 52), 34, NautilusTone("#E9957B", "#A75336"), 8); Rounded(x + 28, fieldY + 2, Math.Max(1, w - 56), 30, NautilusTone("#EBEBEB", "#303033"), 6);
            Field(window.S("input"), window, x + 35, fieldY + 8, Math.Max(1, w - 70), 13, NautilusTone("#303035", "#F3F3F2"), 0, true, scrollKey: "file-name:" + window.S("id"), face: regular, selectionFill: NautilusTone("#EFC3B1", "#8F4E3D"));
            double buttonY = y + h - 61, buttonX = x + w - 171;
            Rounded(buttonX, buttonY, 145, 34, NautilusTone("#E99E87", "#AE4F2E"), 8); Text("Переименовать", buttonX + 16, buttonY + 9, 13, NautilusTone("#FFFFFF", "#F7F7F6"), 115);
            if (ExplorerCommand != null && window.B("active")) AddNotebookHit(new Rect(buttonX, buttonY, 145, 34), ExplorerPrefix + "manager-name-ok", "Переименовать файл");
        }

        private void DrawFieldNautilusFolderDialog(Data window, double width, double height)
        {
            Rectangle(0, 0, width, height, NautilusTone("#33000000", "#99000000"));
            if (ExplorerCommand != null && window.B("active")) AddNotebookHit(new Rect(0, 0, width, height), ExplorerPrefix + "manager-modal-block", null);
            double w = Math.Max(80, Math.Min(450, width - 28)), h = Math.Min(220, Math.Max(130, height - 20));
            double x = (width - w) / 2, y = (height - h) / 2;
            Rounded(x + 1, y + 3, w, h, "#29000000", 15); Rounded(x, y, w, h, NautilusTone("#FAFAFA", "#262626"), 15);
            Text("Создать папку", x + w / 2 - 52, y + 14, 14, NautilusTone("#303035", "#F3F3F2"), 130);
            Rounded(x + w - 35, y + 10, 24, 24, NautilusTone("#E8E8E8", "#414143"), 12); Text("×", x + w - 28, y + 8, 15, NautilusTone("#303035", "#F3F3F2"), 16);
            double inputY = y + Math.Min(70, h * .31);
            Rounded(x + 14, inputY, w - 28, 54, NautilusTone("#E9957B", "#A75336"), 12); Rounded(x + 16, inputY + 2, w - 32, 50, NautilusTone("#FFFFFF", "#3B3B3B"), 10);
            Text("Имя папки", x + 28, inputY + 7, 11, NautilusTone("#99999D", "#AAAAAE"), w - 56);
            Field(window.S("input"), window, x + 28, inputY + 25, Math.Max(1, w - 56), 14, NautilusTone("#303035", "#F3F3F2"), 0, true, scrollKey: "folder-name:" + window.S("id"), face: regular, selectionFill: NautilusTone("#EFC3B1", "#8F4E3D"));
            double buttonY = y + h - 68;
            Rounded(x + w / 2 - 60, buttonY, 120, 44, NautilusTone("#E99E87", "#AE4F2E"), 22); Text("Создать", x + w / 2 - 27, buttonY + 13, 13, NautilusTone("#FFFFFF", "#F7F7F6"), 66);
            if (ExplorerCommand != null && window.B("active"))
            {
                AddNotebookHit(new Rect(x + w - 40, y + 6, 34, 34), ExplorerPrefix + "manager-name-cancel", "Отменить создание папки");
                AddNotebookHit(new Rect(x + w / 2 - 60, buttonY, 120, 44), ExplorerPrefix + "manager-name-ok", "Создать папку");
            }
        }
    }
}
