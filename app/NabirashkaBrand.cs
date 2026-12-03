using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        // Five-column letterforms keep both versions of the mark independent of installed fonts.
        private static readonly Dictionary<char, string> BrandLetters = new Dictionary<char, string>
        {
            { 'N', "10001 11001 11001 10101 10011 10011 10001" },
            { 'A', "01110 10001 10001 11111 10001 10001 10001" },
            { 'B', "11110 10001 10001 11110 10001 10001 11110" },
            { 'I', "11111 00100 00100 00100 00100 00100 11111" },
            { 'R', "11110 10001 10001 11110 10100 10010 10001" },
            { 'S', "01111 10000 10000 01110 00001 00001 11110" },
            { 'H', "10001 10001 10001 11111 10001 10001 10001" },
            { 'K', "10001 10010 10100 11000 10100 10010 10001" },
            { '>', "10000 01000 00100 00010 00100 01000 10000" },
            { '_', "00000 00000 00000 00000 00000 00000 11110" }
        };

        private static Image NabirashkaWordmark(bool compact)
        {
            string text = compact ? ">N_" : ">NABIRASHKA_";
            var shape = new GeometryGroup();
            int x = 0;
            foreach (char letter in text)
            {
                string[] rows = BrandLetters[letter].Split(' ');
                for (int y = 0; y < rows.Length; y++)
                {
                    for (int column = 0; column < rows[y].Length; column++)
                    {
                        if (rows[y][column] == '1')
                            shape.Children.Add(new RectangleGeometry(new Rect(x + column, y, 1, 1)));
                    }
                }
                x += 6;
            }
            shape.Freeze();
            Brush ink = SystemColors.WindowTextBrush;
            if (!SystemParameters.HighContrast)
            {
                var gradient = new LinearGradientBrush { StartPoint = new Point(0, .5), EndPoint = new Point(1, .5) };
                gradient.GradientStops.Add(LivePalette.Stop("#A3B5FF", "#3B518B", 0));
                gradient.GradientStops.Add(LivePalette.Stop("#D1AFF9", "#694885", .55));
                gradient.GradientStops.Add(LivePalette.Stop("#FFC1E0", "#813D63", 1));
                ink = gradient;
            }
            var mark = new Image { Source = new DrawingImage(new GeometryDrawing(ink, null, shape)),
                Height = compact ? 14 : 17.5, Stretch = Stretch.Uniform, IsHitTestVisible = false,
                VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetEdgeMode(mark, EdgeMode.Aliased);
            return mark;
        }
    }
}
