using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        // A separate renderer has its own viewport and no commands, so painting
        // a thumbnail cannot change the live window's scroll or register hits.
        private void DrawFieldWindowPreview(Data window, Rect target)
        {
            if (target.Width <= 1 || target.Height <= 1) return;
            const double sourceWidth = 825, sourceHeight = 374;
            double scale = Math.Min(target.Width / sourceWidth, target.Height / sourceHeight);
            double x = target.X + (target.Width - sourceWidth * scale) / 2;
            double y = target.Y + (target.Height - sourceHeight * scale) / 2;
            var preview = new LabSceneView();
            preview.scene = scene; preview.classApp = classApp; preview.context = context;
            preview.FieldFinished = FieldFinished;
            preview.ExplorerStartFrame(); preview.NotebookStartFrame(1, 0, 0);
            context.PushClip(new RectangleGeometry(target));
            context.PushTransform(new TranslateTransform(x, y));
            context.PushTransform(new ScaleTransform(scale, scale));
            try
            {
                if (scene.S("desktopStyle") == "win10") preview.DrawWindows10Window(window, new Rect(0, 0, sourceWidth, sourceHeight));
                else preview.DrawWindow(window, new Rect(0, 0, sourceWidth, sourceHeight));
            }
            finally { context.Pop(); context.Pop(); context.Pop(); preview.context = null; }
        }

        private string FieldWindowTitle(Data window)
        {
            return window.S("app") == "files" ? FilesCaption(window, scene.S("desktopStyle") == "win10") +
                (scene.S("desktopStyle") == "win10" ? " — Проводник" : " — Файлы") : window.S("title", AppTitle(window.S("app")));
        }

        private void DrawFieldWindowsSwitcher(Data[] windows, double width, double height)
        {
            int selected = Array.FindIndex(windows, w => w.S("id") == scene.S("switchTarget"));
            int count = Math.Min(windows.Length, Math.Max(1, Math.Min(6, (int)((width - 48) / 150))));
            int first = Math.Max(0, Math.Min(Math.Max(0, windows.Length - count), selected - count + 1));
            double tileWidth = Math.Min(188, Math.Max(110, (width - 48) / count - 8));
            double previewHeight = tileWidth * 374 / 825;
            double panelWidth = count * (tileWidth + 8) + 16, panelHeight = previewHeight + 54;
            double x = Math.Max(8, (width - panelWidth) / 2), y = Math.Max(8, (height - panelHeight) / 2);
            Rectangle(0, 0, width, height, "#79050B14");
            Rounded(x, y, panelWidth, panelHeight, "#F0212B38", 8);
            for (int i = first; i < first + count; i++)
            {
                Data window = windows[i]; double tx = x + 12 + (i - first) * (tileWidth + 8);
                bool chosen = i == selected;
                Rounded(tx - 2, y + 9, tileWidth + 4, previewHeight + 30, chosen ? "#99C8ED" : "#546678", 3);
                Rectangle(tx, y + 11, tileWidth, previewHeight + 26, "#202B39");
                DrawFieldWindowPreview(window, new Rect(tx + 2, y + 13, tileWidth - 4, previewHeight - 2));
                WindowsAppIcon(window.S("app"), tx + 5, y + previewHeight + 17, 15);
                Text(FieldWindowTitle(window), tx + 25, y + previewHeight + 17, 12, "#F0F5F9", tileWidth - 31);
            }
        }
    }
}
