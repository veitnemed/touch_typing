using System;
using System.Linq;
using System.Windows;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        internal event Action<string, string> TerminalCommand;
        internal event Action<string, int> PickerCommand;
        internal event Action<string, string, int> EditorSurfaceCommand;
        private const string TerminalPrefix = "code-terminal/", PickerPrefix = "code-picker/", EditorPrefix = "code-editor/";
        private Rect terminalListBounds = Rect.Empty;
        private int terminalListStart, terminalListLimit;
        private string previousTerminal = "";

        private bool OnCodeListHotspot(NotebookHit hit)
        {
            if (hit.Action.StartsWith(EditorPrefix, StringComparison.Ordinal))
            {
                if (EditorSurfaceCommand != null && hit.Action != EditorPrefix + "block")
                    EditorSurfaceCommand(hit.Action.Substring(EditorPrefix.Length), hit.Path, hit.Cell);
                return true;
            }
            if (hit.Action.StartsWith(TerminalPrefix, StringComparison.Ordinal))
            {
                if (TerminalCommand != null) TerminalCommand(hit.Action.Substring(TerminalPrefix.Length), hit.Path);
                return true;
            }
            if (!hit.Action.StartsWith(PickerPrefix, StringComparison.Ordinal)) return false;
            if (PickerCommand != null) PickerCommand(hit.Action.Substring(PickerPrefix.Length), hit.Cell);
            return true;
        }

        private bool ScrollTerminalList(Point point, int delta)
        {
            if (!terminalListBounds.Contains(point) || terminalListLimit == 0 || delta == 0) return false;
            terminalListStart = Math.Max(0, Math.Min(terminalListLimit, terminalListStart - Math.Sign(delta)));
            InvalidateVisual();
            return true;
        }

        private void DrawCodeTerminal(Data window, double x, double y, double width, double height)
        {
            var tabs = window.Items("terminalTabs").ToArray();
            double rail = tabs.Length == 0 ? 0 : Math.Min(208, Math.Max(110, width * .24));
            double divider = x + width - rail;
            string focus = window.S("focus");
            bool interactive = window.B("active") && (focus == "terminal" || focus == "body");
            Rectangle(x, y, width, height, CodeCanvas);
            Rectangle(x, y, width, 1, CodeBorder);
            Text("ТЕРМИНАЛ", x + 13, y + 8, 10, CodeForeground, 75);
            Rectangle(x + 13, y + 24, 60, 2, CodeAccent);
            if (width > 415) Text("ВЫВОД      ПРОБЛЕМЫ", x + 92, y + 8, 10, CodeMuted, width - 240);
            if (rail > 0) Text("СЕАНСЫ", divider + 9, y + 8, 10, CodeMuted, rail - 38);
            double newX = x + width - 29;
            Text("+", newX + 3, y + 1, 19, CodeForeground, 21);
            if (interactive) AddNotebookHit(new Rect(newX, y + 2, 26, 22), TerminalPrefix + "new", "Создать терминал");
            DrawTerminalBody(window, x, y + 28, width - rail, height - 28, true);
            if (rail == 0) return;

            Rectangle(divider, y + 28, rail, height - 28, CodeInset);
            Rectangle(divider, y + 28, 1, height - 28, CodeBorder);
            const double rowHeight = 24;
            int visible = Math.Max(1, (int)((height - 30) / rowHeight));
            int active = Array.FindIndex(tabs, tab => tab.B("active"));
            string activeId = window.S("activeTerminalId");
            if (interactive)
            {
                terminalListBounds = NotebookToSurface(new Rect(divider, y + 28, rail, Math.Max(1, height - 28)));
                terminalListLimit = Math.Max(0, tabs.Length - visible);
                if (activeId != previousTerminal)
                    terminalListStart = Math.Min(Math.Max(0, active), Math.Max(terminalListStart, active - visible + 1));
                terminalListStart = Math.Max(0, Math.Min(terminalListLimit, terminalListStart));
                previousTerminal = activeId;
            }
            int start = interactive ? terminalListStart : Math.Max(0, active - visible + 1);
            for (int n = start; n < Math.Min(tabs.Length, start + visible); n++)
            {
                var tab = tabs[n];
                string id = tab.S("id"), title = tab.S("title");
                double row = y + 28 + (n - start) * rowHeight;
                bool selected = tab.B("active");
                if (selected)
                {
                    Rectangle(divider + 1, row, rail - 1, rowHeight, "#303C47");
                    Rectangle(divider + 1, row, 2, rowHeight, CodeAccent);
                }
                Text("›_", divider + 9, row + 4, 11, selected ? CodeAccent : CodeMuted, 22, 1, true);
                Text(title, divider + 32, row + 3, 12, selected ? CodeForeground : CodeMuted, rail - 58);
                double trash = x + width - 21, top = row + 6;
                Rectangle(trash, top + 3, 9, 1, CodeMuted);
                Rectangle(trash + 3, top + 1, 4, 1, CodeMuted);
                Rectangle(trash + 1, top + 5, 1, 6, CodeMuted);
                Rectangle(trash + 7, top + 5, 1, 6, CodeMuted);
                Rectangle(trash + 2, top + 11, 5, 1, CodeMuted);
                if (!interactive) continue;
                AddNotebookHit(new Rect(divider + 1, row, rail - 26, rowHeight), TerminalPrefix + "select", "Переключиться на " + title, path: id);
                AddNotebookHit(new Rect(x + width - 25, row, 25, rowHeight), TerminalPrefix + "kill", "Завершить терминал " + title, path: id);
            }
        }

        private void DrawCodePicker(Data window, double w, double h)
        {
            string focus = window.S("focus"), mode = window.S("pickerMode");
            bool folderDialog = focus == "quick-open" && mode == "open-folders";
            string title = focus == "palette" ? "Палитра команд" : focus == "symbols" ? "Символы редактора" :
                folderDialog ? "Открыть папку" : mode == "recent-projects" ? "Недавние проекты" : mode == "open-editors" ? "Открытые вкладки" :
                mode == "terminal-list" ? "Открытые терминалы" : "Открыть файл";
            var entries = window.Items("entries").ToArray();
            double panel = Math.Min(595, w - 24), left = (w - panel) / 2, top = Math.Max(0, Math.Min(36, h - 113));
            int shown = Math.Min(entries.Length, Math.Min(8, Math.Max(1, (int)((h - 127) / 26))));
            int index = Math.Max(0, Math.Min(window.I("optionIndex"), entries.Length - 1));
            int first = Math.Max(0, index - shown + 1);
            double height = 86 + Math.Max(1, shown) * 26;
            if (folderDialog)
            {
                top = Math.Max(33, (h - height + 29) / 2);
                Rectangle(0, 29, w, h - 29, LivePalette.IsLight ? "#CCF8FBFF" : "#BB030810");
            }
            Rounded(left - 2, top + 3, panel + 4, height + 3, "#12141A", 8);
            Rounded(left, top, panel, height, "#292D33", 7);
            Text(title, left + 13, top + 5, 10, CodeMuted, panel - 26);
            Rounded(left + 7, top + 22, panel - 14, 28, CodeCanvas, 4);
            Rectangle(left + 9, top + 49, panel - 18, 1, CodeAccent);
            Field(window.S("input"), window, left + 14, top + 27, panel - 28, 13, CodeForeground, 0, true);
            if (window.S("input").Length == 0)
                Text(focus == "palette" ? "Введите название команды" : folderDialog ? "Имя папки или путь" : "Введите часть названия",
                    left + 17, top + 27, 13, CodeMuted, panel - 32);
            if (entries.Length == 0) Text("Совпадений нет", left + 15, top + 61, 13, CodeMuted, panel - 30);
            for (int i = first; i < Math.Min(first + shown, entries.Length); i++)
            {
                var entry = entries[i];
                double row = top + 58 + (i - first) * 26;
                if (i == index) Rounded(left + 5, row - 2, panel - 10, 25, "#284965", 4);
                string caption = entry.S("title"), path = entry.S("path"), kind = entry.S("kind");
                string icon = focus == "palette" ? "›" : kind == "folder" ? "▸" : kind.Contains("terminal") ? "›_" :
                    focus == "symbols" ? "ƒ" : "·";
                if (folderDialog) DrawChromeMark("folder", left + 13, row + 2, 15, CodeMuted);
                else Text(icon, left + 13, row + 1, 13, CodeAccent, 21);
                string detail = entry.S("detail");
                if (detail.Length == 0 && focus == "quick-open" && path.Contains("/") && path != caption) detail = path;
                Text(caption, left + 35, row + 1, 13, CodeForeground, (panel - 52) * (detail.Length > 0 ? .55 : 1));
                if (detail.Length > 0) Text(detail, left + panel * .57, row + 2, 11, CodeMuted, panel * .41);
                if (window.B("active"))
                {
                    var box = new Rect(left + 6, row - 2, panel - 12, 25);
                    AddNotebookHit(box, PickerPrefix + "select", "Выбрать " + caption, i);
                    AddNotebookHit(box, PickerPrefix + "choose", "Открыть " + caption, i, 2);
                }
            }
            string keys = folderDialog ? "↑ ↓  выбрать    Enter  открыть    Esc  отменить" : "↑ ↓  выбрать    Enter  подтвердить";
            if (!scene.B("examMode")) Text(keys, left + 13, top + height - 20, 11, CodeMuted, panel - 26);
        }

        private void DrawCodeWelcome(Data window, double w, double h)
        {
            double width = Math.Min(760, w - 42), left = (w - width) / 2;
            bool compact = h < 279;
            bool columns = width >= 415 || compact && width >= 350;
            double top = 29 + Math.Max(10, Math.Min(61, (h - 287) / 2));
            double sectionY = top + (compact ? 47 : 75), firstRow = sectionY + 23;
            double startWidth = columns ? Math.Min(294, width * .53) : width;
            double rowHeight = compact ? 28 : 42;
            const double gap = 6;
            Rectangle(0, h - 22, w, 22, CodeInset);
            Rectangle(0, h - 22, w, 1, CodeBorder);
            Icon("code", left, top + 2, compact ? 32 : 40);
            double headingX = left + (compact ? 45 : 54);
            Text("Visual Studio Code", headingX, top - 2, compact ? 22 : 26, CodeForeground, left + width - headingX);
            Text("Папка проекта не открыта", headingX + 1, top + (compact ? 25 : 32), 13, CodeMuted, left + width - headingX - 1);

            Text("Начало", left, sectionY, 14, CodeForeground, startWidth);
            string[] titles = { "Открыть папку", "Открыть недавнее" };
            string[] keys = { "Ctrl+K → Ctrl+O", "Ctrl+R" };
            for (int i = 0; i < titles.Length; i++)
            {
                double row = firstRow + i * (rowHeight + gap);
                Rounded(left, row, startWidth, rowHeight, CodeBorder, 7);
                Rounded(left + 1, row + 1, startWidth - 2, rowHeight - 2, CodeCanvas, 6);
                DrawChromeMark(i == 0 ? "folder" : "history", left + 9, row + (rowHeight - 15) / 2, 15, "#58A6FF", CodeCanvas);
                double keySize = startWidth < 235 ? 10 : 11;
                bool showKeys = !scene.B("examMode");
                double keysWidth = showKeys ? MeasureSceneText(keys[i], keySize) + 12 : 0;
                Text(titles[i], left + 31, row + (rowHeight - 17) / 2, startWidth < 235 ? 11 : 13,
                    CodeForeground, startWidth - keysWidth - 41);
                if (showKeys) Text(keys[i], left + startWidth - keysWidth + 3, row + (rowHeight - 15) / 2,
                    keySize, CodeMuted, keysWidth - 9);
            }
            double recentX = columns ? left + startWidth + 25 : left;
            double recentY = columns ? sectionY : firstRow + 2 * (rowHeight + gap) + 9;
            double recentWidth = left + width - recentX, rowTop = recentY + 23;
            double itemHeight = compact ? 29 : 37;
            int capacity = Math.Max(0, (int)((h - 25 - rowTop) / itemHeight));
            var recent = scene.D("circleProject").Items("recentProjects").ToArray();
            Text("Недавние проекты", recentX, recentY, 14, CodeForeground, recentWidth);
            if (recent.Length == 0 && capacity > 0)
                Text("Список пока пуст", recentX, rowTop + 5, 12, CodeMuted, recentWidth);
            for (int i = 0; i < Math.Min(recent.Length, Math.Min(5, capacity)); i++)
            {
                double row = rowTop + i * itemHeight;
                Rectangle(recentX, row + itemHeight - 1, recentWidth, 1, CodeBorder);
                DrawChromeMark("folder", recentX + 2, row + (itemHeight - 14) / 2, 14, CodeMuted, CodeCanvas);
                Text(recent[i].S("title"), recentX + 23, row + (compact ? 1 : 4), 12, "#58A6FF", recentWidth - 25);
                string path = recent[i].S("path");
                const string home = "/home/student";
                if (path.StartsWith(home + "/", StringComparison.Ordinal)) path = "~" + path.Substring(home.Length);
                Text(path, recentX + 23, row + (compact ? 14 : 19), compact ? 9 : 11, CodeMuted, recentWidth - 25);
            }
            string focus = window.S("focus");
            if (focus == "quick-open" || focus == "palette") DrawCodePicker(window, w, h);
        }

        private void DrawCodePaneTab(Data tab, double x, double y, double w, double h, bool focused)
        {
            string background = focused ? CodeActiveLine : CodeInset;
            Rectangle(x, y, w - 1, h, background);
            Rectangle(x, y + h - 1, w - 1, 1, CodeBorder);
            if (focused) Rectangle(x, y, w - 1, 2, "#58A6FF");
            string title = tab.S("title");
            DrawCodeFileIcon(title, x + 11, y + (h - 15) / 2);
            Text(title, x + 33, y + (h - 17) / 2, 12, focused ? CodeForeground : CodeMuted, w - 46);
        }
    }
}
