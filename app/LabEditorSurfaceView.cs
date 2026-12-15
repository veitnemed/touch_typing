using System;
using System.Windows.Media;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        private static readonly string[] EditorCloseChoices = { "Сохранить", "Не сохранять", "Отмена" };

        private void AddEditorSurfaceHit(Data window, Rect rect, string action, string label, int slot = -1)
        {
            if (EditorSurfaceCommand != null && window.B("active") && !scene.B("editorControlsLocked"))
                AddNotebookHit(rect, EditorPrefix + action, label, slot, path: window.S("id"));
        }

        private string EditorCloseDescription()
        {
            var active = scene.Items("windows").FirstOrDefault(w => w.B("active"));
            if (active == null) return "";
            var dialog = active.D("editorClose");
            return dialog.Exists ? ". Сохранить изменения в «" + dialog.S("title") + "»? Выбрано: " +
                EditorCloseChoices[Math.Max(0, Math.Min(EditorCloseChoices.Length - 1, dialog.I("selected")))] +
                ". Enter подтверждает, Esc отменяет." : "";
        }

        private void DrawEditorClosePrompt(Data window, double width, double height)
        {
            var dialog = window.D("editorClose");
            if (!dialog.Exists) return;
            const double panelHeight = 128;
            double panel = Math.Min(392, width - 18), left = (width - panel) / 2;
            double top = Math.Max(33, (height + 29 - panelHeight) / 2);
            Rectangle(0, 29, width, height - 29, "#AA101820");
            AddEditorSurfaceHit(window, new Rect(0, 29, width, height - 29), "block", "Сохранение изменений");
            Rounded(left, top, panel, panelHeight, CodeBorder, 8);
            Rounded(left + 1, top + 1, panel - 2, panelHeight - 2, CodeInset, 7);
            Text("Сохранить изменения?", left + 14, top + 10, 16, CodeForeground, panel - 28);
            Text(dialog.S("title"), left + 14, top + 36, 13, CodeMuted, panel - 28);
            const double gap = 6;
            double button = (panel - 40) / 3;
            for (int i = 0; i < EditorCloseChoices.Length; i++)
            {
                double bx = left + 14 + i * (button + gap);
                Rounded(bx, top + 63, button, 30, i == dialog.I("selected") ? CodeSelection : CodeCanvas, 5);
                Text(EditorCloseChoices[i], bx + 9, top + 69, 12, CodeForeground, button - 17);
                AddEditorSurfaceHit(window, new Rect(bx, top + 63, button, 30), "close-choice", EditorCloseChoices[i], i);
            }
            Text("← →   выбрать     Enter   подтвердить     Esc   отменить", left + 14, top + 103, 11, CodeMuted, panel - 28);
        }

        private void DrawEditorProjectSearch(Data window, double x, double width, double h)
        {
            bool focused = window.S("focus") == "project-search", active = window.B("active");
            string query = window.S(focused ? "input" : "projectSearchQuery");
            Rounded(x + 9, 64, width - 18, 26, focused && active ? CodeAccent : CodeBorder, 4);
            Rounded(x + 10, 65, width - 20, 24, CodeCanvas, 3);
            if (focused && active)
                Field(query, window, x + 15, 69, width - 30, 12, CodeForeground, 0, true, face: regular);
            if (query.Length == 0 || !focused || !active)
                Text(query.Length == 0 ? "Искать в файлах" : query, x + 15, 69, 12,
                    query.Length == 0 ? CodeMuted : CodeForeground, width - 30);
            AddEditorSurfaceHit(window, new Rect(x + 9, 64, width - 18, 26), "search", "Искать в файлах");
            var results = window.Items("searchResults").Select(item => item.Value()).ToArray();
            int selected = window.S("focus") == "project-results" ? window.I("optionIndex") : -1;
            Text(string.IsNullOrWhiteSpace(query) ? "Введите запрос" : "Совпадений: " + results.Length,
                x + 13, 100, 11, CodeMuted, width - 26);
            int visible = Math.Max(0, (int)((h - 139) / 36)), first = Math.Max(0, selected - visible + 1);
            for (int i = first; i < Math.Min(results.Length, first + visible); i++)
            {
                double row = 119 + (i - first) * 36;
                if (i == selected) Rounded(x + 5, row, width - 10, 34, CodeSelection, 4);
                string[] parts = results[i].Split(new[] { " · " }, 2, StringSplitOptions.None);
                Text(parts[0], x + 13, row + 3, 12, CodeForeground, width - 26);
                if (parts.Length > 1) Text(parts[1], x + 13, row + 18, 11, CodeMuted, width - 26, 1, true);
                AddEditorSurfaceHit(window, new Rect(x + 5, row, width - 10, 34), "search-result", results[i], i);
            }
        }

        public bool NativeEditorStatus { get; set; }

        private void DrawCode(Data window, double w, double h)
        {
            const double tabsTop = 29, tabsHeight = 35, breadcrumbY = 70, firstRowY = 92, rowPitch = 20;
            const double activityWidth = 48;
            Rectangle(0, tabsTop, w, h - tabsTop, CodeCanvas);
            if (window.S("url") == "welcome")
            {
                DrawCodeWelcome(window, w, h);
                return;
            }
            bool split = window.B("split");
            var other = window.D("otherTab");
            bool pairedFiles = split && window.B("comparisonSplit");
            string focus = window.S("focus");
            bool sidebar = window.B("sidebar", true);
            double x = sidebar ? activityWidth + Math.Min(226, Math.Max(116, w * .20)) : activityWidth;
            // The Live file lessons have a native status bar shared with the
            // standalone editor. Other desktop scenes still paint their own.
            bool nativeStatus = NativeEditorStatus && window.B("active");
            double sideHeight = nativeStatus ? h + 21 : h;
            DrawCodeActivity(window, activityWidth, sideHeight);
            if (sidebar) DrawCodeSidebar(window, activityWidth, x - activityWidth, sideHeight);
            double fullWidth = w;
            if (window.B("secondarySidebar") && (!pairedFiles || w >= 1050))
            {
                double panelWidth = Math.Min(238, w * .22);
                w -= panelWidth;
                Rectangle(w, tabsTop, panelWidth, h - tabsTop - 21, CodeInset);
                Rectangle(w, tabsTop, 1, h - tabsTop - 21, CodeBorder);
                Text("Дополнительная боковая панель", w + 12, tabsTop + 10, 12, CodeForeground, panelWidth - 22, 2);
            }
            if ((window.S("focus") == "changes" || window.S("focus") == "scm-message" || window.S("focus") == "scm-menu") && DrawCodeWorkingDiff(window.D("sourceControl"), x, w - x, h))
            {
                Rectangle(0, h - 21, fullWidth, 21, CodeInset);
                Text("Git · main", 11, h - 18, 11, CodeMuted, 94);
                return;
            }

            var tabs = window.Items("tabs").ToArray();
            int active = Math.Min(Math.Max(0, window.I("activeTab")), Math.Max(0, tabs.Length - 1));
            string relative = CodeRelativePath(window);
            string file = relative.Split('/').Last();
            Rectangle(x, tabsTop, w - x, tabsHeight, CodeInset);
            Rectangle(x, tabsTop + tabsHeight - 1, w - x, 1, CodeBorder);
            double editorWidth = split ? (w - x) / 2 : w - x;
            double primary = x + (split && window.I("group") == 1 ? editorWidth : 0);
            double secondary = primary == x ? x + editorWidth : x;
            bool bodyFocused = window.B("active") && focus == "body";
            if (pairedFiles)
            {
                DrawCodePaneTab(tabs.ElementAtOrDefault(active) ?? window, primary, tabsTop, editorWidth, tabsHeight, bodyFocused);
                DrawCodePaneTab(other, secondary, tabsTop, editorWidth, tabsHeight, false);
            }
            else
            {
                var widths = tabs.Select(tab => Math.Max(88, Math.Ceiling(MeasureSceneText(tab.S("title", file), 13)) + 54)).ToArray();
                double space = w - x, budget = space;
                int firstTab = 0, endTab = tabs.Length;
                if (widths.Sum() > space && tabs.Length > 1)
                {
                    budget = Math.Max(1, space - 36);
                    firstTab = active; endTab = active + 1;
                    double left = budget - widths[active];
                    while (firstTab > 0 && widths[firstTab - 1] <= left)
                        left -= widths[--firstTab];
                    while (endTab < tabs.Length && widths[endTab] <= left)
                        left -= widths[endTab++];
                }
                double tabX = x + (firstTab > 0 ? 18 : 0);
                if (firstTab > 0)
                {
                    Text("‹", x + 6, tabsTop + 6, 15, CodeMuted, 9);
                    AddEditorSurfaceHit(window, new Rect(x, tabsTop, 18, tabsHeight), "tab", "Предыдущая открытая вкладка", firstTab - 1);
                }
                if (endTab < tabs.Length)
                {
                    Text("›", w - 16, tabsTop + 6, 15, CodeMuted, 10);
                    AddEditorSurfaceHit(window, new Rect(w - 18, tabsTop, 18, tabsHeight), "tab", "Следующая открытая вкладка", endTab);
                }
                for (int i = firstTab; i < endTab; i++)
                {
                    Data tab = tabs[i];
                    string title = tab.S("title", file);
                    double tabWidth = Math.Min(budget, widths[i]);
                    bool selected = i == active;
                    Rectangle(tabX, tabsTop, tabWidth, tabsHeight - (selected ? 0 : 1), selected ? CodeCanvas : CodeInset);
                    Rectangle(tabX + tabWidth - 1, tabsTop, 1, tabsHeight, CodeBorder);
                    if (selected) Rectangle(tabX, tabsTop, tabWidth - 1, 2, CodeAccent);
                    DrawCodeFileIcon(title, tabX + 11, tabsTop + 9);
                    Text(title, tabX + 31, tabsTop + 8, 13, selected ? CodeForeground : CodeMuted, tabWidth - 50);
                    double closeArea = tabs.Length > 1 && tabWidth > 67 ? 24 : 0;
                    if ((closeArea > 0 || tab.B("modified")) && tabWidth > 67)
                        Text(tab.B("modified") ? "●" : "×", tabX + tabWidth - 19, tabsTop + 7, 13, CodeMuted, 14);
                    AddEditorSurfaceHit(window, new Rect(tabX, tabsTop, tabWidth - closeArea, tabsHeight), "tab", title, i);
                    if (closeArea > 0)
                        AddEditorSurfaceHit(window, new Rect(tabX + tabWidth - closeArea, tabsTop, closeArea, tabsHeight), "close", "Закрыть «" + title + "»", i);
                    tabX += tabWidth;
                }
            }
            string path = string.Join("  ›  ", relative.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries));
            Text(path, primary + 16, breadcrumbY - 3, 12, CodeMuted, editorWidth - 24);

            string code = window.S("body");
            if (window.S("focus") == "editor" && window.S("input").Length > 0) code = window.S("input");
            int caret = Math.Max(0, Math.Min(window.I("bodyCursor"), code.Length));
            int anchor = Math.Max(0, Math.Min(window.I("bodyAnchor"), code.Length));
            int caretLine = code.Substring(0, caret).Count(c => c == '\n');
            int caretColumn = caret - (caret == 0 ? -1 : code.LastIndexOf('\n', caret - 1));
            bool maximizedPanel = window.B("panel") && window.B("panelMaximized");
            double bottom = maximizedPanel ? tabsTop : window.B("panel") ? Math.Max(155, h * .55) : h - (nativeStatus ? 0 : 22);
            int visible = maximizedPanel ? 0 : Math.Max(1, (int)((bottom - firstRowY) / rowPitch));
            if (window.D("notebook").Exists && !maximizedPanel)
                DrawNotebookPage(window, window.D("notebook"), window.S("url"), primary, firstRowY - 7, editorWidth, bottom - firstRowY + 7, true);
            else DrawCodeSourceRows(window, code, primary, firstRowY, editorWidth, visible, bodyFocused, caret, anchor);
            if (window.B("panel"))
            {
                double terminalY = bottom;
                Rectangle(x, terminalY, w - x, h - terminalY - (nativeStatus ? 0 : 21), CodeInset);
                Rectangle(x, terminalY, w - x, 1, CodeBorder);
                if (scene.B("diagnosticWorkspace") && window.S("focus") != "terminal")
                {
                    Text(scene.B("examMode") ? "ПРОБЛЕМЫ" : "ПРОБЛЕМЫ · F8", x + 15, terminalY + 8, 10, "#F3CC73");
                    if (window.S("focus") != "code-quick-fix")
                        Text(window.Items("entries").Where(item => item.S("kind") == "problem")
                            .Select(item => item.S("title")).FirstOrDefault() ?? "Нет диагностик",
                            x + 15, terminalY + 30, 12, "#D1DCEB", w - x - 30);
                }
                else
                {
                    DrawCodeTerminal(window, x, terminalY, w - x, h - terminalY - (nativeStatus ? 0 : 21));
                }
            }
            if (split && !maximizedPanel)
            {
                double ruleTop = pairedFiles ? tabsTop : 60;
                if (pairedFiles && !other.D("notebook").Exists)
                {
                    var segments = other.S("url").Split('/');
                    Text(string.Join("  ›  ", segments.Skip(Math.Max(0, segments.Length - 2))),
                        secondary + 16, breadcrumbY - 3, 12, CodeMuted, editorWidth - 24);
                    DrawCodeSourceRows(other, other.S("body"), secondary, firstRowY, editorWidth, visible, false);
                }
                else
                {
                    Text(other.S("title"), secondary + 14, 73, 11, "#BFD0DF", editorWidth - 28);
                    if (other.D("notebook").Exists) DrawNotebookPage(window, other.D("notebook"), other.S("url"), secondary, 94, editorWidth, bottom - 94, false);
                    else Text(other.S("body"), secondary + 18, 94, 12, "#C7D9E7", editorWidth - 32, visible, true);
                }
                Rectangle(x + editorWidth, ruleTop, 1, Math.Max(1, bottom - ruleTop), "#414854");
            }
            if (!nativeStatus) DrawCodeStatus(window, fullWidth, h, caretLine + 1, caretColumn, file);
            string terminalNotice = window.S("terminalNotice");
            if (terminalNotice.Length > 0 && (focus == "terminal" || focus == "body"))
            {
                double size = Math.Min(w - x - 26, Math.Ceiling(MeasureSceneText(terminalNotice, 12)) + 24);
                Rounded(w - size - 9, h - 61, size, 29, "#314044", 5);
                Text(terminalNotice, w - size + 2, h - 55, 12, CodeForeground, size - 18);
            }
            if (focus == "palette" || focus == "quick-open" || focus == "symbols")
                DrawCodePicker(window, w, h);
            else if (focus == "code-quick-fix")
            {
                var options = window.Items("entries").Select(item => item.S("title")).ToArray();
                double pw = Math.Min(500, w - 24), px = (w - pw) / 2, py = 66;
                Rounded(px, py, pw, 110, "#292B30", 7);
                Text("Быстрые исправления", px + 12, py + 8, 14, "#EEF1F8", pw - 24);
                for (int i = 0; i < options.Length; i++)
                {
                    double row = py + 32 + i * 23;
                    if (i == window.I("optionIndex")) Rounded(px + 5, row - 2, pw - 10, 22, "#234D72", 4);
                    Text(options[i], px + 12, row, 12, "#EEF1F8", pw - 24);
                }
                if (!scene.B("examMode"))
                    Text("↑↓ — выбрать   Enter — применить   Esc — закрыть", px + 12, py + 84, 10, "#B4BFCD", pw - 24);
            }
            else if (focus == "symbol-references" || focus == "symbol-rename")
            {
                bool references = focus == "symbol-references";
                var choices = references ? window.Items("entries").Select(item => item.S("title")).ToArray() : new string[0];
                int index = Math.Min(Math.Max(0, window.I("optionIndex")), Math.Max(0, choices.Length - 1));
                int shown = Math.Min(6, Math.Min(choices.Length, Math.Max(1, (int)((h - 135) / 25))));
                int start = Math.Max(0, index - shown + 1);
                double pw = Math.Min(650, w - 25), px = (w - pw) / 2, py = 66;
                Rounded(px - 1, py + 2, pw + 2, 80 + shown * 25, "#121419", 8);
                Rounded(px, py, pw, 80 + shown * 25, "#292B30", 8);
                Text(references ? "Использования · " + choices.Length : "Переименовать символ",
                    px + 13, py + 8, 14, "#EEF1F8", pw - 26);
                if (references)
                {
                    if (choices.Length == 0) Text("Использования не найдены", px + 13, py + 34, 12, "#B4BFCD", pw - 26);
                    for (int i = start; i < Math.Min(start + shown, choices.Length); i++)
                    {
                        double row = py + 35 + (i - start) * 25;
                        if (i == index) Rounded(px + 6, row - 2, pw - 12, 23, "#234D72", 4);
                        Text(choices[i], px + 13, row, 13, "#EEF1F8", pw - 26);
                    }
                }
                else
                {
                    Rounded(px + 7, py + 29, pw - 14, 24, "#1A1D23", 4);
                    Field(window.S("input"), window, px + 13, py + 32, pw - 26, 14, "#EEF1F8", 0, true);
                }
                if (!scene.B("examMode")) Text(references ? "↑↓ — выбрать   Enter — открыть   Esc — закрыть" : "Enter — переименовать   Esc — отменить",
                    px + 13, py + 57 + shown * 25, 11, "#B4BFCD", pw - 26);
            }
            else if (new[] { "clone-url", "goto-line", "find", "replace-find", "replace-with" }.Contains(focus))
            {
                string title = focus == "clone-url" ? "Git: Clone · введите HTTPS-ссылку (учебная копия)" :
                    focus == "replace-find" ? "Найти для замены" : focus == "replace-with" ? "Заменить на" :
                    focus == "goto-line" ? "Перейти к строке" : "Поиск";
                if (focus == "find" && !string.IsNullOrEmpty(window.S("input")) &&
                    (window.S("status").StartsWith("Совпадение ", StringComparison.Ordinal) ||
                     window.S("status") == "Совпадений нет"))
                    title += " · " + window.S("status");
                string[] options = window.Items("entries").Select(item => item.S("title")).ToArray();
                int index = window.I("optionIndex"), shown = Math.Min(options.Length, Math.Min(6, Math.Max(1, (int)((h - 115) / 25))));
                int start = Math.Max(0, index - shown + 1);
                double pw = Math.Min(570, w - 105), px = (w - pw) / 2;
                Rounded(px, 38, pw, 60 + shown * 25, "#292B30", 6);
                Text(title, px + 13, 45, 10, "#C0C4CD", pw - 26);
                Field(window.S("input"), window, px + 13, 64, pw - 26, 14, "#FFFFFF", 0, true);
                for (int i = start; i < Math.Min(start + shown, options.Length); i++)
                {
                    double row = 94 + (i - start) * 25;
                    if (i == index) Rounded(px + 5, row - 3, pw - 10, 24, "#234D72", 3);
                    Text(options[i], px + 15, row, 13, "#EEEEF3", pw - 30);
                }
            }
        }
    }
}
