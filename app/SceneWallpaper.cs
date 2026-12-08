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
        private static readonly Brush AttackText = Ink("#B8E99A"), ScreenSweep = Ink("#A8DF9A");
        private static readonly Brush AmberGlow = Glow("#FFF0A2"), GreenGlow = Glow("#BEFF8C"),
            PlumGlow = Glow("#FFB1DF"), SteamGlow = Glow("#DED6BC");
        private static readonly string[] AttackReferences =
            { "DDoS", "SYN FLOOD", "BRUTE FORCE", "DNS SPOOF", "MITM", "SQLi", "XSS", "SLOWLORIS" };
        private static readonly string[] DeskReferences = ReadReferences();
        private static readonly Random ReferencePicker = new Random();
        private static string lastReference, lastAttack;
        private static readonly DeskArtwork NightDesk = new DeskArtwork("lesson-desk");
        private static readonly DeskArtwork DayDesk = new DeskArtwork("lesson-day");
        private static readonly Lazy<PracticeArtwork> ExamCatalogArt =
            new Lazy<PracticeArtwork>(() => new PracticeArtwork("lesson-scene-exams"));
        private static readonly Dictionary<DeskSceneKind, Lazy<PracticeArtwork>> Artwork = new Dictionary<DeskSceneKind, Lazy<PracticeArtwork>>
        {
            { DeskSceneKind.Text, new Lazy<PracticeArtwork>(() => new PracticeArtwork("lesson-scene-text")) },
            { DeskSceneKind.Code, new Lazy<PracticeArtwork>(() => new PracticeArtwork("lesson-scene-code")) },
            { DeskSceneKind.Git, new Lazy<PracticeArtwork>(() => new PracticeArtwork("lesson-scene-git")) },
            { DeskSceneKind.Exam, new Lazy<PracticeArtwork>(() => new PracticeArtwork("lesson-scene-exam-active")) },
            { DeskSceneKind.ExamCatalog, ExamCatalogArt },
            { DeskSceneKind.Shortcuts, ExamCatalogArt }
        };
        private readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
        private readonly Stopwatch ambientClock = new Stopwatch(), activityClock = new Stopwatch();
        private const int MotionIdleMilliseconds = 6000;
        private DeskSceneKind scene;
        private bool lesson, motion;
        private Window owner;
        private Rect? artworkViewport;
        private Size artworkViewportSize;
        private string deskReference, attackReference;
        private FormattedText caption, attackCaption;
        private double captionScale, captionDpi, attackCaptionScale, attackCaptionDpi;
        private bool captionDay;
        internal string ReferenceLabel { get { return deskReference; } }
        internal string AttackReferenceLabel { get { return attackReference; } }

        private static Brush Ink(string color)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            return brush;
        }

        private static Brush Glow(string color)
        {
            var shade = (Color)ColorConverter.ConvertFromString(color);
            var brush = new RadialGradientBrush(shade, Color.FromArgb(0, shade.R, shade.G, shade.B));
            brush.Freeze();
            return brush;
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
            private const int AtlasWidth = 1280, AtlasHeight = 256, FigureWidth = 416;
            internal readonly BitmapSource Left, Right;

            internal PracticeArtwork(string name)
            {
                var image = Load(name);
                if (image == null || image.PixelWidth != AtlasWidth || image.PixelHeight != AtlasHeight) return;
                Left = Crop(image, new Int32Rect(0, 0, FigureWidth, AtlasHeight));
                Right = Crop(image, new Int32Rect(AtlasWidth - FigureWidth, 0, FigureWidth, AtlasHeight));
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
            timer.Interval = TimeSpan.FromMilliseconds(66);
            timer.Tick += delegate
            {
                UpdateMotion();
                if (timer.IsEnabled) InvalidateVisual();
            };
            IsVisibleChanged += delegate { UpdateMotion(); };
            Loaded += delegate
            {
                SystemParameters.StaticPropertyChanged += ParametersChanged;
                owner = Window.GetWindow(this);
                artworkViewport = null;
                if (owner != null)
                {
                    owner.StateChanged += OwnerChanged;
                    owner.Activated += OwnerChanged;
                    owner.Deactivated += OwnerChanged;
                    owner.LocationChanged += SceneViewportChanged;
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
                    owner.LocationChanged -= SceneViewportChanged;
                }
                owner = null;
                artworkViewport = null;
                StopMotion();
            };
        }

        private void ParametersChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "HighContrast" || args.PropertyName == "ClientAreaAnimation") RefreshVisibility();
            if (args.PropertyName == "WorkArea") SceneViewportChanged(sender, args);
        }

        private void OwnerChanged(object sender, EventArgs args)
        {
            SceneViewportChanged(sender, args);
            if (owner == null || !owner.IsActive || owner.WindowState == WindowState.Minimized) StopMotion();
            else UpdateMotion();
        }

        private void SceneViewportChanged(object sender, EventArgs args)
        {
            artworkViewport = null;
            InvalidateVisual();
        }

        internal void SetMotion(bool enabled)
        {
            if (enabled == motion) return;
            motion = enabled;
            if (enabled) WakeMotion();
            else StopMotion();
        }

        internal void WakeMotion()
        {
            if (!motion || scene == DeskSceneKind.None || !LiveArcadeStyle.AnimationEnabled ||
                owner != null && (!owner.IsActive || owner.WindowState == WindowState.Minimized)) return;
            activityClock.Restart();
            UpdateMotion();
        }

        private void StopMotion()
        {
            activityClock.Reset();
            if (!timer.IsEnabled) return;
            timer.Stop();
            ambientClock.Reset();
            InvalidateVisual();
        }

        private void UpdateMotion()
        {
            if (!IsLoaded) return;
            bool foreground = owner != null && owner.IsActive && owner.WindowState != WindowState.Minimized;
            if (!CanRunMotion(motion && scene != DeskSceneKind.None, IsVisible, foreground,
                LiveArcadeStyle.AnimationEnabled, activityClock.IsRunning ? activityClock.ElapsedMilliseconds : MotionIdleMilliseconds))
            {
                StopMotion();
                return;
            }
            if (!timer.IsEnabled)
            {
                ambientClock.Restart();
                timer.Start();
            }
        }

        internal static bool CanRunMotion(bool enabled, bool visible, bool foreground, bool animations, long millisecondsIdle)
        { return enabled && visible && foreground && animations && millisecondsIdle < MotionIdleMilliseconds; }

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
                deskReference = NextReference(DeskReferences, ref lastReference);
                caption = null;
            }
            attackReference = kind == DeskSceneKind.ExamCatalog || kind == DeskSceneKind.Shortcuts
                ? NextReference(AttackReferences, ref lastAttack) : null;
            attackCaption = null;
            scene = kind;
            lesson = activeLesson;
            RenderOptions.SetBitmapScalingMode(this,
                Artwork.ContainsKey(scene) ? BitmapScalingMode.HighQuality : BitmapScalingMode.NearestNeighbor);
            RefreshVisibility();
            WakeMotion();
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

        private static string NextReference(string[] references, ref string last)
        {
            lock (ReferencePicker)
            {
                var previous = last;
                var choices = Array.FindAll(references, label => label != previous);
                if (choices.Length == 0) choices = references;
                last = choices[ReferencePicker.Next(choices.Length)];
                return last;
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
            var view = ArtworkViewport();
            if (view.Width <= 0 || view.Height <= 0) return;
            bool shifted = view.TopLeft != new Point();
            if (shifted) dc.PushTransform(new TranslateTransform(view.X, view.Y));
            RenderScene(dc, new Rect(view.Size), LivePalette.IsLight);
            if (shifted) dc.Pop();
        }

        private Rect ArtworkViewport()
        {
            if (artworkViewport.HasValue && artworkViewportSize == RenderSize) return artworkViewport.Value;
            var view = new Rect(RenderSize);
            Rect workArea;
            if (owner != null && owner.WindowState == WindowState.Maximized &&
                PresentationSource.FromVisual(this) != null && Native.TryMonitorWorkArea(owner, out workArea))
            {
                // A custom maximized client can extend past the monitor's work area at scaled DPI.
                // Convert the native bounds to this surface before anchoring the artwork.
                var inside = Rect.Intersect(view, new Rect(PointFromScreen(workArea.TopLeft), PointFromScreen(workArea.BottomRight)));
                if (!inside.IsEmpty) view = inside;
            }
            artworkViewport = view;
            artworkViewportSize = RenderSize;
            return view;
        }

        private void RenderScene(DrawingContext dc, Rect view, bool day)
        {
            Lazy<PracticeArtwork> asset;
            if (Artwork.TryGetValue(scene, out asset) && asset.Value.Left != null)
            {
                DrawArtwork(dc, view, asset.Value, day);
                return;
            }
            if (!lesson) return;

            var background = day ? DayBackdrop : Brushes.Black;
            dc.DrawRectangle(background, null, view);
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
            double scale = height / art.Left.PixelHeight, edge = scale * art.Left.PixelWidth;
            dc.DrawImage(art.Left, new Rect(0, top, edge, height));
            dc.DrawImage(art.Right, new Rect(view.Right - edge, top, edge, height));

            if (attackReference != null) DrawAttackCaption(dc, top, scale);
            if (lesson && deskReference != null && attackReference == null)
            {
                double labelScale = Math.Min(1, view.Width / 1300);
                var label = new Rect(view.Width / 2 - 36 * labelScale, view.Bottom - 21 * labelScale,
                    72 * labelScale, 16 * labelScale);
                DrawCaption(dc, day, top, labelScale, label);
            }
            if (timer.IsEnabled)
                DrawArtworkMotion(dc, scene, view.Right - edge, top, scale, ambientClock.Elapsed.TotalSeconds);
        }

        private void DrawAttackCaption(DrawingContext dc, double top, double scale)
        {
            var area = new Rect(60 * scale, top + 57 * scale, 178 * scale, 108 * scale);
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (attackCaption == null || attackCaptionScale != scale || attackCaptionDpi != dpi)
            {
                attackCaptionScale = scale;
                attackCaptionDpi = dpi;
                double size = Math.Min(12, 21 * scale);
                attackCaption = new FormattedText(attackReference, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    LiveUiFont.TypingTypeface, size, AttackText, dpi);
                double width = area.Width * .9;
                if (attackCaption.Width > width) attackCaption.SetFontSize(size * width / attackCaption.Width);
            }
            dc.PushClip(new RectangleGeometry(area));
            dc.DrawText(attackCaption, new Point(area.X + (area.Width - attackCaption.Width) / 2,
                area.Y + (area.Height - attackCaption.Height) / 2));
            dc.Pop();
        }

        internal static void DrawArtworkMotion(DrawingContext dc, DeskSceneKind kind, double right, double top,
            double scale, double seconds)
        {
            double phase = seconds * (2 * Math.PI / 3.8);
            double pulse = .5 + .5 * Math.Sin(phase), alternate = .5 + .5 * Math.Cos(phase * 2);
            switch (kind)
            {
                case DeskSceneKind.Text:
                    LightDetail(dc, AmberGlow, .1 + .26 * alternate, 0, top, scale, 289, 180, 34, 20);
                    LightDetail(dc, GreenGlow, .08 + .48 * pulse, right, top, scale, 171, 181, 30, 14);
                    break;
                case DeskSceneKind.Code:
                    LightDetail(dc, GreenGlow, .11 + .38 * pulse, 0, top, scale, 161, 154, 34, 28);
                    PaintDetail(dc, ScreenSweep, .11 + .12 * alternate, right, top, scale, 274, 105 + 30 * pulse, 39, 2);
                    break;
                case DeskSceneKind.Git:
                    LightDetail(dc, AmberGlow, .12 + .38 * alternate, 0, top, scale, 206, 103, 44, 27);
                    LightDetail(dc, GreenGlow, .08 + .34 * pulse, right, top, scale, 274, 63, 39, 40);
                    break;
                case DeskSceneKind.Exam:
                    LightDetail(dc, AmberGlow, .08 + .30 * alternate, 0, top, scale, 309, 193, 26, 34);
                    for (int i = 0; i < 3; i++)
                    {
                        double drift = (seconds * .46 + .25 * i) % 1;
                        LightDetail(dc, SteamGlow, .44 * Math.Sin(Math.PI * drift), right, top, scale,
                            325 + 8 * Math.Sin(phase + i), 146 - 46 * drift, 18 + 10 * drift, 33);
                    }
                    break;
                case DeskSceneKind.ExamCatalog:
                case DeskSceneKind.Shortcuts:
                    PaintDetail(dc, ScreenSweep, .11 + .14 * alternate, 0, top, scale, 77, 66 + 84 * pulse, 145, 2);
                    LightDetail(dc, AmberGlow, .08 + .34 * pulse, right, top, scale, 306, 68, 61, 35);
                    LightDetail(dc, PlumGlow, .10 + .14 * alternate, 0, top, scale, 155, 204, 31, 14);
                    break;
            }
        }

        private static void LightDetail(DrawingContext dc, Brush ink, double opacity, double left, double top, double scale,
            double x, double y, double width, double height)
        {
            dc.PushOpacity(opacity);
            dc.DrawEllipse(ink, null, new Point(left + x * scale, top + y * scale), width * scale / 2, height * scale / 2);
            dc.Pop();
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
