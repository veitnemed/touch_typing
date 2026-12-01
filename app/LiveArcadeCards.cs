using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private static Button ArcadeCard(Action action, bool selected = false)
        {
            var card = ReferenceButton(action, 0, arcade: true);
            card.Padding = new Thickness(14, 12, 14, 12);
            card.MinHeight = 108;
            card.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            card.VerticalContentAlignment = VerticalAlignment.Stretch;
            card.Background = selected ? ReferencePrimary : ReferencePanel;
            card.BorderBrush = selected ? ReferenceAccent : ReferenceEdge;
            card.BorderThickness = new Thickness(1);
            return card;
        }

        private static Border ArcadeCardPanel(UIElement body)
        {
            return new LiveArcadeCardBorder { Child = body, Background = ReferencePanel, BorderBrush = ReferenceEdge,
                BorderThickness = new Thickness(1), Padding = new Thickness(14, 12, 14, 12), MinHeight = 108 };
        }

        private static DockPanel ArcadeCardHeader(string title, string icon, Brush color = null)
        {
            var row = new DockPanel();
            bool illustrated = ArcadeGlyphName(icon) != null && !SystemParameters.HighContrast;
            var badge = new Border
            {
                Width = 38, Height = 38, Background = illustrated ? LivePalette.Paint("#18243B", "#293955") : ReferenceField,
                Margin = new Thickness(0, 0, 10, 0),
                Child = ArcadeGlyph(icon, color ?? LiveArcadeStyle.Aqua)
            };
            DockPanel.SetDock(badge, Dock.Left);
            row.Children.Add(badge);
            var pixel = new Border { Width = 3, Height = 3, Background = color ?? LiveArcadeStyle.Aqua,
                VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(7, 0, 0, 0) };
            DockPanel.SetDock(pixel, Dock.Right);
            row.Children.Add(pixel);
            var label = ReferenceLabel(title, 17, ReferenceText, true);
            label.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(label);
            return row;
        }

        private static readonly Dictionary<string, BitmapSource> ArcadeGlyphs = new Dictionary<string, BitmapSource>(StringComparer.Ordinal);

        private static string ArcadeGlyphName(string icon)
        { return icon == "language" ? "layout" : icon == "keys" ? "chords" : icon == "history" ? "replay" : null; }

        private static FrameworkElement ArcadeGlyph(string icon, Brush color)
        {
            string resource = ArcadeGlyphName(icon);
            if (SystemParameters.HighContrast) return ReferenceIcon(icon, 22, color: SystemColors.WindowTextBrush);
            if (resource == null) return ReferenceIcon(icon, 22, color: color);
            BitmapSource source;
            if (!ArcadeGlyphs.TryGetValue(resource, out source))
            {
                using (var stream = typeof(LiveStudio).Assembly.GetManifestResourceStream("TouchTyping.Arcade." + resource + ".png"))
                {
                    if (stream != null)
                    {
                        var bitmap = new BitmapImage();
                        bitmap.BeginInit();
                        bitmap.CacheOption = BitmapCacheOption.OnLoad;
                        bitmap.StreamSource = stream;
                        bitmap.EndInit();
                        bitmap.Freeze();
                        source = bitmap;
                    }
                }
                ArcadeGlyphs.Add(resource, source);
            }
            if (source == null) return ReferenceIcon(icon, 22, color: color);
            var glyph = new Image { Width = 32, Height = 32, Source = source,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(glyph, BitmapScalingMode.NearestNeighbor);
            return glyph;
        }

        private static DockPanel ArcadeCardFooter(FrameworkElement data)
        {
            var footer = new DockPanel { Margin = new Thickness(0, 9, 0, 0) };
            var arrow = ReferenceLabel("→", 17, LiveArcadeStyle.Aqua, true);
            arrow.Margin = new Thickness(8, 0, 0, 0);
            arrow.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(arrow, Dock.Right);
            footer.Children.Add(arrow);
            data.VerticalAlignment = VerticalAlignment.Center;
            footer.Children.Add(data);
            return footer;
        }

        private static string TypingCardIcon(string mode)
        {
            if (mode == "Project" || mode.StartsWith("project:", StringComparison.Ordinal)) return "code";
            if (mode == "Digits" || mode == "TopRow" || mode == "WordsDigits" || mode == "Symbols") return "digits";
            if (IsShortcutTypingMode(mode)) return "keys";
            if (mode == "Bilingual") return "language";
            return "learn";
        }

        private static Grid ResponsiveColumns(FrameworkElement rail, FrameworkElement main, double breakpoint, double railWidth)
        {
            var grid = new Grid();
            var first = new ColumnDefinition();
            grid.ColumnDefinitions.Add(first);
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rail.VerticalAlignment = main.VerticalAlignment = VerticalAlignment.Top;
            grid.Children.Add(rail);
            grid.Children.Add(main);
            Action<bool> arrange = delegate(bool wide)
            {
                first.Width = wide ? new GridLength(railWidth) : new GridLength(0);
                Grid.SetColumnSpan(rail, wide ? 1 : 2);
                Grid.SetColumn(main, wide ? 1 : 0);
                Grid.SetColumnSpan(main, wide ? 1 : 2);
                Grid.SetRow(main, wide ? 0 : 1);
                rail.Margin = wide ? new Thickness(0, 0, 18, 0) : new Thickness(0, 0, 0, 15);
            };
            arrange(false);
            grid.SizeChanged += delegate(object sender, SizeChangedEventArgs e)
            {
                if (e.WidthChanged) arrange(e.NewSize.Width >= breakpoint);
            };
            return grid;
        }
    }
}
