using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TouchTypingStudio
{
    internal sealed class SceneWallpaper : FrameworkElement
    {
        private static readonly BitmapSource Left = Load("lesson-desk-left");
        private static readonly BitmapSource Rail = Load("lesson-desk-rail");
        private static readonly BitmapSource Right = Load("lesson-desk-right");
        private bool lesson;

        internal SceneWallpaper()
        {
            Visibility = Visibility.Collapsed;
            ClipToBounds = true;
            IsHitTestVisible = false;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
            AutomationProperties.SetAutomationId(this, "TypingDesk");
            Loaded += delegate { SystemParameters.StaticPropertyChanged += ParametersChanged; RefreshVisibility(); };
            Unloaded += delegate { SystemParameters.StaticPropertyChanged -= ParametersChanged; };
        }

        private void ParametersChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "HighContrast") RefreshVisibility();
        }

        internal void RefreshVisibility()
        {
            Visibility = lesson && !LivePalette.IsLight && !SystemParameters.HighContrast
                ? Visibility.Visible : Visibility.Collapsed;
        }

        internal void SetLesson(bool active)
        {
            lesson = active;
            RefreshVisibility();
        }

        private static BitmapSource Load(string name)
        {
            using (var stream = typeof(SceneWallpaper).Assembly.GetManifestResourceStream("TouchTyping.Arcade." + name + ".png"))
            {
                if (stream == null) return null;
                var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                frame.Freeze();
                return frame;
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            var view = new Rect(RenderSize);
            dc.DrawRectangle(Brushes.Black, null, view);
            if (Left == null || Rail == null || Right == null || view.Width <= 0 || view.Height <= 0) return;

            var referenceWidth = Left.PixelWidth + Rail.PixelWidth + Right.PixelWidth;
            var scale = Math.Min(view.Width / referenceWidth, view.Height / 660);
            var leftWidth = Left.PixelWidth * scale;
            var rightWidth = Right.PixelWidth * scale;
            var leftHeight = Left.PixelHeight * scale;
            var rightHeight = Right.PixelHeight * scale;
            var railHeight = Rail.PixelHeight * scale;
            dc.DrawImage(Left, new Rect(0, view.Bottom - leftHeight, leftWidth, leftHeight));
            dc.DrawImage(Rail, new Rect(leftWidth, view.Bottom - railHeight, view.Width - leftWidth - rightWidth, railHeight));
            dc.DrawImage(Right, new Rect(view.Right - rightWidth, view.Bottom - rightHeight, rightWidth, rightHeight));
        }
    }
}
