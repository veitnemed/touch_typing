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
            if (sample.N("attempts") < 10) return 0;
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
        private string progressLayer = "base";
        private string progressReviewLanguage, progressReviewLayer;
        private string[] progressReviewKeys;
        private bool progressReviewWords;
        private bool progressWordsOnly = true;
        private readonly Dictionary<string, HashSet<string>> progressSelections = new Dictionary<string, HashSet<string>>();

        private void StartProgressReview(string language, string layer, string[] keys, bool words)
        {
            if (active || typingSession.Starting || !EnsureMenuEngine() || keys == null || keys.Length == 0) return;
            const string command = "typing-key-review-start";
            typingSession.Start(engine, command, EngineFields(command, "layout", language, "layer", layer,
                "keys", keys, "wordsOnly", words, "systemCapture", false), answer =>
            {
                progressReviewLanguage = language;
                progressReviewLayer = layer;
                progressReviewKeys = keys;
                progressReviewWords = words;
                typingReviewSource = answer.S("attemptId");
                practiceCatalog = ProgressPage;
                practiceOriginButton = "TypingProgressStartReview";
                practiceOriginScroll = 0;
                page = TypingPage;
                typingAttemptLanguage = language;
                StartSession(answer);
            }, StopSystemTypingCapture);
        }

        private static readonly Brush FocusEdge = Ui.Brush("#8A5172");
        private static string SessionSpan(int count)
        {
            return count == 1 ? "за последнее занятие" : count > 1 && count <= 4 ? "за " + count + " занятия" :
                count > 0 ? "за " + count + " занятий" : "за всё время";
        }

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
            var layerSwitch = Stack(true);
            var layerGroup = FilterPill(layerSwitch, "Карта статистики");
            layerGroup.HorizontalAlignment = HorizontalAlignment.Center;
            layerGroup.Margin = new Thickness(0, 0, 0, 16);
            root.Children.Add(layerGroup);

            var content = Stack();
            var palette = new KeyAccuracyMap(library.D("typing").Items("accuracyBands"));
            var board = new LiveKeyboard { IsHitTestVisible = false, AccuracyPalette = palette };
            var overlay = new Canvas();
            KeyboardNavigation.SetDirectionalNavigation(overlay, KeyboardNavigationMode.Contained);
            var chosenProfile = TypingKeyboard.FindProfile(library.S("keyboardProfile"));
            bool fixedDeck = chosenProfile != null && chosenProfile.Deck.Length > 0;
            var deck = new Grid { Width = fixedDeck ? 850 : 646, Height = fixedDeck ? 214 : 186 };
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
            int greenMin = library.D("typing").I("greenMinimum");
            int greenMax = library.D("typing").I("greenMaximum");
            var threshold = LiveSelect("Порог зелёного цвета", "TypingProgressThreshold",
                Enumerable.Range(greenMin, greenMax - greenMin + 1).Select(v => v == 100 ? "100%" : "от " + v + "%").ToArray(),
                library.D("typing").Items("accuracyBands").Last().I("minimum") - greenMin);
            threshold.Width = 110;
            threshold.ToolTip = "Порог зелёного цвета для всех раскладок";
            var yellow = ReferenceLabel(palette.Title(3), 13, ReferenceMuted, false);
            var legend = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            AutomationProperties.SetName(legend, "Шкала точности клавиш");
            for (int band = 0; band < palette.Count; band++)
            {
                var item = Stack(true);
                item.Margin = new Thickness(7, 3, 7, 3);
                item.Children.Add(new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(3),
                    BorderThickness = new Thickness(1), BorderBrush = KeyAccuracyMap.Edges[band],
                    Background = KeyAccuracyMap.Faces[band], Margin = new Thickness(0, 0, 5, 0) });
                if (band == 4) item.Children.Add(threshold);
                else item.Children.Add(band == 3 ? yellow : ReferenceLabel(palette.Title(band), 13, ReferenceMuted, false));
                legend.Children.Add(item);
            }
            content.Children.Add(legend);
            var practice = Stack();
            practice.Margin = new Thickness(0, 20, 0, 0);
            var practiceHeading = ReferenceLabel("Работа над ошибками", 18, ReferenceText, true);
            practiceHeading.TextAlignment = TextAlignment.Center;
            practice.Children.Add(practiceHeading);
            var selectionNote = ReferenceLabel("Выберите клавиши на клавиатуре", 13, ReferenceMuted, false);
            selectionNote.TextAlignment = TextAlignment.Center;
            selectionNote.Margin = new Thickness(0, 8, 0, 6);
            practice.Children.Add(selectionNote);
            var wordsOnly = new CheckBox { Content = "Только слова в нижнем регистре", IsChecked = progressWordsOnly,
                HorizontalAlignment = HorizontalAlignment.Center, Foreground = ReferenceText, Margin = new Thickness(0, 0, 0, 10) };
            AutomationProperties.SetAutomationId(wordsOnly, "TypingProgressWordsOnly");
            practice.Children.Add(wordsOnly);
            var addMistakes = PauseAction("", delegate { }, "TypingProgressAddMistakes", false, true);
            addMistakes.Visibility = Visibility.Collapsed;
            addMistakes.HorizontalAlignment = HorizontalAlignment.Center;
            addMistakes.Margin = new Thickness(0, 0, 0, 8);
            practice.Children.Add(addMistakes);
            var startReview = PauseAction("Начать тренировку", delegate { }, "TypingProgressStartReview", true);
            startReview.ToolTip = null;
            startReview.HorizontalAlignment = HorizontalAlignment.Center;
            startReview.IsEnabled = false;
            practice.Children.Add(startReview);
            content.Children.Add(practice);
            root.Children.Add(ArcadeCardPanel(content, new Thickness(16)));

            var buttons = new Dictionary<string, Button>();
            var languages = new Dictionary<string, Button>();
            var layers = new Dictionary<string, Button>();
            var selections = progressSelections;
            string[] suggestions = new string[0];
            string selectedKey = null;
            Func<HashSet<string>> chosen = delegate
            {
                string map = progressLanguage + ":" + progressLayer;
                HashSet<string> result;
                if (!selections.TryGetValue(map, out result)) selections.Add(map, result = new HashSet<string>());
                return result;
            };
            Func<string, string> target = delegate(string key)
            {
                if (key == "Space" && progressLayer == "base") return " ";
                if (key.StartsWith("Num", StringComparison.Ordinal) ||
                    new[] { "Up", "Down", "Left", "Right" }.Contains(key)) return "";
                var cap = library.Items("keyboard").SelectMany(row => row.Items()).FirstOrDefault(item => item.S("key") == key);
                if (cap == null) return "";
                string label = cap.S((progressLanguage == "RU" ? "ru" : "en") + (progressLayer == "symbols" ? "Shift" : ""));
                return label.Length == 1 ? label : "";
            };
            Action updateSelection = delegate
            {
                var selected = chosen();
                selected.RemoveWhere(key => !buttons.ContainsKey(key) || target(key).Length != 1);
                if (progressLayer == "base") progressWordsOnly = wordsOnly.IsChecked == true;
                bool invalid = wordsOnly.IsChecked == true && selected.Any(key => !char.IsLetter(target(key)[0]));
                var candidates = (from key in buttons.Keys
                              let sample = board.Accuracy.D(key)
                              let fresh = sample.N("recentMisses") > 0
                              let attempts = sample.N(fresh ? "recentAttempts" : "attempts")
                              let misses = fresh ? sample.N("recentMisses") :
                                  attempts > 0 ? attempts - sample.N("correct") : sample.N("historyMisses")
                              where misses > 0 && (attempts == 0 || misses <= attempts)
                              let value = target(key)
                              where value.Length == 1 && (wordsOnly.IsChecked != true || char.IsLetter(value[0]))
                              select new { Key = key, Name = value == " " ? "Пробел" : value, Misses = misses, Attempts = attempts,
                                  Fresh = fresh, Score = sample.N("focusScore", misses / (attempts + 40)) }).ToArray();
                bool recent = candidates.Any(item => item.Fresh);
                var ranked = candidates.Where(item => item.Fresh == recent)
                    .OrderByDescending(item => item.Score).ThenByDescending(item => item.Misses).ThenBy(item => item.Attempts)
                    .ThenBy(item => item.Key, StringComparer.Ordinal).Take(3).ToArray();
                suggestions = ranked.Select(item => item.Key).ToArray();
                bool legacy = ranked.Any(item => item.Attempts == 0);
                string heading = legacy ? "Ошибки из истории" : "Частые ошибки " +
                    SessionSpan(recent ? board.Accuracy.D(suggestions[0]).I("recentSessions") : 0);
                string summary = string.Join("  ·  ", ranked.Select(item => item.Name +
                    (legacy ? " ×" + item.Misses : "  " + item.Misses + " из " + item.Attempts)));
                bool auto = selected.Count == 0 && ranked.Length > 0 && !legacy;
                string names = string.Join(", ", ranked.Select(item => item.Name));
                startReview.IsEnabled = (auto || selected.Count > 0) && !invalid;
                ((TextBlock)startReview.Content).Text = auto ? "Отработать " + names : "Начать тренировку";
                AutomationProperties.SetName(startReview, ((TextBlock)startReview.Content).Text);
                addMistakes.Visibility = ranked.Length > 0 && !auto ? Visibility.Visible : Visibility.Collapsed;
                addMistakes.IsEnabled = suggestions.Any(key => !selected.Contains(key));
                if (ranked.Length > 0)
                {
                    ((TextBlock)addMistakes.Content).Text = "Добавить " + string.Join(", ", ranked.Select(item => item.Name));
                    AutomationProperties.SetName(addMistakes, "Добавить клавиши. " + heading + ". " + summary);
                    addMistakes.ToolTip = heading + " — " + summary;
                }
                selectionNote.Text = invalid ? "Для режима слов выберите только буквы" :
                    selected.Count > 0 ? "Выбрано клавиш: " + selected.Count :
                    ranked.Length > 0 ? heading + "  ·  " + summary : "Выберите клавиши на клавиатуре";
                foreach (var item in buttons)
                {
                    bool marked = selected.Contains(item.Key);
                    bool suggested = auto && suggestions.Contains(item.Key);
                    item.Value.BorderThickness = marked ? new Thickness(2) : suggested ? new Thickness(0, 0, 0, 4) : new Thickness(0);
                    item.Value.BorderBrush = marked ? ReferenceText : suggested ? FocusEdge : Brushes.Transparent;
                    AutomationProperties.SetItemStatus(item.Value, marked ? "Выбрана для тренировки" : "");
                }
            };
            addMistakes.Click += delegate
            {
                chosen().UnionWith(suggestions);
                updateSelection();
                if (startReview.IsEnabled) startReview.Focus();
                else wordsOnly.Focus();
            };
            wordsOnly.Checked += delegate { updateSelection(); };
            wordsOnly.Unchecked += delegate { updateSelection(); };
            startReview.Click += delegate
            {
                if (!startReview.IsEnabled || active || typingSession.Starting || !EnsureMenuEngine()) return;
                var keys = chosen().Count == 0 ? suggestions : chosen().OrderBy(key => key, StringComparer.Ordinal).ToArray();
                StartProgressReview(progressLanguage, progressLayer, keys, wordsOnly.IsChecked == true);
            };
            Action layoutKeys = delegate
            {
                if (board.ActualWidth <= 0 || board.ActualHeight <= 0) return;
                bool any = false, history = false;
                board.VisitDeck(board.DeckBounds, delegate(string key, string label, int finger, bool anchor, Rect rect)
                {
                    var sample = board.Accuracy.D(key);
                    any |= sample.N("attempts") > 0;
                    Button button;
                    if (!buttons.TryGetValue(key, out button))
                    {
                        Action focus = delegate {
                            selectedKey = key;
                            details.Text = AutomationProperties.GetName(buttons[key]);
                        };
                        Action select = delegate {
                            focus();
                            if (target(key).Length == 0)
                            {
                                selectionNote.Text = "Эту клавишу нельзя добавить в тренировку";
                                return;
                            }
                            if (!chosen().Remove(key)) chosen().Add(key);
                            updateSelection();
                        };
                        button = ReferenceButton(select, 4);
                        button.Background = Brushes.Transparent;
                        button.BorderThickness = new Thickness(0);
                        button.Padding = new Thickness(0);
                        button.GotKeyboardFocus += delegate { focus(); };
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
                    if (sample.N("historyMisses") > 0)
                    {
                        history = true;
                        description = caption + " · ошибок в истории: " + sample.S("historyMisses") + " · точность неизвестна";
                    }
                    if (sample.N("recentAttempts") > 0)
                        description += " · " + SessionSpan(sample.I("recentSessions")) + " " +
                            (sample.N("recentAttempts") - sample.N("recentMisses")) + " из " + sample.S("recentAttempts") + " верно";
                    if (sample.N("legacyAttempts") > 0)
                        description += " · до обновления " + sample.S("legacyCorrect") + " из " + sample.S("legacyAttempts");
                    AutomationProperties.SetName(button, description);
                    AutomationProperties.SetItemStatus(button, palette.Title(palette.Band(sample)));
                    if (sample.N("attempts") > 0 && sample.N("attempts") < 10)
                        AutomationProperties.SetItemStatus(button, "Мало попыток");
                    button.ToolTip = description;
                });
                if (!board.Accuracy.Exists)
                {
                    updateSelection();
                    details.Text = "Не удалось загрузить статистику. Выберите раскладку, чтобы повторить.";
                    return;
                }
                details.Text = selectedKey != null && buttons.ContainsKey(selectedKey) ?
                    AutomationProperties.GetName(buttons[selectedKey]) : any ? "Число под знаком — попытки. Цвет от 10 попыток. Цифры включают NumPad." :
                    history ? "В истории есть ошибки. Точность по клавишам появится после новых нажатий." :
                    "Точность появится после первых нажатий в разделе «Печать».";
                updateSelection();
            };
            Action<string> selectLanguage = delegate(string language)
            {
                progressLanguage = language;
                wordsOnly.IsEnabled = progressLayer == "base";
                wordsOnly.IsChecked = wordsOnly.IsEnabled && progressWordsOnly;
                foreach (var choice in languages) SetTypingLanguageState(choice.Value, choice.Key == progressLanguage);
                foreach (var choice in layers) SetTypingLanguageState(choice.Value, choice.Key == progressLayer);
                board.Accuracy = EnsureMenuEngine() ? Request("typing-key-accuracy", "layout", language, "layer", progressLayer, "includeHistory", true, "byTarget", true, "focus", true) : Data.Empty;
                board.Update(library.Items("keyboard"), language, new Data[0], progressLayer == "symbols" ? new[] { "LShift" } : new string[0], "", true, false, false,
                    library.S("keyboardProfile"), library.S("fnMode"));
                layoutKeys();
            };
            threshold.SelectionChanged += delegate
            {
                int value = greenMin + threshold.SelectedIndex;
                if (threshold.SelectedIndex < 0 || value == library.D("typing").Items("accuracyBands").Last().I("minimum")) return;
                var updated = Request("settings", "typingGreenThreshold", value);
                if (updated.Exists) library = updated;
                var bands = library.D("typing").Items("accuracyBands");
                threshold.SelectedIndex = bands.Last().I("minimum") - greenMin;
                board.AccuracyPalette = palette = new KeyAccuracyMap(bands);
                yellow.Text = palette.Title(3);
                board.InvalidateVisual();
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
            foreach (var item in new[] { new[] { "base", "Основная" }, new[] { "symbols", "Символы и заглавные" } })
            {
                string layer = item[0];
                var button = FilterPillButton(item[1], delegate { progressLayer = layer; selectLanguage(progressLanguage); }, 45);
                AutomationProperties.SetAutomationId(button, "TypingProgressLayer-" + layer);
                layers.Add(layer, button);
                layerSwitch.Children.Add(button);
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
