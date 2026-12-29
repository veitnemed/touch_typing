using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace TouchTypingStudio
{
    // The visible scene fades out while the new scene takes input immediately.
    // This also covers drawn artwork, dialogs and content replaced on navigation.
    internal sealed class LiveThemeTransition : FrameworkElement
    {
        private const double PixelBudget = 2100000;
        private static readonly Duration FadeDuration = new Duration(TimeSpan.FromMilliseconds(240));
        private int generation;
        private BitmapSource frame;

        internal LiveThemeTransition()
        {
            Visibility = Visibility.Collapsed;
            IsHitTestVisible = false;
            Focusable = false;
            Loaded += delegate { SystemParameters.StaticPropertyChanged += MotionPreferenceChanged; };
            Unloaded += delegate
            {
                SystemParameters.StaticPropertyChanged -= MotionPreferenceChanged;
                Cancel();
            };
        }

        private void MotionPreferenceChanged(object sender, PropertyChangedEventArgs args)
        {
            if (!LiveArcadeStyle.AnimationEnabled) Cancel();
        }

        internal void FadeFrom(FrameworkElement surface, Brush background)
        {
            if (!LiveArcadeStyle.AnimationEnabled || !surface.IsLoaded || !surface.IsVisible ||
                surface.ActualWidth < 1 || surface.ActualHeight < 1)
            {
                Cancel();
                return;
            }

            // If the language flips again during an animation, retain the
            // current composite, including the previous translucent layer.
            Present(Capture(surface, background));
        }

        internal AnimationClock Present(BitmapSource previous)
        {
            Cancel();
            frame = previous;
            Visibility = Visibility.Visible;
            InvalidateVisual();
            int stamp = generation;
            var animation = new DoubleAnimation(1, 0, FadeDuration)
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
            };
            var clock = (AnimationClock)animation.CreateClock(true);
            clock.Completed += delegate { if (stamp == generation) Cancel(); };
            ApplyAnimationClock(OpacityProperty, clock, HandoffBehavior.SnapshotAndReplace);
            return clock;
        }

        internal void Cancel()
        {
            generation++;
            ApplyAnimationClock(OpacityProperty, null);
            frame = null;
            Visibility = Visibility.Collapsed;
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (frame != null) dc.DrawImage(frame, new Rect(RenderSize));
        }

        internal static BitmapSource Capture(FrameworkElement surface, Brush background)
        {
            var bounds = new Rect(surface.RenderSize);
            var dpi = VisualTreeHelper.GetDpi(surface);
            double pixels = bounds.Width * dpi.DpiScaleX * bounds.Height * dpi.DpiScaleY;
            double scale = Math.Min(1, Math.Sqrt(PixelBudget / pixels));
            double dpiX = dpi.DpiScaleX * scale, dpiY = dpi.DpiScaleY * scale;
            var bitmap = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(bounds.Width * dpiX)),
                Math.Max(1, (int)Math.Ceiling(bounds.Height * dpiY)), 96 * dpiX, 96 * dpiY, PixelFormats.Pbgra32);
            var snapshot = new DrawingVisual();
            using (var dc = snapshot.RenderOpen())
            {
                dc.DrawRectangle(background, null, bounds);
                // Attach the already arranged scene only after disabling brush layout.
                // The VisualBrush(visual) constructor can otherwise queue a second
                // measure at the root's desired size (zero for a collapsed overlay).
                dc.DrawRectangle(new VisualBrush
                {
                    AutoLayoutContent = false,
                    Visual = surface,
                    ViewboxUnits = BrushMappingMode.Absolute,
                    Viewbox = bounds,
                    Stretch = Stretch.Fill
                }, null, bounds);
            }
            bitmap.Render(snapshot);
            bitmap.Freeze();
            return bitmap;
        }
    }
}
