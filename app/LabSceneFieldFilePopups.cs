using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        private void DrawFieldFileContext(Data window, Data page, double width, double height, double anchorX, double anchorY, bool windows)
        {
            if (!window.B("active")) return;
            var menu = page.D("fileMenu"); var rows = menu.Items("rows").ToArray();
            if (rows.Length == 0) return;
            double w = Math.Min(windows ? 280 : 310, Math.Max(1, width - 12));
            double pitch = windows ? 27 : 30;
            double available = Math.Max(1, height - 12);
            int separators = rows.Count(r => r.B("separator"));
            pitch = Math.Min(pitch, Math.Max(18, (available - 12 - separators * 8) / rows.Length));
            double[] heights = rows.Select(r => pitch + (r.B("separator") ? 8 : 0)).ToArray();
            double total = 12 + heights.Sum();
            double panelHeight = Math.Min(available, total);
            double x = Math.Max(6, Math.Min(width - w - 6, anchorX));
            double top = anchorY + panelHeight <= height - 6 ? anchorY : Math.Max(6, anchorY - panelHeight - pitch);
            top = Math.Max(6, Math.Min(height - panelHeight - 6, top));
            double zoomScale = page.I("zoom") < 0 ? .8 : page.I("zoom") > 0 ? 1.2 : 1;
            double anchorHeight = windows ? 27 : (page.B("grid") ? 92 : 52) * zoomScale;
            if (top < anchorY && top + panelHeight > anchorY - anchorHeight)
                x = Math.Max(6, Math.Min(width - w - 6, x + 220));
            int selected = Math.Max(0, Math.Min(rows.Length - 1, menu.I("index")));
            int first = 0; double through = 6;
            for (int i = 0; i <= selected; i++) through += heights[i];
            while (through > panelHeight && first < selected) through -= heights[first++];
            string background = windows ? "#F8F8F8" : NautilusTone("#FAFAFA", "#303030");
            string border = windows ? "#B8B8B8" : NautilusTone("#D8D8D8", "#4B4B4D");
            Rectangle(x, top, w, panelHeight, background);
            context.DrawRectangle(null, new Pen(SceneInk(border), 1), new Rect(x + .5, top + .5, Math.Max(1, w - 1), Math.Max(1, panelHeight - 1)));
            AddNotebookHit(new Rect(x, top, w, panelHeight), "field-file-panel", null);
            context.PushClip(new RectangleGeometry(new Rect(x, top, w, panelHeight)));
            double y = top + 6;
            for (int i = first; i < rows.Length && y < top + panelHeight - 4; i++)
            {
                var item = rows[i];
                if (item.B("separator")) { Rectangle(x + 7, y + 3, w - 14, 1, border); y += 8; }
                bool enabled = item.B("enabled", true);
                if (enabled && i == selected)
                    Rounded(x + 4, y, w - 8, pitch, windows ? "#DCEBFA" : NautilusTone("#E6E6E6", "#48484A"), windows ? 0 : 6);
                string ink = windows ? (enabled ? "#202020" : "#A4A4A4") : enabled ? NautilusTone("#404045", "#EEEEED") : NautilusTone("#A4A4A7", "#79797D");
                string label = item.S("label"), key = item.S("shortcut");
                if (item.B("checked") || item.B("radio")) Text(item.B("radio") ? (item.B("checked") ? "◉" : "○") : "✓", x + 8, y + 6, 12, ink, 17);
                double keyWidth = key.Length == 0 ? 0 : Math.Min(w * .36, MeasureSceneText(key, 11) + 10);
                Text(label, x + 25, y + (pitch - 16) / 2, 13, ink, Math.Max(1, w - 35 - keyWidth));
                if (keyWidth > 0) Text(key, x + w - keyWidth - 7, y + (pitch - 15) / 2, 11, windows ? "#6E6E6E" : NautilusTone("#939397", "#A8A8AA"), keyWidth);
                if (enabled) AddNotebookHit(Rect.Intersect(new Rect(x + 3, y, w - 6, pitch), new Rect(x, top, w, panelHeight)), ExplorerPrefix + "manager-option", label, path: i.ToString(CultureInfo.InvariantCulture));
                y += pitch;
            }
            context.Pop();
        }

        private void DrawFieldFileProperties(Data window, Data page, double width, double height, bool windows)
        {
            if (!window.B("active")) return;
            var properties = page.D("properties");
            string name = properties.S("name"), ink = windows ? "#202020" : NautilusTone("#303035", "#F2F2F1");
            string muted = windows ? "#626262" : NautilusTone("#77777C", "#AAAAAD");
            Rectangle(0, 0, width, height, windows ? "#66000000" : "#99000000");
            double w = Math.Min(windows ? 420 : 430, Math.Max(1, width - 24));
            double h = Math.Min(windows ? 330 : 370, Math.Max(1, height - 20));
            double x = (width - w) / 2, y = (height - h) / 2;
            Rounded(x, y, w, h, windows ? "#FFFFFF" : NautilusTone("#FAFAFA", "#252526"), windows ? 0 : 12);
            context.DrawRoundedRectangle(null, new Pen(SceneInk(windows ? "#A6A6A6" : NautilusTone("#D4D4D4", "#454547")), 1), new Rect(x + .5, y + .5, Math.Max(1, w - 1), Math.Max(1, h - 1)), windows ? 0 : 12, windows ? 0 : 12);
            AddNotebookHit(new Rect(0, 0, width, height), "field-file-panel", null);
            if (windows) Text("Свойства: " + name, x + 14, y + 9, 13, ink, Math.Max(1, w - 55));
            else if (properties.I("count") == 1)
            {
                Text(properties.B("starred") ? "★" : "☆", x + 15, y + 7, 18, muted, 24);
                AddNotebookHit(new Rect(x + 8, y + 4, 36, 34), ExplorerPrefix + "manager-property-star", properties.B("starred") ? "Убрать из избранного" : "Добавить в избранное");
            }
            Text("×", x + w - 32, y + 7, 18, ink, 22);
            AddNotebookHit(new Rect(x + w - 40, y + 2, 38, 34), ExplorerPrefix + "manager-dismiss", "Закрыть свойства");
            if (windows)
            {
                Text("Общие", x + 17, y + 41, 12, ink, 70);
                Rectangle(x + 10, y + 64, w - 20, 1, "#D4D4D4");
                FilesGlyph(properties.B("folder") ? "folder" : FieldFilesGlyph(name), x + 23, y + 82, true);
                Text(name, x + 52, y + 82, 15, ink, Math.Max(1, w - 70));
            }
            else
            {
                DrawFieldNautilusIcon(name, properties.B("folder"), x + w / 2 - 16, y + 42, 2);
                Text(name, x + 22, y + 94, 16, ink, Math.Max(1, w - 44));
            }
            if (properties.I("count") > 1)
                Text("Объектов: " + properties.I("count").ToString(CultureInfo.InvariantCulture), x + w - 120, y + (windows ? 43 : 72), 11, muted, 105);
            double row = windows ? y + 120 : y + 127;
            string[] labels = { "Тип", windows ? "Расположение" : "Родительская папка", "Размер", "Последнее изменение" };
            string[] values = { properties.S("type"), properties.S("location"), properties.S("size"), properties.S("modified") };
            double end = y + h - (windows ? 49 : 15);
            for (int i = 0; i < labels.Length && row + 30 <= end; i++)
            {
                if (values[i].Length == 0) continue;
                if (windows)
                {
                    Text(labels[i] + ":", x + 18, row + 4, 12, muted, 128);
                    Text(values[i], x + 151, row + 4, 12, ink, Math.Max(1, w - 168));
                    row += 32;
                }
                else
                {
                    Rounded(x + 15, row, w - 30, 43, NautilusTone("#EEEEEF", "#373739"), 7);
                    Text(labels[i], x + 27, row + 4, 11, muted, Math.Max(1, w - 54));
                    Text(values[i], x + 27, row + 21, 12, ink, Math.Max(1, w - 54));
                    row += 47;
                }
            }
            if (windows)
            {
                double bx = x + w - 90, by = y + h - 38;
                Rectangle(bx, by, 76, 25, "#E6E6E6");
                context.DrawRectangle(null, new Pen(SceneInk("#8A8A8A"), 1), new Rect(bx + .5, by + .5, 75, 24));
                Text("ОК", bx + 28, by + 5, 12, ink, 35);
                AddNotebookHit(new Rect(bx, by, 76, 25), ExplorerPrefix + "manager-dismiss", "Закрыть свойства");
            }
        }
    }
}
