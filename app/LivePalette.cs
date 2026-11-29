using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal static class LivePalette
    {
        private sealed class Tone : INotifyPropertyChanged
        {
            private readonly Color dark, light;
            internal readonly SolidColorBrush Brush = new SolidColorBrush();

            internal Tone(string dark, string light)
            {
                this.dark = (Color)ColorConverter.ConvertFromString(dark);
                this.light = (Color)ColorConverter.ConvertFromString(light);
                BindingOperations.SetBinding(Brush, SolidColorBrush.ColorProperty, Bind());
            }

            public Color Color { get { return IsLight ? light : dark; } }
            public event PropertyChangedEventHandler PropertyChanged;

            internal Binding Bind()
            { return new Binding("Color") { Source = this, Mode = BindingMode.OneWay }; }

            internal void Refresh()
            {
                var changed = PropertyChanged;
                if (changed != null) changed(this, new PropertyChangedEventArgs("Color"));
            }
        }

        private static readonly Dictionary<string, Tone> tones = new Dictionary<string, Tone>();
        internal static bool IsLight { get; private set; }

        private static Tone Pair(string dark, string light)
        {
            string key = dark + light;
            Tone tone;
            if (!tones.TryGetValue(key, out tone))
            {
                tone = new Tone(dark, light);
                tones.Add(key, tone);
            }
            return tone;
        }

        internal static Brush Paint(string dark, string light) { return Pair(dark, light).Brush; }

        internal static GradientStop Stop(string dark, string light, double offset)
        {
            var stop = new GradientStop { Offset = offset };
            BindingOperations.SetBinding(stop, GradientStop.ColorProperty, Pair(dark, light).Bind());
            return stop;
        }

        internal static void SetLight(bool light)
        {
            if (IsLight == light) return;
            IsLight = light;
            foreach (Tone tone in new List<Tone>(tones.Values)) tone.Refresh();
        }
    }
}
