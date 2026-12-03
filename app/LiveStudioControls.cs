using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace TouchTypingStudio
{
    // Three square steps survive both small guide rails and Windows display scaling.
    internal static class PixelPlate
    {
        internal static void Fill(DrawingContext dc, Rect box, Brush brush, double step)
        {
            step = Math.Min(step, Math.Min(box.Width, box.Height) / 5);
            dc.DrawRectangle(brush, null, new Rect(box.X + 2 * step, box.Y, box.Width - 4 * step, box.Height));
            dc.DrawRectangle(brush, null, new Rect(box.X + step, box.Y + step, box.Width - 2 * step, box.Height - 2 * step));
            dc.DrawRectangle(brush, null, new Rect(box.X, box.Y + 2 * step, box.Width, box.Height - 4 * step));
        }

        internal static void Frame(DrawingContext dc, Rect box, Brush edge, Brush fill, double step, double border)
        {
            Fill(dc, box, edge, step);
            border = Math.Min(border, Math.Min(box.Width, box.Height) / 4);
            box.Inflate(-border, -border);
            Fill(dc, box, fill, Math.Max(.5, step - border * .5));
        }
    }

    internal sealed class FocusTape : FrameworkElement
    {
        private const char WordGap = '\u2003';
        private static readonly Brush Fill = LiveArcadeStyle.Surface;
        private static readonly Brush Ink = LiveArcadeStyle.Ink;
        private static readonly Brush CursorInk = LivePalette.Paint("#211233", "#FFFFFF");
        private static readonly Brush Previous = LiveArcadeStyle.Muted;
        private static readonly Brush Error = LiveArcadeStyle.Rose;
        private static readonly Typeface Typeface = new Typeface("Consolas");
        private static readonly Typeface Arcade = new Typeface(LiveUiFont.Display, FontStyles.Normal,
            FontWeights.Normal, FontStretches.Normal);
        private static readonly Brush RibbonInk = LivePalette.Paint("#F8F3FF", "#352552");
        private static readonly Brush RibbonFill = LivePalette.Paint("#0B0B18", "#FAF7FF");
        private static readonly Brush RibbonGlow = LivePalette.Paint("#B497F3", "#C5A7EC");
        private static readonly Brush LcdInk = Ui.Brush("#182A23");
        private static readonly Brush LcdShade = Ui.Brush("#506547");
        private static readonly Brush LcdGlass = Ui.Brush("#D1DF9B");

        public void Update(string before, string current, string after, bool error = false, bool command = false)
        {
            Left = before;
            Current = current;
            Right = after;
            Incorrect = error;
            IsCommand = command;
            AutomationPropertiesText();
            InvalidateVisual();
        }

        private string Left = "", Current = "", Right = "";
        private bool Incorrect, IsCommand;
        internal bool Keycaps { get; set; }
        internal string[] PhysicalTargets { get; set; }
        internal bool ShortcutLcd { get; set; }
        internal bool TypingRibbon { get; set; }
        internal Brush Accent { get; set; }
        private void AutomationPropertiesText()
        {
            System.Windows.Automation.AutomationProperties.SetName(this, Current + " " + Right);
            if (Keycaps || IsCommand)
            {
                string physical = string.Join(" ", ShortcutKeycap.Parse(Current.Trim('⟦', '⟧'), PhysicalTargets).Select(key => key.Spoken));
                System.Windows.Automation.AutomationProperties.SetHelpText(this, physical);
                ToolTip = physical;
            }
            else if (TypingRibbon)
            {
                ToolTip = null;
                System.Windows.Automation.AutomationProperties.SetHelpText(this, Current == " " ? "Следующая клавиша — пробел" : "");
            }
        }

        // This ribbon is rendered directly; without a peer Narrator and native
        // keyboard QA see an empty window where the current target is painted.
        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer()
        { return new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this); }

        protected override Size MeasureOverride(Size availableSize)
        { return new Size(double.IsInfinity(availableSize.Width) ? 300 : availableSize.Width, 96); }

        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth < 48 || ActualHeight < 24) return;
            var bounds = new Rect(1, 1, ActualWidth - 2, ActualHeight - 2);
            var color = Accent ?? LiveArcadeStyle.Violet;
            bool neon = TypingRibbon && !SystemParameters.HighContrast;
            if (Keycaps && ShortcutLcd)
            {
                PixelPlate.Frame(dc, bounds, LcdInk, LcdShade, 3, 2);
                var screen = bounds;
                screen.Inflate(-5, -5);
                PixelPlate.Frame(dc, screen, LcdInk, LcdGlass, 2, 2);
                if (ActualWidth > 420)
                    for (int i = 0; i < 3; i++)
                    {
                        dc.DrawRectangle(LcdShade, null, new Rect(11 + 4 * i, 12, 2, 4));
                        dc.DrawRectangle(LcdShade, null, new Rect(ActualWidth - 13 - 4 * i, ActualHeight - 16, 2, 4));
                    }
            }
            else if (neon)
            {
                var outer = bounds;
                outer.Inflate(-1,-1);
                dc.PushOpacity(.20);
                PixelPlate.Fill(dc, outer, RibbonGlow, 5);
                dc.Pop();
                outer.Inflate(-1.5,-1.5);
                dc.PushOpacity(.42);
                PixelPlate.Fill(dc, outer, RibbonGlow, 4.5);
                dc.Pop();
                outer.Inflate(-1.5,-1.5);
                PixelPlate.Frame(dc, outer, RibbonInk, RibbonFill,4.2,2);
            }
            else PixelPlate.Frame(dc, bounds, SystemParameters.HighContrast ? Ink : LiveArcadeStyle.Aqua, Fill, 4, 2);
            if (Keycaps) { DrawKeycaps(dc); return; }
            double center = ActualWidth * (TypingRibbon ? .476 : .5);
            double size = Math.Min(54, Math.Max(41, ActualWidth / 19));
            // Widen word gaps for display without changing the target or its automation name.
            var current = TypingRibbon && !IsCommand ? Current.Replace(' ', WordGap) : Current;
            var active = Make(current, size, CursorInk);
            if (active.Width > center - 20)
            {
                size *= (center - 20) / active.Width;
                active = Make(current, size, CursorInk);
            }
            var previous = Make(TypingRibbon ? Left.Replace(' ', WordGap) : Left, size, Previous);
            var next = Make(TypingRibbon ? Right.Replace(' ', WordGap) : Right, size, Ink);
            // Place all three segments on one baseline even when their glyphs have different bounds.
            double baseline = (ActualHeight - active.Height) / 2 + active.Baseline;
            double gutter = ActualWidth >= 400 ? 62 : 12;
            if (gutter > 12)
                dc.DrawText(Make(">_", TypingRibbon ? 28 : 23,
                    neon ? RibbonInk : SystemParameters.HighContrast ? Ink : LiveArcadeStyle.Aqua),
                    new Point(22, (ActualHeight - 30) / 2));
            dc.PushClip(new RectangleGeometry(new Rect(gutter, 6, ActualWidth - gutter - 10, ActualHeight - 12)));
            double activeWidth = Math.Max(2, active.WidthIncludingTrailingWhitespace);
            double top = baseline - active.Baseline;
            bool commandCaps = IsCommand && TypingRibbon && Current.StartsWith("⟦", StringComparison.Ordinal) &&
                Current.EndsWith("⟧", StringComparison.Ordinal) && Current != "⟦Действие⟧";
            if (Current.Length > 0 && !commandCaps)
                PixelPlate.Fill(dc, new Rect(center - 2, top+1, activeWidth + 4, Math.Max(1,active.Height-2)),
                    Incorrect ? Error : IsCommand ? LiveArcadeStyle.Aqua : color, 2);
            dc.DrawText(previous, new Point(center - previous.WidthIncludingTrailingWhitespace, baseline - previous.Baseline));
            if (commandCaps)
                activeWidth = DrawShortcutLine(dc, Current.Substring(1, Current.Length - 2), PhysicalTargets,
                    new Rect(center, top, activeWidth, active.Height), 23, 44, false, Incorrect) + 3;
            else dc.DrawText(active, new Point(center, baseline - active.Baseline));
            if (Current == " ")
            {
                var mark = new Pen(CursorInk, TypingRibbon ? 3 : 2);
                double left = center + activeWidth * .20, right = center + activeWidth * .80;
                double bottom = TypingRibbon ? ActualHeight * .56 : baseline - 3;
                double depth = TypingRibbon ? size * .18 : 5;
                dc.DrawLine(mark, new Point(left, bottom - depth), new Point(left, bottom));
                dc.DrawLine(mark, new Point(left, bottom), new Point(right, bottom));
                dc.DrawLine(mark, new Point(right, bottom), new Point(right, bottom - depth));
            }
            dc.DrawText(next, new Point(center + (commandCaps ? activeWidth : active.WidthIncludingTrailingWhitespace), baseline - next.Baseline));
            dc.Pop();
        }

        private void DrawKeycaps(DrawingContext dc)
        {
            var area = new Rect(12, 6, ActualWidth - 24, ActualHeight - 12);
            if (Right.Length > 0) area.Height = Math.Max(1, area.Height - 23);
            DrawShortcutLine(dc, Current, PhysicalTargets, area, 25, 50, true, Incorrect);
            if (Right.Length > 0)
                DrawShortcutLine(dc, Right, null, new Rect(12, area.Bottom, area.Width, 22), 13, 21, true, false);
        }

        private double DrawShortcutLine(DrawingContext dc, string display, string[] physical, Rect area,
            double size, double height, bool centered, bool error)
        {
            var keys = ShortcutKeycap.Parse(display, physical);
            if (keys.Count == 0 || area.Width <= 0 || area.Height <= 0) return 0;
            Brush divider = ShortcutLcd ? LcdInk : SystemParameters.HighContrast ? SystemColors.WindowTextBrush : Ink;
            var labels = keys.Select(k => Make(k.Label, k.Separator ? size * .72 : size, k.Separator ? divider : k.TextBrush(ShortcutLcd, error))).ToArray();
            var widths = labels.Select((label, i) => keys[i].Separator ? label.WidthIncludingTrailingWhitespace :
                Math.Max(height * .85, label.WidthIncludingTrailingWhitespace + size * .92)).ToArray();
            double gap = Math.Max(3, size * .33);
            double width = widths.Sum() + gap * (keys.Count - 1);
            double scale = Math.Min(1, Math.Min(area.Width / width, area.Height / height));
            double x = centered ? area.X + (area.Width - width * scale) / 2 : area.X;
            dc.PushTransform(new TranslateTransform(x, area.Y + (area.Height - height * scale) / 2));
            dc.PushTransform(new ScaleTransform(scale, scale));
            x = 0;
            for (int i = 0; i < keys.Count; i++)
            {
                var label = labels[i];
                if (!keys[i].Separator) keys[i].DrawFace(dc, new Rect(x, 0, widths[i], height), ShortcutLcd, error);
                dc.DrawText(label, new Point(x + (widths[i] - label.WidthIncludingTrailingWhitespace) / 2,
                    (height - label.Height) / 2 - (keys[i].Separator ? 0 : 1)));
                x += widths[i] + gap;
            }
            dc.Pop(); dc.Pop();
            return width * scale;
        }

        private FormattedText Make(string value, double size, Brush brush)
        {
            bool pixelText = (TypingRibbon || ShortcutLcd) && !SystemParameters.HighContrast;
            var text = new FormattedText(value, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                pixelText ? Arcade : Typeface,
                size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            // Pixelify Sans draws the lowercase j without a dot.
            if (pixelText)
                for (int index = value.IndexOf('j'); index >= 0; index = value.IndexOf('j', index + 1))
                    text.SetFontFamily(Typeface.FontFamily, index, 1);
            return text;
        }
    }

    internal sealed class LiveKeyboard : FrameworkElement
    {
        private static readonly string[] Colors =
        {
            "#F887C5", "#FFD081", "#AFF38B", "#75E6E7", "#80B8FF",
            "#AFF38B", "#FFD081", "#F887C5", "#C89BF5", "#C89BF5"
        };
        private static readonly Brush GuideHighlight = Ui.Brush("#2B2454");
        private static readonly Brush GuidePressed = Ui.Brush("#6236A0");
        private static readonly Brush GuideError = Ui.Brush("#A72A48");
        private static readonly Brush TextDark = Ui.Brush("#17171B");
        private static readonly Brush Shell = LivePalette.Paint("#1D142D", "#E1D2F6");
        private static readonly Brush Muted = LivePalette.Paint("#E2C8FF", "#48335D");
        private static readonly Brush Edge = LivePalette.Paint("#281B3B", "#514862");
        private static readonly Typeface Mono = new Typeface(new FontFamily("Consolas"), FontStyles.Normal,
            FontWeights.Bold, FontStretches.Normal);
        private static readonly Brush[] Zones = Colors.Select(color => (Brush)Ui.Brush(color)).ToArray();
        private static readonly Brush[] Depth = Zones.Select(zone => KeyTone(zone, .49, 0)).ToArray();
        private static readonly Brush[] Lip = Zones.Select(zone => KeyTone(zone, .52, 122)).ToArray();
        private static Brush KeyTone(Brush zone, double factor, int offset)
        {
            Color c = ((SolidColorBrush)zone).Color;
            var brush = new SolidColorBrush(Color.FromRgb((byte)(offset + c.R * factor),
                (byte)(offset + c.G * factor), (byte)(offset + c.B * factor)));
            brush.Freeze();
            return brush;
        }
        internal static Brush Zone(int finger)
        { return finger >= 0 && finger < Zones.Length ? Zones[finger] : LiveArcadeStyle.Violet; }
        internal static Brush EdgeSignal(int finger)
        { return finger == 2 || finger == 5 ? LiveArcadeStyle.Aqua : Zone(finger); }
        private static readonly BitmapSource[] Hands = LoadHands();
        private static BitmapSource[] LoadHands()
        {
            // Palm-up sprites. Labels 0..4 follow pinky, ring, middle, index and thumb.
            string[] grid = {
                "             22", "            2222", "       11   2222    33",
                "      1111  2222   3333", "      1111  2222   3333",
                " 00   1111  2222   3333", "0000  1111  2222   3333",
                "0000   1111 2222  3333", " 0000  1111 2222  3333",
                " 0000  1111 2222  3333", "  0000  11112222 3333",
                "  0000  1111ppppp3333", "   0000pppppppppppppp",
                "   000ppppppppppppppp", "    0pppppppppppppppp      44",
                "    ppppppppppppppppp     4444", "    pppppppppppppppppp   44444",
                "    pppppppppppppppppp  44444", "     pppppppppppppppppp44444",
                "     pppppppppppppppppp4444", "     pppppppppppppppppp444",
                "     pppppppppppppppppp44", "      ppppppppppppppppp4",
                "       pppppppppppppppp", "        ssssssssssssss", "         ssssssssssss",
                "        cccccccccccccc", "        cccccccccccccc", "        ssssssssssssss"
            };
            const int w = 34, h = 33;
            var hands = new BitmapSource[2];
            for (int side = 0; side < 2; side++)
            {
                var ids = side == 0 ? new[] { 0, 1, 2, 3, 8 } : new[] { 7, 6, 5, 4, 9 };
                var pixels = new byte[w * h * 4];
                var palm = Color.FromRgb(238, 243, 248);
                var edge = Color.FromRgb(76, 46, 112);
                var cuff = Color.FromRgb(166, 120, 213);
                Action<int, int, Color> dot = delegate(int x, int y, Color color)
                {
                    int i = 4 * (y * w + (side == 0 ? x : w - 1 - x));
                    pixels[i] = color.B; pixels[i + 1] = color.G; pixels[i + 2] = color.R; pixels[i + 3] = 255;
                };
                // Outline first so adjoining coloured cells keep a continuous silhouette.
                for (int pass = 0; pass <= 1; pass++)
                for (int y = 0; y < grid.Length; y++)
                for (int x = 0; x < grid[y].Length; x++)
                {
                    char c = grid[y][x];
                    if (c == ' ') continue;
                    if (pass == 0)
                    {
                        dot(x+1,y+2,edge); dot(x+3,y+2,edge); dot(x+2,y+1,edge); dot(x+2,y+3,edge);
                    }
                    else
                    {
                        Color face = c == 'p' ? palm : c == 's' ? edge : c == 'c' ? cuff :
                            ((SolidColorBrush)Zones[ids[c-'0']]).Color;
                        if (c != 's')
                        {
                            bool litEdge = x == 0 || grid[y][x-1] != c;
                            bool darkEdge = x == grid[y].Length-1 || grid[y][x+1] != c;
                            if (side == 1) { bool swap = litEdge; litEdge = darkEdge; darkEdge = swap; }
                            if (y >= 22 && c == 'p' || c == 'c' && y == 27 || darkEdge)
                                face = HandShade(face, 0, c == 'p' ? .86 : .74);
                            else if (litEdge) face = HandShade(face, 255, .76);
                        }
                        dot(x+2,y+2,face);
                    }
                }
                // Print the same forward-reading glyph on both mirrored palms.
                string[] mark = { "  #   # #  ", " #    #  # ", "#    #    #",
                    " #  #    # ", "  # #   #  " };
                for (int row = 0; row < mark.Length; row++)
                    for (int col = 0; col < mark[row].Length; col++)
                        if (mark[row][col] == '#') dot(10 + (side == 0 ? col : 10 - col), 18 + row, edge);
                for (int col = 11; col < 23; col++) dot(col,28,Color.FromRgb(194,157,236));
                var sprite = BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);
                sprite.Freeze(); hands[side] = sprite;
            }
            return hands;
        }

        private static Color HandShade(Color color, byte toward, double keep)
        {
            double blend = toward * (1-keep);
            return Color.FromRgb((byte)(color.R*keep+blend), (byte)(color.G*keep+blend), (byte)(color.B*keep+blend));
        }

        public LiveKeyboard()
        {
            SnapsToDevicePixels = true;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        }
        private static readonly string[] FingerNames =
        {
            "левый мизинец", "левый безымянный", "левый средний", "левый указательный",
            "правый указательный", "правый средний", "правый безымянный", "правый мизинец",
            "левый большой", "правый большой"
        };
        private static readonly string[] Functions = new[] { "Esc" }.Concat(Enumerable.Range(1, 12).Select(i => "F" + i)).Concat(new[] { "Print" }).ToArray();

        private IEnumerable<Data> rows = Enumerable.Empty<Data>();
        private Data[] targets = new Data[0];
        private string[] held = new string[0];
        private int[] fingers = new int[0];
        private string layout = "EN", incorrect = "", keyboardProfile = "", fnMode = "";
        private bool keys = true, hands = true, functionRow;
        private string sparkKey;
        private static readonly DependencyProperty SparkProperty = DependencyProperty.Register("Spark",
            typeof(double), typeof(LiveKeyboard), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

        internal void Spark(string key)
        {
            sparkKey = key;
            BeginAnimation(SparkProperty, LiveArcadeStyle.AnimationEnabled && keys && !string.IsNullOrEmpty(key)
                ? new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(165)) { FillBehavior = FillBehavior.Stop } : null);
        }
        internal bool ReferenceAidRail { get; set; }
        internal bool PracticeBoard { get; set; }
        internal string ReferenceAidDescription { get; private set; }

        private double ReferenceHandScale
        {
            get { return Math.Max(.42, Math.Min(1, Math.Min((ActualHeight - 22) / 148, ActualWidth * .13 / 136))); }
        }
        private Rect ReferenceKeyboardBounds()
        {
            double side = hands ? 2 * (136 * ReferenceHandScale + 14) : 0;
            double width = Math.Max(1, Math.Min(940, ActualWidth - side - 14));
            double height = Math.Max(1, ActualHeight - (hands ? 22 : 4));
            return new Rect((ActualWidth - width) / 2, 1, width, height);
        }
        internal string ReferenceAidExtent
        {
            get
            {
                var bounds = ReferenceKeyboardBounds();
                return string.Format(CultureInfo.InvariantCulture, "keys:{0:F0}x{1:F0};hands:{2:F0}x{3:F0}",
                    keys ? bounds.Width : 0, keys ? bounds.Height : 0,
                    hands ? 136 * ReferenceHandScale : 0, hands ? 148 * ReferenceHandScale : 0);
            }
        }

        public void Update(IEnumerable<Data> rows, string layout, IEnumerable<Data> targets, IEnumerable<string> held,
            string incorrect, bool keys, bool hands, bool functionRow, string keyboardProfile = "", string fnMode = "")
        {
            bool reflow = this.keys != keys || this.hands != hands || this.functionRow != functionRow ||
                this.keyboardProfile != keyboardProfile;
            this.rows = rows;
            this.layout = layout;
            this.targets = targets.ToArray();
            this.held = held.ToArray();
            this.incorrect = incorrect;
            this.keys = keys;
            this.hands = hands;
            this.functionRow = functionRow;
            this.keyboardProfile = keyboardProfile;
            this.fnMode = fnMode;
            fingers = this.targets.Select(target => target.I("finger", -1)).Where(i => i >= 0 && i < FingerNames.Length).Distinct().ToArray();
            System.Windows.Automation.AutomationProperties.SetName(this,
                string.Join(", ", fingers.Select(i => FingerNames[i])));
            if (ReferenceAidRail || System.Windows.Automation.AutomationProperties.GetAutomationId(this) == "TypingKeyboard")
            {
                var caps = this.rows.SelectMany(row => row.Items());
                var shown = this.targets.Select(target => {
                    string id = target.S("key");
                    var cap = caps.FirstOrDefault(item => item.S("key") == id);
                    var aux = TypingKeyboard.Auxiliary.FirstOrDefault(a => a.Key == id);
                    var preferred = PreferredPad(id);
                    if (preferred != null) return AuxiliaryLabel(preferred).Replace("\n", " / ") + " (" + preferred.Key + ")";
                    string label = cap == null ? (aux == null ? Title(id) : aux.Label) : CapCaption(id, cap);
                    if (string.IsNullOrWhiteSpace(label)) label = Title(id);
                    return label.Equals(id, StringComparison.OrdinalIgnoreCase) ? label : label + " (" + id + ")";
                });
                string description = keys ? "Раскладка: " + layout + ". Подсвечены: " + string.Join(" + ", shown) :
                    "Экранная клавиатура скрыта.";
                ReferenceAidDescription = description;
                System.Windows.Automation.AutomationProperties.SetHelpText(this, description);
            }
            if (reflow) InvalidateMeasure();
            InvalidateVisual();
        }

        private string CapCaption(string id, Data cap)
        {
            string language = layout == "RU" ? "ru" : "en";
            string caption = cap.S(language, id);
            if (Array.IndexOf(held, "LShift") >= 0 || Array.IndexOf(held, "RShift") >= 0)
            {
                string shifted = cap.S(language + "Shift");
                if (shifted.Length > 0) caption = shifted;
            }
            if (id == "LSuper") return "⊞";
            if (id == "Space") return "";
            if (id == "CapsLock") return "Caps Lock";
            return caption;
        }

        private AuxiliaryCap PreferredPad(string key)
        {
            if (!functionRow || keyboardProfile != "matebook-d16") return null;
            // Keep the existing directional block for ordinary arrows. On the
            // laptop the secondary Home/Pg/Ins/Del marks live on the number pad.
            if (!TypingKeyboard.Auxiliary.Any(cap => cap.Group == "service" && cap.Key == key)) return null;
            return TypingKeyboard.Auxiliary.FirstOrDefault(cap => cap.Alias == key);
        }

        private string AuxiliaryLabel(AuxiliaryCap cap)
        {
            var nav = cap.Alias == null ? null : PreferredPad(cap.Alias);
            if (nav != cap || !targets.Any(t => t.S("key") == cap.Alias)) return cap.Label;
            return cap.Label + "\n" + TypingKeyboard.Auxiliary.First(a => a.Key == cap.Alias).Label;
        }

        private bool AuxiliaryActive(AuxiliaryCap cap)
        {
            return held.Contains(cap.Key) || incorrect == cap.Key || targets.Any(t =>
            {
                string key = t.S("key");
                var pad = PreferredPad(key);
                return pad == null ? cap.Key == key : cap == pad;
            });
        }

        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer()
        { return new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this); }

        protected override Size MeasureOverride(Size available)
        {
            double width = double.IsInfinity(available.Width) ? 960 : available.Width;
            if (!keys && !hands) return new Size(width, 0);
            if (ReferenceAidRail) return new Size(width, double.IsInfinity(available.Height) ? 148 : available.Height);
            return new Size(width, (keys ? (functionRow ? 212 : 184) : 146) + (hands ? 25 : 0));
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth < 300 || ActualHeight < 65 || (!keys && !hands)) return;
            double standardKeyHeight = Math.Min(functionRow ? 212 : 184, ActualHeight - (hands ? 22 : 2));
            double sideSpace = hands ? Math.Min(280, ActualWidth * .32) : 10;
            var bounds = ReferenceAidRail ? ReferenceKeyboardBounds() :
                new Rect((ActualWidth - Math.Min(636, ActualWidth - sideSpace)) / 2, 1,
                    Math.Min(636, ActualWidth - sideSpace), standardKeyHeight);
            double keyHeight = bounds.Height;
            double keyWidth = bounds.Width;
            if (keys)
            {
                bool contrast = SystemParameters.HighContrast;
                PixelPlate.Frame(dc,bounds,contrast ? SystemColors.WindowTextBrush : LivePalette.Paint("#C18EF2","#674083"),
                    contrast ? SystemColors.WindowBrush : LivePalette.Paint("#503765","#BD9ED0"),3.2,2);
                var innerShell = bounds; innerShell.Inflate(-3.2,-3.2);
                PixelPlate.Frame(dc,innerShell,contrast ? SystemColors.WindowTextBrush : LivePalette.Paint("#66467F","#8C6E9E"),
                    contrast ? SystemColors.WindowBrush : Shell,2,1.3);
                var extra = functionRow ? TypingKeyboard.Auxiliary.GroupBy(cap => cap.Group)
                    .Where(group => group.Any(AuxiliaryActive)).ToArray() : new IGrouping<string, AuxiliaryCap>[0];
                int extraColumns = extra.Sum(group => group.Max(cap => cap.Column + cap.Width));
                double extraUnit = extraColumns == 0 ? 0 : Math.Min(35, bounds.Width * .30 / extraColumns);
                double mainWidth = keyWidth - extraColumns * extraUnit - extra.Length * 5;
                double height = (bounds.Height - 14) / (functionRow ? 6 : 5);
                double y = bounds.Y + 7;
                if (functionRow)
                {
                    var functions = keyboardProfile == "matebook-d16" ? Functions.Take(13).ToArray() : Functions;
                    double unit = (mainWidth - 14) / functions.Length;
                    for (int i = 0; i < functions.Length; i++)
                        DrawKey(dc, functions[i], functions[i] == "F11" && keyboardProfile == "matebook-d16"
                                ? (fnMode == "hotkeys" ? "PrtSc\nF11" : "F11\nPrtSc") : Title(functions[i]), -1, false,
                            new Rect(bounds.X + 7 + unit * i, y, unit - 3, height - 3));
                    y += height;
                }
                foreach (var row in rows)
                {
                    var items = row.Items().Where(cap => functionRow || !new[] { "Up", "Down", "Left", "Right" }.Contains(cap.S("key"))).ToList();
                    int alt = items.FindIndex(cap => cap.S("key") == "RAlt");
                    if (alt >= 0)
                    {
                        if (!functionRow) items.Insert(alt + 1, new Data(new Dictionary<string, object> { { "key", "Menu" }, { "units", 1.25 } }));
                    }
                    double total = items.Sum(item => item.N("units", 1));
                    if (total <= 0) continue;
                    double wanted = (mainWidth - 14) / total;
                    double x = bounds.X + 7;
                    foreach (var cap in items)
                    {
                        string id = cap.S("key");
                        string caption = CapCaption(id, cap);
                        double width = wanted * cap.N("units", 1);
                        DrawKey(dc, id, caption,
                            cap.I("finger", -1), cap.B("anchor"), new Rect(x, y, Math.Max(1, width - 3), height - 3));
                        x += width;
                    }
                    y += height;
                }
                double groupX = bounds.X + mainWidth;
                foreach (var group in extra)
                {
                    groupX += 5;
                    int columns = group.Max(cap => cap.Column + cap.Width);
                    double groupRows = group.Max(cap => cap.Row + cap.Height);
                    double unitHeight = Math.Min(height, (bounds.Height - 14) / groupRows);
                    foreach (var cap in group)
                        DrawKey(dc, cap.Key, AuxiliaryLabel(cap), -1, false,
                            new Rect(groupX + cap.Column * extraUnit, bounds.Y + 7 + cap.Row * unitHeight,
                                Math.Max(1, cap.Width * extraUnit - 3), Math.Max(1, cap.Height * unitHeight - 3)));
                    groupX += columns * extraUnit;
                }
            }
            if (!hands) return;
            double handScale = ReferenceAidRail ? ReferenceHandScale
                : Math.Min(1, Math.Min((ActualHeight - 22) / 148, (keys ? ActualWidth - keyWidth - 24 : ActualWidth - 20) / 272));
            double yHands = keys ? Math.Max(0, (keyHeight - 148 * handScale) / 2) : 0;
            double gap = ReferenceAidRail ? 12 : PracticeBoard ? 15 : 18;
            double left = keys ? bounds.Left - gap - 136 * handScale : ActualWidth / 2 - 150 * handScale;
            double right = keys ? bounds.Right + gap : ActualWidth / 2 + 14 * handScale;
            DrawHand(dc, left, yHands, handScale, false);
            DrawHand(dc, right, yHands, handScale, true);
            if (fingers.Length > 0)
            {
                string instruction = string.Join("  ·  ", fingers.Select(i => FingerNames[i]));
                var labels = Make(instruction, PracticeBoard ? 14 : 13, Muted);
                double captionY = keys ? keyHeight + 6 : yHands + 148 * handScale + 3;
                double labelX = (ActualWidth-labels.Width)/2;
                dc.DrawText(labels, new Point(labelX, captionY));
                var dash = new Pen(SystemParameters.HighContrast ? SystemColors.WindowTextBrush :
                    PracticeBoard ? LiveArcadeStyle.Ink : LiveArcadeStyle.Aqua, 2);
                dc.DrawLine(dash,new Point(labelX-21,captionY+labels.Height/2),new Point(labelX-7,captionY+labels.Height/2));
                dc.DrawLine(dash,new Point(labelX+labels.Width+7,captionY+labels.Height/2),new Point(labelX+labels.Width+21,captionY+labels.Height/2));
            }
        }

        private void DrawKey(DrawingContext dc, string id, string label, int finger, bool anchor, Rect rectangle)
        {
            bool combinedPrint = keyboardProfile == "matebook-d16" && id == "F11";
            var target = targets.FirstOrDefault(item =>
            {
                string key = item.S("key");
                if (key == id || combinedPrint && key == "Print") return true;
                string alias = TypingKeyboard.NavigationAlias(id);
                return alias == key && PreferredPad(key) != null;
            });
            if (target != null) finger = target.I("finger", finger);
            bool pressed = held.Contains(id) || combinedPrint && held.Contains("Print");
            bool error = incorrect.Length > 0 && (id == incorrect || combinedPrint && incorrect == "Print");
            bool special = label.Length > 2;
            bool contrast = SystemParameters.HighContrast;
            Brush text = contrast ? target != null ? SystemColors.HighlightTextBrush : SystemColors.WindowTextBrush : TextDark;
            Brush fill = contrast ? target != null ? SystemColors.HighlightBrush : SystemColors.WindowBrush :
                error ? Ui.Brush("#FFADC5") : id == "Menu" ? Ui.Brush("#D8C6E9") :
                finger < 0 ? Ui.Brush("#E8DFF9") : Zone(finger);
            Brush outline = contrast ? SystemColors.WindowTextBrush : error ? GuideError : pressed ? GuidePressed : target != null ? GuideHighlight : Edge;
            int zone = finger >= 0 && finger < Zones.Length ? finger : 8;
            double depth = contrast ? 1 : Math.Min(3.2,rectangle.Height*.12);
            PixelPlate.Frame(dc,rectangle,outline,contrast ? fill : Depth[zone],1.6,1);
            var face = new Rect(rectangle.X+.9, rectangle.Y+.6,
                Math.Max(.1,rectangle.Width-1.8), Math.Max(.1,rectangle.Height-depth-1.4));
            PixelPlate.Fill(dc,face,fill,1.4);
            if (!contrast && face.Width > 7)
                dc.DrawLine(new Pen(Lip[zone],1.2),new Point(face.Left+2.7,face.Top+1),
                    new Point(face.Right-2.7,face.Top+1));
            if ((target != null || error || pressed) && rectangle.Width > 8 && rectangle.Height > 8)
            {
                var inside = rectangle; inside.Inflate(-1.5,-1.5);
                PixelPlate.Frame(dc,inside,contrast ? text : Brushes.White,fill,1.2,1.6);
                var rim = inside; rim.Inflate(-1.6,-1.6);
                if (rim.Width > 3 && rim.Height > 3)
                    PixelPlate.Frame(dc,rim,outline,fill,1,1.4);
                if (target != null && !error && !contrast && rectangle.Width > 16)
                {
                    // Two solid ticks also identify the target in a very shallow function-key rail.
                    double y = Math.Round(rectangle.Top + 2), h = Math.Max(2,Math.Floor(rectangle.Height-4));
                    dc.DrawRectangle(GuideHighlight,null,new Rect(Math.Round(rectangle.Left+2),y,2,h));
                    dc.DrawRectangle(GuideHighlight,null,new Rect(Math.Round(rectangle.Right-4),y,2,h));
                }
            }
            bool twoLines = label.Contains("\n");
            double textSize = id == "LSuper" ? 18 : twoLines ? 9 : special ? 12 : 20;
            textSize = Math.Max(4, Math.Min(textSize, (rectangle.Height - 1) * (twoLines ? .39 : .8)));
            var primary = Make(label, textSize, text);
            if (primary.Width > rectangle.Width-4 && rectangle.Width > 7)
                primary = Make(label, Math.Max(4,textSize*(rectangle.Width-4)/primary.Width), text);
            var offset = new Point(Math.Max(rectangle.X + 2, rectangle.X + (rectangle.Width - primary.Width) / 2),
                rectangle.Y + (rectangle.Height - depth - primary.Height) / 2);
            dc.PushClip(new RectangleGeometry(rectangle));
            dc.DrawText(primary, offset);
            if (anchor) dc.DrawLine(new Pen(text, 1), new Point(rectangle.X + rectangle.Width / 2 - 3, rectangle.Bottom - 3),
                new Point(rectangle.X + rectangle.Width / 2 + 3, rectangle.Bottom - 3));
            if (error && rectangle.Width > 21 && rectangle.Height > 16)
            {
                var pen = new Pen(text, 1.6);
                var corner = rectangle.TopRight;
                dc.DrawLine(pen,new Point(corner.X-10,corner.Y+5),new Point(corner.X-5,corner.Y+10));
                dc.DrawLine(pen,new Point(corner.X-5,corner.Y+5),new Point(corner.X-10,corner.Y+10));
            }
            dc.Pop();
            double spark = (double)GetValue(SparkProperty);
            if (spark > 0 && id == sparkKey && LiveArcadeStyle.AnimationEnabled)
            {
                double cx = rectangle.X + rectangle.Width / 2;
                for (int i = -1; i <= 1; i++)
                {
                    double sx = cx + i * (6 + (1-spark)*12);
                    double sy = rectangle.Top - (i == 0 ? 14 : 9) * (1-spark);
                    dc.DrawRectangle(GuideHighlight,null,new Rect(Math.Round(sx)-1,Math.Round(sy)-1,6,6));
                    dc.DrawRectangle(Zone(finger),null,new Rect(Math.Round(sx),Math.Round(sy),4,4));
                }
            }
        }

        private void DrawHand(DrawingContext dc, double x, double y, double scale, bool right)
        {
            dc.DrawImage(Hands[right ? 1 : 0], new Rect(x, y, 136 * scale, 148 * scale));
            var tips = new[] { new Point(15,39), new Point(42,25), new Point(62,17), new Point(90,27), new Point(119,82) };
            var codes = right ? new[] { 7, 6, 5, 4, 9 } : new[] { 0, 1, 2, 3, 8 };
            for (int i = 0; i < tips.Length; i++)
                if (fingers.Contains(codes[i]))
                {
                    var center = new Point(x+(right ? 136-tips[i].X : tips[i].X)*scale,y+tips[i].Y*scale);
                    dc.DrawEllipse(Brushes.White, new Pen(GuideHighlight, Math.Max(1.4,2.1*scale)),center,7.2*scale,7.2*scale);
                    dc.DrawEllipse(TextDark, null, center,3.3*scale,3.3*scale);
                }
        }

        internal static string Title(string key)
        {
            switch (key)
            {
                case "Print": return "PrtSc";
                case "Space": return "Пробел";
                case "Super": return "⊞";
                case "LSuper": return "⊞";
                case "RSuper": return "⊞ прав.";
                case "LCtrl": return "Л. Ctrl";
                case "RCtrl": return "Пр. Ctrl";
                case "LShift": return "Л. Shift";
                case "RShift": return "Пр. Shift";
                case "LAlt": return "Л. Alt";
                case "RAlt": return "Пр. Alt";
                case "Up": return "↑";
                case "Down": return "↓";
                case "Left": return "←";
                case "Right": return "→";
                case "CapsLock": return "Caps";
                case "Backspace": return "⌫";
                default: return key;
            }
        }

        private FormattedText Make(string value, double size, Brush brush)
        {
            return new FormattedText(value, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Mono, size, brush,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }
    }

    internal sealed class LiveTrend : FrameworkElement
    {
        private readonly double?[] points;
        private readonly Brush ink;
        public LiveTrend(IEnumerable<double?> points, Brush ink)
        {
            this.points = points.ToArray();
            this.ink = ink;
            Height = 110;
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (points.Length == 0 || ActualWidth < 8) return;
            double high = Math.Max(1, points.Where(point => point.HasValue).Select(point => point.Value).DefaultIfEmpty().Max());
            double left = 5, width = ActualWidth - 10, bottom = ActualHeight - 8, height = bottom - 8;
            var accent = new Pen(ink, 2);
            var lines = new Pen(LivePalette.Paint("#473B38", "#D0DBD7"), 1);
            for (int level = 0; level <= 4; level++)
            {
                double y = bottom - level * height / 4;
                dc.DrawLine(lines, new Point(left, y), new Point(left + width, y));
            }
            Point? previous = null;
            for (int index = 0; index < points.Length; index++)
            {
                double center = left + index * width / Math.Max(1, points.Length - 1);
                if (!points[index].HasValue)
                {
                    dc.DrawEllipse(LivePalette.Paint("#EF8691", "#B82F49"), null, new Point(center, bottom - 5), 3, 3);
                    previous = null;
                    continue;
                }
                var item = new Point(center, bottom - height * Math.Max(0, points[index].Value) / high);
                if (previous.HasValue) dc.DrawLine(accent, previous.Value, item);
                dc.DrawEllipse(ink, null, item, 3, 3);
                previous = item;
            }
        }
    }

    // The same compact speed/error plot is used by all three kinds of results.
    internal sealed class LiveResultChart : FrameworkElement
    {
        private readonly double?[] speed;
        private readonly double[] errors;
        private static readonly Typeface Labels = LiveUiFont.Typeface(FontWeights.Normal);

        internal LiveResultChart(double?[] speed, double[] errors)
        {
            this.speed = speed ?? new double?[0];
            this.errors = errors ?? new double[0];
            Height = 252;
            SnapsToDevicePixels = true;
            System.Windows.Automation.AutomationProperties.SetName(this, "График скорости и ошибок");
        }

        protected override void OnRender(DrawingContext dc)
        {
            double width = ActualWidth;
            if (width < 60 || ActualHeight < 60) return;
            double left = 37, right = width - 12, top = 17, bottom = ActualHeight - 27;
            double plotWidth = right - left, plotHeight = bottom - top;
            double peak = Math.Max(1, speed.Where(item => item.HasValue).Select(item => item.Value).DefaultIfEmpty(0).Max());
            peak = Math.Ceiling(peak / 10) * 10;
            var grid = new Pen(LivePalette.Paint("#333B4B", "#CFDAD7"), 1);
            for (int tick = 0; tick <= 4; tick++)
            {
                double y = bottom - plotHeight * tick / 4;
                dc.DrawLine(grid, new Point(left, y), new Point(right, y));
                DrawLabel(dc, ((int)(peak * tick / 4)).ToString(), 0, y - 7);
            }
            int length = Math.Max(2, Math.Max(speed.Length, errors.Length));
            for (int tick = 0; tick <= 4; tick++)
            {
                double x = left + plotWidth * tick / 4;
                dc.DrawLine(grid, new Point(x, top), new Point(x, bottom));
                DrawLabel(dc, ((length - 1) * tick / 4).ToString(), x - 4, bottom + 5);
            }

            var area = new PathFigure { StartPoint = new Point(left, bottom), IsClosed = true };
            var line = new PathFigure { StartPoint = new Point(left, bottom), IsClosed = false };
            bool started = false;
            for (int index = 0; index < speed.Length; index++)
            {
                if (!speed[index].HasValue) continue;
                var point = new Point(left + index * plotWidth / (length - 1),
                    bottom - Math.Max(0, speed[index].Value) / peak * plotHeight);
                area.Segments.Add(new LineSegment(point, true));
                if (!started) { line.StartPoint = point; started = true; }
                else line.Segments.Add(new LineSegment(point, true));
            }
            if (started)
            {
                area.Segments.Add(new LineSegment(new Point(right, bottom), true));
                dc.DrawGeometry(Ui.Brush("#5A3479A8"), null, new PathGeometry(new[] { area }));
                dc.DrawGeometry(null, new Pen(LivePalette.Paint("#48A7DE", "#1C709E"), 2.4), new PathGeometry(new[] { line }));
            }
            for (int index = 0; index < errors.Length; index++)
            {
                if (errors[index] <= 0) continue;
                double x = left + index * plotWidth / (length - 1);
                double h = Math.Min(plotHeight * .32, 5 + errors[index] * 7);
                dc.DrawRectangle(LivePalette.Paint("#D96468", "#B4324F"), null, new Rect(x - 2, bottom - h, 4, h));
            }
        }

        private void DrawLabel(DrawingContext dc, string value, double x, double y)
        {
            var text = new FormattedText(value, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                Labels, 10, LivePalette.Paint("#89909F", "#4E6667"), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text, new Point(x, y));
        }
    }
}
