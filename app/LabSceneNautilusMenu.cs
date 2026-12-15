using System;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        private void DrawFieldNautilusMenu(Data window, Data page, double width, double height,
            double side, double addressX, double addressWidth)
        {
            var menu = page.D("fileMenu"); var rows = menu.Items("rows").ToArray();
            if (!window.B("active") || !menu.Exists || rows.Length == 0) return;
            string kind = menu.S("kind");
            double w = Math.Min(Math.Max(100, width - 12), kind == "view" ? 285 : 230);
            double x = kind == "main" ? Math.Max(6, side - w * .58) :
                kind == "folder" ? addressX + addressWidth - w * .57 : width - w - 5;
            x = Math.Max(6, Math.Min(Math.Max(6, width - w - 6), x));
            double top = 45, available = Math.Max(1, height - top - 7), rowHeight = 32;
            var heights = rows.Select(r => rowHeight + (r.B("separator") ? 14 : 0)).ToArray();
            int selected = Math.Max(0, Math.Min(rows.Length - 1, menu.I("index")));
            double selectedEnd = 8; for (int i = 0; i <= selected; i++) selectedEnd += heights[i];
            int first = 0; while (selectedEnd > available && first < selected) selectedEnd -= heights[first++];
            double contentHeight = 16; for (int i = first; i < heights.Length; i++) contentHeight += heights[i];
            double panelHeight = Math.Max(1, Math.Min(available, contentHeight));
            if (ExplorerCommand != null && window.B("active")) AddNotebookHit(new Rect(0, 0, width, height), ExplorerPrefix + "manager-dismiss", "Закрыть меню");
            Rectangle(x, top, w, panelHeight, NautilusTone("#FAFAFA", "#303030"));
            context.DrawRectangle(null, new Pen(SceneInk(NautilusTone("#D8D8D8", "#4B4B4D")), 1), new Rect(x + .5, top + .5, Math.Max(1, w - 1), Math.Max(1, panelHeight - 1)));
            context.PushClip(new RectangleGeometry(new Rect(x, top, w, panelHeight)));
            double y = top + 8;
            for (int i = first; i < rows.Length && y < top + panelHeight - 4; i++)
            {
                var row = rows[i];
                if (row.B("separator")) { Rectangle(x + 7, y + 6, w - 14, 1, NautilusTone("#DDDDDD", "#4A4A4C")); y += 14; }
                bool enabled = row.B("enabled", true), zoom = kind == "view" && i == 0;
                if (i == selected && enabled && !zoom) Rounded(x + 6, y, w - 12, rowHeight, NautilusTone("#E6E6E6", "#48484A"), 7);
                string ink = enabled ? NautilusTone("#404045", "#EEEEED") : NautilusTone("#A4A4A7", "#79797D"), label = row.S("label"), shortcut = row.S("shortcut");
                if (zoom)
                {
                    Text(label, x + 20, y + 8, 13, ink, Math.Max(1, w - 110));
                    for (int j = 0; j < 2; j++)
                    {
                        double bx = x + w - 68 + j * 34;
                        Rounded(bx, y + 2, 30, 28, NautilusTone("#EAEAEA", "#49494B"), 6); Text(j == 0 ? "−" : "+", bx + 9, y + 3, 16, NautilusTone("#39393D", "#F3F3F2"), 16);
                        if (ExplorerCommand != null && window.B("active") && enabled) AddNotebookHit(Rect.Intersect(new Rect(bx, y + 2, 30, 28), new Rect(x, top, w, panelHeight)), ExplorerPrefix + "manager-zoom", j == 0 ? "Уменьшить значки" : "Увеличить значки", path: j == 0 ? "-1" : "+1");
                    }
                }
                else
                {
                    double labelX = x + 18;
                    if (row.B("radio")) { Text(row.B("checked") ? "◉" : "○", x + 14, y + 6, 15, ink, 20); labelX = x + 39; }
                    else if (row.B("checked")) { Text("✓", x + 14, y + 6, 14, ink, 20); labelX = x + 39; }
                    double shortcutWidth = shortcut.Length == 0 ? 0 : Math.Min(w * .40, MeasureSceneText(shortcut, 12) + 10);
                    Text(label, labelX, y + 8, 13, ink, Math.Max(1, x + w - labelX - shortcutWidth - 10));
                    if (shortcutWidth > 0) Text(shortcut, x + w - shortcutWidth - 8, y + 8, 12, NautilusTone("#939397", "#A8A8AA"), shortcutWidth);
                    if (enabled && ExplorerCommand != null && window.B("active")) AddNotebookHit(Rect.Intersect(new Rect(x + 4, y, w - 8, rowHeight), new Rect(x, top, w, panelHeight)), ExplorerPrefix + "manager-option", label, path: i.ToString(CultureInfo.InvariantCulture));
                }
                y += rowHeight;
            }
            context.Pop();
        }
    }
}
