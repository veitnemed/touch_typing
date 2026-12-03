using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TouchTypingStudio
{
    internal enum CultureScene { Network, Press, Keys, Lesson, Result, Archive }

    internal sealed class SceneWallpaper : Grid
    {
        private static readonly Dictionary<CultureScene, BitmapSource> Pictures = new Dictionary<CultureScene, BitmapSource>();
        private static readonly string[] Files = { "network", "press", "keys", "lesson", "result", "archive" };
        private readonly PracticeAtmosphere light = new PracticeAtmosphere();
        private static readonly Dictionary<int, BitmapSource> Sprites = new Dictionary<int, BitmapSource>();
        private static BitmapSource atlas;
        private bool reveal, practice, effects = true;
        internal CultureScene? Current { get; private set; }

        internal SceneWallpaper()
        {
            ClipToBounds = true;
            IsHitTestVisible = false;
            Focusable = false;
            Children.Add(light);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
            AutomationProperties.SetAutomationId(this, "CultureWallpaper");
            Loaded += delegate { SystemParameters.StaticPropertyChanged += ParametersChanged; RefreshVisibility(); };
            Unloaded += delegate { SystemParameters.StaticPropertyChanged -= ParametersChanged; };
        }

        private void ParametersChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "HighContrast") RefreshVisibility();
        }

        internal void RefreshVisibility()
        {
            Visibility = Current.HasValue && !LivePalette.IsLight && !SystemParameters.HighContrast
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private static BitmapSource Load(string name)
        {
            using (var stream = typeof(SceneWallpaper).Assembly.GetManifestResourceStream("TouchTyping.Arcade." + name + ".png"))
            {
                if (stream == null) return null;
                var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                frame.Freeze();
                return frame;
            }
        }

        internal static BitmapSource Picture(CultureScene scene)
        {
            BitmapSource frame;
            if (!Pictures.TryGetValue(scene, out frame))
            {
                frame = Load("wall-" + Files[(int)scene]);
                Pictures.Add(scene, frame);
            }
            return frame;
        }

        internal void ShowScene(CultureScene? scene, bool training = false)
        {
            if (Current != scene || practice != training)
            {
                Current = scene;
                practice = training;
                reveal = false;
                light.Visibility = training && effects ? Visibility.Visible : Visibility.Collapsed;
                if (training) light.Update(0, 0, "berry");
                AutomationProperties.SetName(this, scene.HasValue ? "Обои / " + Files[(int)scene.Value] : "");
                InvalidateVisual();
            }
            RefreshVisibility();
        }

        internal void SetProgress(int correct, int total, string palette)
        {
            if (!practice) return;
            light.Update(correct, total, palette);
            bool show = Current == CultureScene.Lesson && correct >= 5;
            if (show == reveal) return;
            reveal = show;
            InvalidateVisual();
        }

        internal void SetEffectsEnabled(bool enabled)
        {
            if (effects == enabled) return;
            effects = enabled;
            light.Visibility = practice && effects ? Visibility.Visible : Visibility.Collapsed;
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            var view = new Rect(RenderSize);
            if (!Current.HasValue || view.Width < 1 || view.Height < 1) return;
            if (practice && Current == CultureScene.Lesson)
            {
                DrawLessonDesk(dc, view);
                return;
            }
            var img = Picture(Current.Value);
            if (img == null) return;
            // Keep the entire board in view. Match the matte at the edges on taller or ultrawide windows.
            dc.DrawRectangle(Ui.Brush("#0B0B12"), null, view);
            double scale = Math.Min(view.Width / img.PixelWidth, view.Height / img.PixelHeight);
            double width = img.PixelWidth * scale, height = img.PixelHeight * scale;
            var area = new Rect((view.Width - width) / 2, (view.Height - height) / 2, width, height);
            // Catalog labels also scroll over the board. Keep the printed paper quieter there.
            dc.PushOpacity(Current == CultureScene.Press ? .38 : .68);
            dc.DrawImage(img, area);
            dc.Pop();
        }

        private void DrawLessonDesk(DrawingContext dc, Rect area)
        {
            dc.DrawRectangle(Ui.Brush("#030305"), null, area);
            double unit = Math.Max(.28, Math.Min(1, Math.Min(area.Width / 1100, area.Height / 570)));
            double floor = area.Bottom - 23 * unit;
            var purple = Ui.Brush("#694291");
            var edge = Ui.Brush("#C390ED");
            var dark = Ui.Brush("#31214B");
            var rail = new Pen(purple, 3 * unit);
            dc.DrawLine(rail, new Point(15*unit, floor), new Point(area.Right-15*unit, floor));
            dc.DrawLine(rail, new Point(3*unit, floor+12*unit), new Point(15*unit, floor));
            dc.DrawLine(rail,new Point(area.Right-15*unit,floor),new Point(area.Right-3*unit,floor+12*unit));
            for (int i = 0; i < 4; i++)
            {
                double x = (18 + 34*i) * unit, y = floor + (5 + i%2*4) * unit;
                dc.DrawRectangle(dark, null, new Rect(x, y, (18-i*2)*unit, 3*unit));
                dc.DrawRectangle(dark, null, new Rect(area.Right-x-16*unit, y, (18-i*2)*unit, 3*unit));
            }
            if (area.Height < 310 || area.Width < 520) return;
            double books = area.Right - 193*unit;
            PixelPlate.Frame(dc,new Rect(books,floor-11*unit,76*unit,10*unit),purple,dark,1.8*unit,unit);
            PixelPlate.Frame(dc,new Rect(books+9*unit,floor-20*unit,59*unit,8*unit),
                Ui.Brush("#559CB2"),Ui.Brush("#102D40"),1.4*unit,unit);
            PixelPlate.Frame(dc,new Rect(area.Right-23*unit-48*unit,floor-15*unit,48*unit,14*unit),
                purple,dark,1.8*unit,unit);
            PixelPlate.Frame(dc,new Rect(area.Right-55*unit,floor-58*unit,32*unit,43*unit),
                edge,dark,1.8*unit,1.4*unit);
            dc.DrawRectangle(dark,new Pen(edge,1.4*unit),new Rect(area.Right-23*unit,floor-51*unit,9*unit,16*unit));
            DrawSticker(dc,0,area.Right-52*unit,floor-52*unit,26*unit); // Onion badge on the mug.
            DrawSticker(dc,11,21*unit,floor-80*unit,82*unit); // Kali.
            DrawSticker(dc,20,104*unit,floor-74*unit,76*unit); // Tux.
            if (reveal) DrawSticker(dc,15,area.Right-109*unit,floor-72*unit,64*unit);
        }

        private static void DrawSticker(DrawingContext dc, int index, double x, double y, double size)
        {
            BitmapSource sprite;
            if (!Sprites.TryGetValue(index, out sprite))
            {
                if (atlas == null) atlas = Load("underground");
                if (atlas == null) return;
                sprite = new CroppedBitmap(atlas, new Int32Rect(index%8*96,index/8*96,96,96));
                sprite.Freeze();
                Sprites.Add(index,sprite);
            }
            dc.DrawImage(sprite, new Rect(x,y,size,size));
        }
    }
}
