using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal sealed class SceneWallpaper : FrameworkElement
    {
        private static readonly BitmapSource Left = Load("lesson-desk-left");
        private static readonly BitmapSource Rail = Load("lesson-desk-rail");
        private static readonly BitmapSource Right = Load("lesson-desk-right");
        private static readonly Int32Rect SteamArea = new Int32Rect(137, 0, 27, 37);
        private static readonly Int32Rect ChirpArea = new Int32Rect(224, 18, 30, 39);
        private static readonly Color DayPaper = Color.FromRgb(245, 247, 252);
        private static readonly Brush DayBackdrop = new SolidColorBrush(DayPaper);
        private static readonly DeskArtwork NightDesk = new DeskArtwork(Left, Rail, Right);
        private static readonly Lazy<DeskArtwork> DayDesk = new Lazy<DeskArtwork>(() =>
            new DeskArtwork(ToDaylight(Left), ToDaylight(Rail), ToDaylight(Right)));
        private readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
        private bool lesson, motion;
        private int frame;
        private Window owner;

        private sealed class DeskArtwork
        {
            internal readonly BitmapSource Left, Rail, Right, Steam, Chirp;

            internal DeskArtwork(BitmapSource left, BitmapSource rail, BitmapSource right)
            {
                Left = left;
                Rail = rail;
                Right = right;
                Steam = Crop(right, SteamArea);
                Chirp = Crop(left, ChirpArea);
            }
        }

        private static BitmapSource ToDaylight(BitmapSource image)
        {
            if (image == null) return null;
            var source = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            int stride = source.PixelWidth * 4;
            var pixels = new byte[stride * source.PixelHeight];
            source.CopyPixels(pixels, stride, 0);
            // Same difference blend as GTK. Black blends into the paper; the
            // painted details become saturated daylight colors at their old coordinates.
            for (int i = 0; i < pixels.Length; i += 4)
            {
                pixels[i] = (byte)Math.Abs(DayPaper.B - pixels[i]);
                pixels[i + 1] = (byte)Math.Abs(DayPaper.G - pixels[i + 1]);
                pixels[i + 2] = (byte)Math.Abs(DayPaper.R - pixels[i + 2]);
            }
            var daylight = BitmapSource.Create(source.PixelWidth, source.PixelHeight, source.DpiX, source.DpiY,
                PixelFormats.Bgra32, null, pixels, stride);
            daylight.Freeze();
            return daylight;
        }

        private static BitmapSource Crop(BitmapSource image, Int32Rect area)
        {
            if (image == null) return null;
            var part = new CroppedBitmap(image, area);
            part.Freeze();
            return part;
        }

        internal SceneWallpaper()
        {
            Visibility = Visibility.Collapsed;
            ClipToBounds = true;
            IsHitTestVisible = false;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
            AutomationProperties.SetAutomationId(this, "TypingDesk");
            timer.Interval = TimeSpan.FromMilliseconds(160);
            timer.Tick += delegate { frame = (frame + 1) % 40; InvalidateVisual(); };
            IsVisibleChanged += delegate { UpdateMotion(); };
            Loaded += delegate
            {
                SystemParameters.StaticPropertyChanged += ParametersChanged;
                owner = Window.GetWindow(this);
                if (owner != null) owner.StateChanged += OwnerChanged;
                RefreshVisibility();
            };
            Unloaded += delegate
            {
                SystemParameters.StaticPropertyChanged -= ParametersChanged;
                if (owner != null) owner.StateChanged -= OwnerChanged;
                owner = null;
                timer.Stop();
            };
        }

        private void ParametersChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "HighContrast" || args.PropertyName == "ClientAreaAnimation") RefreshVisibility();
        }

        private void OwnerChanged(object sender, EventArgs args) { UpdateMotion(); }

        internal void SetMotion(bool enabled)
        {
            if (enabled == motion) return;
            motion = enabled;
            UpdateMotion();
        }

        private void UpdateMotion()
        {
            bool run = IsLoaded && IsVisible && motion && lesson && owner != null &&
                owner.WindowState != WindowState.Minimized && LiveArcadeStyle.AnimationEnabled;
            if (run == timer.IsEnabled) return;
            if (run) timer.Start();
            else { timer.Stop(); frame = 0; InvalidateVisual(); }
        }

        internal void RefreshVisibility()
        {
            Visibility = lesson && !SystemParameters.HighContrast
                ? Visibility.Visible : Visibility.Collapsed;
            InvalidateVisual();
            UpdateMotion();
        }

        internal void SetLesson(bool active)
        {
            lesson = active;
            RefreshVisibility();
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

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            var view = new Rect(RenderSize);
            var day = LivePalette.IsLight;
            var background = day ? DayBackdrop : Brushes.Black;
            dc.DrawRectangle(background, null, view);
            var desk = day ? DayDesk.Value : NightDesk;
            if (desk.Left == null || desk.Rail == null || desk.Right == null || view.Width <= 0 || view.Height <= 0) return;

            var referenceWidth = desk.Left.PixelWidth + desk.Rail.PixelWidth + desk.Right.PixelWidth;
            var scale = Math.Min(view.Width / referenceWidth, view.Height / 660);
            var leftWidth = desk.Left.PixelWidth * scale;
            var rightWidth = desk.Right.PixelWidth * scale;
            var leftHeight = desk.Left.PixelHeight * scale;
            var rightHeight = desk.Right.PixelHeight * scale;
            var railHeight = desk.Rail.PixelHeight * scale;
            dc.DrawImage(desk.Left, new Rect(0, view.Bottom - leftHeight, leftWidth, leftHeight));
            dc.DrawImage(desk.Rail, new Rect(leftWidth, view.Bottom - railHeight, view.Width - leftWidth - rightWidth, railHeight));
            dc.DrawImage(desk.Right, new Rect(view.Right - rightWidth, view.Bottom - rightHeight, rightWidth, rightHeight));
            if (!timer.IsEnabled) return;
            // Keep the original painted details. Only the wisp and the penguin's three marks move.
            double wave = Math.Sin(frame * Math.PI / 10);
            DrawDetail(dc, desk.Steam, SteamArea, background, view.Right-rightWidth, view.Bottom-rightHeight, scale,
                wave * 2, -1.5 + wave * 1.5, .76 + .18 * wave);
            double chirp = frame < 8 ? Math.Sin(frame * Math.PI / 8) : 0;
            DrawDetail(dc, desk.Chirp, ChirpArea, background, 0, view.Bottom-leftHeight, scale,
                chirp * 3, -chirp * 2, .75 + .25 * chirp);
        }

        private static void DrawDetail(DrawingContext dc, BitmapSource cropped, Int32Rect area, Brush background,
            double x, double y, double scale, double dx, double dy, double opacity)
        {
            if (cropped == null) return;
            var clip = new Rect(x + scale*area.X, y + scale*area.Y, scale*area.Width, scale*area.Height);
            dc.PushClip(new RectangleGeometry(clip));
            dc.DrawRectangle(background, null, clip);
            clip.Offset(dx*scale, dy*scale);
            dc.PushOpacity(opacity);
            dc.DrawImage(cropped, clip);
            dc.Pop();
            dc.Pop();
        }
    }
}
