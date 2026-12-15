using System;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;

namespace TouchTypingStudio
{
    // The picture is decorative; its accessible name describes the actual project state.
    internal sealed class SelectionProjectArtwork : FrameworkElement
    {
        private readonly string kind;
        private readonly int step;
        internal SelectionProjectArtwork(string artifactKind, int artifactStep)
        {
            kind = artifactKind ?? ""; step = Math.Max(0, Math.Min(4, artifactStep));
            IsHitTestVisible = false; Focusable = false;
        }
        protected override AutomationPeer OnCreateAutomationPeer() { return new ArtworkPeer(this); }
        private sealed class ArtworkPeer : FrameworkElementAutomationPeer
        {
            internal ArtworkPeer(SelectionProjectArtwork owner) : base(owner) { }
            protected override string GetClassNameCore() { return "SelectionProjectArtwork"; }
            protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.Image; }
            protected override bool IsControlElementCore() { return true; }
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double scale = Math.Min(ActualWidth / 160.0, ActualHeight / 100.0);
            if (scale <= 0) return;
            dc.PushTransform(new TranslateTransform((ActualWidth - 160 * scale) / 2, (ActualHeight - 100 * scale) / 2));
            dc.PushTransform(new ScaleTransform(scale, scale));
            var edge = new Pen(Ui.Brush("#b9a2c9"), 2);
            var faint = new Pen(Ui.Brush("#625667"), 1.5);
            var accent = Ui.Brush("#e7c484");
            var dim = Ui.Brush("#675a70");
            var surface = Ui.Brush("#302936");
            if (kind == "ticket")
            {
                dc.DrawRoundedRectangle(surface, edge, new Rect(24, 21, 112, 58), 8, 8);
                dc.DrawLine(faint, new Point(105, 25), new Point(105, 75));
                dc.DrawLine(faint, new Point(38, 40), new Point(83, 40));
                dc.DrawLine(faint, new Point(38, 52), new Point(75, 52));
                dc.DrawEllipse(step > 1 ? accent : dim, null, new Point(120, 50), 5, 5);
            }
            else if (kind == "signal")
            {
                dc.DrawRoundedRectangle(surface, edge, new Rect(48, 14, 64, 72), 12, 12);
                for (int i = 0; i < 3; i++) dc.DrawEllipse(i < step ? accent : dim, null, new Point(80, 31 + i * 19), 6, 6);
            }
            else if (kind == "label")
            {
                dc.DrawGeometry(surface, edge, Geometry.Parse("M 28,25 L 92,25 L 132,50 L 92,75 L 28,75 Z"));
                dc.DrawEllipse(dim, faint, new Point(104, 50), 4, 4);
                dc.DrawLine(faint, new Point(40, 43), new Point(79, 43));
                if (step > 1) dc.DrawLine(new Pen(accent, 2), new Point(40, 56), new Point(86, 56));
            }
            else if (kind == "compass")
            {
                dc.DrawEllipse(surface, edge, new Point(80, 50), 36, 36);
                dc.DrawEllipse(null, faint, new Point(80, 50), 25, 25);
                dc.DrawGeometry(step > 1 ? accent : dim, edge, Geometry.Parse("M 91,32 L 84,54 L 69,68 L 76,46 Z"));
            }
            else if (kind == "score")
            {
                dc.DrawRoundedRectangle(surface, edge, new Rect(27, 18, 106, 64), 7, 7);
                for (int i = 0; i < 4; i++) dc.DrawRoundedRectangle(i < step ? accent : dim, null, new Rect(41 + i * 19, 61 - i * 8, 10, 12 + i * 8), 3, 3);
            }
            else if (kind == "receipt")
            {
                dc.DrawGeometry(surface, edge, Geometry.Parse("M 43,15 L 117,15 L 117,78 L 108,84 L 99,78 L 90,84 L 80,78 L 70,84 L 60,78 L 51,84 L 43,78 Z"));
                for (int i = 0; i < 3; i++) dc.DrawLine(i < step ? new Pen(accent, 2) : faint, new Point(56, 32 + 13 * i), new Point(104 - 6 * i, 32 + 13 * i));
            }
            else if (kind == "poster")
            {
                dc.DrawRoundedRectangle(surface, edge, new Rect(40, 12, 80, 76), 4, 4);
                dc.DrawEllipse(step > 0 ? accent : dim, null, new Point(80, 40), 13, 13);
                dc.DrawLine(faint, new Point(54, 64), new Point(106, 64));
                if (step > 2) dc.DrawLine(new Pen(accent, 2), new Point(65, 73), new Point(95, 73));
            }
            else
            {
                dc.DrawRoundedRectangle(surface, edge, new Rect(35, 18, 90, 64), 8, 8);
                dc.DrawLine(faint, new Point(50, 41), new Point(110, 41));
            }
            for (int i = 0; i < 4; i++) dc.DrawEllipse(i < step ? Ui.Brush("#c9acf1") : dim, null, new Point(65 + i * 10, 95), 2.3, 2.3);
            dc.Pop(); dc.Pop();
        }
    }
}
