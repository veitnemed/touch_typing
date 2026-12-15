using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        // Primer GitHub Dark Default: primer/github-vscode-theme, src/theme.js.
        private const string CodeCanvas = "#0D1117", CodeInset = "#010409", CodeBorder = "#30363D";
        private const string CodeForeground = "#E6EDF3", CodeMuted = "#7D8590", CodeAccent = "#F78166";
        private const string CodeGutter = "#87919D", CodeExplorerSelection = "#666E7681";
        private const string CodeActiveLine = "#1A6E7681", CodeCaret = "#2F81F7";
        // No Primer override: inherited VS Code dark selection and its half-alpha inactive state.
        private const string CodeSelection = "#264F78", CodeInactiveSelection = "#80264F78";
        private const double CodeFontSize = 14;
        private static readonly Geometry[] CodeActivityIcons = {
            Geometry.Parse("M7,3 H15 L19,7 V20 H7 Z M15,3 V7 H19 M4,6 H2 V23 H15 V20"),
            Geometry.Parse("M16,10 A6,6 0 1 1 4,10 A6,6 0 1 1 16,10 M14.3,14.3 L20,20"),
            Geometry.Parse("M6,8 V16 M17,9 V11 L14,14 H6 M9,5 A3,3 0 1 1 3,5 A3,3 0 1 1 9,5 " +
                "M9,19 A3,3 0 1 1 3,19 A3,3 0 1 1 9,19 M20,6 A3,3 0 1 1 14,6 A3,3 0 1 1 20,6"),
            Geometry.Parse("M2,4 H22 V20 H2 Z M6,9 L9,12 L6,15 M12,16 H17"),
            Geometry.Parse("M3,3 H10 V10 H3 Z M3,13 H10 V20 H3 Z M13,13 H20 V20 H13 Z M14,3 L20,2 L21,8 L15,9 Z"),
            Geometry.Parse("M3,4 H21 M3,10 H21 M3,16 H21 M7,20 H17"),
            Geometry.Parse("M6,3 L21,12 L6,21 Z")
        };

        internal static IEnumerable<Geometry> ExpressActivities
        {
            get
            {
                // The short exercises offer Run in place of the integrated terminal.
                foreach (int index in new[] { 0, 1, 2, 6, 4 }) yield return CodeActivityIcons[index];
            }
        }

        private static string CodeRelativePath(Data window)
        {
            string relative = window.S("projectRelative").Trim('/');
            if (relative.Length > 0) return relative;
            string url = window.S("url").Replace('\\', '/').Trim('/');
            return url.Split('/').Last();
        }

        private static string CodeProjectName(Data window)
        {
            string project = window.S("projectName");
            return project.Length > 0 ? project : "EXPLORER";
        }

        private void DrawCodeTitle(Data window, double width)
        {
            Rectangle(0, 0, width, 29, CodeCanvas);
            Rectangle(0, 28, width, 1, CodeBorder);
            Icon("code", 8, 6, 16);
            if (width >= 790)
                Text("File   Edit   Selection   View   Go   Run   Terminal   Help", 34, 6, 12, CodeForeground, 375);
            double fieldWidth = Math.Min(380, width < 790 ? width * .5 : width * .36);
            double fieldX = (width - fieldWidth) / 2 + (width >= 790 ? 65 : 0);
            Rounded(fieldX, 4, fieldWidth, 21, CodeActiveLine, 5);
            string title = window.S("url") == "welcome" ? "Visual Studio Code" : CodeProjectName(window);
            if (title == "EXPLORER") title = "Visual Studio Code";
            Text("⌕   " + title, fieldX + 10, 6, 12, CodeMuted, fieldWidth - 18);
            if (window.S("url") != "welcome")
                AddEditorSurfaceHit(window, new Rect(fieldX, 4, fieldWidth, 21), "file-search", "Быстрый поиск файла · Ctrl+P");
            Text("−       □       ×", width - 98, 5, 13, CodeMuted, 96);
        }

        private void DrawCodeActivity(Data window, double width, double h)
        {
            Rectangle(0, 29, width, h - 50, CodeCanvas);
            Rectangle(width - 1, 29, 1, h - 50, CodeBorder);
            string[] actions = { "explorer", "search", "", "terminal", "extensions", "editors" };
            string[] titles = { "Проводник файлов", "Поиск по проекту", "", "Показать или скрыть терминал", "Расширения", "Открытые редакторы" };
            string view = window.S("view");
            int current = view == "project-search" ? 1 : view == "changes" ? 2 : view == "extensions" ? 4 : 0;
            for (int index = 0; index < actions.Length && 39 + index * 44 < h - 66; index++)
            {
                double y = 29 + index * 44;
                if (current == index && window.B("sidebar", true)) Rectangle(0, y, 2, 44, CodeForeground);
                string tint = current == index ? CodeForeground : CodeMuted;
                if (index == 2) {
                    DrawWorkbenchMark("branch", (width - 20) / 2, y + 12, 20, tint);
                    var git=window.D("sourceControl");
                    int count=git.Exists ? git.Items("changes").Select(c=>c.S("path")).Distinct().Count() : window.Items("changedFiles").Count();
                    if (count>0)
                    {
                        string badge=Math.Min(count,99).ToString(CultureInfo.InvariantCulture);
                        Rounded(width-21,y+26,17,16,"#1F6FEB",8);
                        Text(badge,width-12.5-MeasureSceneText(badge,10)/2,y+26,10,"#FFFFFF",16);
                    }
                    AddNotebookHit(new Rect(0,y,width,44),ExplorerPrefix+"scm-open","Source Control · Git");
                }
                else
                {
                    var pen = new Pen(SceneInk(tint), 1.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                    context.PushTransform(new TranslateTransform((width - 24) / 2, y + 10));
                    context.DrawGeometry(null, pen, CodeActivityIcons[index]);
                    context.Pop();
                    AddEditorSurfaceHit(window, new Rect(0, y, width, 44), actions[index], titles[index]);
                }
            }
            if (h > 270) Text("◉", 12, h - 93, 22, CodeMuted, 27);
            Text("⚙", 12, h - 54, 22, CodeMuted, 27);
        }

        private void DrawCodeSidebar(Data window, double x, double width, double h)
        {
            Rectangle(x, 29, width, h - 50, CodeInset);
            Rectangle(x + width - 1, 29, 1, h - 50, CodeBorder);
            string view = window.S("view");
            string heading = view == "changes" ? "SOURCE CONTROL" : view == "project-search" ? "SEARCH" :
                view == "extensions" ? "EXTENSIONS" : "EXPLORER";
            Text(heading, x + 16, 41, 11, CodeForeground, width - 40);
            Text("···", x + width - 27, 39, 15, CodeMuted, 20);
            if (view == "changes" && window.D("sourceControl").Exists)
            {
                DrawCodeSourceControl(window.D("sourceControl"), x, width, h);
                return;
            }
            if (view == "project-search")
            {
                DrawEditorProjectSearch(window, x, width, h);
                return;
            }
            bool projectView = view != "changes" && view != "extensions";
            if (projectView && window.B("explorerActions"))
            {
                DrawWorkingExplorer(window, x, width, h);
                return;
            }
            if (projectView)
                Text("⌄   " + CodeProjectName(window).ToUpperInvariant(), x + 6, 65, 12, CodeForeground, width - 12);
            var names = view == "extensions" ? new[] { "Python", "Pylance" } :
                window.Items(view == "changes" ? "changedFiles" : "projectFiles").Select(item => item.Value()).ToArray();
            string active = CodeRelativePath(window);
            double row = projectView ? 85 : 68;
            if (projectView && (window.S("focus") == "explorer" || window.S("focus") == "file-name"))
            {
                var entries = window.Items("entries").ToArray();
                var expanded = new HashSet<string>(window.Items("expandedFolders").Select(item => item.Value()), StringComparer.Ordinal);
                int selected = window.I("item", -1), capacity = Math.Max(1, (int)((h - 39 - row)/22));
                int first = Math.Max(0, selected-capacity+1);
                for (int i = first; i < Math.Min(entries.Length, first+capacity); i++, row += 22)
                {
                    var entry = entries[i];
                    string path = entry.S("path");
                    int depth = Math.Max(0, path.Count(c => c == '/') - window.I("projectRootDepth", 3) - 1);
                    double left = x + 8 + depth * 13;
                    if (i == selected) Rectangle(x+1, row, width-3, 22, CodeSelection);
                    Text(entry.S("kind") == "folder" ? expanded.Contains(path) ? "⌄" : "›" : "▤",
                        left, row+2, 12, CodeMuted, 16);
                    left += 16;
                    double textWidth = Math.Max(1, x + width - left - 5);
                    if (i == selected && window.S("focus") == "file-name")
                    {
                        Rounded(left-2, row+1, textWidth, 20, CodeCanvas, 2);
                        Field(window.S("input"), window, left, row+2, textWidth-2, 12, CodeForeground, 0, true, face: regular);
                    }
                    else Text(entry.S("title"), left, row+2, 12, CodeForeground, textWidth);
                }
                return;
            }
            var shownFolders = new HashSet<string>(StringComparer.Ordinal);
            foreach (string value in names)
            {
                if (row >= h - 39) break;
                string[] path = projectView ? value.Trim('/').Split('/') : new[] { value };
                string folder = "";
                for (int depth = 0; depth < path.Length - 1 && row < h - 39; depth++)
                {
                    folder += "/" + path[depth];
                    if (!shownFolders.Add(folder)) continue;
                    double offset = x + 14 + depth * 13;
                    Text("⌄   " + path[depth], offset, row + 2, 12, CodeForeground, x + width - offset - 6);
                    row += 22;
                }
                if (row >= h - 39) break;
                string file = path[path.Length - 1];
                bool selected = projectView && (value == active || path.Length == 1 && active.Split('/').Last() == file);
                if (selected) Rectangle(x, row, width - 1, 22, CodeExplorerSelection);
                double itemX = x + 15 + Math.Min(5, path.Length - 1) * 13;
                DrawCodeFileIcon(file, itemX, row + 3);
                Text(file, itemX + 17, row + 2, 13, selected ? CodeForeground : CodeMuted, x + width - itemX - 20);
                row += 22;
            }
        }

        private void DrawCodeSourceControl(Data source, double x, double width, double h)
        {
            var changes = source.Items("changes").ToArray();
            Text("⌄  CHANGES",x+8,66,11,CodeForeground,width-75);
            DrawWorkbenchMark("branch",x+width-62,68,12,CodeMuted);
            Text(source.S("branch","main"),x+width-44,66,11,CodeMuted,39);
            string focus = source.S("focus"), message = source.S("message");
            Rounded(x + 8, 88, width - 16, 27, focus == "scm-message" ? CodeCaret : CodeBorder, 3);
            Rounded(x + 9, 89, width - 18, 25, CodeCanvas, 2);
            string display = message.Length == 0 ? (scene.B("examMode") ? "Message" : "Message (Ctrl+Enter)") : message;
            if (focus == "scm-message")
            {
                int caret = Math.Max(0, Math.Min(message.Length, source.I("messageCursor")));
                int left = Math.Max(0, caret - Math.Max(4, (int)((width-32)/7)));
                display = message.Substring(left,caret-left) + "│" + message.Substring(caret);
            }
            Text(display, x+14, 93, 12, message.Length != 0 || focus == "scm-message" ? CodeForeground : CodeMuted, width-29);
            AddNotebookHit(new Rect(x+8,88,width-16,27), ExplorerPrefix+"scm-message","Сообщение локального коммита");
            bool enabled = source.B("canCommit") && !string.IsNullOrWhiteSpace(message);
            Rounded(x+8,120,width-16,23,enabled ? "#238636" : "#182821",3);
            Text("✓  Commit",x+(width-MeasureSceneText("✓  Commit",12))/2,123,12,enabled ? "#FFFFFF" : CodeMuted,width/2+10);
            if (enabled) AddNotebookHit(new Rect(x+8,120,width-16,23),ExplorerPrefix+"scm-commit","Зафиксировать подготовленные изменения");
            int selected = source.I("selected", -1), stage = changes.Count(c=>c.B("staged"));
            var listing = new List<int>();
            if (stage!=0) listing.Add(-2);
            listing.AddRange(Enumerable.Range(0,changes.Length).Where(i=>changes[i].B("staged")));
            listing.Add(-1);
            listing.AddRange(Enumerable.Range(0,changes.Length).Where(i=>!changes[i].B("staged")));
            int slot = selected<0 ? 0 : Math.Max(0,listing.IndexOf(selected));
            int capacity = Math.Max(0,(int)((h-174)/22));
            int start = Math.Max(0,slot-capacity+1);
            for (int n=start;n<Math.Min(listing.Count,start+capacity);n++)
            {
                int i=listing[n]; double row=150+22*(n-start);
                if (i<0)
                {
                    Rectangle(x,row,width,21,CodeInset);
                    Text(i==-2 ? "⌄  Staged Changes" : "⌄  Changes", x+9,row+2,12,CodeForeground,width-36);
                    string count=(i==-2 ? stage : changes.Length-stage).ToString(CultureInfo.InvariantCulture);
                    Rounded(x+width-27,row+3,20,15,CodeBorder,7);
                    Text(count,x+width-17-MeasureSceneText(count,10)/2,row+2,10,CodeForeground,17);
                    continue;
                }
                var change=changes[i]; string path=change.S("path"), state=change.S("state");
                bool staged=change.B("staged");
                if (i==selected) Rectangle(x+1,row,width-3,21,CodeExplorerSelection);
                DrawCodeFileIcon(path,x+8,row+3);
                Text(path.Split('/').Last(),x+26,row+2,12,CodeForeground,width-72);
                Text(state,x+width-18,row+2,11,state=="D" ? "#FF7B72" : state=="M" ? "#D29922" : "#7EE787",16);
                Text(staged ? "−" : "+",x+width-43,row,15,CodeForeground,15);
                AddNotebookHit(new Rect(x,row,width-48,21),ExplorerPrefix+(staged?"scm-index":"source-control"),"Diff: "+path,path:path);
                AddNotebookHit(new Rect(x+width-48,row,25,21),ExplorerPrefix+(staged?"scm-unstage":"scm-stage"),staged?"Убрать из индекса":"Подготовить",path:path);
            }
            if (focus=="scm-menu" && selected>=0 && selected<changes.Length)
            {
                var c=changes[selected]; double top=Math.Max(88,Math.Min(h-56,150+(slot-start+1)*22));
                Rounded(x+9,top,width-18,28,CodeBorder,3);
                Rounded(x+10,top+1,width-20,26,"#1F2937",2);
                Text(c.B("staged")?"Unstage Changes":"Stage Changes",x+18,top+4,12,CodeForeground,width-32);
                AddNotebookHit(new Rect(x+9,top,width-18,28),ExplorerPrefix+(c.B("staged")?"scm-unstage":"scm-stage"),"Применить к выбранному файлу",path:c.S("path"));
            }
            if (changes.Length==0 && h>221) Text("Рабочая копия чиста",x+10,177,11,CodeMuted,width-21);
        }

        private bool DrawCodeWorkingDiff(Data source, double x, double w, double h)
        {
            var changes = source.Items("changes").ToArray();
            int selected = source.I("selected", -1);
            if (selected < 0 || selected >= changes.Length) return false;
            var change = changes[selected];
            string path = change.S("path"), tab = path.Split('/').Last() + (change.B("staged") ? " (Index)" : " (Working Tree)");
            Rectangle(x, 29, w, 35, CodeInset);
            double tabWidth = Math.Min(w, Math.Max(190, MeasureSceneText(tab, 13) + 23));
            Rectangle(x, 29, tabWidth, 35, CodeCanvas);
            Rectangle(x, 29, tabWidth, 2, CodeAccent);
            Rectangle(x + tabWidth - 1, 29, 1, 35, CodeBorder);
            Text(tab, x + 13, 37, 13, CodeForeground, tabWidth - 21);
            Text(string.Join("  ›  ", path.Split('/')), x + 12, 70, 11, CodeMuted, w - 22);
            var aligned = change.Items("rows").ToArray();
            int start = Math.Max(0, Array.FindIndex(aligned, row => row.B("changed")) - 2);
            double pane = w / 2;
            Action<double, string, string, string, string, string> draw = (at, side, title, sign, color, tint) =>
            {
                Rectangle(at, 92, pane, 24, CodeInset);
                Text(title, at + 12, 97, 11, CodeMuted, pane - 21);
                int visible = Math.Max(0, (int)((h - 139) / 19));
                for (int i = start; i < Math.Min(aligned.Length, start + visible); i++)
                {
                    double row = 117 + (i - start) * 19;
                    var line = aligned[i].D(side);
                    bool changed = aligned[i].B("changed");
                    if (changed) Rectangle(at, row, pane, 19, line.Exists ? tint : CodeInset);
                    if (!line.Exists) continue;
                    Text(line.I("number").ToString(CultureInfo.InvariantCulture), at + 7, row + 2, 11, CodeMuted, 22, code: true);
                    if (changed) Text(sign, at + 30, row + 1, 12, color, 11);
                    Text(line.S("text"), at + 44, row + 1, 12, CodeForeground, pane - 50, code: true);
                }
            };
            draw(x, "before", change.B("staged") ? "HEAD" : "Index", "−", "#FF7B72", "#351B21");
            draw(x + pane, "after", change.B("staged") ? "Index" : "Working Tree", "+", "#7EE787", "#142B22");
            Rectangle(x + pane, 92, 1, Math.Max(1, h - 113), CodeBorder);
            return true;
        }

        private void DrawWorkbenchMark(string name, double x, double y, double size, string color)
        {
            // Vector equivalents of the Copy and Source Control marks. No platform font fallback.
            double factor = size / 16;
            var pen = new Pen(SceneInk(color), 1.35 * factor) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            Func<double, double, Point> point = (a, b) => new Point(x + a * factor, y + b * factor);
            var paths = name == "copy" ? new[] {
                new[] { point(2, 11), point(2, 2), point(10, 2), point(10, 4) },
                new[] { point(2, 11), point(4, 11) },
                new[] { point(5, 5), point(14, 5), point(14, 14), point(5, 14), point(5, 5) }
            } : new[] {
                new[] { point(4, 5.5), point(4, 10.5) },
                new[] { point(11.5, 6), point(11.5, 7.5), point(9.5, 9.5), point(4, 9.5) }
            };
            foreach (var path in paths)
                for (int index = 1; index < path.Length; index++) context.DrawLine(pen, path[index - 1], path[index]);
            if (name == "branch")
                foreach (var center in new[] { point(4, 3.5), point(4, 12.5), point(11.5, 4) })
                    context.DrawEllipse(SceneFill(CodeCanvas), pen, center, 1.975 * factor, 1.975 * factor);
        }

        private void DrawCodeFileIcon(string file, double x, double y)
        {
            if (file.EndsWith(".py", StringComparison.OrdinalIgnoreCase))
            {
                // Small two-tone Python mark, instead of a textual placeholder prefix.
                Rounded(x + 1, y + 1, 9, 7, "#58A6FF", 2);
                Rounded(x + 4, y + 7, 9, 7, "#E3B341", 2);
                Rectangle(x + 6, y + 3, 1, 1, CodeCanvas);
                Rectangle(x + 9, y + 11, 1, 1, CodeCanvas);
            }
            else if (file.EndsWith(".ipynb", StringComparison.OrdinalIgnoreCase))
            {
                var ring = new Pen(SceneFill("#F4A261"), 1.2);
                context.DrawEllipse(null, ring, new Point(x + 7, y + 7), 5.5, 4);
                Rectangle(x + 11, y + 1, 2, 2, "#F4A261");
                Rectangle(x + 2, y + 11, 2, 2, "#B1BAC4");
            }
            else
            {
                Rounded(x+2,y+1,10,13,CodeMuted,1);
                Rectangle(x+3,y+2,8,11,CodeInset);
                string ink = file.EndsWith(".md",StringComparison.OrdinalIgnoreCase) ? "#58A6FF" : CodeMuted;
                Rectangle(x+4,y+5,5,1,ink); Rectangle(x+4,y+8,5,1,ink);
            }
        }

        private void DrawCodeSourceRows(Data document, string code, double x, double y, double width, int visible,
            bool focused, int caret = 0, int anchor = 0)
        {
            const int rowPitch = 20;
            string[] lines = code.Split('\n');
            int caretLine = code.Substring(0, caret).Count(c => c == '\n');
            var page = document.D("fieldPage"); var issue = page.D("activeIssue");
            int issuePosition = issue.I("position", -1);
            bool issueOpen = document.B("active") && focused && issue.Exists && issuePosition >= 0 && issuePosition <= code.Length && issuePosition == caret;
            int issueLine = issueOpen ? code.Substring(0, issuePosition).Count(c => c == '\n') : -1;
            const double issueHeight = 44;
            int reserveRows = issueOpen ? 4 : 1;
            int first = focused ? Math.Max(0, caretLine - visible + reserveRows) : 0;
            double gutter = Math.Max(49, 21 + lines.Length.ToString(CultureInfo.InvariantCulture).Length * 8);
            int offset = 0;
            var syntax = document.Items("syntax").ToArray();
            var diagnostics = page.Items("diagnostics").Select(item => item.Integer(-1))
                .Where(position => position >= 0 && position <= code.Length).Distinct().ToArray();
            int visibleDiagnostics = 0;
            bool issueVisible = false, caretVisible = false;
            double viewBottom = y + Math.Max(0, visible) * rowPitch;
            for (int i = 0; i < lines.Length; i++)
            {
                if (i >= first)
                {
                    double row = y + (i - first) * rowPitch + (issueOpen && i > issueLine ? issueHeight : 0);
                    if (row + rowPitch > viewBottom + .1) break;
                    bool current = focused && i == caretLine;
                    if (current) { Rectangle(x, row - 1, width, rowPitch, CodeActiveLine); caretVisible = true; }
                    CodeRightText((i + 1).ToString(CultureInfo.InvariantCulture), x + 5, row, gutter - 19, 13,
                        current ? CodeForeground : CodeGutter);
                    bool hasLineBreak = i + 1 < lines.Length;
                    string line = hasLineBreak && lines[i].EndsWith("\r", StringComparison.Ordinal)
                        ? lines[i].Substring(0, lines[i].Length - 1) : lines[i];
                    visibleDiagnostics += DrawStyledCodeLine(line, document, syntax, x + gutter, row, width - gutter - 10,
                        offset, caret, anchor, focused, hasLineBreak, diagnostics: diagnostics);
                    if (issueOpen && i == issueLine && row + rowPitch + issueHeight <= viewBottom + .1)
                    {
                        double top = row + rowPitch;
                        Rectangle(x, top, width, issueHeight, "#0D1117");
                        Rectangle(x, top, width, 20, "#3A2226");
                        Rectangle(x, top, width, 1, "#F85149"); Rectangle(x, top + issueHeight - 1, width, 1, "#F85149");
                        string heading = "×  " + issue.S("file") + "  ·  " + issue.I("number") + " из " + issue.I("total");
                        Text(heading, x + 12, top + 3, 11, "#F0CAC6", Math.Max(1, width - 24));
                        Text(issue.S("message"), x + 12, top + 23, 12, CodeForeground, Math.Max(1, width - 24));
                        issueVisible = true;
                    }
                }
                offset += lines[i].Length + 1;
            }
            if (document.B("active") && page.D("diagnostics").Exists)
            {
                string current = System.Windows.Automation.AutomationProperties.GetItemStatus(this) ?? "";
                int marker = current.IndexOf(";diagnostics=", StringComparison.Ordinal);
                if (marker >= 0) current = current.Substring(0, marker);
                current += ";diagnostics=" + diagnostics.Length + ";diagnostics-visible=" + visibleDiagnostics + ";problems=" + scene.I("diagnosticProblemCount");
                current += ";issue-open=" + issueOpen + ";issue-visible=" + issueVisible + ";issue-caret-visible=" + caretVisible;
                if (issueOpen) current += ";issue-position=" + issuePosition + ";issue-number=" + issue.I("number") + ";issue-total=" + issue.I("total");
                System.Windows.Automation.AutomationProperties.SetItemStatus(this, current);
            }
        }

        private void DrawCodeStatus(Data window, double w, double h, int line, int column, string file)
        {
            Rectangle(0, h - 22, w, 22, CodeCanvas);
            Rectangle(0, h - 22, w, 1, CodeBorder);
            string language = file.EndsWith(".py", StringComparison.OrdinalIgnoreCase) ? "Python" :
                file.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? "Markdown" : "Plain Text";
            double rightWidth = Math.Min(w * .64, 345);
            DrawWorkbenchMark("branch", 12, h - 18, 13, CodeMuted);
            string branch = scene.D("terminal").S("branch", "main");
            string count = scene.I("diagnosticProblemCount").ToString(CultureInfo.InvariantCulture);
            double issues = MeasureSceneText(count, 12) + 2;
            double space = w - rightWidth - 28;
            double branchWidth = Math.Min(MeasureSceneText(branch, 12) + 2, Math.Max(8, space - 62 - issues));
            Text(branch, 28, h - 19, 12, CodeMuted, branchWidth);
            if (space >= branchWidth + 62 + issues)
            {
                var pen = new Pen(SceneInk(CodeMuted), 1.25) { LineJoin = PenLineJoin.Round };
                double cx = 28 + branchWidth + 14, cy = h - 11;
                context.DrawEllipse(null, pen, new Point(cx, cy), 6, 6);
                context.DrawLine(pen, new Point(cx - 2.4, cy - 2.4), new Point(cx + 2.4, cy + 2.4));
                context.DrawLine(pen, new Point(cx - 2.4, cy + 2.4), new Point(cx + 2.4, cy - 2.4));
                Text(count, cx + 10, h - 19, 12, CodeMuted, issues);
                cx += 24 + issues;
                context.DrawLine(pen, new Point(cx - 6, cy + 5), new Point(cx, cy - 6));
                context.DrawLine(pen, new Point(cx, cy - 6), new Point(cx + 6, cy + 5));
                context.DrawLine(pen, new Point(cx + 6, cy + 5), new Point(cx - 6, cy + 5));
                context.DrawLine(pen, new Point(cx, cy - 2), new Point(cx, cy + 1));
                context.DrawEllipse(pen.Brush, null, new Point(cx, cy + 3), .7, .7);
                Text("0", cx + 10, h - 19, 12, CodeMuted, 12);
            }
            if (window.D("notebook").Exists)
            {
                Data nb = window.D("notebook");
                string note = "Ячейка " + (nb.I("selected") + 1) + "/" + nb.Items("cells").Count() + "   ·   " +
                    (window.S("focus") != "body" ? "Фокус вне блокнота" : nb.B("editing") ? "Редактирование" : "Выбор ячеек");
                Text(note, w - rightWidth, h - 19, 12, NotebookMuted, rightWidth - 6);
                return;
            }
            Text(string.Format(CultureInfo.InvariantCulture, "Ln {0}, Col {1}     Spaces: 4     UTF-8     LF     {2}", line, column, language),
                w - rightWidth, h - 19, 12, CodeMuted, rightWidth - 6);
        }

        private void CodeRightText(string value, double x, double y, double width, double size, string color)
        {
            var text = new FormattedText(value, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                mono, size, SceneInk(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            text.TextAlignment = TextAlignment.Right;
            text.MaxTextWidth = Math.Max(1, width);
            context.DrawText(text, new Point(x, y));
        }

        private static string CodeTokenColor(string kind)
        {
            switch (kind)
            {
                case "keyword": case "operator": return "#FF7B72";
                case "string": return "#A5D6FF";
                case "comment": return "#8B949E";
                case "number": return "#79C0FF";
                case "function": return "#D2A8FF";
                case "variable": return "#FFA657";
                default: return null;
            }
        }

        private int DrawStyledCodeLine(string value, Data window, Data[] syntax, double x, double y, double width,
            int offset, int caret, int anchor, bool focused, bool hasLineBreak, double manualScroll = -1, int[] diagnostics = null)
        {
            if (width <= 0) return 0;
            int visibleDiagnostics = 0;
            int localCaret = caret - offset, localAnchor = anchor - offset;
            bool drawCaret = focused && localCaret >= 0 && localCaret <= value.Length;
            bool hasSelection = window.I("bodyAnchor") != window.I("bodyCursor");
            int low = Math.Min(localCaret, localAnchor), high = Math.Max(localCaret, localAnchor);
            bool selectBreak = hasSelection && hasLineBreak && low <= value.Length && high > value.Length;
            var colors = new TextEffectCollection();
            foreach (Data span in syntax)
            {
                int start = Math.Max(0, span.I("start") - offset);
                int end = Math.Min(value.Length, span.I("end") - offset);
                if (end <= start) continue;
                string color = CodeTokenColor(span.S("kind"));
                if (color != null) colors.Add(new TextEffect(null, SceneInk(color), null, start, end - start));
            }

            using (var line = new ChromeTextLine(value, mono, CodeFontSize, SceneInk(CodeForeground),
                VisualTreeHelper.GetDpi(this).PixelsPerDip, colors))
            {
                double cx = drawCaret ? line.Distance(localCaret) : 0;
                double breakWidth = Math.Ceiling(CodeFontSize * .6);
                double shift = manualScroll >= 0 ? manualScroll : Math.Max(0, cx - width + (selectBreak ? breakWidth + 2 : 3));
                var origin = new Point(x - shift, y);
                context.PushClip(new RectangleGeometry(new Rect(x, y, width, 20)));
                try
                {
                    int matchLength = Math.Abs(localAnchor - localCaret);
                    foreach (Data match in window.Items("matches"))
                    {
                        int mark = match.Integer() - offset;
                        DrawProportionalBounds(line, origin, mark, mark + matchLength, SceneFill("#8063461C"));
                    }
                    string selection = focused ? CodeSelection : CodeInactiveSelection;
                    if (hasSelection) DrawProportionalBounds(line, origin, low, high, SceneFill(selection));
                    if (selectBreak)
                        Rectangle(origin.X + line.WidthWithTrailingWhitespace, y, breakWidth, 17, selection);
                    line.Draw(context, origin);
                    if (diagnostics != null)
                    {
                        foreach (int position in diagnostics)
                        {
                            int local = position - offset;
                            if (local < 0 || local > value.Length) continue;
                            double distance = line.Distance(local);
                            double start = origin.X + Math.Max(0, distance - (local == value.Length && local > 0 ? 6 : 0));
                            double end = start + 6;
                            if (end <= x || start >= x + width) continue;
                            var pen = new Pen(SceneInk("#FF7B72"), 1.25);
                            context.DrawLine(pen, new Point(start, y + 18), new Point(start + 2, y + 16));
                            context.DrawLine(pen, new Point(start + 2, y + 16), new Point(start + 4, y + 18));
                            context.DrawLine(pen, new Point(start + 4, y + 18), new Point(end, y + 16));
                            visibleDiagnostics++;
                        }
                    }
                    if (drawCaret) Rectangle(origin.X + cx, y + 1, 1.5, 17, CodeCaret);
                }
                finally { context.Pop(); }
            }
            return visibleDiagnostics;
        }
    }
}
