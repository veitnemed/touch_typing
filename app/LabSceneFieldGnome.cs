using System;
using System.Linq;
using System.Windows;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        private void DrawFieldGnomeBar()
        {
            Rectangle(0, 0, WidthUnits, 28, "#17171A");
            Text("Деятельность", 15, 6, 11, "#F4F4F4", 105);
            AddNotebookHit(new Rect(0, 0, 116, 28), ExplorerPrefix + "gnome-overview", "Обзор приложений и окон");
            DateTime storyDate;
            string clock = storyClock.Exists
                ? (DateTime.TryParseExact(storyClock.S("date"), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out storyDate) ? storyDate.ToString("d MMM", System.Globalization.CultureInfo.CurrentCulture) + "  " : "") + storyClock.S("time")
                : DateTime.Now.ToString("d MMM  HH:mm", System.Globalization.CultureInfo.CurrentCulture);
            Text(clock, (WidthUnits - MeasureSceneText(clock, 11)) / 2, 6, 11, "#F4F4F4", 180);
            Text(scene.S("layout", "EN").ToLowerInvariant() + "    ◉    ◖)    ▰", 1080, 6, 11, "#E5E5E8", 116);
        }

        private void DrawFieldGnomeDock()
        {
            var windows = scene.Items("windows").Where(w => w.S("state") != "closed").ToArray();
            string[] apps = scene.Items("dock").Select(x => x.Value()).Concat(windows.Select(w => w.S("app")))
                .Where(x => x.Length > 0).Distinct(StringComparer.Ordinal).Take(9).ToArray();
            if (apps.Length == 0) return;
            double pitch = 47, dockWidth = apps.Length * pitch + 20, left = (WidthUnits - dockWidth) / 2, top = HeightUnits - 53;
            Rounded(left, top, dockWidth, 47, "#E62B2B2F", 14);
            var targets = scene.Items("gnomeDockTargets").Select(x => x.Value()).ToArray();
            for (int i = 0; i < apps.Length; i++)
            {
                double x = left + 10 + i * pitch;
                Icon(apps[i], x + 5, top + 5, 33);
                if (windows.Any(w => w.S("app") == apps[i])) Rounded(x + 19, top + 40, 6, 3, "#F39B6C", 1.5);
                if (targets.Contains(apps[i]) || windows.Any(w => w.S("app") == apps[i]))
                    AddNotebookHit(new Rect(x, top + 2, pitch, 43), ExplorerPrefix + "gnome-dock", AppTitle(apps[i]), path: apps[i]);
            }
        }
    }
}
