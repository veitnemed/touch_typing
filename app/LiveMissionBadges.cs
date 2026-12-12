using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private static FrameworkElement LiveMissionBadge(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return null;
            Geometry geometry;
            try { geometry = Geometry.Parse(path); }
            catch (FormatException) { return null; }
            var canvas = new Canvas { Width = 24, Height = 24, IsHitTestVisible = false };
            canvas.Children.Add(new System.Windows.Shapes.Path { Data = geometry, Stroke = ReferenceAccent,
                StrokeThickness = 1.65, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round });
            var view = new Viewbox { Width = 25, Height = 25, Child = canvas, Stretch = Stretch.Uniform };
            return new Border { Width = 37, Height = 37, CornerRadius = new CornerRadius(8),
                Background = LivePalette.Paint("#332B40", "#EDE6F4"), BorderBrush = ReferenceEdge,
                BorderThickness = new Thickness(1), Child = view, IsHitTestVisible = false };
        }

        private static DockPanel LiveMissionCardHeader(string title, string icon, string fallback)
        {
            var badge = LiveMissionBadge(icon);
            if (badge == null) return ArcadeCardHeader(title, fallback, ReferenceAccent);
            badge.Margin = new Thickness(0, 0, 10, 0);
            var row = new DockPanel(); DockPanel.SetDock(badge, Dock.Left); row.Children.Add(badge);
            var label = ReferenceLabel(title, 17, ReferenceText, true);
            label.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(label);
            return row;
        }
    }
}
