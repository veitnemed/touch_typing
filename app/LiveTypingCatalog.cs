using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private static readonly string[] PythonDifficultyNames = { "Базовый", "Средний", "Сложный" };
        private const string PythonDifficultyGuide = "Базовый — слова, : и (); в примерах кода — cfg.fs и fs: int   ·   Средний — [] и {}   ·   Сложный — декораторы и спецсимволы";
        private readonly Dictionary<string, ComboBox> pythonDifficulty = new Dictionary<string, ComboBox>();
        private bool synchronizingPythonDifficulty;

        private string TypingCourseLayout()
        {
            if (typingCourseLanguage != "RU" && typingCourseLanguage != "EN") typingCourseLanguage = CurrentLayout();
            return typingCourseLanguage;
        }

        private string TypingPracticeLayout()
        {
            string layout = library.S("typingPracticeLayout");
            return layout == "RU" || layout == "EN" ? layout : CurrentLayout();
        }

        private void SaveTypingPracticeLayout(string layout)
        {
            var saved = Request("settings", "typingPracticeLayout", layout);
            if (saved.Exists && string.IsNullOrWhiteSpace(engine.Notice)) library = saved;
        }

        private static bool IsNavigationShorts(string mode)
        { return mode == "ShortsArrows" || IsNavigationEditor(mode); }

        private static bool IsNavigationEditor(string mode)
        { return mode == "NavigationFlow" || mode == "NavigationSelection"; }

        private static bool IsNavigationCourse(string mode)
        { return mode == "navigation-text" || mode == "navigation-switch"; }

        private static string NavigationDescription(string mode)
        {
            switch (mode)
            {
                case "ShortsArrows": return "Печатайте слова и нажимайте стрелки, Home и End.";
                case "NavigationFlow": return "Caps + J K L I U O  ·  Shift  ·  6 этапов в редакторе";
                case "NavigationSelection": return "Удерживайте Shift и выделяйте подчёркнутый текст стрелками, Home и End.";
                case "navigation-text": return "Перемещайте курсор, выделяйте и правьте текст.";
                case "navigation-switch": return "Чередуйте правки, перемещения и выделение в одном документе.";
                default: return "";
            }
        }

        private void StartNavigationLesson(string mode)
        {
            navigationFromPlan = false;
            var origin = center.Content as ScrollViewer;
            practiceOriginScroll = origin == null ? 0 : origin.VerticalOffset;
            practiceOriginButton = "TypingRow-" + mode;
            practiceCatalog = TypingPage;
            StartSelection(mode, navigationLayout: TypingPracticeLayout());
        }

        private void ApplyStudioTheme(bool refreshAppearance = true)
        {
            bool locked = active && !labActive && page == TypingPage;
            if (locked && state.S("expectedKind") == "command")
                typingAttemptLanguage = state.B("logicalNavigation") ? state.S("wantedLayout", "EN") : "EN";
            if (locked && state.S("expectedKind") != "command")
            {
                if (state.B("bilingual")) typingAttemptLanguage = state.S("wantedLayout", typingAttemptLanguage ?? "EN");
                string target = state.S("trueTypeTarget");
                if (target.Length == 0) target = state.S("expected");
                if (target.Length != 1 && state.S("trueTypeTarget").Length == 0) target = state.S("after");
                if (target.Length > 0)
                {
                    var script = CodeText.Language(target[0]);
                    if (script == Layout.Russian) typingAttemptLanguage = "RU";
                    else if (script == Layout.English) typingAttemptLanguage = "EN";
                }
            }
            string language = locked ? typingAttemptLanguage ?? TypingCourseLayout() : null;
            bool light = locked && state.B("isExam");
            bool changed = LivePalette.IsLight != light;
            if (changed && themeSurface != null && WindowState != WindowState.Minimized)
            {
                if (TypingVisualEffectsEnabled) themeTransition.FadeFrom(themeSurface, Background);
                else themeTransition.Cancel();
            }
            LivePalette.SetLight(light);
            if (changed || refreshAppearance) ApplyReferenceAppearance();
            AutomationProperties.SetItemStatus(this, locked ? "Печать · " + language + (light ? " · светлая тема" : " · тёмная тема") : "");
            if (!changed) return;
            if (keyboard != null) keyboard.InvalidateVisual();
            if (tape != null) tape.InvalidateVisual();
            if (labDesktop != null) labDesktop.InvalidateVisual();
        }

        private FrameworkElement SavedClassicActions(Data item)
        {
            var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) };
            string status = item.S("title") + " · цикл " + item.I("cycle") + "/" + item.I("cycles") +
                " · " + item.I("done") + "/" + item.I("total");
            var text = Label(status, 14, ReferenceText);
            text.VerticalAlignment = VerticalAlignment.Center;
            text.MaxWidth = 365;
            text.ToolTip = status;
            text.Margin = new Thickness(0, 0, 12, 0);
            row.Children.Add(text);
            var resume = ActionButton("Продолжить", delegate { ContinueSavedClassic(item); }, true);
            AutomationProperties.SetAutomationId(resume, "TypingContinueClassic");
            AutomationProperties.SetName(resume, "Продолжить · " + status);
            resume.Loaded += delegate { if (!active && page == TypingPage) resume.Focus(); };
            row.Children.Add(resume);
            var reject = ActionButton("Отказаться", delegate
            {
                if (active || typingSession.Starting || typingSession.Ending || !EnsureMenuEngine()) return;
                if (!ShowStudioDialog("Отказаться от занятия?", status +
                    ". Сохранённая позиция будет удалена. Результат в историю не попадёт.",
                    "Отказаться", true, "TypingForget")) { resume.Focus(); return; }
                if (Request("typing-forget", "id", item.S("id"), "revision", item.S("revision")).Value() == "ok")
                    ShowPage(TypingPage);
            });
            AutomationProperties.SetAutomationId(reject, "TypingForgetClassic");
            AutomationProperties.SetName(reject, "Отказаться от сохранённого занятия");
            row.Children.Add(reject);
            return row;
        }

        private void ContinueSavedClassic(Data item)
        {
            if (active || typingSession.Starting || typingSession.Ending || !EnsureMenuEngine()) return;
            const string command = "typing-continue";
            var fields = EngineFields(command, "id", item.S("id"), "revision", item.S("revision"), "layout", CurrentLayout());
            typingSession.Start(engine, command, fields, answer =>
            {
                selectedTyping = answer.S("mode");
                selectedTypingLevel = answer.I("level");
                selectedCycleChoice = Math.Max(0, answer.I("cycles") - 1);
                lastTypingExam = false;
                lastTrueType = answer.B("trueType");
                selectedTime = Math.Max(0, Array.IndexOf(new[] { 0, 60, 180, 300, 600, 30 }, answer.I("timeLimit")));
                practiceCatalog = TypingPage;
                practiceOriginButton = null;
                practiceOriginScroll = 0;
                typingAttemptLanguage = answer.S("wantedLayout", CurrentLayout());
                StartSession(answer);
            }, StopSystemTypingCapture);
        }

        private FrameworkElement BuildTypingCatalog(Data[] course, Data[] reading, Dictionary<string, Option> options,
            FrameworkElement practiceOptions)
        {
            TypingCourseLayout();

            var catalog = Stack();
            var sections = new UniformGrid { Rows = 1, HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center };
            var languages = new UniformGrid { Rows = 1 };
            var practiceLanguages = new UniformGrid { Rows = 1 };
            var navigationLanguages = new UniformGrid { Rows = 1 };
            var content = Stack();
            var buttons = new Dictionary<string, Button>();
            var languageButtons = new Dictionary<string, Button>();
            var practiceLanguageButtons = new Dictionary<string, Button>();
            var navigationLanguageButtons = new Dictionary<string, Button>();
            var title = TerminalHeading(TypingPage);
            AutomationProperties.SetAutomationId(title, "TypingCatalogHeading");
            string typingHeading = title.Text;
            catalog.Children.Add(title);
            var saved = library.D("typing").D("savedClassic");
            if (saved.Exists) catalog.Children.Add(SavedClassicActions(saved));
            var filters = Stack();
            filters.HorizontalAlignment = HorizontalAlignment.Center;
            var sectionGroup = FilterGroup(sections);
            var languageGroup = FilterPill(languages, "Раскладка курса и экзаменов");
            var practiceLanguageGroup = FilterPill(practiceLanguages, "Язык связного текста и навигации");
            var navigationLanguageGroup = FilterPill(navigationLanguages, "Язык текста навигации");
            var navigationFilters = Stack(true);
            navigationFilters.Margin = new Thickness(0, 0, 0, 10);
            var navigationCaption = Label("Язык текста", 14, ReferenceMuted);
            navigationCaption.VerticalAlignment = VerticalAlignment.Center;
            navigationCaption.Margin = new Thickness(0, 0, 10, 0);
            navigationFilters.Children.Add(navigationCaption);
            navigationFilters.Children.Add(navigationLanguageGroup);
            sectionGroup.CornerRadius = new CornerRadius(14);
            sectionGroup.HorizontalAlignment = languageGroup.HorizontalAlignment = practiceLanguageGroup.HorizontalAlignment = HorizontalAlignment.Center;
            languageGroup.Margin = practiceLanguageGroup.Margin = new Thickness(0, 7, 0, 0);
            filters.Children.Add(sectionGroup);
            filters.Children.Add(languageGroup);
            filters.Children.Add(practiceLanguageGroup);
            catalog.Children.Add(new Border { Child = filters, BorderBrush = ReferenceEdge,
                BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 10) });
            catalog.Children.Add(practiceOptions);
            catalog.Children.Add(content);

            Action show = delegate
            {
                typingRows.Clear();
                pythonDifficulty.Clear();
                content.Children.Clear();
                string section = typingCatalogSection;
                bool practice = section == "free", exams = section == "exams";
                wallpaper.SetScene(exams ? DeskSceneKind.TypingExamCatalog : DeskSceneKind.None);
                wallpaper.SetMotion(exams && TypingSceneMotionEnabled);
                title.Text = exams ? "› ЭКЗАМЕНЫ_" : typingHeading;
                AutomationProperties.SetName(title, exams ? "Экзамены" : TypingPage);
                if (!SystemParameters.HighContrast)
                {
                    title.Foreground = exams ? LilacAccent : practice ? WarmAccent : TerminalInk();
                    practiceLanguageGroup.Background = navigationLanguageGroup.Background = WarmPanel;
                    practiceLanguageGroup.BorderBrush = navigationLanguageGroup.BorderBrush = WarmEdge;
                    sectionGroup.Background = exams ? LilacPanel : practice ? WarmPanel : ArcadePanelFill;
                    sectionGroup.BorderBrush = exams ? LilacEdge : practice ? WarmEdge : ArcadePanelEdge;
                }
                languageGroup.Visibility = practice ? Visibility.Collapsed : Visibility.Visible;
                practiceLanguageGroup.Visibility = practice ? Visibility.Visible : Visibility.Collapsed;
                practiceOptions.Visibility = section == "exams" ? Visibility.Collapsed : Visibility.Visible;
                foreach (var pair in buttons)
                {
                    SetTypingTabState(pair.Value, pair.Key == section);
                    if (pair.Key == section && !SystemParameters.HighContrast)
                    {
                        pair.Value.Foreground = exams ? LilacAccent : practice ? WarmAccent : ReferenceAccent;
                        pair.Value.BorderBrush = exams ? LilacEdge : practice ? WarmEdge : Brushes.Transparent;
                        pair.Value.Background = exams ? LilacPanel : practice ? WarmPanel : ReferencePrimary;
                    }
                }
                foreach (var pair in languageButtons) SetTypingLanguageState(pair.Value, pair.Key == typingCourseLanguage);
                string practiceLayout = TypingPracticeLayout();
                foreach (var pair in practiceLanguageButtons.Concat(navigationLanguageButtons))
                {
                    SetTypingLanguageState(pair.Value, pair.Key == practiceLayout);
                    if (!SystemParameters.HighContrast && pair.Key == practiceLayout)
                    {
                        pair.Value.Background = WarmAction;
                        pair.Value.Foreground = WarmActionInk;
                    }
                }

                if (section == "exams")
                {
                    beginControl = null;
                    content.Children.Add(BuildTypingExamCatalog(typingCourseLanguage));
                    if (!SystemParameters.HighContrast)
                        content.Children.Add(new Border { Height = 100, IsHitTestVisible = false });
                    ApplyStudioTheme();
                    return;
                }
                if (section == "free")
                {
                    var texts = reading.Where(item => item.S("language") == practiceLayout).ToArray();
                    if (texts.Length > 0) AddTypingCourseGroup(content, texts, options, "reading", "Связный текст", 4);
                    foreach (var group in library.D("typing").Items("practiceGroups"))
                    {
                        var entries = group.Items("modes").Select(item => item.Value()).Where(options.ContainsKey)
                            .Select(id => options[id]).ToArray();
                        if (entries.Length == 0) continue;
                        string groupId = group.S("id");
                        var heading = TypingSectionHeading(group.S("title"));
                        AutomationProperties.SetAutomationId(heading, "TypingGroup-" + groupId);
                        if (!SystemParameters.HighContrast) heading.Foreground = WarmAccent;
                        content.Children.Add(heading);
                        bool python = groupId == "code";
                        if (python)
                        {
                            var guide = Label(PythonDifficultyGuide, 13, ReferenceMuted);
                            guide.Margin = new Thickness(0, 0, 0, 8);
                            content.Children.Add(guide);
                        }
                        if (groupId == "navigation")
                        {
                            content.Children.Add(navigationFilters);
                            entries = entries.Concat(new[] {
                                new Option("navigation-text", "Навигация и редактирование текста"),
                                new Option("navigation-switch", "Переключение: правки и навигация")
                            }).ToArray();
                        }
                        content.Children.Add(BuildTypingGrid(entries, python));
                    }
                    if (typingRows.Count > 0 && !typingRows.Any(row => row.Mode == Get(typingSelect)))
                        typingSelect.SelectedItem = options[typingRows[0].Mode];
                    RefreshSelectedCourseCard();
                    ApplyStudioTheme();
                    return;
                }

                var lessons = course.Where(item => item.S("language") == typingCourseLanguage).ToArray();
                foreach (var group in lessons.GroupBy(item => item.S("group")))
                    AddTypingCourseGroup(content, group, options, group.Key, group.First().S("groupTitle"), 4);
                if (lessons.Length > 0 && !lessons.Any(item => item.S("id") == Get(typingSelect)))
                    typingSelect.SelectedItem = options[lessons[0].S("id")];
                RefreshSelectedCourseCard();
                ApplyStudioTheme();
            };

            Action redraw = delegate { show(); RefreshTypingRecords(); };
            if (course.Length > 0)
                AddTypingTab("lessons", "Курс", sections, buttons, delegate { typingCatalogSection = "lessons"; redraw(); });
            AddTypingTab("free", "Практика", sections, buttons, delegate { typingCatalogSection = "free"; redraw(); });
            if (library.D("typing").Items("exams").Any())
                AddTypingTab("exams", "Экзамены", sections, buttons, delegate { typingCatalogSection = "exams"; redraw(); });
            foreach (string layout in new[] { "RU", "EN" })
            {
                var button = FilterPillButton(layout, delegate
                {
                    if (typingCourseLanguage == layout) return;
                    typingCourseLanguage = layout;
                    redraw();
                }, 45);
                AutomationProperties.SetAutomationId(button, "TypingCatalog-" + layout);
                string description = layout == "RU" ? "Русская раскладка" : "Английская раскладка";
                button.ToolTip = description;
                AutomationProperties.SetHelpText(button, description);
                languageButtons.Add(layout, button);
                languages.Children.Add(button);

                foreach (bool navigation in new[] { false, true })
                {
                    var choices = navigation ? navigationLanguageButtons : practiceLanguageButtons;
                    var choice = FilterPillButton(layout, delegate
                    {
                        SaveTypingPracticeLayout(layout);
                        redraw();
                        choices[layout].Focus();
                    }, 45);
                    AutomationProperties.SetAutomationId(choice, (navigation ? "TypingNavigation-" : "TypingPractice-") + layout);
                    choice.ToolTip = "Связный текст и навигация · " + description;
                    AutomationProperties.SetHelpText(choice, (string)choice.ToolTip);
                    choices.Add(layout, choice);
                    (navigation ? navigationLanguages : practiceLanguages).Children.Add(choice);
                    choice.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
                    {
                        if (Keyboard.Modifiers != ModifierKeys.None) return;
                        var next = e.Key == Key.Left || e.Key == Key.Home ? "RU" :
                            e.Key == Key.Right || e.Key == Key.End ? "EN" : "";
                        if (next.Length == 0) return;
                        e.Handled = true;
                        if (!e.IsRepeat) choices[next].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    };
                }
            }
            typingSelect.SelectionChanged += delegate
            {
                string mode = Get(typingSelect);
                var lesson = course.FirstOrDefault(item => item.S("id") == mode);
                string section = lesson == null ? "free" : "lessons";
                if (section != typingCatalogSection || lesson != null && lesson.S("language") != typingCourseLanguage)
                {
                    typingCatalogSection = section;
                    if (lesson != null) typingCourseLanguage = lesson.S("language");
                    redraw();
                }
                else RefreshSelectedCourseCard();
            };
            show();
            return catalog;
        }

        private FrameworkElement PracticeDifficulty(Option option)
        {
            var stored = Request("mode-options", "scope", "typing", "mode", option.Value);
            var level = Select("Сложность · " + option.Caption, PythonDifficultyNames, stored.I("level"), 119);
            level.HorizontalAlignment = HorizontalAlignment.Right;
            level.VerticalAlignment = VerticalAlignment.Top;
            level.Margin = new Thickness(0, 7, 9, 0);
            if (option.Value.StartsWith("Code") || option.Value == "Project") level.ToolTip = PythonDifficultyGuide;
            AutomationProperties.SetAutomationId(level, "PythonDifficulty-" + option.Value);
            pythonDifficulty.Add(option.Value, level);
            level.SelectionChanged += delegate
            {
                if (synchronizingPythonDifficulty || level.SelectedIndex < 0) return;
                int wanted = level.SelectedIndex;
                typingSelect.SelectedItem = option;
                typingLevel.SelectedIndex = wanted;
                SynchronizePythonDifficulty();
            };
            return level;
        }

        private void SynchronizePythonDifficulty()
        {
            ComboBox level;
            if (!pythonDifficulty.TryGetValue(Get(typingSelect), out level)) return;
            synchronizingPythonDifficulty = true;
            try { level.SelectedIndex = typingLevel.SelectedIndex; }
            finally { synchronizingPythonDifficulty = false; }
        }

        private void AddTypingCourseGroup(Panel content, IEnumerable<Data> lessons, Dictionary<string, Option> options,
            string id, string name, int maximum)
        {
            var heading = TypingSectionHeading(name);
            AutomationProperties.SetAutomationId(heading, "TypingGroup-" + id);
            content.Children.Add(heading);
            var grid = new Grid();
            foreach (var lesson in lessons) grid.Children.Add(BuildCourseCard(lesson, options[lesson.S("id")]));
            ArrangeTypingCards(grid, true, maximum, id == "reading");
            content.Children.Add(grid);
        }

        private void RefreshSelectedCourseCard()
        {
            string current = Get(typingSelect);
            var selectedRow = typingRows.FirstOrDefault(row => row.Mode == current);
            beginControl = selectedRow == null ? null : selectedRow.Button;
            foreach (var row in typingRows)
            {
                bool selected = row.Mode == current;
                if (row.RoundProgress == null)
                {
                    if (typingCatalogSection == "free") ModeCard(row.Button, WarmPanel, selected ? WarmAccent : WarmEdge);
                    continue;
                }
                SetArcadeCardTone(row.Button, row.Band, IsReadingCard(row.Mode), selected);
                AutomationProperties.SetItemStatus(row.Button, selected ? "Выбран" : "");
            }
        }

        private static void AddTypingTab(string id, string label, Panel panel, Dictionary<string, Button> buttons, Action select)
        {
            var button = ActionButton(label, select);
            button.Margin = new Thickness(1, 0, 1, 0);
            button.MinHeight = 34;
            button.MinWidth = 84;
            AutomationProperties.SetAutomationId(button, "TypingCatalog-" + id);
            AutomationProperties.SetName(button, label);
            buttons.Add(id, button);
            panel.Children.Add(button);
        }

        private static void SetTypingTabState(Button button, bool selected)
        {
            button.Background = selected ? ReferencePrimary : Brushes.Transparent;
            button.Foreground = selected ? ReferenceAccent : ReferenceMuted;
            if (selected && SystemParameters.HighContrast)
            {
                button.Background = SystemColors.HighlightBrush;
                button.Foreground = SystemColors.HighlightTextBrush;
            }
            button.BorderBrush = Brushes.Transparent;
            AutomationProperties.SetItemStatus(button, selected ? "Открыта" : "");
        }

        private static void SetTypingLanguageState(Button button, bool selected)
        {
            button.Background = selected ? PrimaryFill : Brushes.Transparent;
            button.Foreground = selected ? PrimaryInk : ReferenceText;
            button.BorderBrush = Brushes.Transparent;
            AutomationProperties.SetItemStatus(button, selected ? "Выбрана" : "");
        }

        private static TextBlock TypingSectionHeading(string title)
        {
            var heading = Label(title, 21, ReferenceText, true);
            heading.Margin = new Thickness(0, 18, 0, 9);
            return heading;
        }

        private static bool IsReadingCard(string mode)
        { return mode.StartsWith("lesson:reading-", StringComparison.Ordinal); }

        private static string ReadingCardSample(string mode, bool russian)
        {
            if (mode.EndsWith("-words", StringComparison.Ordinal))
                return russian ? "лес река ветер тропа" : "forest river wind trail";
            if (mode.EndsWith("-sentences", StringComparison.Ordinal))
                return russian ? "Ветер стих, и стало тихо." : "The wind fell, and all was quiet.";
            if (mode.EndsWith("-longwords", StringComparison.Ordinal))
                return russian ? "непредсказуемое" : "interconnected";
            return russian ? "«Море!» — Кто там?" : "“At last!” — Who’s there?";
        }

        private static readonly Brush[] CardKeyColors = {
            Ui.Brush("#C8E898"), Ui.Brush("#A7C7F5"), Ui.Brush("#FFD099"),
            Ui.Brush("#C5B6F3"), Ui.Brush("#9EDED6"), Ui.Brush("#FFAECC")
        };

        private static FrameworkElement CourseTitleKeys(string title, Data[] groups, bool russian, int tint, bool reading)
        {
            if (SystemParameters.HighContrast)
                return ReferenceLabel(title, 20, SystemColors.WindowTextBrush, true);
            bool keyboard = groups.Length != 0;
            string[] words = keyboard ? groups.Select(group => group.Value()).ToArray() :
                title.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            Panel caps = keyboard ? (Panel)Stack(true) : new WrapPanel();
            for (int word = 0; word < words.Length; word++)
            {
                var chunk = Stack(true);
                if (!keyboard) chunk.Margin = new Thickness(0, 0, 4, 2);
                var glyphs = StringInfo.GetTextElementEnumerator(words[word]);
                while (glyphs.MoveNext())
                {
                    string glyph = glyphs.GetTextElement();
                    var finger = keyboard && glyph.Length == 1 ? TypingKeyboard.Hint(glyph[0], russian ? Layout.Russian : Layout.English) : null;
                    var face = finger == null ?
                        CardKeyColors[reading ? word == 0 ? 5 : 2 : (tint + word) % CardKeyColors.Length] :
                        LiveKeyboard.Zone(finger.Cap.Finger);
                    double width = keyboard ? Math.Max(25, Math.Min(42, 145.0 / Math.Max(title.Length, 1))) : 17;
                    var cap = new Grid { Width = width, Height = keyboard ? 39 : 29, Margin = new Thickness(0, 0, 2, 0) };
                    var stem = new Border { CornerRadius = new CornerRadius(4), Background = Ui.Brush("#544A5F"),
                        Margin = new Thickness(0, 3, 0, 0) };
                    cap.Children.Add(stem);
                    var letter = new TextBlock { Text = glyph, Foreground = Ui.Brush("#1A1924"), FontWeight = FontWeights.Bold,
                        FontFamily = LiveArcadeStyle.Mono, FontSize = keyboard ? 20 : 14,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    cap.Children.Add(new Border { Background = face, BorderBrush = Ui.Brush("#BAFFFFFF"),
                        BorderThickness = new Thickness(1, 1, 1, 0), CornerRadius = new CornerRadius(4),
                        Margin = new Thickness(0, 0, 0, 4), Child = letter });
                    chunk.Children.Add(cap);
                }
                if (keyboard) caps.Children.Add(chunk);
                else caps.Children.Add(new Viewbox { Child = chunk, MaxWidth = reading ? 208 : 168,
                    StretchDirection = StretchDirection.DownOnly, Stretch = Stretch.Uniform });
            }
            if (!keyboard) return caps;
            return new Viewbox { Child = caps, StretchDirection = StretchDirection.DownOnly, Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        }

        private FrameworkElement MakeTrueTypeControl(Option option, bool reading, bool practice)
        {
            var mode = ReferenceButton(delegate {
                typingSelect.SelectedItem = option;
                StartTyping(true);
            }, 6);
            mode.Content = "True Type";
            mode.FontFamily = LiveUiFont.ForWeight(FontWeights.Bold);
            mode.FontWeight = FontWeights.Bold;
            mode.FontSize = reading ? 15 : 13;
            mode.Background = SystemParameters.HighContrast ? SystemColors.HighlightBrush : practice ? WarmAction : ArcadeMint;
            mode.Foreground = SystemParameters.HighContrast ? SystemColors.HighlightTextBrush : practice ? WarmActionInk : ArcadeMintInk;
            mode.BorderBrush = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : practice ? WarmEdge : ArcadeMintStem;
            mode.BorderThickness = new Thickness(1, 1, 1, 3);
            mode.Padding = new Thickness(10, 3, 10, 4);
            mode.MinHeight = reading ? 36 : 32;
            mode.MinWidth = reading ? 104 : 92;
            mode.ToolTip = "Печатайте дальше после ошибки. Исправляйте символы клавишей Backspace.";
            AutomationProperties.SetAutomationId(mode, "TypingTrueType-" + option.Value);
            AutomationProperties.SetName(mode, "True Type · " + option.Caption);
            AutomationProperties.SetHelpText(mode, (string)mode.ToolTip);
            return mode;
        }

        private Grid TypingCardWithMode(Button card, Option option, bool practice = false)
        {
            var tile = new Grid();
            tile.Children.Add(card);
            if (option.Value == "CodeAssist")
            {
                var libraryChoice = Select("Библиотеки Python", CodeLibraries, library.S("typingCodeLibrary", "python"), 116);
                libraryChoice.HorizontalAlignment = HorizontalAlignment.Right;
                libraryChoice.VerticalAlignment = VerticalAlignment.Bottom;
                libraryChoice.Margin = new Thickness(0, 0, 13, 11);
                libraryChoice.ToolTip = "Библиотеки для подсказок в практике кода";
                AutomationProperties.SetAutomationId(libraryChoice, "TypingCodeLibrary");
                libraryChoice.GotKeyboardFocus += delegate { typingSelect.SelectedItem = option; };
                libraryChoice.SelectionChanged += delegate
                {
                    string selected = Get(libraryChoice);
                    if (selected == library.S("typingCodeLibrary", "python")) return;
                    var saved = Request("settings", "typingCodeLibrary", selected);
                    if (saved.Exists && string.IsNullOrWhiteSpace(engine.Notice)) library = saved;
                    libraryChoice.SelectedIndex = Pick(CodeLibraries, library.S("typingCodeLibrary", "python"));
                };
                tile.Children.Add(libraryChoice);
                return tile;
            }
            if (IsNavigationShorts(option.Value) || IsNavigationCourse(option.Value)) return tile;
            // The primary and secondary actions remain sibling controls for independent activation.
            bool reading = IsReadingCard(option.Value);
            var mode = MakeTrueTypeControl(option, reading, practice);
            mode.Margin = new Thickness(0, 0, reading ? 0 : 13, 11);
            mode.HorizontalAlignment = reading ? HorizontalAlignment.Center : HorizontalAlignment.Right;
            mode.VerticalAlignment = VerticalAlignment.Bottom;
            if (reading && !SystemParameters.HighContrast)
            {
                var vents = new Grid { Height = 28, Margin = new Thickness(14, 0, 14, 16),
                    VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false };
                vents.ColumnDefinitions.Add(new ColumnDefinition());
                vents.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(126) });
                vents.ColumnDefinitions.Add(new ColumnDefinition());
                for (int column = 0; column <= 2; column += 2)
                {
                    var ribs = Stack();
                    Grid.SetColumn(ribs, column);
                    for (int rib = 0; rib < 3; rib++)
                        ribs.Children.Add(new Border { Height = 4, Background = ArcadeReadingInset,
                            BorderBrush = ArcadeReadingEdge, BorderThickness = new Thickness(0, 0, 0, 1),
                            CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 0, 4) });
                    vents.Children.Add(ribs);
                }
                tile.Children.Add(vents);
            }
            tile.Children.Add(mode);
            return tile;
        }

        private FrameworkElement BuildCourseCard(Data lesson, Option option)
        {
            string name = lesson.S("title");
            int total = lesson.I("roundCount");
            int completed = Math.Max(0, Math.Min(total, lesson.I("completedRounds")));
            var card = ArcadeCard(delegate
            {
                typingSelect.SelectedItem = option;
                StartTyping();
            });
            bool reading = IsReadingCard(option.Value);
            bool russian = lesson.S("language") == "RU";
            card.MinHeight = reading ? 173 : 131;
            card.Padding = new Thickness(15, 14, 15, reading ? 52 : 13);
            AutomationProperties.SetAutomationId(card, "TypingRow-" + option.Value);
            card.GotKeyboardFocus += delegate { typingSelect.SelectedItem = option; };
            var row = new TypingRow { Button = card, Mode = option.Value, Name = name,
                RoundProgress = "Пройдено подходов " + completed + " из " + total + "." };
            typingRows.Add(row);
            var groups = lesson.Items("keyGroups").ToArray();
            bool pythonSymbols = option.Value.StartsWith("lesson:python-symbols-", StringComparison.Ordinal);
            int sourceId = lesson.I("sourceLessonId");
            int tint = name.Length == 0 ? 0 : char.ToLowerInvariant(name[0]) % CardKeyColors.Length;
            var shownGroups = option.Value.EndsWith("python-symbols-3", StringComparison.Ordinal) ? groups.Skip(groups.Length - 3).ToArray() : groups;
            var title = CourseTitleKeys(name, shownGroups, russian, tint, reading);
            title.Margin = new Thickness(0, 0, sourceId > 0 && groups.Length != 0 ? 23 : 0, 0);
            var face = Stack();
            face.VerticalAlignment = VerticalAlignment.Center;
            if (pythonSymbols)
            {
                var heading = ReferenceLabel(name, 16, ReferenceText, true);
                heading.Margin = new Thickness(0, 0, 0, 8);
                face.Children.Add(heading);
                card.ToolTip = "Клавиши: " + lesson.S("specimen");
            }
            face.Children.Add(title);
            if (reading)
            {
                var sample = ReferenceLabel(ReadingCardSample(option.Value, russian), 13, ReferenceText, false);
                sample.FontFamily = LiveArcadeStyle.Mono;
                sample.TextWrapping = TextWrapping.NoWrap;
                sample.TextTrimming = TextTrimming.CharacterEllipsis;
                var inset = new Border { Child = sample, Padding = new Thickness(10, 7, 10, 7),
                    CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1),
                    Background = SystemParameters.HighContrast ? SystemColors.WindowBrush : ArcadeReadingInset,
                    BorderBrush = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : ArcadeReadingEdge,
                    Margin = new Thickness(0, 9, 0, 0) };
                AutomationProperties.SetAutomationId(inset, "TypingReadingSample-" + option.Value);
                face.Children.Add(inset);
            }
            card.Content = TypingCardFace(face, row, reading, true);
            var tile = TypingCardWithMode(card, option);
            if (reading) return WithPlanControls(tile, option);
            if (sourceId <= 0) return tile;
            string url = "https://stamina-online.com/ru/workout/lesson/" + sourceId.ToString(CultureInfo.InvariantCulture);
            var original = ReferenceButton(delegate
            {
                try
                {
                    using (Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { }
                }
                catch (Win32Exception) { SetNotice("Не удалось открыть урок в браузере. Адрес урока — " + url); }
                catch (InvalidOperationException) { SetNotice("Не удалось открыть урок в браузере. Адрес урока — " + url); }
            }, 5);
            original.Content = Label("↗", 15, ReferenceMuted);
            original.HorizontalAlignment = HorizontalAlignment.Right;
            original.VerticalAlignment = VerticalAlignment.Top;
            original.Background = Brushes.Transparent;
            original.BorderThickness = new Thickness(0);
            original.Padding = new Thickness(5, 1, 5, 1);
            original.Margin = new Thickness(0, 6, 6, 0);
            original.MinWidth = original.MinHeight = 27;
            original.ToolTip = url;
            AutomationProperties.SetName(original, "Оригинал урока «" + name + "» в Stamina. Открыть в браузере");
            AutomationProperties.SetHelpText(original, url);
            AutomationProperties.SetAutomationId(original, "TypingOriginal-" + option.Value);
            tile.Children.Insert(1, original);
            return tile;
        }

        private static Grid TypingCardFace(FrameworkElement face, TypingRow row, bool reading, bool hasAlternateMode)
        {
            var body = new Grid();
            body.RowDefinitions.Add(new RowDefinition());
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            face.VerticalAlignment = VerticalAlignment.Center;
            body.Children.Add(face);
            var metrics = Stack(true);
            metrics.VerticalAlignment = VerticalAlignment.Center;
            row.Metrics = metrics;
            row.Seconds = Label("", 13, ReferenceMuted, true);
            row.Seconds.TextWrapping = TextWrapping.NoWrap;
            metrics.Children.Add(row.Seconds);
            row.Separator = Label("  │  ", 12, ReferenceMuted);
            metrics.Children.Add(row.Separator);
            row.Accuracy = Label("", 16, ReferenceText, true);
            row.Accuracy.TextWrapping = TextWrapping.NoWrap;
            metrics.Children.Add(row.Accuracy);
            var footer = new Viewbox { Child = metrics, StretchDirection = StretchDirection.DownOnly,
                Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left,
                Height = reading ? double.NaN : 31, MaxHeight = 31,
                Margin = new Thickness(0, reading ? 4 : 0, row.Mode == "CodeAssist" ? 132 :
                    hasAlternateMode && !reading ? 98 : 0, 0) };
            Grid.SetRow(footer, 1);
            body.Children.Add(footer);
            return body;
        }

    }
}
