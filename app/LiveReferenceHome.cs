using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private static readonly Brush ReferenceText = LivePalette.Paint("#F5F1FA", "#2B2038");
        private static readonly Brush ReferenceMuted = LivePalette.Paint("#C3B9CF", "#584A69");
        private static readonly Brush ReferenceEdge = LivePalette.Paint("#473B59", "#C5B6D6");
        private static readonly Brush ReferencePrimary = LivePalette.Paint("#4A326F", "#E7D7FC");
        private static readonly Brush ReferenceAccent = LivePalette.Paint("#CC9BFF", "#6534A2");
        private static readonly Brush ReferencePanel = LivePalette.Paint("#241D30", "#FCFAFE");
        private static readonly Brush ReferenceField = LivePalette.Paint("#2D243D", "#F1ECF8");
        private readonly bool customLiveChrome;
        private Border referenceHeader;
        private TextBlock referenceLayoutEn, referenceLayoutRu;
        private Border referenceEnChip, referenceRuChip;
        private Button referenceTheme;
        private Grid referenceHome;

        private void ConfigureLiveChrome()
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 63, CornerRadius = new CornerRadius(0),
                ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0),
                UseAeroCaptionButtons = false
            });
        }

        private Border BuildReferenceHeader()
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var brand = Stack(true);
            brand.VerticalAlignment = VerticalAlignment.Center;
            var emblem = new Border { Width = 40, Height = 40, Background = ReferenceGradient("#563B7F", "#4A326F", 85, "#EBDCFC", "#DECCF7"),
                CornerRadius = new CornerRadius(12), Child = ReferenceIcon("brand", 28) };
            brand.Children.Add(emblem);
            var brandText = ReferenceLabel("КОД ВСЛЕПУЮ", 22, ReferenceText, true);
            brandText.VerticalAlignment = VerticalAlignment.Center;
            brandText.Margin = new Thickness(13, 0, 0, 0);
            brand.Children.Add(brandText);
            var brandButton = ReferenceButton(delegate { NavigateReference(LivePage); }, 10);
            brandButton.Content = brand;
            brandButton.ToolTip = "Код вслепую " + typeof(LiveStudio).Assembly.GetName().Version.ToString(3) + " · В каталог";
            brandButton.BorderThickness = new Thickness(0);
            brandButton.Background = Brushes.Transparent;
            AutomationProperties.SetName(brandButton, "Код вслепую · Главная");
            grid.Children.Add(brandButton);

            top.VerticalAlignment = VerticalAlignment.Center;
            top.HorizontalAlignment = HorizontalAlignment.Left;
            top.Margin = new Thickness(37, 0, 3, 0);
            Grid.SetColumn(top, 1);
            grid.Children.Add(top);

            var trailing = Stack(true);
            trailing.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(trailing, 2);
            var language = Stack(true);
            language.VerticalAlignment = VerticalAlignment.Center;
            language.ToolTip = "Системная раскладка Windows. Переключение: Win + пробел.";
            referenceEnChip = ReferenceLanguage("EN", out referenceLayoutEn);
            referenceRuChip = ReferenceLanguage("RU", out referenceLayoutRu);
            language.Children.Add(referenceEnChip);
            language.Children.Add(referenceRuChip);
            trailing.Children.Add(language);
            trailing.Children.Add(BuildStudioMenu());
            referenceTheme = ReferenceHeaderButton("Сменить тему", "moon", ToggleStudioTheme);
            AutomationProperties.SetAutomationId(referenceTheme, "HomeAppearance");
            trailing.Children.Add(referenceTheme);

            if (customLiveChrome)
            {
                var minimize = ReferenceHeaderButton("Свернуть", "minimize", delegate { SystemCommands.MinimizeWindow(this); });
                var maximize = ReferenceHeaderButton("Развернуть или восстановить", "maximize", delegate
                {
                    if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
                    else SystemCommands.MaximizeWindow(this);
                });
                var close = ReferenceHeaderButton("Закрыть", "close", delegate { SystemCommands.CloseWindow(this); });
                foreach (var button in new[] { minimize, maximize, close })
                {
                    button.Width = 24;
                    trailing.Children.Add(button);
                }
            }
            grid.Children.Add(trailing);
            referenceHeader = new Border { Height = 65, BorderBrush = LivePalette.Paint("#3B304C", "#D7CBE3"), BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(27, 0, 14, 0), Child = grid };
            referenceHeader.SizeChanged += delegate
            {
                bool compact = referenceHeader.ActualWidth < 970;
                brandText.Visibility = referenceHeader.ActualWidth < 850 ? Visibility.Collapsed : Visibility.Visible;
                brandText.FontSize = compact ? 17 : 22;
                brandText.Margin = new Thickness(compact ? 8 : 13, 0, 0, 0);
                referenceHeader.Padding = new Thickness(compact ? 12 : 27, 0, compact ? 9 : 14, 0);
                top.Margin = new Thickness(compact ? 10 : 37, 0, 3, 0);
                foreach (Button child in top.Children)
                {
                    var row = child.Content as StackPanel;
                    if (row == null || row.Children.Count < 2) continue;
                    row.Children[0].Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
                    child.Padding = new Thickness(compact ? 7 : 11, 0, compact ? 7 : 11, 0);
                }
            };
            ApplyReferenceAppearance();
            return referenceHeader;
        }

        private void NavigateReference(string destination)
        {
            if (active) FinishSession();
            if (active) return;
            if (destination == HotkeysPage) OpenHotkeys();
            else ShowPage(destination);
        }

        private void UpdateReferenceHeader()
        {
            top.Children.Clear();
            string[] keys = { LivePage, TypingPage, HotkeysPage, JourneyPage };
            string[] titles = { "Live", "Печать", HotkeysPage, JourneyPage };
            string[] icons = { "practice", "learn", "keys", "journey" };
            for (int index = 0; index < keys.Length; index++)
            {
                string target = keys[index];
                var button = ReferenceButton(delegate { NavigateReference(target); }, 11);
                var row = Stack(true);
                row.Children.Add(ReferenceIcon(icons[index], 21, new Thickness(0, 0, 7, 0)));
                var label = ReferenceLabel(titles[index], 13, ReferenceText, true);
                label.FontWeight = FontWeights.Medium;
                label.FontFamily = LiveUiFont.ForWeight(FontWeights.Medium);
                label.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(label);
                button.Content = row;
                button.Height = 40;
                button.Padding = new Thickness(11, 0, 11, 0);
                button.Margin = new Thickness(0, 0, 2, 0);
                button.BorderThickness = new Thickness(0);
                string currentPage = page == TypingPage || page == HotkeysPage ? practiceCatalog : page;
                if (page == EditorPage && shortcutEditorSource) currentPage = HotkeysPage;
                bool selected = target == currentPage || target == LivePage && (page == ConfigurePage || page == LiveExamPage);
                button.Background = selected ? ReferencePrimary : Brushes.Transparent;
                if (referenceHeader != null && referenceHeader.ActualWidth > 0 && referenceHeader.ActualWidth < 970)
                {
                    row.Children[0].Visibility = Visibility.Collapsed;
                    button.Padding = new Thickness(7, 0, 7, 0);
                }
                AutomationProperties.SetName(button, titles[index]);
                AutomationProperties.SetAutomationId(button, "ReferenceNav-" + icons[index]);
                top.Children.Add(button);
            }
            UpdateHeaderLayout();
        }

        private void UpdateHeaderLayout()
        {
            string layout = KnownNativeLessonLayout(KeyboardLayout(0));
            bool russian = layout == "RU", english = layout == "EN";
            referenceEnChip.Background = english ? ReferencePrimary : Brushes.Transparent;
            referenceRuChip.Background = russian ? ReferencePrimary : Brushes.Transparent;
            referenceLayoutEn.FontWeight = english ? FontWeights.Medium : FontWeights.Normal;
            referenceLayoutEn.FontFamily = LiveUiFont.ForWeight(referenceLayoutEn.FontWeight);
            referenceLayoutRu.FontWeight = russian ? FontWeights.Medium : FontWeights.Normal;
            referenceLayoutRu.FontFamily = LiveUiFont.ForWeight(referenceLayoutRu.FontWeight);
            AutomationProperties.SetName(referenceEnChip, english ? "Текущая раскладка: EN" : "EN");
            AutomationProperties.SetName(referenceRuChip, russian ? "Текущая раскладка: RU" : "RU");
        }

        private void ApplyReferenceAppearance()
        {
            if (referenceHeader != null)
                referenceHeader.Background = SystemParameters.HighContrast
                    ? LivePalette.Paint("#1C1727", "#EEE8F6")
                    : ReferenceGradient("#221B30", "#171320", 90, "#F6F1FB", "#EEE8F6");
            if (referenceHome != null)
                referenceHome.Background = ReferenceHomeSurface();
            if (referenceTheme != null)
            {
                string name = LivePalette.IsLight ? "Включить тёмную тему" : "Включить светлую тему";
                referenceTheme.ToolTip = name;
                AutomationProperties.SetName(referenceTheme, name);
            }
            if (studioThemeCheck != null) studioThemeCheck.IsChecked = LivePalette.IsLight;
        }

        private void ToggleStudioTheme()
        {
            bool light = !LivePalette.IsLight;
            var saved = Request("settings", "lightTheme", light);
            if (!saved.Exists || !string.IsNullOrWhiteSpace(engine.Notice)) return;
            library = saved;
            LivePalette.SetLight(light);
            ApplyReferenceAppearance();
            if (keyboard != null) keyboard.InvalidateVisual();
            if (tape != null) tape.InvalidateVisual();
            if (labDesktop != null) labDesktop.InvalidateVisual();
        }

        private static Border ReferenceLanguage(string code, out TextBlock label)
        {
            label = ReferenceLabel(code, 13, ReferenceText, false);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.VerticalAlignment = VerticalAlignment.Center;
            return new Border { Child = label, Width = 35, Height = 27, CornerRadius = new CornerRadius(8),
                Margin = new Thickness(1, 0, 1, 0) };
        }

        private static Button ReferenceHeaderButton(string name, string glyph, Action action)
        {
            var b = ReferenceButton(action, 7);
            b.Content = ReferenceIcon(glyph, glyph == "minimize" || glyph == "maximize" || glyph == "close" ? 13 : 20);
            b.Width = 29; b.Height = 31;
            b.Background = Brushes.Transparent; b.BorderThickness = new Thickness(0);
            b.Margin = new Thickness(2, 0, 0, 0);
            AutomationProperties.SetName(b, name);
            b.ToolTip = name;
            return b;
        }

        private FrameworkElement BuildReferenceHome()
        {
            var catalog = Request("lab-catalog", "desktopProfile", labDesktopProfile);
            var classes = catalog.Items("classes").Where(UsesSelectedDesktop).ToArray();
            var distinctConfirmed = new HashSet<string>(library.Items("liveSkills").Where(item => item.B("confirmed")).Select(item => item.S("key")));
            var main = new Grid { Background = ReferenceHomeSurface() };
            referenceHome = main;

            var pageContent = Stack();
            pageContent.Margin = new Thickness(32, 28, 32, 24);
            pageContent.MaxWidth = 1120;
            var hero = Stack();
            hero.Margin = new Thickness(0, 0, 0, 12);
            var headline = ReferenceLabel("Практика без мыши", 34, ReferenceText, true);
            hero.Children.Add(headline);
            var lead = ReferenceLabel("Выберите среду для тренировки горячих клавиш.", 16, ReferenceMuted, false);
            lead.Margin = new Thickness(0, 8, 0, 0);
            lead.MaxWidth = 600;
            lead.HorizontalAlignment = HorizontalAlignment.Left;
            hero.Children.Add(lead);
            pageContent.Children.Add(hero);
            var profile = BuildDesktopProfileChoice(delegate { center.Content = BuildReferenceHome(); });
            profile.Margin = new Thickness(0, 0, 0, 16);
            pageContent.Children.Add(profile);

            var recorded = catalog.Items("recordedMissions").ToArray();
            if (recorded.Length > 0)
            {
                var workouts = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                foreach (var mission in recorded)
                {
                    var start = ActionButton(mission.S("title"), delegate
                    {
                        labApp = mission.S("app");
                        labLevel = mission.I("level");
                        labMode = "sandbox";
                        StartLabAttempt(mission.S("id"), "recorded-loop", actionOverride: 0, timeOverride: 0);
                    });
                    AutomationProperties.SetAutomationId(start, "RecordedStart-" + mission.S("id"));
                    start.ToolTip = mission.S("app") == "code" ?
                        "Открывайте папку проекта, управляйте проводником, создавайте файлы и запускайте код. Порядок этапов меняется." :
                        "Повторять сценарий по кругу";
                    workouts.Children.Add(start);
                    var exam = ActionButton("Экзамен по записи", delegate
                    {
                        labApp = mission.S("app");
                        labLevel = mission.I("level");
                        labMode = "sandbox";
                        StartLabAttempt(mission.S("id"), "recorded-loop", actionOverride: 0, timeOverride: 0, examMode: true);
                    });
                    AutomationProperties.SetName(exam, "Экзамен · " + mission.S("title"));
                    AutomationProperties.SetAutomationId(exam, "RecordedExam-" + mission.S("id"));
                    workouts.Children.Add(exam);
                }
                var plans = new Expander { Header = Label("По моей записи", 15, ReferenceText, true),
                    Content = workouts, Foreground = ReferenceText, Margin = new Thickness(0, 0, 0, 12) };
                AutomationProperties.SetAutomationId(plans, "RecordedMissions");
                pageContent.Children.Add(plans);
            }

            var grid = new Grid();
            pageContent.Children.Add(grid);
            var cards = new List<FrameworkElement>();
            var density = new List<Action<bool>>();
            foreach (var item in classes)
            {
                string app = item.S("id");
                string[] shortcuts = item.Items("shortcuts").Select(x => x.S("id")).Where(x => x.Length > 0).Distinct().ToArray();
                int completed = shortcuts.Count(id => distinctConfirmed.Contains("lab/" + app + "/" + id));
                int percent = shortcuts.Length > 0 ? (int)Math.Round(completed * 100.0 / shortcuts.Length) : 0;
                Action<bool> applyDensity;
                var example = item.Items("shortcuts").FirstOrDefault(task => task.S("id") == item.S("exampleShortcutId"));
                var card = BuildReferenceCard(item, example, percent, completed, shortcuts.Length, app == labApp, out applyDensity);
                density.Add(applyDensity);
                var tile = Stack();
                tile.Children.Add(card);
                var actions = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
                var configure = ReferenceButton(delegate { OpenLiveConfigure(app); }, 8);
                configure.Content = "Настроить";
                configure.Padding = new Thickness(12, 7, 12, 7);
                configure.Margin = new Thickness(0, 0, 7, 0);
                configure.Foreground = ReferenceText;
                configure.Background = LivePalette.Paint("#2D243D", "#F1ECF8");
                AutomationProperties.SetName(configure, "Настроить: " + item.S("title"));
                AutomationProperties.SetAutomationId(configure, "LiveConfigure-" + app);
                actions.Children.Add(configure);
                if (catalog.Items("exams").Any(exam => exam.S("app") == app))
                {
                    var exams = ActionButton("Экзамен", delegate { labApp = app; ShowPage(LiveExamPage); });
                    AutomationProperties.SetName(exams, "Экзамен · " + item.S("title"));
                    AutomationProperties.SetAutomationId(exams, "LiveExams-" + app);
                    actions.Children.Add(exams);
                }
                tile.Children.Add(actions);
                density.Add(delegate(bool compact)
                {
                    actions.Margin = new Thickness(0, compact ? 4 : 7, 0, 0);
                    foreach (Button action in actions.Children)
                        action.Padding = new Thickness(11, compact ? 4 : 7, 11, compact ? 4 : 7);
                });
                cards.Add(tile);
            }

            if (cards.Count > 0)
            {
                Action<int, bool> arrange = delegate(int columns, bool compact)
                {
                    foreach (var card in cards)
                    {
                        var parent = card.Parent as Panel;
                        if (parent != null) parent.Children.Remove(card);
                    }
                    grid.Children.Clear();
                    grid.ColumnDefinitions.Clear();
                    grid.RowDefinitions.Clear();
                    for (int i = 0; i < columns; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
                    for (int i = 0; i < (cards.Count + columns - 1) / columns; i++)
                        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    for (int i = 0; i < cards.Count; i++)
                    {
                        var card = cards[i];
                        int col = i % columns, row = i / columns;
                        card.Margin = new Thickness(0, 0, col == columns - 1 ? 0 : compact ? 12 : 18, compact ? 10 : 18);
                        Grid.SetColumn(card, col);
                        Grid.SetRow(card, row);
                        grid.Children.Add(card);
                    }
                };
                int currentColumns = 0;
                bool wasCompact = false;
                Action reflow = delegate
                {
                    if (main.ActualWidth <= 0 || main.ActualHeight <= 0) return;
                    bool compact = main.ActualHeight <= 705;
                    int requested = main.ActualWidth >= (compact ? 850 : 875) ? 3 : main.ActualWidth >= 535 ? 2 : 1;
                    if (requested == currentColumns && compact == wasCompact) return;
                    currentColumns = requested;
                    wasCompact = compact;
                    var focused = Keyboard.FocusedElement as FrameworkElement;
                    bool cardHadFocus = focused != null && cards.Any(tile => tile.IsAncestorOf(focused));
                    pageContent.Margin = compact ? new Thickness(20, 15, 20, 12) : new Thickness(32, 28, 32, 24);
                    hero.Margin = compact ? new Thickness(2, 0, 0, 7) : new Thickness(0, 0, 0, 12);

                    headline.FontSize = compact ? 27 : 34;
                    headline.LineHeight = headline.FontSize * 1.26;
                    lead.FontSize = compact ? 14 : 16;
                    lead.LineHeight = lead.FontSize * 1.26;
                    lead.Margin = new Thickness(0, compact ? 3 : 8, 0, 0);
                    lead.MaxWidth = compact ? 820 : 600;
                    profile.Margin = compact ? new Thickness(2, 0, 0, 7) : new Thickness(0, 0, 0, 16);
                    foreach (var set in density) set(compact);
                    arrange(requested, compact);
                    if (cardHadFocus) focused.Focus();
                };
                arrange(3, false);
                main.SizeChanged += delegate { reflow(); };
                main.Loaded += delegate { reflow(); };
            }
            else
            {
                pageContent.Children.Add(ReferenceLabel("Каталог недоступен. Откройте Live, чтобы повторить загрузку.", 17, ReferenceMuted, false));
            }

            var scroll = new ScrollViewer { Content = pageContent, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            ApplyLiveScrollStyle(scroll);
            main.Children.Add(scroll);
            AutomationProperties.SetAutomationId(scroll, "HomeDashboard");
            AutomationProperties.SetName(scroll, "Практика без мыши");
            AutomationProperties.SetAutomationId(hero.Children[0], "HomeTitle");
            ApplyReferenceAppearance();
            return main;
        }

        private Button BuildReferenceCard(Data course, Data example, int percent, int completed, int total, bool selected, out Action<bool> applyDensity)
        {
            string app = course.S("id"), title = course.S("title"), summary = course.S("description");
            var body = Stack();
            var emblem = new Border
            {
                Width = 44, Height = 44, CornerRadius = new CornerRadius(17), HorizontalAlignment = HorizontalAlignment.Left,
                Background = app == "windows" ? ReferenceGradient("#21557D", "#183855", 70, "#DCEFFD", "#CDE2F5") :
                    app == "ubuntu" ? ReferenceGradient("#823E50", "#632831", 70, "#F7E6E2", "#F2D9D4") :
                    app == "workday" ? LivePalette.Paint("#23423D", "#DDEDE3") : app == "terminal" ? LivePalette.Paint("#3C375E", "#E6E1F4") : LivePalette.Paint("#303057", "#E0E5F6"),
                Child = ReferenceIcon(app, 46)
            };
            var identity = new DockPanel();
            DockPanel.SetDock(emblem, Dock.Top);
            identity.Children.Add(emblem);
            var primary = ReferenceLabel(title, 27, ReferenceText, true);
            primary.Margin = new Thickness(0, 8, 0, 0);
            identity.Children.Add(primary);
            body.Children.Add(identity);
            var preview = new DockPanel();
            var sample = new Border { Child = preview, Background = LivePalette.Paint("#26353F", "#EAF3F0"),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 3, 9, 3) };
            if (example != null)
            {
                var keys = Stack(true);
                keys.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(keys, Dock.Left);
                foreach (string key in example.S("keys").Split('+'))
                {
                    string name = key == "Super" && labDesktopProfile == "windows" ? "Win" :
                        key == "Left" ? "←" : key;
                    var cap = new Border { Child = ReferenceLabel(name, 12, ReferenceText, true),
                        Padding = new Thickness(5, 3, 5, 3), Margin = new Thickness(0, 0, 3, 0),
                        Background = ReferenceField, BorderBrush = LivePalette.Paint("#586D78", "#ABC5BB"), BorderThickness = new Thickness(1, 1, 1, 2),
                        CornerRadius = new CornerRadius(5) };
                    keys.Children.Add(cap);
                }
                preview.Children.Add(keys);
                var description = ReferenceLabel(example.S("title"), 14, ReferenceMuted, false);
                description.VerticalAlignment = VerticalAlignment.Center;
                description.Margin = new Thickness(6, 0, 0, 0);
                preview.Children.Add(description);
            }
            body.Children.Add(sample);
            var row = new DockPanel();
            var count = ReferenceLabel(completed + " / " + total, 13, ReferenceText, true);
            DockPanel.SetDock(count, Dock.Right);
            row.Children.Add(count);
            row.Children.Add(ReferenceLabel("Освоено сочетаний", 13, ReferenceMuted, false));
            body.Children.Add(row);
            var meter = ReferenceProgress(percent);
            body.Children.Add(meter);

            var button = ReferenceButton(delegate { LaunchLiveCard(app); }, 12);
            applyDensity = delegate(bool compact)
            {
                DockPanel.SetDock(emblem, Dock.Left);
                emblem.Margin = new Thickness(0, 0, compact ? 9 : 12, 0);
                emblem.Width = emblem.Height = compact ? 34 : 44;
                emblem.CornerRadius = new CornerRadius(9);
                var drawing = emblem.Child as FrameworkElement;
                if (drawing != null) drawing.Width = drawing.Height = compact ? 22 : 28;
                primary.FontSize = compact ? 17 : 21;
                primary.LineHeight = primary.FontSize * 1.26;
                primary.VerticalAlignment = VerticalAlignment.Center;
                primary.Margin = new Thickness(0);
                preview.MinHeight = compact ? 30 : 38;
                sample.Margin = new Thickness(0, compact ? 4 : 7, 0, 0);
                row.Margin = new Thickness(0, compact ? 5 : 11, 0, 5);
                meter.Height = compact ? 4 : 5;
                button.Padding = compact ? new Thickness(12, 9, 12, 9) :
                    new Thickness(18, 16, 18, 16);
            };
            button.Content = body;
            button.Cursor = Cursors.Hand;
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.VerticalContentAlignment = VerticalAlignment.Top;
            button.Padding = new Thickness(18, 16, 18, 16);
            button.BorderThickness = new Thickness(selected ? 2 : 1);
            button.BorderBrush = selected ? LivePalette.Paint("#CC9BFF", "#6534A2") : LivePalette.Paint("#473B59", "#C5B6D6");
            button.Background = selected ? LivePalette.Paint("#312444", "#F0E4FC") :
                ReferencePanel;
            AutomationProperties.SetName(button, title + ". " + summary + " Прогресс: " + percent + "%.");
            AutomationProperties.SetAutomationId(button, "HomeClass-" + app);
            button.ToolTip = "Подтверждено сочетаний в текущей раскладке: " + completed + " из " + total +
                ". Открыть тренировку.";
            return button;
        }

        private static Grid ReferenceProgress(int percent)
        {
            var meter = new Grid { Height = 12 };
            meter.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(percent, GridUnitType.Star) });
            meter.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100 - percent, GridUnitType.Star) });
            var track = new Border { Background = LivePalette.Paint("#413450", "#DBD0E8"), CornerRadius = new CornerRadius(6) };
            Grid.SetColumnSpan(track, 2);
            meter.Children.Add(track);
            if (percent > 0) meter.Children.Add(new Border { Background = ReferenceAccent, CornerRadius = new CornerRadius(6) });
            return meter;
        }

        private static TextBlock ReferenceLabel(string text, double size, Brush foreground, bool strong)
        {
            return new TextBlock { Text = text, FontSize = size, FontFamily = strong ? LiveUiFont.ForWeight(FontWeights.Bold) : LiveUiFont.Sans, Foreground = foreground, TextWrapping = TextWrapping.Wrap,
                FontWeight = strong ? FontWeights.Bold : FontWeights.Normal, LineHeight = size * 1.26,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
        }

        private static Brush ReferenceGradient(string first, string second, double angle, string lightFirst = null, string lightSecond = null)
        {
            var gradient = new LinearGradientBrush(Colors.Transparent, Colors.Transparent, angle);
            gradient.GradientStops.Clear();
            gradient.GradientStops.Add(LivePalette.Stop(first, lightFirst ?? first, 0));
            gradient.GradientStops.Add(LivePalette.Stop(second, lightSecond ?? second, 1));
            return gradient;
        }

        private static Brush ReferenceHomeSurface()
        {
            return SystemParameters.HighContrast ? LivePalette.Paint("#171320", "#F3EFF8")
                : ReferenceGradient("#171320", "#1A1426", 60, "#F8F4FC", "#F0E8F7");
        }

        private static Button ReferenceButton(Action action, double radius)
        {
            var b = new Button { HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
            if (action != null) b.Click += delegate { action(); };
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            var template = new ControlTemplate(typeof(Button));
            var frame = new FrameworkElementFactory(typeof(Border), "ReferenceFocusFrame");
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            frame.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            frame.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            frame.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            frame.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            frame.AppendChild(presenter);
            var layers = new FrameworkElementFactory(typeof(Grid));
            layers.AppendChild(frame);
            var ring = new FrameworkElementFactory(typeof(Border), "FocusOutline");
            ring.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            ring.SetValue(Border.IsHitTestVisibleProperty, false);
            ring.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            layers.AppendChild(ring);
            template.VisualTree = layers;
            var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            over.Setters.Add(new Setter(Border.BorderBrushProperty, LivePalette.Paint("#8766A8", "#845FAD"), "FocusOutline"));
            template.Triggers.Add(over);
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, ReferenceAccent, "FocusOutline"));
            template.Triggers.Add(focus);
            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .5));
            template.Triggers.Add(disabled);
            b.Template = template;
            return b;
        }

        private static FrameworkElement ReferenceIcon(string icon, double size, Thickness? margin = null, Brush color = null)
        {
            var drawing = new DrawingGroup();
            Brush white = color ?? ReferenceText;
            var bounds = new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 48, 48)));
            drawing.Children.Add(bounds);
            Action<string, Brush> fill = (path, brush) => drawing.Children.Add(new GeometryDrawing(brush, null, Geometry.Parse(path)));
            Action<string, Brush, double> stroke = (path, brush, width) =>
            {
                var pen = new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                drawing.Children.Add(new GeometryDrawing(null, pen, Geometry.Parse(path)));
            };
            Action<double, double, double, Brush> circle = (cx, cy, radius, brush) =>
                drawing.Children.Add(new GeometryDrawing(brush, null, new EllipseGeometry(new Point(cx, cy), radius, radius)));

            switch (icon)
            {
                case "brand":
                    stroke("M 15,13 L 5,24 15,34 M 33,13 L 43,24 33,34 M 29,9 L 19,39", white, 5.3); break;
                case "windows":
                    fill("M6,10 L22,7 L22,23 L6,23 Z M25,7 L43,4 L43,23 L25,23 Z M6,26 L22,26 L22,42 L6,39 Z M25,26 L43,26 L43,45 L25,42 Z", Ui.Brush("#6FC9FF"));
                    break;
                case "ubuntu":
                    var orange = Ui.Brush("#FF8415");
                    stroke("M 13,13 A 15,15 0 0 1 33,12 M 37,19 A 15,15 0 0 1 33,35 M 27,39 A 15,15 0 0 1 9,29", orange, 5.7);
                    circle(35, 6, 4.7, orange); circle(37, 40, 4.7, orange); circle(4.7, 23, 4.7, orange);
                    break;
                case "chrome":
                    fill("M 24,2 A 22,22 0 0 1 43.1,13 L 24,13 A 11,11 0 0 0 15,30 L 6,15 A 22,22 0 0 1 24,2 Z", Ui.Brush("#E64135"));
                    fill("M 43.1,13 A 22,22 0 0 1 23,46 L 33.5,29.5 A 11,11 0 0 0 24,13 Z", Ui.Brush("#F7BD13"));
                    fill("M 23,46 A 22,22 0 0 1 6,15 L 15,30 A 11,11 0 0 0 33.5,29.5 Z", Ui.Brush("#16A660"));
                    circle(24, 24, 11, Ui.Brush("#EAF5FA")); circle(24, 24, 8.6, Ui.Brush("#1D7AE8")); break;
                case "code":
                    fill("M 34,3 L 46,9 L 46,39 L 34,45 L 7,30 L 2,34 L 0,31 L 9,23 L 0,16 L 3,11 L 9,16 Z M 34,14 L 17,23 34,34 Z", Ui.Brush("#0E8DD1"));
                    fill("M 34,3 L 46,9 L 46,39 L 34,45 Z", Ui.Brush("#27B6ED")); break;
                case "terminal": stroke("M 7,12 L 20,24 7,36 M 24,36 L 41,36", white, 4.5); break;
                case "workday": stroke("M 8,16 H 40 Q 42,16 42,19 V 35 Q 42,38 39,38 H 9 Q 6,38 6,35 V 19 Q 6,16 8,16 Z M 16,16 V 10 Q 16,7 19,7 H 29 Q 32,7 32,10 V 16", LivePalette.Paint("#55F588", "#236442"), 3.8); break;
                case "home": stroke("M 5,23 L 24,7 43,23 M 10,20 L 10,41 19,41 19,29 29,29 29,41 38,41 38,20", white, 3.8); break;
                case "keys":
                case "keyboard-aid":
                    stroke("M7,12 H41 Q44,12 44,15 V33 Q44,36 41,36 H7 Q4,36 4,33 V15 Q4,12 7,12 Z M12,20 H14 M22,20 H24 M32,20 H34 M12,26 H14 M22,26 H24 M32,26 H34 M17,31 H29", white, 2.5);
                    break;
                case "hand-aid":
                    stroke("M14,26 V13 C14,9 20,9 20,13 V22 V8 C20,4 26,4 26,8 V22 V11 C26,7 32,7 32,11 V23 V16 C32,12 38,12 38,16 V31 C38,39 32,43 25,43 C19,43 16,40 13,36 L6,26 C4,22 9,20 12,23 L16,28", white, 2.7);
                    break;
                case "practice": stroke("M 38,17 A 17,17 0 1 1 29,7 M 32,20 A 9,9 0 1 1 25,15 M 24,24 L 40,8 M 39,8 L 40,2 M 40,8 L 46,9", white, 3.7); break;
                case "learn": stroke("M 24,13 Q 16,5 5,9 V 38 Q 17,34 24,42 Q 31,34 43,38 V 9 Q 32,5 24,13 Z M 24,13 V 42", white, 3.8); break;
                case "clock":
                    stroke("M 24,5 A 19,19 0 1 1 23.9,5 Z M 24,14 V 25 L 31,29", white, 3.5); break;
                case "journey":
                    stroke("M 8,39 V 10 M 9,11 Q 17,5 26,11 Q 33,15 42,9 V 28 Q 34,34 26,29 Q 17,23 9,29", white, 3.7); break;
                case "progress": stroke("M 10,40 V 29 M 22,40 V 19 M 34,40 V 7", white, 5.9); break;
                case "gear": stroke("M24,5 V11 M24,37 V43 M5,24 H11 M37,24 H43 M11,11 L15,15 M33,33 L37,37 M11,37 L15,33 M33,15 L37,11", white, 3.2); circle(24,24,11,Ui.Brush("#9271E8")); circle(24,24,5,Ui.Brush("#342758")); break;
                case "moon": fill("M 33,37 A 19,19 0 1 1 16,7 A 15,15 0 0 0 33,37 Z", LivePalette.Paint("#C4AEF7", "#455A6B")); break;
                case "menu": stroke("M 10,13 H 38 M 10,24 H 38 M 10,35 H 38", white, 3.3); break;
                case "minimize": stroke("M 8,26 H 39", white, 3.3); break;
                case "maximize": stroke("M 11,11 H 37 V 37 H 11 Z", white, 3.3); break;
                case "close": stroke("M 11,11 L 37,37 M 37,11 L 11,37", white, 3.3); break;
                default: circle(12, 24, 2.4, white); circle(24, 24, 2.4, white); circle(36, 24, 2.4, white); break;
            }
            if (drawing.CanFreeze) drawing.Freeze();
            return new Image { Source = new DrawingImage(drawing), Width = size, Height = size, Margin = margin ?? new Thickness(0),
                IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        }
    }
}
