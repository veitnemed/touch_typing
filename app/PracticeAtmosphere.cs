using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TouchTypingStudio
{
    // Glows are painted over the wallpaper, with no layout or camera transforms.
    internal sealed class PracticeAtmosphere : FrameworkElement
    {
        internal static readonly string[] Presets = { "berry", "plum", "coral" };
        internal static readonly string[] Labels = { "Красный → малина → фиолетовый",
            "Красный → слива → фиолетовый", "Красный → коралл → фиолетовый" };

        private static readonly Color Red = Color.FromRgb(255, 54, 68);
        private static readonly Color[] Midtones = {
            Color.FromRgb(255, 44, 153), Color.FromRgb(166, 60, 140), Color.FromRgb(255, 129, 83)
        };
        private static readonly Color[] Violets = {
            Color.FromRgb(161, 67, 254), Color.FromRgb(187, 111, 252), Color.FromRgb(142, 73, 255)
        };
        private static readonly DependencyProperty PhaseProperty = DependencyProperty.Register("Phase", typeof(double),
            typeof(PracticeAtmosphere), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
        private int lastCount = -1, lastTotal, preset;

        internal PracticeAtmosphere()
        {
            IsHitTestVisible = false;
            Focusable = false;
            Loaded += delegate { SystemParameters.StaticPropertyChanged += ParametersChanged; };
            Unloaded += delegate { SystemParameters.StaticPropertyChanged -= ParametersChanged; };
        }

        internal void Update(int correct, int total, string mode)
        {
            int nextPreset = Math.Max(0, Array.IndexOf(Presets, mode));
            correct = Math.Max(0, correct);
            if (nextPreset == preset && lastCount == correct && lastTotal == total) return;
            bool animate = correct > lastCount && lastCount >= 0 && nextPreset == preset && total == lastTotal;
            lastCount = correct;
            lastTotal = total;
            preset = nextPreset;
            SetPhase(animate);
        }

        private void ParametersChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "HighContrast" || e.PropertyName == "ClientAreaAnimation")
                SetPhase(false);
        }

        private void SetPhase(bool animate)
        {
            double target = Math.Min(1, Math.Max(0, lastCount) / (double)(lastTotal > 0 ? lastTotal : 240));
            bool motion = LiveArcadeStyle.AnimationEnabled;
            if (!motion) target = Math.Floor(target * 4) / 4;
            double from = (double)GetValue(PhaseProperty);
            BeginAnimation(PhaseProperty, null);
            SetValue(PhaseProperty, target);
            if (animate && motion && IsVisible && Math.Abs(from-target) > .0001)
                BeginAnimation(PhaseProperty, new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(160))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                });
            InvalidateVisual();
        }

        private static Color Blend(Color a, Color b, double t)
        {
            return Color.FromRgb((byte)Math.Round(a.R+(b.R-a.R)*t),
                (byte)Math.Round(a.G+(b.G-a.G)*t), (byte)Math.Round(a.B+(b.B-a.B)*t));
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (SystemParameters.HighContrast || ActualWidth < 1 || ActualHeight < 1 || lastCount <= 0) return;
            double phase = (double)GetValue(PhaseProperty);
            Color color = phase <= .5 ? Blend(Red, Midtones[preset], phase*2)
                : Blend(Midtones[preset], Violets[preset], phase*2-1);
            var area = new Rect(RenderSize);
            Glow(dc, area, color, new Point(.012, .54));
            Glow(dc, area, color, new Point(.988, .59));
        }

        private static void Glow(DrawingContext dc, Rect area, Color color, Point center)
        {
            byte strength = LivePalette.IsLight ? (byte)40 : (byte)68;
            var glow = new RadialGradientBrush { Center = center, GradientOrigin = center, RadiusX = .275, RadiusY = .85 };
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(strength, color.R, color.G, color.B), 0));
            glow.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(strength*.48), color.R, color.G, color.B), .54));
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
            glow.Freeze();
            dc.DrawRectangle(glow, null, area);
        }
    }
}
