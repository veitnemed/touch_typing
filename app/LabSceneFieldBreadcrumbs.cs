using System;
using System.Linq;
using System.Windows;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        // The address background is registered first, then the path segments,
        // so unused space still opens address editing.
        private void DrawFieldBreadcrumbs(Data window, double x, double y, double width, double size, string ink)
        {
            var crumbs = window.D("fieldPage").Items("breadcrumbs").ToArray();
            if (crumbs.Length == 0 || width <= 0) return;
            double[] widths = crumbs.Select(c => Math.Min(190, Math.Max(24, MeasureSceneText(c.S("label"), size) + 10))).ToArray();
            int first = crumbs.Length - 1; double used = Math.Min(width, widths[first]);
            while (first > 0 && used + 16 + widths[first - 1] <= width) used += 16 + widths[--first];
            if (first > 0 && used + 18 > width && first + 1 < crumbs.Length) { used -= widths[first] + 16; first++; }
            double pos = x;
            if (first > 0 && width > 50) { Text("…", pos, y, size, ink, 17); pos += 18; }
            for (int i = first; i < crumbs.Length && pos < x + width; i++)
            {
                if (i > first) { Text("›", pos, y, size + 1, ink, 14); pos += 16; }
                double available = Math.Max(0, x + width - pos), span = Math.Min(widths[i], available);
                if (span < 1) break;
                string label = crumbs[i].S("label"), path = crumbs[i].S("path");
                Text(label, pos + 3, y, size, ink, Math.Max(1, span - 6));
                if (!crumbs[i].B("active") && i != crumbs.Length - 1 && path.Length > 0)
                    FilesHit(window, new Rect(pos, y - 5, span, 27), "breadcrumb", "Открыть " + label, path);
                pos += span;
            }
        }
    }
}
