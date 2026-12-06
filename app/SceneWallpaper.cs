using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal enum DeskSceneKind { None, Classic, Text, Code, Git, Exam, ExamCatalog, Shortcuts }

    internal sealed class SceneWallpaper : FrameworkElement
    {
        private static readonly Int32Rect SteamArea = new Int32Rect(137, 0, 27, 37);
        private static readonly Int32Rect ChirpArea = new Int32Rect(224, 18, 30, 39);
        private static readonly Color DayColor = Color.FromRgb(245, 247, 252);
        private static readonly Brush DayBackdrop = new SolidColorBrush(DayColor);
        private static readonly Brush DayPlaque = Ink("#455e65"), DayLetters = Ink("#fff5d8");
        private static readonly Brush NightScreen = Ink("#0a0b15"), NightLetters = Ink("#e1edff");
        private static readonly Brush Lamp = Ink("#fff3be"), Wake = Ink("#ecfbf8"), Ripple = Ink("#edfef6");
        private static readonly Brush Glint = Ink("#fff1bf"), ScreenCursor = Ink("#83efdb"), Led = Ink("#c3fbff");
        private static readonly Brush SecondLed = Ink("#eea5ff"), Leaf = Ink("#c0ffe8");
        private static readonly string[] DeskReferences = ReadReferences();
        private static readonly Random ReferencePicker = new Random();
        private static string lastReference;
        private static readonly DeskArtwork NightDesk = new DeskArtwork("lesson-desk");
        private static readonly DeskArtwork DayDesk = new DeskArtwork("lesson-day");
        private static readonly Lazy<PracticeArtwork> ExamCatalogArt =
            new Lazy<PracticeArtwork>(() => new PracticeArtwork("lesson-scene-exams", 0));
        private static readonly Dictionary<DeskSceneKind, Lazy<PracticeArtwork>> Artwork = new Dictionary<DeskSceneKind, Lazy<PracticeArtwork>>
        {
            { DeskSceneKind.Text, new Lazy<PracticeArtwork>(() => new PracticeArtwork("lesson-scene-text", .38)) },
            { DeskSceneKind.Code, new Lazy<PracticeArtwork>(() => new PracticeArtwork("lesson-scene-code", .45)) },
            { DeskSceneKind.Git, new Lazy<PracticeArtwork>(() => new PracticeArtwork("lesson-scene-git", .49)) },
            { DeskSceneKind.Exam, new Lazy<PracticeArtwork>(() => new PracticeArtwork("lesson-scene-exam-active", .16)) },
            { DeskSceneKind.ExamCatalog, ExamCatalogArt },
            { DeskSceneKind.Shortcuts, ExamCatalogArt }
        };
        private static readonly Brush DayArtBlend = ArtBlend(DayColor), NightArtBlend = ArtBlend(Colors.Black);
        private readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
        private readonly Stopwatch ambientClock = new Stopwatch();
        private DeskSceneKind scene;
        private bool lesson, motion;
        private Window owner;
        private string deskReference;
        private FormattedText caption;
        private double captionScale, captionDpi;
        private bool captionDay;
        internal string ReferenceLabel { get { return deskReference; } }

        private static Brush Ink(string color)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            return brush;
        }

        private static Brush ArtFade(Point start, Point end, params GradientStop[] stops)
        {
            var brush = new LinearGradientBrush(new GradientStopCollection(stops), start, end);
            brush.Freeze();
            return brush;
        }

        private static Brush ArtBlend(Color surface)
        {
            var clear = Color.FromArgb(0, surface.R, surface.G, surface.B);
            return ArtFade(new Point(0, 0), new Point(0, 1), new GradientStop(surface, 0), new GradientStop(clear, 1));
        }

        private sealed class DeskArtwork
        {
            internal readonly BitmapSource Left, Rail, Right, Steam, Chirp;

            internal DeskArtwork(string prefix)
            {
                Left = Load(prefix + "-left");
                Rail = Load(prefix + "-rail");
                Right = Load(prefix + "-right");
                Steam = Crop(Right, SteamArea);
                Chirp = Crop(Left, ChirpArea);
            }
        }

        private sealed class PracticeArtwork
        {
            internal readonly BitmapSource Left, Rail, Right;

            internal PracticeArtwork(string name, double topTrim)
            {
                var image = Load(name);
                if (image == null) return;
                int top = (int)(image.PixelHeight * topTrim), height = image.PixelHeight - top;
                int edge = (int)(image.PixelWidth * .36), farEdge = image.PixelWidth - edge;
                // Keep the side artwork proportional. Only the quieter center stretches to fill the window.
                Left = Crop(image, new Int32Rect(0, top, edge, height));
                Rail = Crop(image, new Int32Rect(edge, top, farEdge - edge, height));
                Right = Crop(image, new Int32Rect(farEdge, top, edge, height));
            }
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
            timer.Interval = TimeSpan.FromMilliseconds(50);
            timer.Tick += delegate { InvalidateVisual(); };
            IsVisibleChanged += delegate { UpdateMotion(); };
            Loaded += delegate
            {
                SystemParameters.StaticPropertyChanged += ParametersChanged;
                owner = Window.GetWindow(this);
                if (owner != null)
                {
                    owner.StateChanged += OwnerChanged;
                    owner.Activated += OwnerChanged;
                    owner.Deactivated += OwnerChanged;
                }
                RefreshVisibility();
            };
            Unloaded += delegate
            {
                SystemParameters.StaticPropertyChanged -= ParametersChanged;
                if (owner != null)
                {
                    owner.StateChanged -= OwnerChanged;
                    owner.Activated -= OwnerChanged;
                    owner.Deactivated -= OwnerChanged;
                }
                owner = null;
                timer.Stop();
                ambientClock.Reset();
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
                owner.IsActive && owner.WindowState != WindowState.Minimized && LiveArcadeStyle.AnimationEnabled;
            if (run == timer.IsEnabled) return;
            if (run) { ambientClock.Restart(); timer.Start(); }
            else { timer.Stop(); ambientClock.Reset(); InvalidateVisual(); }
        }

        internal void RefreshVisibility()
        {
            Visibility = scene != DeskSceneKind.None && !SystemParameters.HighContrast
                ? Visibility.Visible : Visibility.Collapsed;
            InvalidateVisual();
            UpdateMotion();
        }

        internal void SetScene(DeskSceneKind kind, bool activeLesson = false)
        {
            if (scene == kind && lesson == activeLesson) return;
            if (activeLesson)
            {
                deskReference = NextReference();
                caption = null;
            }
            scene = kind;
            lesson = activeLesson;
            RefreshVisibility();
        }

        private static string[] ReadReferences()
        {
            using (var stream = typeof(SceneWallpaper).Assembly.GetManifestResourceStream("TouchTyping.Arcade.desk-references.txt"))
            {
                if (stream != null)
                    using (var reader = new StreamReader(stream))
                    {
                        var labels = reader.ReadToEnd().Split('\n')
                            .Where(line => line.IndexOf('|') > 0 && !line.StartsWith("#", StringComparison.Ordinal))
                            .Select(line => line.Substring(0, line.IndexOf('|')).Trim()).ToArray();
                        if (labels.Length > 0) return labels;
                    }
            }
            return new[] { "TUX", "ELIZA" };
        }

        private static string NextReference()
        {
            lock (ReferencePicker)
            {
                var choices = Array.FindAll(DeskReferences, label => label != lastReference);
                if (choices.Length == 0) choices = DeskReferences;
                lastReference = choices[ReferencePicker.Next(choices.Length)];
                return lastReference;
            }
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
            if (view.Width <= 0 || view.Height <= 0) return;

            Lazy<PracticeArtwork> asset;
            if (Artwork.TryGetValue(scene, out asset) && asset.Value.Left != null)
            {
                DrawArtwork(dc, view, asset.Value, day);
                return;
            }
            if (!lesson) return;

            var desk = day ? DayDesk : NightDesk;
            if (desk.Left == null || desk.Rail == null || desk.Right == null) return;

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
            if (deskReference != null) DrawCaption(dc, day, view.Bottom - leftHeight, scale);
            if (!timer.IsEnabled) return;
            double phase = 2 * Math.PI * (ambientClock.Elapsed.TotalSeconds % 6) / 6;
            double wave = Math.Sin(phase);
            DrawDetail(dc, desk.Steam, SteamArea, background, view.Right-rightWidth, view.Bottom-rightHeight, scale,
                wave * 2, -1.5 + wave * 1.5, .76 + .18 * wave);
            double chirp = (.5 + .5 * Math.Cos(phase)) * (.5 + .5 * Math.Cos(phase));
            DrawDetail(dc, desk.Chirp, ChirpArea, background, 0, view.Bottom-leftHeight, scale,
                chirp * 3, -chirp * 2, .75 + .25 * chirp);
            DrawMotion(dc, day, view.Right - rightWidth, view.Bottom - leftHeight,
                view.Bottom - rightHeight, scale, phase);
        }

        private void DrawArtwork(DrawingContext dc, Rect view, PracticeArtwork art, bool day)
        {
            // Match the footprint of the original 1280 × 145 desk scene.
            double height = 145 * Math.Min(view.Width / 1280, view.Height / 660);
            double top = view.Bottom - height;
            double edge = Math.Min(view.Width / 2, height * art.Left.PixelWidth / art.Left.PixelHeight);
            dc.DrawImage(art.Left, new Rect(0, top, edge, height));
            dc.DrawImage(art.Rail, new Rect(edge, top, view.Width - 2 * edge, height));
            dc.DrawImage(art.Right, new Rect(view.Right - edge, top, edge, height));
            dc.DrawRectangle(day ? DayArtBlend : NightArtBlend, null,
                new Rect(0, top, view.Width, height * (day ? .22 : .16)));

            if (!lesson || deskReference == null) return;
            double labelScale = Math.Min(1, view.Width / 1300);
            var label = new Rect(view.Width / 2 - 36 * labelScale, view.Bottom - 21 * labelScale,
                72 * labelScale, 16 * labelScale);
            DrawCaption(dc, day, top, labelScale, label);
            if (timer.IsEnabled)
            {
                double pulse = .5 + .5 * Math.Sin(ambientClock.Elapsed.TotalSeconds * Math.PI);
                var tint = day ? Glint : ScreenCursor;
                PaintDetail(dc, tint, .22 + .48 * pulse, 0, top, 1, view.Width * .22, height * .90, 5, 2);
                PaintDetail(dc, tint, .18 + .45 * (1 - pulse), 0, top, 1, view.Width * .82, height * .88, 5, 2);
            }
        }

        private void DrawCaption(DrawingContext dc, bool day, double top, double scale, Rect? placement = null)
        {
            var area = placement ?? (day ? new Rect(31 * scale, top + 72 * scale, 64 * scale, 13 * scale) :
                new Rect(58 * scale, top + 26 * scale, 63 * scale, 29 * scale));
            dc.DrawRectangle(day ? DayPlaque : NightScreen, null, area);
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (caption == null || captionScale != scale || captionDpi != dpi || captionDay != day)
            {
                captionScale = scale;
                captionDpi = dpi;
                captionDay = day;
                double size = (day ? 11.5 : 13) * scale;
                var ink = day ? DayLetters : NightLetters;
                caption = new FormattedText(deskReference, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    LiveUiFont.TypingTypeface, size, ink, dpi);
                var available = 58 * scale;
                if (caption.Width > available)
                    caption.SetFontSize(size * available / caption.Width);
            }
            dc.PushClip(new RectangleGeometry(area));
            dc.DrawText(caption, new Point(area.X + (area.Width - caption.Width) / 2,
                area.Y + (area.Height - caption.Height) / 2));
            dc.Pop();
        }

        private static void DrawMotion(DrawingContext dc, bool day, double right, double leftTop, double rightTop,
            double size, double phase)
        {
            var swell = .5 + .5 * Math.Sin(phase);
            var pulse = .5 + .5 * Math.Sin(phase * 2);
            if (day)
            {
                PaintDetail(dc, Lamp, .28 + .36 * swell, right, rightTop, size, 214 + 7 * swell, 53, 7, 8);
                PaintDetail(dc, Wake, .20 + .48 * pulse, right, rightTop, size, 99 + 4 * swell, 111, 7 + 3 * pulse, 2);
                PaintDetail(dc, Ripple, .19 + .38 * swell, right, rightTop, size, 119 - 4 * swell, 123, 9, 2);
                PaintDetail(dc, Glint, .16 + .58 * pulse, 0, leftTop, size, 182, 63, 4, 3);
            }
            else
            {
                PaintDetail(dc, ScreenCursor, .15 + .53 * pulse, 0, leftTop, size, 62, 49, 6, 2);
                PaintDetail(dc, Led, .17 + .67 * swell, 0, leftTop, size, 66, 94, 3, 2);
                PaintDetail(dc, SecondLed, .13 + .60 * (1 - swell), 0, leftTop, size, 73, 94, 3, 2);
                PaintDetail(dc, Leaf, .10 + .40 * pulse, right, rightTop, size, 273 - 3 * swell, 34, 4, 2);
            }
        }

        private static void PaintDetail(DrawingContext dc, Brush ink, double opacity, double left, double top,
            double scale, double x, double y, double width, double height)
        {
            dc.PushOpacity(opacity);
            dc.DrawRectangle(ink, null, new Rect(left + x * scale, top + y * scale, width * scale, height * scale));
            dc.Pop();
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
