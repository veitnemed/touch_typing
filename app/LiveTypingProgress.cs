using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed class KeyAccuracyMap
    {
        internal static readonly Brush[] Faces = {
            Ui.Brush("#45414B"), Ui.Brush("#F48A98"), Ui.Brush("#F5AC74"), Ui.Brush("#F1D77E"), Ui.Brush("#A8DEA6")
        };
        internal static readonly Brush[] Edges = {
            Ui.Brush("#67616E"), Ui.Brush("#A44C60"), Ui.Brush("#A96A4A"), Ui.Brush("#A9924D"), Ui.Brush("#659163")
        };
        private readonly Data[] bands;
        internal int Count { get { return bands.Length; } }

        internal KeyAccuracyMap(IEnumerable<Data> definitions)
        {
            bands = definitions.ToArray();
            if (bands.Length != Faces.Length)
                throw new InvalidOperationException("Оболочка и учебный движок используют разные шкалы точности.");
        }

        internal string Title(int band) { return bands[band].S("title"); }

        private static int Percentage(Data sample)
        {
            double attempts = sample.N("attempts");
            return attempts > 0 ? (int)Math.Floor(100.0 * sample.N("correct") / attempts) : -1;
        }

        internal int Band(Data sample)
        {
            int value = Percentage(sample);
            for (int band = bands.Length - 1; band > 0; band--)
                if (value >= bands[band].I("minimum")) return band;
            return 0;
        }

        internal static string Describe(string caption, Data sample)
        {
            int value = Percentage(sample);
            return caption + " · " + (value < 0 ? "нет данных" :
                value + "% · " + sample.S("correct") + " из " + sample.S("attempts") + " верно");
        }
    }

    internal sealed partial class LiveStudio
    {
        private string progressLanguage;

        private FrameworkElement BuildKeyProgress()
        {
            var root = Stack();
            root.Margin = new Thickness(22, 18, 22, 20);
            root.MaxWidth = 1160;
            var title = TerminalHeading(ProgressPage);
            AutomationProperties.SetAutomationId(title, "TypingProgressHeading");
            root.Children.Add(title);
            var switches = Stack(true);
            var group = FilterPill(switches, "Раскладка статистики");
            group.HorizontalAlignment = HorizontalAlignment.Center;
            group.Margin = new Thickness(0, 0, 0, 20);
            root.Children.Add(group);

            var content = Stack();
            var palette = new KeyAccuracyMap(library.D("typing").Items("accuracyBands"));
            var board = new LiveKeyboard { IsHitTestVisible = false, AccuracyPalette = palette };
            var overlay = new Canvas();
            KeyboardNavigation.SetDirectionalNavigation(overlay, KeyboardNavigationMode.Contained);
            var deck = new Grid { Width = library.S("keyboardProfile") == "matebook-d16" ? 850 : 646,
                Height = library.S("keyboardProfile") == "matebook-d16" ? 214 : 186 };
            deck.Children.Add(board);
            deck.Children.Add(overlay);
            content.Children.Add(new Viewbox { Child = deck, Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center });

            var details = ReferenceLabel("", 15, ReferenceText, false);
            details.Margin = new Thickness(0, 12, 0, 10);
            details.TextAlignment = TextAlignment.Center;
            AutomationProperties.SetAutomationId(details, "TypingProgressDetails");
            AutomationProperties.SetLiveSetting(details, AutomationLiveSetting.Polite);
            content.Children.Add(details);
            var legend = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            AutomationProperties.SetName(legend, "Шкала точности клавиш");
            for (int band = 0; band < palette.Count; band++)
            {
                var item = Stack(true);
                item.Margin = new Thickness(7, 3, 7, 3);
                item.Children.Add(new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(3),
                    BorderThickness = new Thickness(1), BorderBrush = KeyAccuracyMap.Edges[band],
                    Background = KeyAccuracyMap.Faces[band], Margin = new Thickness(0, 0, 5, 0) });
                item.Children.Add(ReferenceLabel(palette.Title(band), 13, ReferenceMuted, false));
                legend.Children.Add(item);
            }
            content.Children.Add(legend);
            root.Children.Add(ArcadeCardPanel(content, new Thickness(16)));

            var buttons = new Dictionary<string, Button>();
            var languages = new Dictionary<string, Button>();
            string selectedKey = null;
            Action layoutKeys = delegate
            {
                if (board.ActualWidth <= 0 || board.ActualHeight <= 0) return;
                bool any = false;
                board.VisitDeck(board.DeckBounds, delegate(string key, string label, int finger, bool anchor, Rect rect)
                {
                    var sample = board.Accuracy.D(key);
                    any |= sample.N("attempts") > 0;
                    Button button;
                    if (!buttons.TryGetValue(key, out button))
                    {
                        Action select = delegate {
                            selectedKey = key;
                            details.Text = AutomationProperties.GetName(buttons[key]);
                        };
                        button = ReferenceButton(select, 4);
                        button.Background = Brushes.Transparent;
                        button.BorderThickness = new Thickness(0);
                        button.Padding = new Thickness(0);
                        button.GotKeyboardFocus += delegate { select(); };
                        AutomationProperties.SetAutomationId(button, "TypingProgressKey-" + key);
                        buttons.Add(key, button);
                        overlay.Children.Add(button);
                    }
                    button.Width = rect.Width;
                    button.Height = rect.Height;
                    Canvas.SetLeft(button, rect.Left);
                    Canvas.SetTop(button, rect.Top);
                    string caption = key == "Space" ? "Пробел" : string.IsNullOrWhiteSpace(label) ? key : label.Replace("\n", " / ");
                    string description = KeyAccuracyMap.Describe(caption, sample);
                    AutomationProperties.SetName(button, description);
                    AutomationProperties.SetItemStatus(button, palette.Title(palette.Band(sample)));
                    button.ToolTip = description;
                });
                if (!board.Accuracy.Exists)
                {
                    details.Text = "Не удалось загрузить статистику. Выберите раскладку, чтобы повторить.";
                    return;
                }
                details.Text = selectedKey != null && buttons.ContainsKey(selectedKey) ?
                    AutomationProperties.GetName(buttons[selectedKey]) : any ? "Выберите клавишу, чтобы увидеть точность." :
                    "Точность появится после первых нажатий в разделе «Печать».";
            };
            Action<string> selectLanguage = delegate(string language)
            {
                progressLanguage = language;
                foreach (var choice in languages) SetTypingLanguageState(choice.Value, choice.Key == progressLanguage);
                board.Accuracy = EnsureMenuEngine() ? Request("typing-key-accuracy", "layout", language) : Data.Empty;
                board.Update(library.Items("keyboard"), language, new Data[0], new string[0], "", true, false, false,
                    library.S("keyboardProfile"), library.S("fnMode"));
                layoutKeys();
            };
            foreach (string language in new[] { "RU", "EN" })
            {
                string layout = language;
                var button = FilterPillButton(layout, delegate { selectLanguage(layout); }, 45);
                languages.Add(layout, button);
                AutomationProperties.SetAutomationId(button, "TypingProgress-" + layout);
                AutomationProperties.SetName(button, layout == "RU" ? "Русская раскладка" : "Английская раскладка");
                switches.Children.Add(button);
            }
            switches.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (Keyboard.Modifiers != ModifierKeys.None) return;
                string layout;
                if (e.Key == Key.Left || e.Key == Key.Home) layout = "RU";
                else if (e.Key == Key.Right || e.Key == Key.End) layout = "EN";
                else return;
                e.Handled = true;
                selectLanguage(layout);
                languages[layout].Focus();
            };
            selectLanguage(progressLanguage ?? TypingCourseLayout());
            board.Loaded += delegate { layoutKeys(); };
            return Scroll(root);
        }
    }
}
