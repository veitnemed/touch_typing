using System;
using System.Linq;
using System.Windows;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        private const string FieldPagePrefix = "field-page:";
        internal event Action<string, int> FieldPageCommand;

        private bool OnFieldPageHotspot(NotebookHit hit)
        {
            if (!hit.Action.StartsWith(FieldPagePrefix, StringComparison.Ordinal) || FieldPageCommand == null) return false;
            FieldPageCommand(hit.Action.Substring(FieldPagePrefix.Length), hit.Cell);
            return true;
        }

        private static string FieldWebSelectionText(Data page, Data web, Data match)
        {
            string node = match.S("node"), value = "";
            if (node == "brand" || node == "title" || node == "intro") value = web.S(node);
            else if (node.StartsWith("c", StringComparison.Ordinal))
            {
                int index;
                if (Int32.TryParse(node.Substring(1), out index))
                    value = page.Items("columns").Skip(Math.Max(0, index)).Select(item => item.Value()).FirstOrDefault() ?? "";
            }
            else if (node.StartsWith("l", StringComparison.Ordinal))
            {
                int index;
                if (Int32.TryParse(node.Substring(1), out index))
                {
                    var link = web.Items("links").FirstOrDefault(item => item.I("index", -1) == index);
                    if (link != null) value = link.S("label");
                }
            }
            else if (node.StartsWith("i", StringComparison.Ordinal))
            {
                int dot = node.IndexOf('.'), index;
                if (dot > 1 && Int32.TryParse(node.Substring(1, dot-1), out index))
                {
                    var item = web.Items("items").FirstOrDefault(candidate => candidate.I("index", -1) == index);
                    if (item != null) value = item.S(node.Substring(dot+1));
                }
            }
            int start = Math.Max(0, Math.Min(value.Length, match.I("start")));
            int length = Math.Max(0, Math.Min(value.Length-start, match.I("length")));
            return value.Substring(start, length);
        }

        private void UpdateFieldAccessibility()
        {
            var active = scene.Items("windows").FirstOrDefault(w => w.B("active"));
            if (active == null) return;
            if (active.S("app") == "chrome" && active.S("url") == "chrome://history")
            {
                System.Windows.Automation.AutomationProperties.SetHelpText(this, ChromeHistoryAccessible(active));
                return;
            }
            var page = active.D("fieldPage");
            string summary = active.S("title") + ". " + page.S("heading");
            var dossier = page.D("dossier");
            if (page.S("role") == "review" && page.S("kind") == "chrome" && dossier.Exists)
            {
                summary = active.S("title");
                summary += ". Документ: " + dossier.S("brand") + ". " + dossier.S("issue") + ". " + dossier.S("title") + ". " + dossier.S("note");
                foreach (var item in dossier.Items("items"))
                {
                    string state = item.S("state");
                    string status = state == "ready" ? "место для вставки" : state == "pending" ? "подготовлено" : state == "saved" ? "принято" : "пусто";
                    summary += ". " + item.S("label") + ": " + status;
                    if (!String.IsNullOrEmpty(item.S("primary"))) summary += ": " + item.S("primary");
                    if (!String.IsNullOrEmpty(item.S("detail"))) summary += " · " + item.S("detail");
                    if (item.B("focused") && state != "empty") summary += " (текущий элемент)";
                }
                if (!String.IsNullOrWhiteSpace(dossier.S("action"))) summary += ". Действие: " + dossier.S("action");
                if (dossier.B("done")) summary += ". Документ завершён";
                System.Windows.Automation.AutomationProperties.SetHelpText(this, summary);
                return;
            }
            var crumbs = page.Items("breadcrumbs").Select(c => c.S("label")).Where(label => label.Length > 0).ToArray();
            if (crumbs.Length > 0) summary += ". Путь: " + String.Join(" / ", crumbs);
            int cursor = page.I("cursor", -1), anchor = page.I("anchor", -1); var rows = page.Items("rows").ToArray();
            var entries = active.Items("entries").ToArray();
            if (active.S("app") == "files")
            {
                int fileWindows = scene.Items("windows").Count(w => w.S("app") == "files" && w.S("state") != "closed");
                int fileTabs = Math.Max(1, active.Items("tabs").Count());
                summary += ". Окон файлового менеджера: " + fileWindows + "; вкладок в текущем окне: " + fileTabs;
                string fileFocus = active.S("focus");
                if (fileFocus == "file-search" || fileFocus == "file-results")
                    summary += ". Поиск в папке: " + active.S("folder") + "; запрос: " + active.S(fileFocus == "file-search" ? "input" : "query") +
                        (fileFocus == "file-search" ? "; фокус в поиске" : "; фокус в результатах");
                else if (fileFocus == "file-address") summary += ". Фокус в адресной строке";
                else if (fileFocus == "body") summary += ". Фокус в списке файлов";
            }
            if (active.S("app") == "files" && page.D("selected").Exists) {
                var selected = page.Items("selected").Select(item => item.Integer(-1)).Where(i => i >= 0 && i < entries.Length).Distinct().OrderBy(i => i).ToArray();
                summary += ". Выделено объектов: " + selected.Length;
                if (selected.Length > 0) summary += ": " + String.Join("; ", selected.Select(i => entries[i].S("title")).ToArray());
                if (cursor >= 0 && cursor < entries.Length) summary += ". Курсор: " + entries[cursor].S("title");
            }
            else if (active.S("app") == "files" && cursor >= 0 && cursor < entries.Length) {
                summary += ". Выбрано: " + entries[cursor].S("title");
                if (anchor >= 0 && anchor != cursor) { int first = Math.Max(0, Math.Min(anchor, cursor)), last = Math.Min(entries.Length - 1, Math.Max(anchor, cursor)); summary += ". Выделено объектов: " + (last - first + 1) + ": " + String.Join("; ", entries.Skip(first).Take(last - first + 1).Select(item => item.S("title")).ToArray()); }
            }
            else if (cursor >= 0 && cursor < rows.Length) {
                summary += ". Выбрано: " + String.Join(" · ", rows[cursor].Items().Select(x => x.Value()).ToArray());
                if (anchor >= 0 && anchor != cursor) { int first = Math.Max(0, Math.Min(anchor, cursor)), last = Math.Min(rows.Length - 1, Math.Max(anchor, cursor)); summary += ". Выделено строк: " + (last - first + 1) + ": " + String.Join("; ", rows.Skip(first).Take(last - first + 1).Select(row => String.Join(" · ", row.Items().Select(x => x.Value()).ToArray())).ToArray()); }
            }
            if (active.S("app") == "code" && active.S("focus") == "body" && !active.D("notebook").Exists)
            {
                string text = active.S("body");
                int anchorOffset = Math.Max(0, Math.Min(text.Length, active.I("bodyAnchor")));
                int cursorOffset = Math.Max(0, Math.Min(text.Length, active.I("bodyCursor")));
                int begin = Math.Min(anchorOffset, cursorOffset), length = Math.Abs(anchorOffset - cursorOffset);
                summary += ". Каретка: " + cursorOffset + "; начало выделения: " + anchorOffset;
                var issue = page.D("activeIssue");
                if (issue.Exists) summary += ". Ошибка " + issue.I("number") + " из " + issue.I("total") + ": " + issue.S("file") + ". " + issue.S("message");
                if (length > 0) summary += ". Выделенный текст: " + text.Substring(begin, Math.Min(length, 160)).Replace("\r", "").Replace("\n", " ↵ ");
            }
            var confirmation = page.D("confirmation");
            if (confirmation.Exists) summary += ". " + (confirmation.S("kind") == "bookmark" ? "Новая закладка: " : "Переместить в корзину: ") + confirmation.S("name") + ". " + confirmation.S("detail") + (confirmation.B("cancel") ? ". Выбрана отмена" : ". Выбрано подтверждение");
            if (active.S("app") == "code" && fieldEditorSwitcher.Exists) { var names = fieldEditorSwitcher.Items().Select(item => item.Value()).ToArray(); if (fieldEditorPreview >= 0 && fieldEditorPreview < names.Length) summary += ". Открытые редакторы. Выбран: " + names[fieldEditorPreview]; }
            if (page.S("field").Length > 0) summary += ". " + page.S("field") + ": " + page.S("input") + ". Каретка " + page.I("caret") + ", начало выделения " + page.I("inputAnchor", -1);
            var mail = page.D("mail"); if (mail.Exists)
            {
                var mailLines = mail.Items("lines").Select(x => x.Value()).ToArray(); var mailFiles = mail.Items("attachments").Select(x => x.Value()).ToArray();
                summary += ". Кому: " + mail.S("to") + " · " + mail.S("role") + " " + mail.S("address") + ". Тема: " + mail.S("subject") + ". Контекст: " + mail.S("context") + ". " + String.Join("; ", mailLines) + ". Вложения: " + String.Join("; ", mailFiles);
                int pendingLine = mail.I("pendingLine", -1), pendingFile = mail.I("pendingFile", -1), editLine = mail.I("editLine", -1);
                if (pendingLine >= 0 && pendingLine < mailLines.Length) summary += ". Ожидает добавления: " + String.Join("; ", mailLines.Skip(pendingLine));
                if (pendingFile >= 0 && pendingFile < mailFiles.Length) summary += ". Ожидают добавления: " + String.Join("; ", mailFiles.Skip(pendingFile));
                if (editLine >= 0 && editLine < mailLines.Length) summary += ". Редактируется строка " + editLine + "; anchor=" + mail.I("start") + "; caret=" + mail.I("end");
                if (mail.B("sent")) summary += ". Отправлено";
            }
            var menu = page.D("fileMenu"); if (menu.Exists) { var options = menu.Items("rows").ToArray(); int index = menu.I("index", -1); summary += ". Меню " + menu.S("kind"); if (index >= 0 && index < options.Length) summary += ". " + options[index].S("label") + (options[index].B("checked") ? ", выбрано" : "") + (options[index].B("enabled", true) ? "" : ", недоступно") + ". " + options[index].S("shortcut"); }
            var web = page.D("web");
            if (web.Exists)
            {
                var match = web.D("match");
                summary += ". " + web.S("brand") + ". " + web.S("title");
                if (active.S("focus") == "find") summary += ". Совпадение " + web.I("current") + " из " + web.I("count") +
                    (match.Exists ? "; узел " + match.S("node") : "");
                else if (web.B("selection") && match.Exists)
                {
                    string selectedText = FieldWebSelectionText(page, web, match);
                    if (selectedText.Length > 0) summary += ". Выделенный текст: " + selectedText;
                }
                int link = web.I("link", -1);
                var links = web.Items("links").ToArray();
                if (link >= 0 && link < links.Length) summary += ". Ссылка в фокусе: " + links[link].S("label");
            }
            if (active.S("app") == "chrome") summary += page.B("bookmarked") ? ". В закладках" : ". Не в закладках";
            var notebook = active.D("notebook");
            if (notebook.Exists) { var cells = notebook.Items("cells").ToArray(); int selected = notebook.I("selected", -1); if (selected >= 0 && selected < cells.Length) summary += ". Ячейка " + (selected + 1) + " из " + cells.Length +
                    "; focus=" + notebook.S("focus") + "; editing=" + notebook.B("editing") + "; caret=" + notebook.I("caret") +
                    "; anchor=" + notebook.I("anchor") + "; selectionStart=" + notebook.I("selectionStart") + "; selectionEnd=" + notebook.I("selectionEnd") +
                    "; target=" + notebook.I("targetCell", -1) + "; source=" + cells[selected].S("source") + "; output=" + cells[selected].S("output") + "; " + cells[selected].S("traceback"); }
            if (active.S("app") == "terminal") summary += ". " + String.Join(" ", scene.D("terminal").Items("output").Select(x => x.Value()).ToArray()) + ". " + scene.S("terminalInput");
            System.Windows.Automation.AutomationProperties.SetHelpText(this, summary);
        }

        // Chrome provides the application chrome; fieldPage supplies only the
        // current site's data. Each role keeps its own content hierarchy.
        private void DrawFieldPage(Data window, double width, double top, double bottom)
        {
            var page = window.D("fieldPage");
            if (page.D("web").Exists)
            {
                DrawFieldWeb(window, page, width, top, bottom);
                return;
            }
            if (page.S("role") == "review" && page.S("kind") == "chrome" && page.D("dossier").Exists)
            {
                DrawFieldDossier(window, page, page.D("dossier"), width, top, bottom);
                return;
            }
            var columns = page.Items("columns").Select(x => x.Value()).ToArray();
            var rows = page.Items("rows").Select(row => row.Items().Select(x => x.Value()).ToArray()).ToArray();
            string role = page.S("role", page.B("detail") ? "detail" : "list");
            double pad = Math.Max(20, Math.Min(44, width * .045));
            double contentWidth = Math.Min(960, Math.Max(1, width - pad * 2));
            double left = Math.Max(pad, (width - contentWidth) / 2), right = left + contentWidth;
            Rectangle(0, top, width, Math.Max(0, bottom - top), "#FFFFFF");
            context.PushClip(new System.Windows.Media.RectangleGeometry(new Rect(0, top, Math.Max(0, width), Math.Max(0, bottom - top))));
            double y = top + 20;
            string heading = page.S("heading"), title = page.S("title");
            if (role == "mail") DrawFieldMail(window, page, width, top, bottom);
            else if (role == "review") DrawFieldReview(window, page, rows, left, top, right, bottom);
            else if (role == "detail")
            {
                DrawFieldPageAction(window, "back", "‹  Назад", left, y, 92, 30, false); y += 42;
                if (title.Length > 0) { Text(title, left, y, 13, "#6E7F90", contentWidth); y += 24; }
                Text(heading, left, y, 23, "#202B3A", contentWidth, 2); y += 42;
                Rectangle(left, y - 5, contentWidth, 1, "#E6EAF0");
                if (rows.Length > 0)
                {
                    for (int c = 0; c < rows[0].Length && y < bottom - 20; c++)
                    {
                        string value = rows[0][c];
                        if (value.Length > 0 && heading.EndsWith(" · " + value, StringComparison.Ordinal)) continue;
                        if (c < columns.Length) Text(columns[c], left, y + 6, 12, "#788798", contentWidth);
                        var measured = SceneText(value, 16, "#26364A", false); measured.MaxTextWidth = Math.Max(1, contentWidth);
                        Text(value, left, y + 24, 16, "#26364A", contentWidth, 20);
                        y += Math.Max(58, measured.Height + 36);
                    }
                }
            }
            else
            {
                if (title.Length > 0 && title != heading) { Text(title, left, y, 13, "#6E7F90", contentWidth); y += 24; }
                Text(heading, left, y, 23, "#202B3A", contentWidth, 2); y += 44;
                Rectangle(left, y - 4, contentWidth, 1, "#E6EAF0");
                DrawFieldRows(window, page, columns, rows, role, left, y, right, bottom);
            }
            context.Pop();
        }
        private void DrawFieldRows(Data window, Data page, string[] columns, string[][] rows, string role,
            double left, double top, double right, double bottom)
        {
            double width = right - left;
            int cursor = page.I("cursor", -1), anchor = page.I("anchor", -1);
            bool list = role == "list";
            int main = list && columns.Length > 1 && columns[0].IndexOf("код", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0;
            int secondary = list && main == 1 ? 2 : 1;
            double stateWidth = Math.Min(list ? 160 : 145, width * .25);
            double textWidth = Math.Max(1, width - stateWidth - 34);
            var heights = rows.Select(row => {
                string primary = list ? (main < row.Length ? row[main] : "") : (row.Length > 0 ? row[0] : "");
                string secondaryText = list ? (secondary < row.Length ? row[secondary] : "") : (row.Length > 1 && row[1] != "—" ? row[1] : "");
                var primaryMeasure = SceneText(primary, list ? 15 : 14, "#24364A", false); primaryMeasure.MaxTextWidth = textWidth;
                var secondaryMeasure = SceneText(secondaryText, list ? 14 : 13, "#65798C", false); secondaryMeasure.MaxTextWidth = Math.Max(1, list ? stateWidth - 12 : textWidth);
                double body = primaryMeasure.Height + (list ? (main == 1 && row.Length > 0 && row[0].Length > 0 ? 17 : 0) : (secondaryText.Length > 0 ? secondaryMeasure.Height + 4 : 0));
                return Math.Max(list ? 52 : 56, Math.Max(body + 16, list ? secondaryMeasure.Height + 18 : 0));
            }).ToArray();
            int first = cursor < 0 || rows.Length == 0 ? 0 : Math.Max(0, Math.Min(rows.Length - 1, cursor));
            double used = rows.Length == 0 ? 0 : heights[first], usable = Math.Max(0, bottom - top - 8);
            while (first > 0 && used + heights[first - 1] <= usable) used += heights[--first];
            double y = top;
            for (int i = first; i < rows.Length && y < bottom - 8; i++)
            {
                double pitch = heights[i]; var row = rows[i];
                bool selected = cursor >= 0 && (anchor < 0 ? i == cursor : i >= Math.Min(cursor, anchor) && i <= Math.Max(cursor, anchor));
                if (selected) { Rounded(left, y, width, pitch - 2, "#E7F1FF", 4); Rectangle(left, y + 2, 3, pitch - 6, "#5A8FC5"); }
                else Rectangle(left, y + pitch - 2, width, 1, "#E9EDF1");
                if (list)
                {
                    string primary = main < row.Length ? row[main] : "";
                    string extra = secondary < row.Length ? row[secondary] : "";
                    string code = main == 1 && row.Length > 0 ? row[0] : "";
                    var measured = SceneText(primary, 15, "#24364A", false); measured.MaxTextWidth = textWidth;
                    Text(primary, left + 14, y + 6, 15, "#24364A", textWidth, 20);
                    if (code.Length > 0) Text(code, left + 14, y + 8 + measured.Height, 12, "#7A8998", textWidth, 4);
                    if (extra.Length > 0) Text(extra, right - stateWidth, y + 10, 14, "#425C75", Math.Max(1, stateWidth - 12), 20);
                }
                else
                {
                    string name = row.Length > 0 ? row[0] : "", value = row.Length > 1 ? row[1] : "", status = row.Length > 2 ? row[2] : "";
                    var measured = SceneText(name, 14, "#24364A", false); measured.MaxTextWidth = textWidth;
                    Text(name, left + 14, y + 6, 14, "#24364A", textWidth, 20);
                    if (value.Length > 0 && value != "—") Text(value, left + 14, y + 10 + measured.Height, 13, "#65798C", textWidth, 20);
                    if (status.Length > 0) Text(status, right - stateWidth, y + 12, 12, "#718296", Math.Max(1, stateWidth - 12), 20);
                }
                if (window.B("active") && FieldPageCommand != null)
                {
                    var bounds = new Rect(left, y, width, Math.Max(0, Math.Min(pitch - 2, bottom - y)));
                    string name = row.Length > main ? row[main] : "строку";
                    AddNotebookHit(bounds, FieldPagePrefix + "select", "Выбрать " + name, i);
                    AddNotebookHit(bounds, FieldPagePrefix + "open", "Открыть " + name, i, 2);
                }
                y += pitch;
            }
        }
    }
}
