using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Controls;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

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
        private static readonly Typeface TapeFont = new Typeface("Consolas");
        private static readonly Typeface KeyFont = LiveUiFont.Typeface(FontWeights.Medium);
        private static readonly Brush PendingInk = LivePalette.Paint("#E8B4CA", "#98516F");
        private static readonly Brush ErrorCell = LivePalette.Paint("#4F1729", "#F8D4DF");
        private static readonly Brush PendingBand = LivePalette.Paint("#30212C", "#F3E4EC");
        private static readonly Brush PendingCursor = LivePalette.Paint("#273C48", "#E7EFF4");
        private static readonly Brush MistypedInk = LivePalette.Paint("#FF8098", "#A31A3A");
        private static readonly Brush RibbonInk = LivePalette.Paint("#F8F3FF", "#352552");
        private static readonly Brush RibbonFill = LivePalette.Paint("#0B0B18", "#FAF7FF");
        private static readonly Brush RibbonGlow = LivePalette.Paint("#B497F3", "#C5A7EC");

        public void Update(string before, string current, string after, bool error = false, bool command = false,
            string pendingInput = "", string pendingTarget = "")
        {
            // A timer tick or key-up can carry the same ribbon as the last stroke.
            // Shortcut cards have additional mutable presentation options.
            bool ribbon = TypingRibbon && !Keycaps && !ActionCaption && !PlainShortcut;
            if (ribbon && wasRibbon && before == Left && current == Current && after == Right &&
                Incorrect == error && IsCommand == command && PendingInput == pendingInput && PendingTarget == pendingTarget &&
                previousOpening == OpeningCorrection && previousAccent == Accent &&
                (previousTargets == PhysicalTargets || previousTargets != null && PhysicalTargets != null &&
                 previousTargets.SequenceEqual(PhysicalTargets))) return;
            wasRibbon = ribbon;
            previousOpening = OpeningCorrection;
            previousAccent = Accent;
            previousTargets = PhysicalTargets;
            Left = before;
            PendingInput = pendingInput;
            PendingTarget = pendingTarget;
            Current = current;
            Right = after;
            Incorrect = error;
            IsCommand = command;
            AutomationPropertiesText();
            InvalidateVisual();
        }

        private string Left = "", Current = "", Right = "";
        private string PendingInput = "", PendingTarget = "";
        private bool Incorrect, IsCommand;
        private bool wasRibbon, previousOpening;
        private Brush previousAccent;
        private string[] previousTargets;
        internal bool Keycaps { get; set; }
        internal bool ActionCaption { get; set; }
        internal string ActionCategory { get; set; }
        internal bool PlainShortcut { get; set; }
        internal Brush KeycapFace { get; set; }
        internal Brush ChordSurface { get; set; }
        internal string[] PhysicalTargets { get; set; }
        internal bool TypingRibbon { get; set; }
        internal bool OpeningCorrection { get; set; }
        internal Brush Accent { get; set; }
        internal Brush CursorFill
        {
            get
            {
                if (SystemParameters.HighContrast) return SystemColors.HighlightBrush;
                if (Incorrect) return Error;
                if (IsCommand) return LiveArcadeStyle.Aqua;
                if (PendingInput.Length > 0) return PendingCursor;
                return Accent ?? LiveArcadeStyle.Violet;
            }
        }
        private void AutomationPropertiesText()
        {
            System.Windows.Automation.AutomationProperties.SetName(this, OpeningCorrection ? PendingTarget + " " + Current + Right : Current + " " + Right);
            System.Windows.Automation.AutomationProperties.SetItemStatus(this, PendingInput.Length > 0 ?
                "На исправление: " + PendingTarget : Incorrect ? "Ошибка" : "");
            if (ActionCaption)
            {
                ToolTip = null;
                System.Windows.Automation.AutomationProperties.SetHelpText(this, "");
            }
            else if ((Keycaps && !PlainShortcut) || IsCommand)
            {
                string physical = string.Join(" ", ShortcutKeycap.Parse(Current.Trim('⟦', '⟧'), PhysicalTargets).Select(key => key.Spoken));
                System.Windows.Automation.AutomationProperties.SetHelpText(this, physical);
                ToolTip = physical;
            }
            else if (TypingRibbon || PlainShortcut)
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

        // Format just the visible neighbourhood of a long monospace run. The
        // full strings still drive accessibility and correction. Keep complex
        // scripts intact so that shaping, combining marks and bidi are unchanged.
        private static string VisibleRun(string text, int limit, bool tail)
        {
            if (text.Length <= limit) return text;
            foreach (char ch in text)
                if (!(ch >= ' ' && ch <= '~' || ch >= 'А' && ch <= 'я' || ch == 'ё' || ch == 'Ё'))
                    return text;
            if (!tail) return text.Substring(0, limit);
            // The previous run is right aligned. Keep an unbroken word whole:
            // starting mid-run would shift its subpixel glyph origin.
            int gap = text.LastIndexOf(' ', text.Length - limit);
            return gap > 0 ? text.Substring(gap) : text;
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth < 48 || ActualHeight < 24) return;
            var bounds = new Rect(1, 1, ActualWidth - 2, ActualHeight - 2);
            var color = Accent ?? LiveArcadeStyle.Violet;
            bool highContrast = SystemParameters.HighContrast;
            bool neon = TypingRibbon && !highContrast;
            if (neon)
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
            else PixelPlate.Frame(dc, bounds, highContrast ? SystemColors.WindowTextBrush : Keycaps ? color : LiveArcadeStyle.Aqua,
                highContrast ? SystemColors.WindowBrush : ChordSurface ?? Fill, 4, 2);
            if (Keycaps) { DrawKeycaps(dc); return; }
            double center = ActualWidth * (TypingRibbon ? .476 : .5);
            double size = Math.Min(54, Math.Max(41, ActualWidth / 19));
            // Widen word gaps for display without changing the target or its automation name.
            var displayedCurrent = OpeningCorrection ? PendingTarget : Current;
            var current = TypingRibbon && !IsCommand ? displayedCurrent.Replace(' ', WordGap) : displayedCurrent;
            Brush activeInk = highContrast ? SystemColors.HighlightTextBrush : OpeningCorrection ? MistypedInk : PendingInput.Length > 0 ? PendingInk : CursorInk;
            var active = Make(current, size, activeInk);
            if (active.Width > center - 20)
            {
                size *= (center - 20) / active.Width;
                active = Make(current, size, activeInk);
            }
            int limit = TypingRibbon && !IsCommand && !OpeningCorrection && PendingTarget.Length == 0 ?
                (int)Math.Ceiling(Math.Max(center, ActualWidth - center) / (size * .40)) + 4 : int.MaxValue;
            string history = TypingRibbon ? VisibleRun(Left, limit, true).Replace(' ', WordGap) : Left;
            string pending = OpeningCorrection ? "" : TypingRibbon ? PendingTarget.Replace(' ', WordGap) : PendingTarget;
            var previous = Make(history + pending, size, highContrast ? SystemColors.WindowTextBrush : Previous);
            if (pending.Length > 0)
                previous.SetForegroundBrush(highContrast ? SystemColors.WindowTextBrush : PendingInk, history.Length, pending.Length);
            if (pending.Length > 0)
            {
                previous.SetForegroundBrush(highContrast ? SystemColors.WindowTextBrush : MistypedInk, history.Length, 1);
                previous.SetTextDecorations(TextDecorations.Underline, history.Length, 1);
            }
            var future = OpeningCorrection ? Current + Right : VisibleRun(Right, limit, false);
            var next = Make(TypingRibbon ? future.Replace(' ', WordGap) : future, size,
                highContrast ? SystemColors.WindowTextBrush : PendingInput.Length > 0 ? PendingInk : Ink);
            // Place all three segments on one baseline even when their glyphs have different bounds.
            double baseline = (ActualHeight - active.Height) / 2 + active.Baseline;
            double gutter = ActualWidth >= 400 ? 62 : 12;
            // Keep the entire correctable span on screen even in a narrow window.
            double pendingWidth = pending.Length == 0 ? 0 : Make(pending, size, MistypedInk).WidthIncludingTrailingWhitespace;
            if (pending.Length > 0) center = Math.Min(ActualWidth - active.WidthIncludingTrailingWhitespace - 12,
                Math.Max(center, gutter + pendingWidth + 2));
            if (gutter > 12)
                dc.DrawText(Make(">_", TypingRibbon ? 28 : 23,
                    neon ? RibbonInk : highContrast ? SystemColors.WindowTextBrush : LiveArcadeStyle.Aqua),
                    new Point(22, (ActualHeight - 30) / 2));
            dc.PushClip(new RectangleGeometry(new Rect(gutter, 6, ActualWidth - gutter - 10, ActualHeight - 12)));
            double activeWidth = Math.Max(2, active.WidthIncludingTrailingWhitespace);
            double top = baseline - active.Baseline;
            bool commandCaps = IsCommand && TypingRibbon && Current.StartsWith("⟦", StringComparison.Ordinal) &&
                Current.EndsWith("⟧", StringComparison.Ordinal) && Current != "⟦Действие⟧";
            if (PendingInput.Length > 0)
            {
                double errorLeft = OpeningCorrection ? center : center - pendingWidth;
                double errorWidth = OpeningCorrection ? active.WidthIncludingTrailingWhitespace :
                    Make(pending.Substring(0, 1), size, MistypedInk).WidthIncludingTrailingWhitespace;
                double bandLeft = errorLeft + errorWidth;
                if (bandLeft < ActualWidth - 10)
                    dc.DrawRoundedRectangle(PendingBand, null, new Rect(bandLeft, top + 1, ActualWidth - 10 - bandLeft, active.Height - 2), 4, 4);
                dc.DrawRoundedRectangle(ErrorCell, null, new Rect(errorLeft - 3, top - 1, errorWidth + 6, active.Height + 2), 5, 5);
                dc.DrawLine(new Pen(MistypedInk, 3), new Point(errorLeft, top + active.Height - 1),
                    new Point(errorLeft + errorWidth, top + active.Height - 1));
            }
            if (Current.Length > 0 && !commandCaps && !OpeningCorrection)
            {
                var plate = new Rect(center - 2, top + 1, activeWidth + 4, Math.Max(1, active.Height - 2));
                PixelPlate.Fill(dc, plate, CursorFill, 2);
                if (highContrast && Incorrect)
                    dc.DrawLine(new Pen(activeInk, 2), new Point(plate.Left + 3, plate.Bottom - 4),
                        new Point(plate.Right - 3, plate.Bottom - 4));
            }
            dc.DrawText(previous, new Point(center - previous.WidthIncludingTrailingWhitespace, baseline - previous.Baseline));
            if (commandCaps)
                activeWidth = DrawShortcutLine(dc, Current.Substring(1, Current.Length - 2), PhysicalTargets,
                    new Rect(center, top, activeWidth, active.Height), 23, 44, false, Incorrect) + 3;
            else dc.DrawText(active, new Point(center, baseline - active.Baseline));
            if (displayedCurrent == " ")
            {
                var mark = new Pen(activeInk, TypingRibbon ? 3 : 2);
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
            if (ActionCaption)
            {
                // Keep the command face, font and depth. Wrap inside its available width.
                var face = ShortcutKeycap.Key("Ctrl", null);
                var label = Make(Current, 27, face.TextBrush(false), KeyFont);
                double badgeSize = Math.Min(70, area.Width * .22), gap = 8;
                double width = Math.Min(Math.Max(1, area.Width - badgeSize - gap), Math.Max(320, label.Width + 48));
                label.MaxTextWidth = Math.Max(1, width - 36);
                label.TextAlignment = TextAlignment.Center;
                for (int size = 26; label.Height > 62 && size >= 10; --size)
                    label.SetFontSize(size);
                double left = (ActualWidth - width - gap - badgeSize) / 2;
                var iconBox = new Rect(left, (ActualHeight - badgeSize) / 2, badgeSize, badgeSize);
                var box = new Rect(iconBox.Right + gap, (ActualHeight - 70) / 2, width, 70);
                face.DrawFace(dc, iconBox, false, LivePalette.Paint("#56384D", "#8C637D"));
                var categoryImage = (Image)LiveStudio.ReferenceIcon(LiveStudio.ShortcutCategoryIcon(ActionCategory), 30, color: Brushes.White);
                double iconSize = Math.Min(30, badgeSize - 8);
                dc.DrawImage(categoryImage.Source, new Rect(iconBox.Left + (badgeSize - iconSize) / 2,
                    iconBox.Top + (badgeSize - iconSize) / 2, iconSize, iconSize));
                face.DrawFace(dc, box, false, KeycapFace);
                dc.DrawText(label, new Point(box.Left + (width - label.MaxTextWidth) / 2, (ActualHeight - label.Height) / 2 - 1));
                return;
            }
            if (PlainShortcut)
            {
                var instruction = Make(Current, 25, Ink, KeyFont);
                if (instruction.Width > area.Width)
                    instruction = Make(Current, Math.Max(10, 25 * area.Width / instruction.Width), Ink, KeyFont);
                dc.DrawText(instruction, new Point((ActualWidth - instruction.Width) / 2, (ActualHeight - instruction.Height) / 2));
                return;
            }
            if (Right.Length > 0) area.Height = Math.Max(1, area.Height - 23);
            DrawShortcutLine(dc, Current, PhysicalTargets, area, 27, 70, true, Incorrect, true);
            if (Right.Length > 0)
                DrawShortcutLine(dc, Right, null, new Rect(12, area.Bottom, area.Width, 22), 13, 21, true, false);
        }

        private double DrawShortcutLine(DrawingContext dc, string display, string[] physical, Rect area,
            double size, double height, bool centered, bool error, bool square = false)
        {
            var keys = ShortcutKeycap.Parse(display, physical);
            if (keys.Count == 0 || area.Width <= 0 || area.Height <= 0) return 0;
            Brush divider = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : Ink;
            var labels = keys.Select(k => {
                Brush ink = k.Separator ? divider : k.TextBrush(error);
                var label = Make(k.Label, k.Separator ? size * .72 : size, ink, KeyFont);
                if (square && !k.Separator && label.WidthIncludingTrailingWhitespace > height - 10)
                    label = Make(k.Label, size * (height - 10) / label.WidthIncludingTrailingWhitespace, ink, KeyFont);
                return label;
            }).ToArray();
            var widths = labels.Select((label, i) => keys[i].Separator ? label.WidthIncludingTrailingWhitespace :
                square ? height : Math.Max(height * .85, label.WidthIncludingTrailingWhitespace + size * .92)).ToArray();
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
                if (!keys[i].Separator) keys[i].DrawFace(dc, new Rect(x, 0, widths[i], height), error, Keycaps ? KeycapFace : null);
                dc.DrawText(label, new Point(x + (widths[i] - label.WidthIncludingTrailingWhitespace) / 2,
                    (height - label.Height) / 2 - (keys[i].Separator ? 0 : 1)));
                x += widths[i] + gap;
            }
            dc.Pop(); dc.Pop();
            return width * scale;
        }

        private FormattedText Make(string value, double size, Brush brush, Typeface face = null)
        {
            return new FormattedText(value, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                face ?? (TypingRibbon ? LiveUiFont.TypingTypeface : TapeFont),
                size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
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
        private static readonly Brush MonoFace = Ui.Brush("#373737");
        private static readonly Brush MonoAnchor = Ui.Brush("#303030");
        private static readonly Brush MonoRim = Ui.Brush("#626262");
        private static readonly Brush MonoDepth = Ui.Brush("#222222");
        private static readonly Brush MonoLabel = Ui.Brush("#E7E7E7");
        private static readonly Brush ShortcutFace = Ui.Brush("#373039");
        private static readonly Brush ShortcutTarget = Ui.Brush("#E9B5D0");
        private static readonly Brush ShortcutPressed = Ui.Brush("#76506D");
        private static readonly Brush ShortcutRim = Ui.Brush("#796475");
        private static readonly Brush ShortcutShell = Ui.Brush("#2C242C");
        private static readonly Brush HeldFace = Ui.Brush("#616C7C");
        private static readonly Brush HeldEdge = Ui.Brush("#333C49");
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
        private static readonly Brush[] HomeFaces = Zones.Select(zone => KeyTone(zone, .84, 0)).ToArray();
        private static readonly Brush ErrorFace = Ui.Brush("#FF636E");
        private static readonly Brush HandInk = Ui.Brush("#503270");
        private static readonly Point[] Fingertips = { new Point(15, 44), new Point(40, 26),
            new Point(63, 16), new Point(89, 29), new Point(118, 82) };
        private static readonly DrawingImage[] Hands = { MakeHand(false), MakeHand(true) };

        private static DrawingImage MakeHand(bool right)
        {
            var drawing = new DrawingGroup();
            var outline = new Pen(HandInk, 2.8) { LineJoin = PenLineJoin.Round };
            var digits = right ? new[] { 7, 6, 5, 4, 9 } : new[] { 0, 1, 2, 3, 8 };
            double[] angles = { -16, -9, 0, 7, 38 };
            double[] lengths = { 48, 65, 69, 60, 53 };
            using (var dc = drawing.Open())
            {
                if (right) dc.PushTransform(new ScaleTransform(-1, 1, 68, 0));
                for (int i = 0; i < digits.Length; i++)
                {
                    var tip = Fingertips[i];
                    dc.PushTransform(new RotateTransform(angles[i], tip.X, tip.Y));
                    var shape = new Rect(tip.X-8.5, tip.Y-9, 17, lengths[i]);
                    dc.DrawRoundedRectangle(Zone(digits[i]), outline, shape, 8.5, 8.5);
                    dc.DrawLine(new Pen(Lip[digits[i]], 1.8) { StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round },
                        new Point(tip.X-4.5, tip.Y-1), new Point(tip.X-4.5, tip.Y+8));
                    dc.Pop();
                }
                var palm = Geometry.Parse("M 23,76 C 26,69 33,69 39,68 Q 49,61 56,65 Q 67,59 75,65 " +
                    "Q 89,62 94,71 Q 98,79 97,88 Q 107,86 113,91 Q 120,96 111,106 " +
                    "L 96,122 Q 89,131 78,131 L 55,131 Q 36,130 31,116 L 23,95 Q 19,84 23,76 Z");
                dc.DrawGeometry(Ui.Brush("#EEF3F8"), outline, palm);
                dc.DrawGeometry(null, new Pen(Ui.Brush("#D1BFDF"), 2.3) { EndLineCap=PenLineCap.Round },
                    Geometry.Parse("M 93,92 Q 82,96 81,106"));
                dc.DrawRoundedRectangle(Ui.Brush("#AE84DD"), outline, new Rect(41,126,49,15), 4, 4);
                dc.DrawRoundedRectangle(Ui.Brush("#DBC1F4"), null, new Rect(45,128.5,41,2), 1, 1);
                if (right) dc.Pop();
                dc.PushTransform(new TranslateTransform(right ? 9 : 0, 0));
                dc.DrawGeometry(null, new Pen(HandInk, 2.4) { StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round },
                    Geometry.Parse("M 57,92 L 51,97 L 57,102 M 67,90 L 62,104 M 72,92 L 78,97 L 72,102"));
                dc.Pop();
                // DrawingImage uses its content bounds. Reserve the same box for both hands and their finger rings.
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0,0,136,148));
            }
            var image = new DrawingImage(drawing);
            image.Freeze();
            return image;
        }

        private static readonly string[] FingerNames =
        {
            "левый мизинец", "левый безымянный", "левый средний", "левый указательный",
            "правый указательный", "правый средний", "правый безымянный", "правый мизинец",
            "левый большой", "правый большой"
        };
        private static readonly string[] Functions = new[] { "Esc" }.Concat(Enumerable.Range(1, 12).Select(i => "F" + i)).Concat(new[] { "Print" }).ToArray();
        private static readonly Dictionary<string, Cap> MainCaps = TypingKeyboard.Rows.SelectMany(row => row)
            .ToDictionary(cap => cap.PhysicalName, StringComparer.Ordinal);

        private Data[] rows = new Data[0];
        private Data[] targets = new Data[0];
        private readonly Dictionary<string, Data> caps = new Dictionary<string, Data>();
        private readonly Dictionary<string, Data> activeKeys = new Dictionary<string, Data>();
        private string[] held = new string[0];
        private int[] fingers = new int[0];
        private string layout = "EN", incorrect = "", keyboardProfile = "", fnMode = "";
        private bool keys = true, hands = true, functionRow, monochrome;
        internal bool AidsHidden { get { return !keys && !hands; } }
        private bool initialized;
        private string sparkKey;
        private Brush sparkTint;
        private readonly DrawingVisual sparks = new DrawingVisual();
        private bool hasSpark;
        internal LiveKeyboard() { AddVisualChild(sparks); }
        protected override int VisualChildrenCount { get { return 1; } }
        protected override Visual GetVisualChild(int index)
        {
            if (index != 0) throw new ArgumentOutOfRangeException("index");
            return sparks;
        }
        private static readonly DependencyProperty SparkProperty = DependencyProperty.Register("Spark",
            typeof(double), typeof(LiveKeyboard), new PropertyMetadata(0d,
                (sender, args) => ((LiveKeyboard)sender).DrawSpark((double)args.NewValue)));

        internal void Spark(string key, Brush tint = null)
        {
            if (!keys || !LiveArcadeStyle.AnimationEnabled) key = null;
            if (key == null && sparkKey == null) return;
            sparkKey = key;
            sparkTint = tint;
            BeginAnimation(SparkProperty, !string.IsNullOrEmpty(key)
                ? new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(165)) { FillBehavior = FillBehavior.Stop } : null);
        }
        internal bool ReferenceAidRail { get; set; }
        internal bool PracticeBoard { get; set; }
        internal bool ShortcutBoard { get; set; }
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
            string incorrect, bool keys, bool hands, bool functionRow, string keyboardProfile = "", string fnMode = "", bool monochrome = false)
        {
            if (initialized && AidsHidden && !keys && !hands) return;
            bool reflow = this.keys != keys || this.hands != hands || this.functionRow != functionRow ||
                this.keyboardProfile != keyboardProfile;
            var nextRows = rows.ToArray();
            var nextTargets = targets.ToArray();
            var nextHeld = held.ToArray();
            bool rowsChanged = !initialized || !SameItems(this.rows, nextRows);
            bool deckChanged = rowsChanged || reflow || this.layout != layout || this.fnMode != fnMode ||
                this.monochrome != monochrome;
            bool shiftChanged = Shifted(this.held) != Shifted(nextHeld);
            if (Accuracy == null && !deckChanged && this.incorrect == incorrect && this.held.SequenceEqual(nextHeld) &&
                SameItems(this.targets, nextTargets)) return;
            initialized = true;
            if (rowsChanged)
            {
                this.rows = nextRows;
                caps.Clear();
                foreach (var row in nextRows)
                    foreach (var cap in row.Items()) caps[cap.S("key")] = cap;
            }
            this.layout = layout;
            this.targets = nextTargets;
            this.held = nextHeld;
            if (ShortcutBoard)
                System.Windows.Automation.AutomationProperties.SetItemStatus(this, keys ? string.Join("+", this.held) : "");
            this.incorrect = incorrect;
            this.keys = keys;
            this.hands = hands;
            this.functionRow = functionRow;
            this.keyboardProfile = keyboardProfile;
            this.fnMode = fnMode;
            this.monochrome = monochrome;
            if (!keys) Spark(null);
            if (deckChanged) deck = alternateShiftDeck = null;
            else if (shiftChanged)
            {
                var previous = deck;
                deck = alternateShiftDeck;
                alternateShiftDeck = previous;
            }
            activeKeys.Clear();
            foreach (var target in nextTargets)
            {
                var id = target.S("key");
                if (!activeKeys.ContainsKey(id)) activeKeys.Add(id, target);
                var pad = PreferredPad(id);
                string alias = pad != null ? pad.Key : IsMateBook && id == "Print" ? "F11" : null;
                if (alias != null && !activeKeys.ContainsKey(alias)) activeKeys.Add(alias, target);
            }
            var nextFingers = this.targets.Select(target => target.I("finger", -1)).Where(i => i >= 0 && i < FingerNames.Length).Distinct().ToArray();
            if (!fingers.SequenceEqual(nextFingers)) fingerCaption = null;
            fingers = nextFingers;
            System.Windows.Automation.AutomationProperties.SetName(this,
                string.Join(", ", fingers.Select(i => FingerNames[i])));
            if (ReferenceAidRail || PracticeBoard || System.Windows.Automation.AutomationProperties.GetAutomationId(this) == "ShortcutKeyboard")
            {
                var shown = this.targets.Select(target => {
                    string id = target.S("key");
                    Data cap;
                    caps.TryGetValue(id, out cap);
                    var aux = TypingKeyboard.Auxiliary.FirstOrDefault(a => a.Key == id);
                    var preferred = PreferredPad(id);
                    if (preferred != null) return AuxiliaryLabel(preferred).Replace("\n", " / ") + " (" + preferred.Key + ")";
                    string label = cap == null ? (aux == null ? Title(id) : aux.Label) : CapCaption(id, cap);
                    if (string.IsNullOrWhiteSpace(label)) label = Title(id);
                    return label.Equals(id, StringComparison.OrdinalIgnoreCase) ? label : label + " (" + id + ")";
                });
                var keyboardModel = TypingKeyboard.FindProfile(keyboardProfile);
                string model = keyboardModel == null ? "Стандартная клавиатура" : keyboardModel.Title;
                string description = keys ? model + ". Раскладка: " + layout + ". Подсвечены: " + string.Join(" + ", shown) :
                    "Экранная клавиатура скрыта.";
                if (keys && (ShortcutBoard || PracticeBoard) && !string.IsNullOrEmpty(incorrect))
                    description += ". Ошибка: " + Title(incorrect);
                ReferenceAidDescription = description;
                System.Windows.Automation.AutomationProperties.SetHelpText(this, description);
            }
            if (reflow) { paintSilhouette = null; InvalidateMeasure(); }
            InvalidateVisual();
        }

        private static bool Shifted(string[] pressed)
        { return Array.IndexOf(pressed, "LShift") >= 0 || Array.IndexOf(pressed, "RShift") >= 0; }

        private static bool SameItems(Data[] previous, Data[] next)
        {
            if (previous.Length != next.Length) return false;
            for (int i = 0; i < next.Length; i++)
                if (!previous[i].Same(next[i])) return false;
            return true;
        }

        private string CapCaption(string id, Data cap)
        {
            string language = layout == "RU" ? "ru" : "en";
            string caption = cap.S(language, id);
            if (Shifted(held))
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
            if (!IsMateBook || key == "Delete") return null;
            // Keep the existing directional block for ordinary arrows. On the
            // laptop the secondary Home/Pg/Ins/Del marks live on the number pad.
            if (!TypingKeyboard.Auxiliary.Any(cap => cap.Group == "service" && cap.Key == key)) return null;
            return TypingKeyboard.Auxiliary.FirstOrDefault(cap => cap.Alias == key);
        }

        private string AuxiliaryLabel(AuxiliaryCap cap)
        {
            if (!IsMateBook || cap.Alias == null) return cap.Label;
            var service = TypingKeyboard.Auxiliary.FirstOrDefault(a => a.Key == cap.Alias);
            return cap.Label + "\n" + (service == null ? Title(cap.Alias) : service.Label);
        }

        private bool IsMateBook { get { return keyboardProfile == "matebook-d16"; } }
        private bool HasFixedDeck { get { var model = TypingKeyboard.FindProfile(keyboardProfile); return model != null && model.Deck.Length > 0; } }

        private static readonly IGrouping<string, AuxiliaryCap>[] AuxiliaryGroups =
            TypingKeyboard.Auxiliary.GroupBy(cap => cap.Group).ToArray();

        private bool AuxiliaryActive(AuxiliaryCap cap)
        { return held.Contains(cap.Key) || incorrect == cap.Key || activeKeys.ContainsKey(cap.Key); }

        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer()
        { return new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this); }

        private Geometry paintSilhouette;
        private Size silhouetteSize;
        private bool paintHalo;

        internal bool PaintHalo
        {
            get { return paintHalo; }
            set { if (paintHalo != value) { paintHalo = value; InvalidateVisual(); } }
        }

        private static Geometry HandSilhouette(Drawing drawing)
        {
            var group = drawing as DrawingGroup;
            if (group != null)
            {
                var shape = new GeometryGroup { FillRule = FillRule.Nonzero, Transform = group.Transform };
                foreach (var child in group.Children)
                {
                    var geometry = HandSilhouette(child);
                    if (geometry != null) shape.Children.Add(geometry);
                }
                return shape;
            }
            var item = drawing as GeometryDrawing;
            if (item == null) return null;
            var solid = item.Brush as SolidColorBrush;
            if (solid == null || solid.Color.A == 0) return null;
            return item.Geometry;
        }

        internal Rect PaintCaptionBounds
        {
            get
            {
                if (!hands || fingers.Length == 0) return Rect.Empty;
                var caption = FingerCaption();
                double height = Math.Min(functionRow || HasFixedDeck ? 212 : 184, ActualHeight - 22);
                double scale = Math.Min(1, Math.Min((ActualHeight - 22) / 148, (ActualWidth - 20) / 272));
                double y = keys ? height + 6 : 148 * scale + 3;
                return new Rect((ActualWidth - caption.Width) / 2 - 3, y - 2, caption.Width + 6, caption.Height + 4);
            }
        }

        internal Geometry PaintSilhouette
        {
            get
            {
                if (paintSilhouette != null && silhouetteSize == RenderSize) return paintSilhouette;
                silhouetteSize = RenderSize;
                var shape = new GeometryGroup { FillRule = FillRule.Nonzero };
                if (ActualWidth < 300 || ActualHeight < 65 || !keys && !hands) return shape;
                double height = Math.Min(functionRow || HasFixedDeck ? 212 : 184, ActualHeight - (hands ? 22 : 2));
                double width = Math.Min(HasFixedDeck ? 840 : 636, ActualWidth - (hands ? Math.Min(280, ActualWidth * .32) : 10));
                var deck = ReferenceAidRail ? ReferenceKeyboardBounds() : new Rect((ActualWidth - width) / 2, 1, width, height);
                if (keys) shape.Children.Add(new RectangleGeometry(deck, 5, 5));
                if (hands)
                {
                    double scale = ReferenceAidRail ? ReferenceHandScale : Math.Min(1, Math.Min((ActualHeight - 22) / 148,
                        (keys ? ActualWidth - deck.Width - 24 : ActualWidth - 20) / 272));
                    double y = keys ? Math.Max(0, (deck.Height - 148 * scale) / 2) : 0;
                    double gap = ReferenceAidRail ? 12 : PracticeBoard ? 15 : 18;
                    double left = keys ? deck.Left - gap - 136 * scale : ActualWidth / 2 - 150 * scale;
                    double right = keys ? deck.Right + gap : ActualWidth / 2 + 14 * scale;
                    for (int side = 0; side < 2; side++)
                    {
                        var hand = HandSilhouette(Hands[side].Drawing).Clone();
                        hand.Transform = new MatrixTransform(scale, 0, 0, scale, side == 0 ? left : right, y);
                        shape.Children.Add(hand);
                    }
                }
                shape.Freeze();
                paintSilhouette = shape;
                return shape;
            }
        }

        protected override Size MeasureOverride(Size available)
        {
            double width = double.IsInfinity(available.Width) ? 960 : available.Width;
            if (!keys && !hands) return new Size(width, 0);
            if (ReferenceAidRail) return new Size(width, double.IsInfinity(available.Height) ? 148 : available.Height);
            return new Size(width, (keys ? (functionRow || HasFixedDeck ? 212 : 184) : 146) + (hands ? 25 : 0));
        }

        internal Rect DeckBounds
        {
            get
            {
                if (ReferenceAidRail) return ReferenceKeyboardBounds();
                double height = Math.Min(functionRow || HasFixedDeck ? 212 : 184, ActualHeight - (hands ? 22 : 2));
                double sideSpace = hands ? Math.Min(280, ActualWidth * .32) : 10;
                double width = Math.Min(HasFixedDeck ? 840 : 636, ActualWidth - sideSpace);
                return new Rect((ActualWidth - width) / 2, 1, width, height);
            }
        }

        internal Data Accuracy { get; set; }
        internal KeyAccuracyMap AccuracyPalette { get; set; }
        internal delegate void VisitKey(string id, string caption, int finger, bool anchor, Rect bounds);

        internal void VisitDeck(Rect bounds, VisitKey visit)
        {
            if (HasFixedDeck) VisitFixedDeck(bounds, visit);
            else VisitStandardDeck(bounds, visit);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth < 300 || ActualHeight < 65 || (!keys && !hands)) return;
            var bounds = DeckBounds;
            double keyHeight = bounds.Height;
            double keyWidth = bounds.Width;
            if (paintHalo && LivePalette.IsLight && !SystemParameters.HighContrast)
                dc.DrawGeometry(Brushes.White, new Pen(Brushes.White, 4), PaintSilhouette);
            if (keys)
            {
                bool contrast = SystemParameters.HighContrast;
                PixelPlate.Frame(dc,bounds,contrast ? SystemColors.WindowTextBrush : ShortcutBoard ? ShortcutRim : LivePalette.Paint("#C18EF2","#674083"),
                    contrast ? SystemColors.WindowBrush : ShortcutBoard ? ShortcutFace : LivePalette.Paint("#503765","#BD9ED0"),3.2,2);
                var innerShell = bounds; innerShell.Inflate(-3.2,-3.2);
                PixelPlate.Frame(dc,innerShell,contrast ? SystemColors.WindowTextBrush : ShortcutBoard ? ShortcutRim : LivePalette.Paint("#66467F","#8C6E9E"),
                    contrast ? SystemColors.WindowBrush : ShortcutBoard ? ShortcutShell : Shell,2,1.3);
                DrawDeck(dc, bounds, contrast);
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
                var labels = FingerCaption();
                double captionY = keys ? keyHeight + 6 : yHands + 148 * handScale + 3;
                double labelX = (ActualWidth-labels.Width)/2;
                dc.DrawText(labels, new Point(labelX, captionY));
                var dash = new Pen(SystemParameters.HighContrast ? SystemColors.WindowTextBrush :
                    PracticeBoard ? LiveArcadeStyle.Ink : LiveArcadeStyle.Aqua, 2);
                dc.DrawLine(dash,new Point(labelX-21,captionY+labels.Height/2),new Point(labelX-7,captionY+labels.Height/2));
                dc.DrawLine(dash,new Point(labelX+labels.Width+7,captionY+labels.Height/2),new Point(labelX+labels.Width+21,captionY+labels.Height/2));
            }
        }

        private FormattedText fingerCaption;
        private double captionSize;
        private FormattedText FingerCaption()
        {
            double size = PracticeBoard ? 14 : 13;
            if (fingerCaption == null || fingerCaption.PixelsPerDip != VisualTreeHelper.GetDpi(this).PixelsPerDip ||
                captionSize != size)
            {
                captionSize = size;
                fingerCaption = Make(string.Join("  ·  ", fingers.Select(i => FingerNames[i])), size, Muted);
            }
            return fingerCaption;
        }

        private void VisitFixedDeck(Rect bounds, VisitKey visit)
        {
            var profile = TypingKeyboard.FindProfile(keyboardProfile);
            double unitX = (bounds.Width - 14) / profile.Columns;
            double unitY = (bounds.Height - 14) / profile.Rows;
            var language = layout == "RU" ? Layout.Russian : Layout.English;
            bool shifted = held.Contains("LShift") || held.Contains("RShift");
            foreach (var cap in profile.Deck)
            {
                Cap main;
                MainCaps.TryGetValue(cap.Key, out main);
                string label = AuxiliaryLabel(cap);
                if (main != null && (IsMateBook ? cap.Row < 19 : cap.Group == "main"))
                {
                    string secondary = shifted ? main.Shifted(language) : "";
                    label = secondary.Length == 0 ? main.Base(language) : secondary;
                }
                if (IsMateBook && cap.Key == "F11") label = fnMode == "functions" ? "F11\nPrtSc" : "PrtSc\nF11";
                if (IsMateBook && cap.Key == "F12") label = fnMode == "functions" ? "F12\nIns" : "Ins\nF12";
                visit(cap.Key, label, main == null ? -1 : main.Finger, main != null && main.Anchor,
                    new Rect(bounds.Left + 7 + cap.Column * unitX, bounds.Top + 7 + cap.Row * unitY,
                        System.Math.Max(1, cap.Width * unitX - 2), System.Math.Max(1, cap.Height * unitY - 2)));
            }
        }

        private void VisitStandardDeck(Rect bounds, VisitKey visit)
        {
            var extra = functionRow ? AuxiliaryGroups
                .Where(group => group.Any(AuxiliaryActive)).ToArray() : new IGrouping<string, AuxiliaryCap>[0];
            int extraColumns = extra.Sum(group => group.Max(cap => cap.Column + cap.Width));
            double extraUnit = extraColumns == 0 ? 0 : Math.Min(35, bounds.Width * .30 / extraColumns);
            double mainWidth = bounds.Width - extraColumns * extraUnit - extra.Length * 5;
            double height = (bounds.Height - 14) / (functionRow ? 6 : 5);
            double y = bounds.Y + 7;
            if (functionRow)
            {
                var functions = Functions;
                double unit = (mainWidth - 14) / functions.Length;
                for (int i = 0; i < functions.Length; i++)
                    visit(functions[i], Title(functions[i]), -1, false,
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
                    visit(id, caption,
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
                    visit(cap.Key, AuxiliaryLabel(cap), -1, false,
                        new Rect(groupX + cap.Column * extraUnit, bounds.Y + 7 + cap.Row * unitHeight,
                            Math.Max(1, cap.Width * extraUnit - 3), Math.Max(1, cap.Height * unitHeight - 3)));
                groupX += columns * extraUnit;
            }
        }

        // Keep both Shift states of the current deck. Each face owns a retained vector
        // drawing, so a keystroke only formats labels whose appearance changed.
        private sealed class KeyTile
        {
            internal string Id, Caption;
            internal Rect Bounds;
            internal int Finger;
            internal bool Anchor, Pressed, Error;
            internal Data Target;
            internal DrawingGroup Face;
        }
        private List<KeyTile> deck, alternateShiftDeck;
        private Rect cachedBounds;
        private double cachedDpi;
        private int cachedGroups;
        private bool cachedContrast, cachedShortcut;

        private void DrawDeck(DrawingContext dc, Rect bounds, bool contrast)
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            int groups = 0;
            if (functionRow && !HasFixedDeck)
                for (int i = 0; i < AuxiliaryGroups.Length; i++)
                    if (AuxiliaryGroups[i].Any(AuxiliaryActive)) groups |= 1 << i;
            if (bounds != cachedBounds || groups != cachedGroups ||
                dpi != cachedDpi || cachedContrast != contrast || cachedShortcut != ShortcutBoard)
                deck = alternateShiftDeck = null;
            if (deck == null)
            {
                cachedBounds = bounds;
                cachedDpi = dpi;
                cachedGroups = groups;
                cachedContrast = contrast;
                cachedShortcut = ShortcutBoard;
                deck = new List<KeyTile>();
                VisitDeck(bounds, (id, label, finger, anchor, box) => deck.Add(new KeyTile {
                    Id = id, Caption = label, Finger = finger, Anchor = anchor, Bounds = box
                }));
                DrawSpark((double)GetValue(SparkProperty));
            }
            foreach (var tile in deck)
            {
                bool combinedPrint = IsMateBook && tile.Id == "F11";
                bool pressed = held.Contains(tile.Id) || combinedPrint && held.Contains("Print");
                bool error = incorrect.Length > 0 && (tile.Id == incorrect || combinedPrint && incorrect == "Print");
                Data target;
                activeKeys.TryGetValue(tile.Id, out target);
                if (tile.Face == null || Accuracy != null || tile.Pressed != pressed || tile.Error != error ||
                    (tile.Target != target && (target == null || !target.Same(tile.Target))))
                {
                    tile.Target = target;
                    tile.Pressed = pressed;
                    tile.Error = error;
                    tile.Face = new DrawingGroup();
                    using (var face = tile.Face.Open())
                        DrawKey(face, tile.Id, tile.Caption, tile.Finger, tile.Anchor, tile.Bounds, target, pressed, error);
                }
                dc.DrawDrawing(tile.Face);
            }
        }

        private void DrawKey(DrawingContext dc, string id, string label, int finger, bool anchor, Rect rectangle,
            Data target, bool pressed, bool error)
        {
            if (target != null) finger = target.I("finger", finger);
            bool special = label.Length > 2;
            bool contrast = SystemParameters.HighContrast;
            bool heldShortcut = pressed && ShortcutBoard;
            bool highlighted = target != null || heldShortcut;
            bool neutral = monochrome && target == null;
            Brush text = contrast ? highlighted ? SystemColors.HighlightTextBrush : SystemColors.WindowTextBrush :
                heldShortcut ? Brushes.White : neutral ? MonoLabel : TextDark;
            Brush fill = contrast ? highlighted ? SystemColors.HighlightBrush : SystemColors.WindowBrush :
                heldShortcut ? HeldFace : neutral ? (anchor ? MonoAnchor : MonoFace) : error ? ErrorFace : id == "Menu" ? Ui.Brush("#D8C6E9") :
                finger < 0 ? (monochrome ? Zones[8] : Ui.Brush("#E8DFF9")) : anchor ? HomeFaces[finger] : Zone(finger);
            Brush outline = contrast ? SystemColors.WindowTextBrush : neutral ? (error || pressed ? Brushes.White : MonoRim) : error ? GuideError : heldShortcut ? HeldEdge :
                pressed ? GuidePressed : target != null ? GuideHighlight : Edge;
            if (ShortcutBoard && !contrast)
            {
                fill = error ? ErrorFace : heldShortcut ? ShortcutPressed : target != null ? ShortcutTarget : ShortcutFace;
                text = error || !heldShortcut && target != null ? TextDark : MonoLabel;
                outline = error ? GuideError : highlighted ? ShortcutTarget : ShortcutRim;
            }
            if (Accuracy != null)
            {
                int band = AccuracyPalette.Band(Accuracy.D(id));
                fill = contrast ? SystemColors.WindowBrush : KeyAccuracyMap.Faces[band];
                text = contrast ? SystemColors.WindowTextBrush : band == 0 ? Brushes.White : TextDark;
                outline = contrast ? SystemColors.WindowTextBrush : KeyAccuracyMap.Edges[band];
            }
            int zone = finger >= 0 && finger < Zones.Length ? finger : 8;
            double depth = contrast ? 1 : Math.Min(3.2,rectangle.Height*.12);
            PixelPlate.Frame(dc,rectangle,outline,contrast ? fill : Accuracy != null ? outline : ShortcutBoard ? ShortcutShell : heldShortcut ? HeldEdge : neutral ? MonoDepth : Depth[zone],1.6,1);
            var face = new Rect(rectangle.X+.9, rectangle.Y+.6,
                Math.Max(.1,rectangle.Width-1.8), Math.Max(.1,rectangle.Height-depth-1.4));
            PixelPlate.Fill(dc,face,fill,1.4);
            if (!contrast && !heldShortcut && face.Width > 7)
                dc.DrawLine(new Pen(Accuracy != null ? outline : ShortcutBoard ? ShortcutRim : neutral ? MonoRim : Lip[zone],1.2),new Point(face.Left+2.7,face.Top+1),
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
                    dc.DrawRectangle(ShortcutBoard ? ShortcutPressed : GuideHighlight,null,new Rect(Math.Round(rectangle.Left+2),y,2,h));
                    dc.DrawRectangle(ShortcutBoard ? ShortcutPressed : GuideHighlight,null,new Rect(Math.Round(rectangle.Right-4),y,2,h));
                }
            }
            if (Accuracy != null && Accuracy.D(id).N("attempts") > 0)
                label = label.Split('\n')[0] + "\n" + Accuracy.D(id).S("attempts");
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
            if (heldShortcut && rectangle.Width > 12 && rectangle.Height > 10)
            {
                double markWidth = Math.Min(12, rectangle.Width / 4);
                double x = rectangle.Left + (rectangle.Width - markWidth) / 2;
                if (LiveStudio.IsModifier(id))
                    x = id[0] == 'L' ? rectangle.Left + 4 : rectangle.Right - markWidth - 4;
                dc.DrawRectangle(text, null, new Rect(x, rectangle.Bottom - 5, markWidth, 2));
            }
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
        }

        // Animation ticks update six small rectangles, without invalidating the
        // keyboard element, the hand drawings or the label below the deck.
        private void DrawSpark(double spark)
        {
            if (spark <= 0 || !keys || deck == null || sparkKey == null || !LiveArcadeStyle.AnimationEnabled)
            {
                if (hasSpark) using (sparks.RenderOpen()) { }
                hasSpark = false;
                return;
            }
            hasSpark = true;
            using (var dc = sparks.RenderOpen())
            foreach (var tile in deck)
            {
                if (tile.Id != sparkKey) continue;
                var rectangle = tile.Bounds;
                double cx = rectangle.X + rectangle.Width / 2;
                for (int i = -1; i <= 1; i++)
                {
                    double sx = cx + i * (6 + (1-spark)*12);
                    double sy = rectangle.Top - (i == 0 ? 14 : 9) * (1-spark);
                    dc.DrawRectangle(GuideHighlight,null,new Rect(Math.Round(sx)-1,Math.Round(sy)-1,6,6));
                    dc.DrawRectangle(sparkTint,null,new Rect(Math.Round(sx),Math.Round(sy),4,4));
                }
                break;
            }
        }

        private void DrawHand(DrawingContext dc, double x, double y, double scale, bool right)
        {
            dc.DrawImage(Hands[right ? 1 : 0], new Rect(x, y, 136 * scale, 148 * scale));
            var tips = Fingertips;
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
