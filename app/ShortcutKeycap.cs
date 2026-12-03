using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace TouchTypingStudio
{
    // Display labels are localised; physical targets carry side information, including left Win.
    internal sealed class ShortcutKeycap
    {
        private readonly int side;
        internal readonly string Label;
        internal readonly bool Separator;
        internal string Spoken
        {
            get
            {
                if (!Separator)
                    switch (Label)
                    {
                        case "→": return "Стрелка вправо";
                        case "←": return "Стрелка влево";
                        case "↑": return "Стрелка вверх";
                        case "↓": return "Стрелка вниз";
                    }
                return (side < 0 ? "Левый " : side > 0 ? "Правый " : "") + Label;
            }
        }

        private static readonly Brush LeftFace = Ui.Brush("#8ED4FF"), RightFace = Ui.Brush("#FFC580"), PlainFace = Ui.Brush("#DED5F5");
        private static readonly Brush Ink = Ui.Brush("#191728"), Rim = Ui.Brush("#443650"), Lip = Ui.Brush("#FFF5FC");
        private static readonly Brush LcdInk = Ui.Brush("#182A23"), LcdLight = Ui.Brush("#F3F4C5"),
            LcdLeft = Ui.Brush("#D1DF9B"), LcdRight = Ui.Brush("#38533E"), LcdPlain = Ui.Brush("#AFCA83");

        private ShortcutKeycap(string label, int side, bool separator = false)
        { Label = label; this.side = side; Separator = separator; }

        private static string Modifier(string text, out int side)
        {
            side = 0;
            string value = text.Trim();
            if (value == "⊞ прав.") { side = 1; return "Win"; }
            foreach (string prefix in new[] { "Левый ", "Правый ", "Л. ", "Пр. ", "L. ", "R. ", "Left ", "Right ", "L", "R" })
            {
                if (!value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                string suffix = value.Substring(prefix.Length);
                if (!(suffix == "Ctrl" || suffix == "Alt" || suffix == "Shift" || suffix == "Super" || suffix == "Win")) continue;
                side = prefix[0] == 'Л' || prefix[0] == 'L' ? -1 : 1;
                value = suffix;
                break;
            }
            if (value == "⊞" || value == "Super") return "Win";
            return value == "Ctrl" || value == "Shift" || value == "Alt" || value == "Win" ? value : null;
        }

        internal static ShortcutKeycap Key(string text, string[] physical)
        {
            int side;
            string family = Modifier(text, out side);
            if (family != null && side == 0 && physical != null)
                foreach (string token in physical)
                {
                    int targetSide;
                    if (Modifier(token, out targetSide) == family && targetSide != 0) { side = targetSide; break; }
                }
            return new ShortcutKeycap(family ?? LiveKeyboard.Title(text.Trim()), side);
        }

        internal static List<ShortcutKeycap> Parse(string display, string[] physical)
        {
            var result = new List<ShortcutKeycap>();
            if (display.StartsWith(" → ", StringComparison.Ordinal))
            {
                result.Add(new ShortcutKeycap("→", 0, true));
                display = display.Substring(3);
            }
            // Inside a chord the arrow after a plus is a physical Right key, even before another step.
            var steps = display.Replace("+ →", "+ Right").Split(new[] { " → " }, StringSplitOptions.RemoveEmptyEntries);
            for (int stepIndex = 0; stepIndex < steps.Length; stepIndex++)
            {
                string step = steps[stepIndex];
                if (stepIndex > 0) result.Add(new ShortcutKeycap("→", 0, true));
                string[] keys = step == "+" ? new[] { "+" } : step.Contains(" + ") ?
                    step.Split(new[] { " + " }, StringSplitOptions.None) : step.Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
                if (step.EndsWith("++", StringComparison.Ordinal)) keys = keys.Concat(new[] { "+" }).ToArray();
                for (int i = 0; i < keys.Length; i++)
                {
                    if (i > 0) result.Add(new ShortcutKeycap("+", 0, true));
                    result.Add(Key(keys[i], physical));
                }
            }
            return result;
        }

        internal Brush TextBrush(bool lcd, bool error)
        {
            if (SystemParameters.HighContrast) return error ? SystemColors.HighlightTextBrush : SystemColors.WindowTextBrush;
            return lcd && (side > 0 || error && side == 0) ? LcdLight : lcd ? LcdInk : Ink;
        }

        internal void DrawFace(DrawingContext dc, Rect box, bool lcd, bool error)
        {
            bool high = SystemParameters.HighContrast;
            Brush outline = high ? SystemColors.WindowTextBrush : lcd ? LcdInk : Rim;
            Brush face = high ? (error ? SystemColors.HighlightBrush : SystemColors.WindowBrush) :
                lcd ? (side < 0 ? LcdLeft : side > 0 ? LcdRight : error ? LcdInk : LcdPlain) :
                side < 0 ? LeftFace : side > 0 ? RightFace : PlainFace;
            double step = box.Height >= 30 ? 3 : 1.5, depth = box.Height >= 30 ? 4 : 2;
            PixelPlate.Fill(dc, box, outline, step);
            var top = new Rect(box.X, box.Y, box.Width, box.Height - depth);
            PixelPlate.Frame(dc, top, !high && error && !lcd ? LiveArcadeStyle.Rose : outline, face, step, 1.5);
            if (!high && !error) dc.DrawRectangle(lcd ? LcdPlain : Lip, null,
                new Rect(box.X + 2 * step, box.Y + 2, Math.Max(1, box.Width - 4 * step), 1));
            if (lcd && error) dc.DrawRectangle(TextBrush(lcd, true), null,
                new Rect(box.X + 2 * step, top.Bottom - 5, Math.Max(1, box.Width - 4 * step), 2));
            if (side != 0)
            {
                double x = side < 0 ? box.X + step + 2 : box.Right - step - 8;
                dc.DrawRectangle(TextBrush(lcd, error), null, new Rect(x, box.Y + 4, 6, 2));
            }
        }
    }

    internal sealed class ShortcutLessonKey : FrameworkElement
    {
        private readonly ShortcutKeycap key;
        internal ShortcutLessonKey(ShortcutKeycap key) { this.key = key; }

        private FormattedText Text()
        {
            return new FormattedText(key.Label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(LiveUiFont.ForWeight(FontWeights.Bold), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 16, key.TextBrush(false, false),
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }
        protected override Size MeasureOverride(Size availableSize)
        { return new Size(Math.Max(29, Text().WidthIncludingTrailingWhitespace + 18), 26); }
        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth < 4 || ActualHeight < 4) return;
            key.DrawFace(dc, new Rect(RenderSize), false, false);
            var text = Text();
            dc.DrawText(text, new Point((ActualWidth - text.WidthIncludingTrailingWhitespace) / 2, (ActualHeight - text.Height) / 2 - 1));
        }
    }
}
