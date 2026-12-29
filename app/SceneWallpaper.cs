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

namespace TouchTypingStudio
{
    internal enum DeskSceneKind { None, Classic, Text, Code, Git, Exam, ExamCatalog, Shortcuts, TypingExam, TypingExamCatalog }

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
        // The photos and captions are retained by the parent. A moving lamp on one
        // side must not invalidate the scaled artwork or the large empty centre.
        private readonly DrawingVisual leftMotion = new DrawingVisual(), rightMotion = new DrawingVisual();
        private readonly Stopwatch ambientClock = new Stopwatch(), activityClock = new Stopwatch();
        private long lastFrame;
        private const int MotionIdleMilliseconds = 6000;
        private DeskSceneKind scene;
        private bool lesson, motion;
        private double examDawn;
        private DrawingGroup examHorizonCache;
        private Size examHorizonSize;
        private bool cachedExamLight;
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
            AddVisualChild(leftMotion);
            AddVisualChild(rightMotion);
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

        protected override int VisualChildrenCount { get { return 2; } }
        protected override Visual GetVisualChild(int index)
        {
            if (index == 0) return leftMotion;
            if (index == 1) return rightMotion;
            throw new ArgumentOutOfRangeException("index");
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
            if (!ambientClock.IsRunning) UpdateMotion();
        }

        private void StopMotion()
        {
            activityClock.Reset();
            if (!ambientClock.IsRunning) return;
            CompositionTarget.Rendering -= Animate;
            ambientClock.Reset();
            using (leftMotion.RenderOpen()) { }
            using (rightMotion.RenderOpen()) { }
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
            if (!ambientClock.IsRunning)
            {
                ambientClock.Restart();
                lastFrame = 0;
                CompositionTarget.Rendering += Animate;
            }
        }

        private void Animate(object sender, EventArgs args)
        {
            if (!ambientClock.IsRunning) return;
            if (activityClock.ElapsedMilliseconds >= MotionIdleMilliseconds)
            {
                StopMotion();
                return;
            }
            if (!LiveArcadeStyle.FrameDue(args, ref lastFrame, ambient: true)) return;
            var view = ArtworkViewport();
            using (var left = leftMotion.RenderOpen())
            using (var right = rightMotion.RenderOpen())
            {
                if (view.Width <= 0 || view.Height <= 0) return;
                RenderScene(left, new Rect(view.Size), LivePalette.IsLight, right);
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

        internal void SetExamProgress(int passed, int total, bool started = false)
        {
            double progress = started && passed == 0 ? .4 : passed;
            bool complete = !started && total > 0 && passed == total;
            double dawn = complete ? 1 : progress / (Math.Max(1, total) + .8);
            if (examDawn == dawn) return;
            examDawn = dawn;
            examHorizonCache = null;
            InvalidateVisual();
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
            leftMotion.Offset = rightMotion.Offset = (Vector)view.TopLeft;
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

        private void RenderScene(DrawingContext dc, Rect view, bool day, DrawingContext rightLayer = null)
        {
            // A composition frame only records tiny animated details in the two child visuals.
            if (scene == DeskSceneKind.TypingExam || scene == DeskSceneKind.TypingExamCatalog)
            {
                bool light = scene == DeskSceneKind.TypingExam;
                if (rightLayer == null) DrawExamHorizon(dc, view, light);
                else DrawExamMotion(rightLayer, view, light, ambientClock.Elapsed.TotalSeconds);
                return;
            }
            Lazy<PracticeArtwork> asset;
            if (Artwork.TryGetValue(scene, out asset) && asset.Value.Left != null)
            {
                DrawArtwork(dc, view, asset.Value, day, rightLayer);
                return;
            }
            if (!lesson) return;

            var background = day ? DayBackdrop : Brushes.Black;
            if (rightLayer == null) dc.DrawRectangle(background, null, view);
            var desk = day ? DayDesk : NightDesk;
            if (desk.Left == null || desk.Rail == null || desk.Right == null) return;

            var referenceWidth = desk.Left.PixelWidth + desk.Rail.PixelWidth + desk.Right.PixelWidth;
            var scale = Math.Min(view.Width / referenceWidth, view.Height / 660);
            var leftWidth = desk.Left.PixelWidth * scale;
            var rightWidth = desk.Right.PixelWidth * scale;
            var leftHeight = desk.Left.PixelHeight * scale;
            var rightHeight = desk.Right.PixelHeight * scale;
            var railHeight = desk.Rail.PixelHeight * scale;
            if (rightLayer == null)
            {
                dc.DrawImage(desk.Left, new Rect(0, view.Bottom - leftHeight, leftWidth, leftHeight));
                dc.DrawImage(desk.Rail, new Rect(leftWidth, view.Bottom - railHeight, view.Width - leftWidth - rightWidth, railHeight));
                dc.DrawImage(desk.Right, new Rect(view.Right - rightWidth, view.Bottom - rightHeight, rightWidth, rightHeight));
                if (deskReference != null) DrawCaption(dc, day, view.Bottom - leftHeight, scale);
                return;
            }
            double phase = 2 * Math.PI * (ambientClock.Elapsed.TotalSeconds % 6) / 6;
            double wave = Math.Sin(phase);
            DrawDetail(rightLayer, desk.Steam, SteamArea, background, view.Right-rightWidth, view.Bottom-rightHeight, scale,
                wave * 2, -1.5 + wave * 1.5, .76 + .18 * wave);
            double chirp = (.5 + .5 * Math.Cos(phase)) * (.5 + .5 * Math.Cos(phase));
            DrawDetail(dc, desk.Chirp, ChirpArea, background, 0, view.Bottom-leftHeight, scale,
                chirp * 3, -chirp * 2, .75 + .25 * chirp);
            DrawMotion(dc, rightLayer, day, view.Right - rightWidth, view.Bottom - leftHeight,
                view.Bottom - rightHeight, scale, phase);
        }

        private void DrawExamHorizon(DrawingContext dc, Rect view, bool light)
        {
            if (examHorizonCache == null || examHorizonSize != view.Size || cachedExamLight != light)
            {
                var drawing = new DrawingGroup();
                using (var context = drawing.Open()) DrawExamHorizonCore(context, view, light);
                drawing.Freeze();
                examHorizonCache = drawing;
                examHorizonSize = view.Size; cachedExamLight = light;
            }
            dc.DrawDrawing(examHorizonCache);
        }

        private static readonly Brush ExamNightGlow = Glow("#FFC28A"), ExamDayGlow = Glow("#CF8057");
        private static readonly Brush ExamNightGlint = Ink("#FFD29A"), ExamDayGlint = Ink("#B8785C");

        private static void DrawExamMotion(DrawingContext dc, Rect view, bool light, double seconds)
        {
            double h = Math.Min(view.Height * .24, Math.Max(55, 145 * Math.Min(view.Width / 1280, view.Height / 660)));
            double top = view.Bottom - h, w = view.Width;
            double pulse = .5 + .5 * Math.Sin(seconds * 2 * Math.PI / 6);
            dc.PushOpacity((light ? .10 : .15) + (light ? .10 : .14) * pulse);
            dc.DrawRectangle(light ? ExamDayGlow : ExamNightGlow, null, new Rect(.827 * w, top + .30 * h, .08 * w, .42 * h));
            dc.Pop();
            dc.PushOpacity((light ? .14 : .19) + (light ? .14 : .18) * pulse);
            var ink = light ? ExamDayGlint : ExamNightGlint;
            double[] lines = { .782,.846,.027, .752,.882,.018, .777,.920,.028 };
            for (int i = 0; i < lines.Length; i += 3)
                dc.DrawRectangle(ink, null, new Rect(lines[i] * w, top + lines[i + 1] * h, lines[i + 2] * w, Math.Max(.7, h * .007)));
            dc.Pop();
        }

        private void DrawExamHorizonCore(DrawingContext dc, Rect view, bool light)
        {
            double h = Math.Min(view.Height * .24, Math.Max(55, 145 * Math.Min(view.Width / 1280, view.Height / 660)));
            double top = view.Bottom - h, w = view.Width;
            double dawn = examDawn;
            Func<Color, Color, Color> mix = (a, b) => Color.FromRgb(
                (byte)(a.R + (b.R - a.R) * dawn), (byte)(a.G + (b.G - a.G) * dawn), (byte)(a.B + (b.B - a.B) * dawn));
            Func<Color, double, Brush> ink = (c, a) => new SolidColorBrush(Color.FromArgb((byte)(a * 255), c.R, c.G, c.B));
            Color glow = light ? mix(Color.FromRgb(179,145,184), Color.FromRgb(252,176,133)) : mix(Color.FromRgb(122,94,148), Color.FromRgb(252,158,122));
            var sky = new LinearGradientBrush();
            sky.StartPoint = new Point(0, 0); sky.EndPoint = new Point(0, 1);
            sky.GradientStops.Add(new GradientStop(Color.FromArgb(0, glow.R, glow.G, glow.B), 0));
            sky.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(light ? 38 : 31), glow.R, glow.G, glow.B), .55));
            sky.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(light ? 61 : 59), glow.R, glow.G, glow.B), .82));
            sky.GradientStops.Add(new GradientStop(Color.FromArgb(18, glow.R, glow.G, glow.B), 1));
            dc.DrawRectangle(sky, null, new Rect(0, top, w, h));
            Action<double[], Brush> shapeBrush = (points, brush) => {
                var geometry = new StreamGeometry();
                using (var context = geometry.Open()) {
                    context.BeginFigure(new Point(points[0] * w, top + points[1] * h), true, true);
                    for (int i = 2; i < points.Length; i += 2)
                        context.LineTo(new Point(points[i] * w, top + points[i + 1] * h), true, false);
                }
                dc.DrawGeometry(brush, null, geometry);
            };
            Action<double[], Color, double> shape = (points, color, alpha) => shapeBrush(points, ink(color, alpha));
            Color distant = light ? mix(Color.FromRgb(120,120,148), Color.FromRgb(163,122,138)) : mix(Color.FromRgb(102,97,135), Color.FromRgb(166,120,138));
            shape(new double[] {0,.71,.045,.65,.08,.57,.105,.55,.12,.58,.15,.55,.18,.61,.205,.57,.235,.47,.255,.43,.27,.44,.29,.50,.315,.52,.34,.61,.37,.58,.405,.50,.425,.51,.46,.59,.49,.61,.54,.70,1,.73,1,1,0,1}, distant, light ? .34 : .36);
            Color mid = light ? mix(Color.FromRgb(102,115,135), Color.FromRgb(135,112,120)) : mix(Color.FromRgb(77,79,110), Color.FromRgb(128,94,107));
            shape(new double[] {0,.84,.06,.79,.11,.77,.15,.79,.19,.76,.23,.78,.27,.72,.31,.69,.34,.73,.39,.75,.43,.71,.47,.73,.51,.70,.55,.74,.60,.78,.66,.80,.72,.79,1,.81,1,1,0,1}, mid, light ? .28 : .32);
            Color water = light ? mix(Color.FromRgb(117,135,153), Color.FromRgb(168,135,133)) : mix(Color.FromRgb(74,87,115), Color.FromRgb(150,107,110));
            dc.DrawRectangle(ink(water, light ? .22 : .21), null, new Rect(0, top + .79*h, w, .21*h));
            var beam = new LinearGradientBrush();
            beam.StartPoint = new Point(0, .5); beam.EndPoint = new Point(1, .5);
            beam.GradientStops.Add(new GradientStop(Color.FromArgb(0,255,194,135), 0));
            beam.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(light ? 31 : 36),255,194,135), 1));
            shapeBrush(new double[] {.58,.87,.865,.755,.865,.80,.58,.94}, beam);
            Color coast = light ? mix(Color.FromRgb(89,105,125), Color.FromRgb(120,97,105)) : mix(Color.FromRgb(56,59,84), Color.FromRgb(99,74,89));
            shape(new double[] {.58,1,.60,.975,.63,.94,.66,.91,.69,.91,.71,.89,.74,.90,.77,.88,.79,.89,.81,.86,.825,.85,.84,.80,.85,.805,.86,.78,.875,.79,.89,.81,.91,.80,.93,.82,.95,.79,.97,.80,1,.77,1,1,.58,1}, coast, light ? .57 : .72);
            Color foreground = light ? mix(Color.FromRgb(77,92,112), Color.FromRgb(102,82,92)) : mix(Color.FromRgb(43,48,69), Color.FromRgb(79,59,74));
            shape(new double[] {.76,1,.79,.97,.81,.98,.83,.94,.85,.95,.87,.91,.89,.92,.91,.89,.94,.91,.96,.88,.98,.89,1,.87,1,1}, foreground, light ? .40 : .52);
            Color moon = light ? mix(Color.FromRgb(140,128,166), Color.FromRgb(199,130,120)) : mix(Color.FromRgb(219,217,237), Color.FromRgb(255,201,163));
            double radius = Math.Max(3.5, Math.Min(7, h * .052));
            dc.DrawEllipse(ink(moon, light ? .55 : .82), null, new Point(.72*w, top + (.29 + .13*dawn)*h), radius, radius);
            Color reflection = light ? mix(Color.FromRgb(122,128,158), Color.FromRgb(184,133,125)) : mix(Color.FromRgb(191,189,217), Color.FromRgb(250,184,143));
            double[] lines = {.706,.82,.028,.713,.855,.020,.702,.885,.027,.715,.915,.017,.703,.95,.029,.718,.975,.012};
            for (int i = 0; i < lines.Length; i += 3)
                dc.DrawRectangle(ink(reflection, light ? .36 : .38), null, new Rect(lines[i]*w, top+lines[i+1]*h, lines[i+2]*w, Math.Max(.7,.006*h)));
            double[] glints = {.78,.845,.035,.745,.88,.025,.77,.918,.038};
            Color warm = light ? Color.FromRgb(184,110,84) : Color.FromRgb(252,191,135);
            for (int i = 0; i < glints.Length; i += 3)
                dc.DrawRectangle(ink(warm, light ? .25 : .26), null, new Rect(glints[i]*w, top+glints[i+1]*h, glints[i+2]*w, Math.Max(.6,.005*h)));
            var lanternGlow = new RadialGradientBrush();
            lanternGlow.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(light ? 38 : 56),255,186,110), 0));
            lanternGlow.GradientStops.Add(new GradientStop(Color.FromArgb(0,255,186,110), 1));
            dc.DrawEllipse(lanternGlow, null, new Point(.867*w, top+.51*h), .035*w, .20*h);
            Color tower = light ? mix(Color.FromRgb(156,148,163), Color.FromRgb(186,153,145)) : mix(Color.FromRgb(199,194,199), Color.FromRgb(240,207,179));
            shape(new double[] {.860,.80,.863,.55,.871,.55,.875,.80}, tower, light ? .85 : .96);
            shape(new double[] {.870,.56,.871,.56,.875,.80,.871,.80}, foreground, .25);
            dc.DrawRectangle(ink(foreground, .72), null, new Rect(.859*w, top+.535*h, .017*w, .018*h));
            dc.DrawRectangle(ink(tower, .92), null, new Rect(.862*w, top+.485*h, .011*w, .050*h));
            dc.DrawRectangle(ink(Color.FromRgb(255,194,110), .94), null, new Rect(.864*w, top+.493*h, .007*w, .031*h));
            shape(new double[] {.859,.485,.8675,.448,.876,.485}, foreground, .88);
            dc.DrawRectangle(ink(foreground, .75), null, new Rect(.8635*w, top+.655*h, .003*w, .035*h));
        }

        private void DrawArtwork(DrawingContext dc, Rect view, PracticeArtwork art, bool day, DrawingContext rightLayer)
        {
            // Match the footprint of the original 1280 × 145 desk scene.
            double height = 145 * Math.Min(view.Width / 1280, view.Height / 660);
            double top = view.Bottom - height;
            double scale = height / art.Left.PixelHeight, edge = scale * art.Left.PixelWidth;
            if (rightLayer != null)
            {
                DrawArtworkMotion(dc, scene, view.Right - edge, top, scale, ambientClock.Elapsed.TotalSeconds, rightLayer);
                return;
            }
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
            double scale, double seconds, DrawingContext rightLayer = null)
        {
            if (rightLayer == null) rightLayer = dc;
            double phase = seconds * (2 * Math.PI / 3.8);
            double pulse = .5 + .5 * Math.Sin(phase), alternate = .5 + .5 * Math.Cos(phase * 2);
            switch (kind)
            {
                case DeskSceneKind.Text:
                    LightDetail(dc, AmberGlow, .1 + .26 * alternate, 0, top, scale, 289, 180, 34, 20);
                    LightDetail(rightLayer, GreenGlow, .08 + .48 * pulse, right, top, scale, 171, 181, 30, 14);
                    break;
                case DeskSceneKind.Code:
                    LightDetail(dc, GreenGlow, .11 + .38 * pulse, 0, top, scale, 161, 154, 34, 28);
                    PaintDetail(rightLayer, ScreenSweep, .11 + .12 * alternate, right, top, scale, 274, 105 + 30 * pulse, 39, 2);
                    break;
                case DeskSceneKind.Git:
                    LightDetail(dc, AmberGlow, .12 + .38 * alternate, 0, top, scale, 206, 103, 44, 27);
                    LightDetail(rightLayer, GreenGlow, .08 + .34 * pulse, right, top, scale, 274, 63, 39, 40);
                    break;
                case DeskSceneKind.Exam:
                    LightDetail(dc, AmberGlow, .08 + .30 * alternate, 0, top, scale, 309, 193, 26, 34);
                    for (int i = 0; i < 3; i++)
                    {
                        double drift = (seconds * .46 + .25 * i) % 1;
                        LightDetail(rightLayer, SteamGlow, .44 * Math.Sin(Math.PI * drift), right, top, scale,
                            325 + 8 * Math.Sin(phase + i), 146 - 46 * drift, 18 + 10 * drift, 33);
                    }
                    break;
                case DeskSceneKind.ExamCatalog:
                case DeskSceneKind.Shortcuts:
                    PaintDetail(dc, ScreenSweep, .11 + .14 * alternate, 0, top, scale, 77, 66 + 84 * pulse, 145, 2);
                    LightDetail(rightLayer, AmberGlow, .08 + .34 * pulse, right, top, scale, 306, 68, 61, 35);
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

        private static void DrawMotion(DrawingContext dc, DrawingContext rightLayer, bool day, double right, double leftTop, double rightTop,
            double size, double phase)
        {
            var swell = .5 + .5 * Math.Sin(phase);
            var pulse = .5 + .5 * Math.Sin(phase * 2);
            if (day)
            {
                PaintDetail(rightLayer, Lamp, .28 + .36 * swell, right, rightTop, size, 214 + 7 * swell, 53, 7, 8);
                PaintDetail(rightLayer, Wake, .20 + .48 * pulse, right, rightTop, size, 99 + 4 * swell, 111, 7 + 3 * pulse, 2);
                PaintDetail(rightLayer, Ripple, .19 + .38 * swell, right, rightTop, size, 119 - 4 * swell, 123, 9, 2);
                PaintDetail(dc, Glint, .16 + .58 * pulse, 0, leftTop, size, 182, 63, 4, 3);
            }
            else
            {
                PaintDetail(dc, ScreenCursor, .15 + .53 * pulse, 0, leftTop, size, 62, 49, 6, 2);
                PaintDetail(dc, Led, .17 + .67 * swell, 0, leftTop, size, 66, 94, 3, 2);
                PaintDetail(dc, SecondLed, .13 + .60 * (1 - swell), 0, leftTop, size, 73, 94, 3, 2);
                PaintDetail(rightLayer, Leaf, .10 + .40 * pulse, right, rightTop, size, 273 - 3 * swell, 34, 4, 2);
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
