using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed class InterfaceScale
    {
        internal static readonly int[] Percentages = { 0, 60, 65, 70, 75, 80, 85, 90, 95, 100, 105, 110, 115, 120, 125 };
        private readonly Window window;
        private readonly ScaleTransform scale;
        private readonly string path;

        internal int Percent { get; private set; }
        internal bool SaveFailed { get; private set; }
        internal event Action Changed;
        internal double Factor { get { return scale.ScaleX; } }

        internal InterfaceScale(Window window, FrameworkElement root, bool persistent = true)
        {
            this.window = window;
            var profile = Environment.GetEnvironmentVariable("NABIRASHKA_DEV_PROFILE");
            var folder = !string.IsNullOrEmpty(profile) && Path.IsPathRooted(profile) ? profile :
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            path = persistent ? Path.Combine(folder, "TouchTypingStudio", "interface-scale") : null;
            Percent = ReadPercent();
            scale = new ScaleTransform(1, 1);
            root.LayoutTransform = scale;
            window.SizeChanged += delegate { Apply(); };
            window.Loaded += delegate { Apply(); };
        }

        internal static double FittedScale(int percent, double width, double height)
        {
            double requested = (percent == 0 ? 100 : percent) / 100d;
            return Math.Max(0.35, Math.Min(requested, Math.Min(width / 960, height / 620)));
        }

        private void Apply()
        {
            if (window.ActualWidth <= 0 || window.ActualHeight <= 0) return;
            var value = FittedScale(Percent, window.ActualWidth, window.ActualHeight);
            if (Math.Abs(scale.ScaleX - value) < 0.005) return;
            scale.ScaleX = value;
            scale.ScaleY = value;
            var notify = Changed;
            if (notify != null) notify();
        }

        private int ReadPercent()
        {
            if (path == null) return 0;
            try
            {
                int value;
                return int.TryParse(File.ReadAllText(path), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) &&
                    Array.IndexOf(Percentages, value) >= 0 ? value : 0;
            }
            catch (IOException) { return 0; }
            catch (UnauthorizedAccessException) { return 0; }
        }

        internal void SetPercent(int value)
        {
            if (Array.IndexOf(Percentages, value) < 0 || (Percent == value && !SaveFailed)) return;
            SaveFailed = false;
            Percent = value;
            Apply();
            if (path == null) return;
            string staged = path + "." + Guid.NewGuid().ToString("N");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(staged, value.ToString(CultureInfo.InvariantCulture) + "\n");
                if (File.Exists(path)) File.Replace(staged, path, null);
                else File.Move(staged, path);
            }
            catch (IOException) { SaveFailed = true; }
            catch (UnauthorizedAccessException) { SaveFailed = true; }
            finally
            {
                try { File.Delete(staged); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
