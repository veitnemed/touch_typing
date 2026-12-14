using System;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        private const string FieldRibbonPrefix = "field-ribbon:";
        private string fieldRibbonKind = "";
        private int fieldRibbonPage, fieldRibbonLastIndex = -1;

        private bool OnFieldWindowsRibbonHotspot(NotebookHit hit)
        {
            if (!hit.Action.StartsWith(FieldRibbonPrefix, StringComparison.Ordinal)) return false;
            if (hit.Action == FieldRibbonPrefix + "next") fieldRibbonPage++;
            else if (hit.Action == FieldRibbonPrefix + "previous") fieldRibbonPage = Math.Max(0, fieldRibbonPage - 1);
            InvalidateVisual(); return true;
        }

        private void DrawFieldWindowsFileMenu(Data window, Data page, double width, double height, double top, double ribbonHeight)
        {
            var menu = page.D("fileMenu"); string kind = menu.S("kind");
            bool open = menu.Exists && (kind == "win-file" || kind == "win-home" || kind == "win-share" || kind == "win-view");
            if (open && ExplorerCommand != null && window.B("active"))
                AddNotebookHit(new Rect(0, 0, width, height), ExplorerPrefix + "manager-dismiss", "Закрыть панель команд");
            string[] captions = { "Файл", "Главная", "Поделиться", "Вид" };
            string[] kinds = { "win-file", "win-home", "win-share", "win-view" };
            double[] widths = { 56, 76, 100, 54 }; double x = 0;
            Rectangle(0, top, width, 27, "#F8F9FB");
            for (int i = 0; i < captions.Length && x < width; i++)
            {
                double w = Math.Min(widths[i], width - x); bool active = kind == kinds[i];
                if (i == 0) Rectangle(x, top, w, 26, active ? "#005A9E" : "#0067B8");
                else if (active) { Rectangle(x, top, w, 26, "#FFFFFF"); Rectangle(x, top, 1, 26, "#D5DCE4"); Rectangle(x + w - 1, top, 1, 26, "#D5DCE4"); }
                Text(captions[i], x + 10, top + 5, 12, i == 0 ? "#FFFFFF" : "#242A31", Math.Max(1, w - 16));
                FilesHit(window, new Rect(x, top, w, 26), "menu", "Панель «" + captions[i] + "»", kinds[i]);
                x += widths[i];
            }
            Rectangle(0, top + 26, width, 1, "#D8DFE7");
            if (!open) { fieldRibbonKind = ""; fieldRibbonPage = 0; fieldRibbonLastIndex = -1; return; }
            var rows = menu.Items("rows").ToArray();
            if (kind == "win-file") DrawFieldWindowsFilePopup(window, menu, rows, width, height, top + 27);
            else DrawFieldWindowsRibbon(window, menu, rows, width, top + 27, ribbonHeight);
        }

        private void DrawFieldWindowsFilePopup(Data window, Data menu, Data[] rows, double width, double height, double top)
        {
            double w = Math.Min(310, Math.Max(90, width - 8)), available = Math.Max(1, height - top - 4), pitch = 38;
            int selected = Math.Max(0, Math.Min(rows.Length - 1, menu.I("index")));
            double[] heights = rows.Select(row => pitch + (row.B("separator") ? 8 : 0)).ToArray();
            int first = 0; double through = 0; for (int i = 0; i <= selected && i < heights.Length; i++) through += heights[i];
            while (through > available && first < selected) through -= heights[first++];
            double total = 8; for (int i = first; i < heights.Length; i++) total += heights[i];
            double h = Math.Min(available, total);
            Rectangle(0, top, w, h, "#F6F8FB"); Rectangle(0, top, 4, h, "#0067B8");
            context.PushClip(new RectangleGeometry(new Rect(0, top, w, Math.Max(1, h))));
            double y = top + 4;
            for (int i = first; i < rows.Length && y < top + h; i++)
            {
                var item = rows[i]; if (item.B("separator")) { Rectangle(12, y + 3, w - 22, 1, "#D9E1E9"); y += 8; }
                bool enabled = item.B("enabled", true); if (enabled && i == selected) Rectangle(5, y, w - 7, pitch, "#DBEAF8");
                string label = item.S("label"), key = item.S("shortcut");
                if (item.B("checked") || item.B("radio")) Text(item.B("radio") ? (item.B("checked") ? "◉" : "○") : "✓", 12, y + 7, 13, enabled ? "#3476AE" : "#A4AAB0", 17);
                Text(label, 34, y + 5, 13, enabled ? "#273541" : "#A4AAB0", Math.Max(1, w - 109), 2);
                Text(key, w - 75, y + 7, 11, "#77828C", 67);
                if (enabled && ExplorerCommand != null && window.B("active"))
                    AddNotebookHit(Rect.Intersect(new Rect(5, y, w - 7, pitch), new Rect(0, top, w, h)), ExplorerPrefix + "manager-option", label, path: i.ToString(CultureInfo.InvariantCulture));
                y += pitch;
            }
            context.Pop();
        }

        private void DrawFieldWindowsRibbon(Data window, Data menu, Data[] rows, double width, double top, double height)
        {
            if (height < 1) return;
            Rectangle(0, top, width, height, "#F7F9FC"); Rectangle(0, top + height - 1, width, 1, "#CFD8E3");
            int selected = Math.Max(0, menu.I("index", 0)); string kind = menu.S("kind");
            int columns = Math.Max(1, (int)(Math.Max(1, width - 44) / 112));
            int maxGroup = 0, groupLength = 0;
            for (int i = 0; i < rows.Length; i++) { if (i > 0 && rows[i].B("separator")) { maxGroup = Math.Max(maxGroup, groupLength); groupLength = 0; } groupLength++; }
            maxGroup = Math.Max(maxGroup, groupLength);
            int slotsPerColumn = Math.Max(3, (maxGroup + columns - 1) / columns);
            var pageOf = new int[rows.Length]; var columnOf = new int[rows.Length]; var rowOf = new int[rows.Length];
            int page = 0, nextColumn = 0, groupStart = 0;
            while (groupStart < rows.Length)
            {
                int groupEnd = groupStart + 1; while (groupEnd < rows.Length && !rows[groupEnd].B("separator")) groupEnd++;
                int groupColumns = (groupEnd - groupStart + slotsPerColumn - 1) / slotsPerColumn;
                if (groupColumns <= columns && nextColumn > 0 && nextColumn + groupColumns > columns) { page++; nextColumn = 0; }
                int within = 0;
                for (int i = groupStart; i < groupEnd; i++, within++)
                {
                    if (nextColumn >= columns) { page++; nextColumn = 0; }
                    pageOf[i] = page; columnOf[i] = nextColumn; rowOf[i] = within % slotsPerColumn;
                    if (within % slotsPerColumn == slotsPerColumn - 1) nextColumn++;
                }
                if (within % slotsPerColumn != 0) nextColumn++;
                groupStart = groupEnd;
            }
            int pages = Math.Max(1, page + 1), selectedPage = rows.Length == 0 ? 0 : pageOf[Math.Min(selected, rows.Length - 1)];
            if (kind != fieldRibbonKind || selected != fieldRibbonLastIndex)
            { fieldRibbonKind = kind; fieldRibbonLastIndex = selected; fieldRibbonPage = selectedPage; }
            fieldRibbonPage = Math.Max(0, Math.Min(pages - 1, fieldRibbonPage));
            double right = pages > 1 ? 24 : 0, cellWidth = Math.Max(1, (width - right - 8) / columns), rowHeight = Math.Max(1, (height - 8) / slotsPerColumn);
            context.PushClip(new RectangleGeometry(new Rect(0, top, Math.Max(1, width - right), height)));
            for (int i = 0; i < rows.Length; i++)
            {
                if (pageOf[i] != fieldRibbonPage) continue;
                int col = columnOf[i], row = rowOf[i]; double x = 4 + col * cellWidth, y = top + 3 + row * rowHeight;
                var item = rows[i]; bool enabled = item.B("enabled", true); string label = item.S("label"), key = item.S("shortcut");
                if (item.B("separator")) Rectangle(x, y, Math.Max(1, cellWidth - 5), 1, "#D9E0E7");
                if (enabled && i == selected) Rounded(x + 1, y + 1, Math.Max(1, cellWidth - 4), Math.Max(1, rowHeight - 2), "#DCEBFA", 2);
                string ink = enabled ? "#293847" : "#A4ABB3", icon = item.B("radio") ? (item.B("checked") ? "◉" : "○") : item.B("checked") ? "✓" : FieldWindowsCommandIcon(label);
                Text(icon, x + 5, y + Math.Max(2, (rowHeight - 15) / 2), 14, enabled ? "#3476AE" : "#AFB6BE", 19);
                Text(label, x + 25, y + Math.Max(1, (rowHeight - 25) / 2), 11, ink, Math.Max(1, cellWidth - 31), 2);
                if (enabled && ExplorerCommand != null && window.B("active"))
                    AddNotebookHit(Rect.Intersect(new Rect(x, y, cellWidth, rowHeight), new Rect(0, top, Math.Max(1, width - right), height)), ExplorerPrefix + "manager-option", label + (key.Length > 0 ? " · " + key : ""), path: i.ToString(CultureInfo.InvariantCulture));
            }
            context.Pop();
            if (pages > 1)
            {
                double x = width - 22;
                Text("⌃", x + 4, top + 10, 14, fieldRibbonPage > 0 ? "#566B80" : "#B9C1C9", 14);
                Text("⌄", x + 4, top + height - 27, 14, fieldRibbonPage + 1 < pages ? "#566B80" : "#B9C1C9", 14);
                if (fieldRibbonPage > 0) AddNotebookHit(new Rect(x, top + 3, 21, Math.Max(0, height / 2 - 3)), FieldRibbonPrefix + "previous", "Предыдущие команды");
                if (fieldRibbonPage + 1 < pages) AddNotebookHit(new Rect(x, top + height / 2, 21, Math.Max(0, height / 2 - 3)), FieldRibbonPrefix + "next", "Следующие команды");
            }
        }

        private void DrawFieldWindowsTaskbar(Data[] windows)
        {
            const double top = WindowsWorkHeight;
            Rectangle(0, top, WidthUnits, HeightUnits - top, "#111B2B");
            double[][] panes = { new[] { 13.0, 488.0 }, new[] { 24.0, 488.0 }, new[] { 13.0, 499.0 }, new[] { 24.0, 499.0 } };
            foreach (var pane in panes) Rectangle(pane[0], pane[1], 9, 9, "#F4F4F4");
            AddNotebookHit(new Rect(0, top, 48, 44), ExplorerPrefix + "desktop-start", "Пуск");
            DrawChromeMark("search", 61, top + 13, 17, "#F4F4F4", "#111B2B");
            AddNotebookHit(new Rect(52, top, 38, 44), ExplorerPrefix + "desktop-search", "Поиск");
            Text("▣", 100, top + 9, 18, "#F4F4F4", 24);
            AddNotebookHit(new Rect(94, top, 38, 44), ExplorerPrefix + "desktop-task-view", "Представление задач");
            string[] apps = scene.Items("desktopStartApps").Select(a => a.Value()).Concat(windows.Select(w => w.S("app")))
                .Where(a => a.Length > 0).Distinct(StringComparer.Ordinal).Take(12).ToArray();
            for (int i = 0; i < apps.Length; i++)
            {
                double x = 145 + i * 44; var running = windows.Where(w => w.S("app") == apps[i]).ToArray();
                if (running.Any(w => w.B("active") && w.S("state") != "minimized" && !scene.B("showDesktop"))) Rectangle(x - 7, top + 2, 40, 40, "#314255");
                WindowsAppIcon(apps[i], x, top + 9, 25);
                AddNotebookHit(new Rect(x - 7, top, 40, 44), ExplorerPrefix + "desktop-taskbar", AppTitle(apps[i]), path: apps[i]);
                if (running.Length > 0) Rectangle(x, HeightUnits - 3, 25, 2, "#65C7FF");
            }
            Text("⌃", 988, top + 12, 14, "#F4F4F4", 18);
            Text("◖))", 1010, top + 13, 11, "#F4F4F4", 28);
            Text("▱", 1040, top + 12, 14, "#F4F4F4", 18);
            Text(scene.S("layout", "EN"), 1061, top + 13, 11, "#F4F4F4", 32);
            string clock = storyClock.Exists ? storyClock.S("time") : DateTime.Now.ToString("t", CultureInfo.CurrentCulture);
            string date = storyClock.Exists ? StoryClockText(true) : DateTime.Now.ToString("d", CultureInfo.CurrentCulture);
            double clockX = 1139 - MeasureSceneText(clock, 11), dateX = 1139 - MeasureSceneText(date, 10);
            Text(clock, Math.Max(1092, clockX), top + 5, 11, "#F4F4F4", 56);
            Text(date, Math.Max(1080, dateX), top + 23, 10, "#F4F4F4", 68);
            Text("▤", 1151, top + 11, 16, "#F4F4F4", 23);
            Rectangle(1193, top, 1, 44, "#778798");
            AddNotebookHit(new Rect(1194, top, 6, 44), ExplorerPrefix + "desktop-show-desktop", "Показать рабочий стол");
        }

        private static string FieldWindowsCommandIcon(string label)
        {
            string value = label.ToLowerInvariant();
            if (value.Contains("встав")) return "▤";
            if (value.Contains("копир")) return "▣";
            if (value.Contains("вырез")) return "✂";
            if (value.Contains("удал")) return "×";
            if (value.Contains("папк")) return "▰";
            if (value.Contains("выдел")) return "☑";
            if (value.Contains("сорт")) return "↕";
            return "▤";
        }
    }
}
