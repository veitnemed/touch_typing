using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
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

        // A single, compact wayfinding line sits next to the real work surface.
        // Missing cue data keeps older engines and saved sessions usable.
        private static FrameworkElement LiveMissionCue(Data state, bool editor)
        {
            var cue = state.D("cue");
            string label = cue.S("label"), focus = cue.S("focus");
            if (!cue.Exists || (label.Length == 0 && focus.Length == 0)) return null;
            string accent = editor ? "#D1B8E9" : "#AFCADD";
            var row = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 4), IsHitTestVisible = false };
            var badge = LiveMissionBadge(cue.S("icon"));
            if (badge != null)
            {
                badge.Width = badge.Height = 23;
                var badgeBorder = badge as Border; var badgeView = badgeBorder == null ? null : badgeBorder.Child as Viewbox;
                if (badgeView != null) badgeView.Width = badgeView.Height = 18;
                badge.Margin = new Thickness(0, 0, 7, 0);
                DockPanel.SetDock(badge, Dock.Left); row.Children.Add(badge);
            }
            int phase = cue.I("phase"), phases = cue.I("phases");
            string prefix = phase > 0 && phases > 0 ? phase + " / " + phases + "  ·  " : "";
            var text = ExpressText(prefix + label + (focus.Length > 0 ? "   →   " + focus : ""), 12, accent, true);
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            AutomationProperties.SetAutomationId(row, "LiveMissionCue");
            AutomationProperties.SetName(row, prefix + label + (focus.Length > 0 ? ". Назначение: " + focus : ""));
            row.Children.Add(text);
            return row;
        }

        private static void AddLiveCardSkill(Panel face, Data item)
        {
            string skill = item.S("skill");
            if (String.IsNullOrWhiteSpace(skill)) return;
            var line = ReferenceLabel(skill, 12, ReferenceAccent, true);
            line.Margin = new Thickness(0, 8, 0, 0); line.TextWrapping = TextWrapping.Wrap;
            AutomationProperties.SetAutomationId(line, "LiveCardSkill");
            face.Children.Add(line);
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
