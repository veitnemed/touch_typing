using System;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        private void DrawFieldTerminalDesktop(DrawingContext dc)
        {
            double scale = Math.Min(ActualWidth / WidthUnits, ActualHeight / HeightUnits);
            double ox = (ActualWidth - WidthUnits * scale) / 2, oy = (ActualHeight - HeightUnits * scale) / 2;
            NotebookStartFrame(scale, ox, oy);
            dc.PushTransform(new TranslateTransform(ox, oy)); dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, WidthUnits, HeightUnits), 10, 10));
            bool windows = scene.S("desktopStyle") == "win10";
            if (windows) DrawWindows10Backdrop(dc, new Rect(0, 0, WidthUnits, HeightUnits));
            else { DrawUbuntuGrayWallpaper(dc); DrawFieldGnomeBar(); }
            var terminal = scene.Items("windows").FirstOrDefault(w => w.B("active") && w.S("app") == "terminal");
            if (terminal != null)
            {
                double workspaceTop = windows ? 0 : 28, workspaceBottom = windows ? WindowsWorkHeight : HeightUnits - 55;
                double windowWidth = Math.Min(820, WidthUnits - 80), windowHeight = Math.Min(365, Math.Max(100, workspaceBottom - workspaceTop - 36));
                var bounds = new Rect((WidthUnits - windowWidth) / 2, workspaceTop + (workspaceBottom - workspaceTop - windowHeight) / 2, windowWidth, windowHeight);
                NotebookWindow(bounds);
                dc.PushTransform(new TranslateTransform(bounds.X, bounds.Y));
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, bounds.Width, bounds.Height)));
                DrawFieldTerminal(terminal, bounds.Width, bounds.Height);
                dc.Pop(); dc.Pop();
            }
            NotebookWindow(new Rect(0, 0, WidthUnits, HeightUnits));
            if (windows) DrawWindows10Taskbar(scene.Items("windows").Where(w => w.S("state") != "closed").ToArray());
            else DrawFieldGnomeDock();
            dc.Pop(); dc.Pop(); dc.Pop();
        }

        private void DrawFieldTerminal(Data window, double width, double height)
        {
            var model = scene.D("terminalWindow"); bool powershell = scene.D("terminal").S("shell") == "powershell";
            const double header = 46;
            string bar = powershell ? "#F1F1F1" : "#400027", ink = powershell ? "#20242A" : "#F5F1F4";
            Rectangle(0, 0, width, height, powershell ? "#012457" : "#2C0D25");
            Rectangle(0, 0, width, header, bar);
            string title = model.S("title");
            if (powershell) Text("▣", 12, 12, 17, "#285486", 20);
            Text(title, powershell ? 39 : Math.Max(12, (width - MeasureSceneText(title, 14)) / 2), 14, 14, ink, Math.Max(1, width - 210));
            double menuX = Math.Max(0, width - 166);
            Text("☰", menuX + 8, 11, 17, ink, 24);
            if (window.B("active") && TerminalCommand != null) AddNotebookHit(new Rect(menuX, 2, 39, 42), TerminalPrefix + "menu", "Меню терминала", path: "");
            for (int i = 0; i < 3; i++)
            {
                double x = width - 119 + i * 36;
                if (!powershell) Rounded(x + 5, 11, 24, 24, "#66324E", 12);
                Text(i == 0 ? "−" : i == 1 ? "□" : "×", x + 11, 11, 14, ink, 16);
                if (window.B("active") && TerminalCommand != null)
                    AddNotebookHit(new Rect(x, 2, 35, 42), TerminalPrefix + (i == 0 ? "minimize" : i == 1 ? "maximize" : "close"), i == 0 ? "Свернуть" : i == 1 ? "Развернуть или восстановить" : "Закрыть", path: "");
            }
            Rectangle(0, header, width, 1, powershell ? "#5476A2" : "#69324E");
            DrawTerminalBody(window, 0, header, width, Math.Max(0, height - header), false);
            if (model.B("menu")) DrawFieldTerminalMenu(window, model, width, height, menuX);
        }

        private void DrawFieldTerminalMenu(Data window, Data model, double width, double height, double menuX)
        {
            var rows = model.Items("rows").ToArray(); double w = Math.Min(264, Math.Max(90, width - 12));
            double x = Math.Max(6, Math.Min(width - w - 6, menuX - w + 35)), top = 43, rowHeight = 32;
            var heights = rows.Select(r => r.B("separator") && r.S("label").Length == 0 ? 12 : rowHeight + (r.B("separator") ? 12 : 0)).ToArray();
            double available = Math.Max(1, height - top - 6), end = 8; int selected = Math.Max(0, Math.Min(rows.Length - 1, model.I("index")));
            for (int i = 0; i <= selected && i < heights.Length; i++) end += heights[i];
            int first = 0; while (end > available && first < selected) end -= heights[first++];
            double full = 16; for (int i = first; i < heights.Length; i++) full += heights[i];
            double h = Math.Max(1, Math.Min(available, full));
            if (TerminalCommand != null && window.B("active")) AddNotebookHit(new Rect(0, 0, width, height), TerminalPrefix + "dismiss", "Закрыть меню", path: "");
            Rounded(x, top, w, h, "#303034", 6); context.PushClip(new RectangleGeometry(new Rect(x, top, w, h)));
            double y = top + 8;
            for (int i = first; i < rows.Length && y < top + h - 4; i++)
            {
                var row = rows[i]; if (row.B("separator")) { Rectangle(x + 8, y + 5, w - 16, 1, "#55555A"); y += 12; if (row.S("label").Length == 0) continue; }
                bool enabled = row.B("enabled", true); if (i == selected && enabled) Rounded(x + 5, y, w - 10, rowHeight, "#49494D", 5);
                string label = row.S("label"), shortcut = row.S("shortcut");
                Text(label, x + 15, y + 7, 13, enabled ? "#F1F1F2" : "#88888C", Math.Max(1, w - 90));
                Text(shortcut, x + w - 75, y + 8, 12, "#B5B5B8", 65);
                if (enabled && TerminalCommand != null && window.B("active"))
                    AddNotebookHit(Rect.Intersect(new Rect(x + 4, y, w - 8, rowHeight), new Rect(x, top, w, h)), TerminalPrefix + "option", label, path: i.ToString(CultureInfo.InvariantCulture));
                y += rowHeight;
            }
            context.Pop();
        }

        private void DrawFieldTerminalLine(string line, double x, double y, double width, double size, bool powershell)
        {
            const string trainer = "Тренажёр: ";
            if (line.StartsWith(trainer, StringComparison.Ordinal))
            {
                if (line.StartsWith(trainer + "│ ", StringComparison.Ordinal)) line = line.Substring(trainer.Length);
                Text(line, x, y, size, "#F1C77C", width, 1, true);
                return;
            }
            if (powershell) { Text(line, x, y, size, "#F1F4FA", width, 1, true); return; }
            int at = line.IndexOf('@'), colon = line.IndexOf(':'), prompt = line.IndexOf("$ ", StringComparison.Ordinal);
            if (at <= 0 || colon <= at || prompt <= colon || line.Substring(0, colon).IndexOf(' ') >= 0)
            { Text(line, x, y, size, "#EDE4EB", width, 1, true); return; }
            string[] parts = { line.Substring(0, colon), ":", line.Substring(colon + 1, prompt - colon - 1), line.Substring(prompt) };
            string[] colors = { "#8AE234", "#EDE4EB", "#729FCF", "#EDE4EB" };
            double offset = 0; context.PushClip(new RectangleGeometry(new Rect(x, y, Math.Max(1, width), size * 1.65)));
            for (int i = 0; i < parts.Length; i++) { Text(parts[i], x + offset, y, size, colors[i], Math.Max(1, width - offset), 1, true); offset += SceneText(parts[i], size, colors[i], true).WidthIncludingTrailingWhitespace; }
            context.Pop();
        }

        private void DrawFieldTerminalInput(Data window, double x, double y, double width, double size, bool powershell)
        {
            string prompt = scene.D("terminal").S("prompt"), input = scene.S("terminalInput"), value = prompt + input;
            int caret = Math.Max(0, Math.Min(input.Length, window.I("cursor", input.Length)));
            int anchor = Math.Max(0, Math.Min(input.Length, window.I("anchor", caret)));
            double promptWidth = SceneText(prompt, size, "#EDE4EB", true).WidthIncludingTrailingWhitespace;
            double caretX = promptWidth + SceneText(input.Substring(0, caret), size, "#EDE4EB", true).WidthIncludingTrailingWhitespace;
            double shift = Math.Max(0, caretX - width + size * .8), start = Math.Min(anchor, caret), end = Math.Max(anchor, caret);
            double low = promptWidth + SceneText(input.Substring(0, (int)start), size, "#EDE4EB", true).WidthIncludingTrailingWhitespace;
            double high = promptWidth + SceneText(input.Substring(0, (int)end), size, "#EDE4EB", true).WidthIncludingTrailingWhitespace;
            context.PushClip(new RectangleGeometry(new Rect(x, y, Math.Max(1, width), size * 1.6)));
            if (high > low) Rectangle(x + low - shift, y, high - low, size * 1.35, powershell ? "#4E77A9" : "#72506B");
            DrawFieldTerminalLine(value, x - shift, y, width + shift, size, powershell);
            double cell = SceneText("M", size, "#EDE4EB", true).WidthIncludingTrailingWhitespace;
            Rectangle(x + caretX - shift, y + 1, Math.Max(3, cell), size * 1.25, powershell ? "#ECF4FF" : "#DED5DF");
            if (caret < input.Length) Text(input.Substring(caret, 1), x + caretX - shift, y, size, powershell ? "#012457" : "#2C0D25", cell + 2, 1, true);
            context.Pop();
        }
    }
}
