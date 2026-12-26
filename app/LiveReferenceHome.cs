using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private const double ReferenceCaptionHeight = 53;
        private static readonly Brush ReferenceText = LiveArcadeStyle.Ink;
        private static readonly Brush ReferenceMuted = LiveArcadeStyle.Muted;
        private static readonly Brush ReferenceEdge = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : LivePalette.Paint("#53465E", "#C9C1D5");
        private static readonly Brush ReferencePrimary = SystemParameters.HighContrast ? SystemColors.WindowBrush : LivePalette.Paint("#30223D", "#F0E8FA");
        private static readonly Brush ReferenceAccent = SystemParameters.HighContrast ? SystemColors.HighlightBrush : LivePalette.Paint("#D1ADF4", "#69478E");
        private static readonly Brush ReferencePanel = SystemParameters.HighContrast ? SystemColors.WindowBrush : LivePalette.Paint("#1A1621", "#FFFDFF");
        private static readonly Brush ReferenceField = SystemParameters.HighContrast ? SystemColors.ControlBrush : LivePalette.Paint("#282033", "#EEE9F4");
        private readonly bool customLiveChrome;
        private Border referenceHeader;
        private TextBlock referenceLayout;
        private Grid referenceHome;
        private ContextMenu referenceNavigation;
        private MenuItem referenceUpdateItem;

        private System.Diagnostics.Process pythonCourse;

        private void OpenPythonCourse()
        {
            if (pythonCourse != null && !pythonCourse.HasExited)
            {
                MessageBox.Show(this, "Окно курса уже открыто. Перейдите к нему через Alt+Tab.", "Набирашка");
                return;
            }
            string folder = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "course");
            string host = System.IO.Path.Combine(folder, "python", "pythonw.exe");
            try
            {
                if (!System.IO.File.Exists(System.IO.Path.Combine(folder, "reader.py")))
                    throw new System.IO.FileNotFoundException();
                var info = new System.Diagnostics.ProcessStartInfo(host, "-IB -X utf8 reader.py");
                info.UseShellExecute = false;
                info.WorkingDirectory = folder;
                info.EnvironmentVariables.Remove("TCL_LIBRARY");
                info.EnvironmentVariables.Remove("TK_LIBRARY");
                if (pythonCourse != null) pythonCourse.Dispose();
                pythonCourse = System.Diagnostics.Process.Start(info);
            }
            catch (Exception error)
            {
                pythonCourse = null;
                MessageBox.Show(this, "Не удалось открыть курс. Проверьте распаковку папки course.\n" + error.Message, "Набирашка");
            }
        }

        private void ConfigureLiveChrome()
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = ReferenceCaptionHeight, CornerRadius = new CornerRadius(0),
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
            var wordmark = NabirashkaWordmark();
            brand.Children.Add(wordmark);
            var brandButton = ReferenceButton(null, 7);
            brandButton.Content = brand;
            brandButton.Padding = new Thickness(5, 6, 5, 6);
            brandButton.ToolTip = "На главный экран · Alt+0";
            brandButton.BorderThickness = new Thickness(1);
            brandButton.BorderBrush = Brushes.Transparent;
            brandButton.Background = Brushes.Transparent;
            AutomationProperties.SetAutomationId(brandButton, "DashboardBrand");
            AutomationProperties.SetName(brandButton, "Nabirashka · Главная");
            brandButton.Click += delegate { NavigateReference(DashboardPage); };
            GuardMouseButton(brandButton, "restrictMouseHome");
            var quickMenu = ReferenceButton(null, 7);
            quickMenu.Content = ReferenceLabel("▾", 13, Ui.Brush("#C5BBD4"), true);
            quickMenu.Background = Brushes.Transparent;
            quickMenu.BorderBrush = Brushes.Transparent;
            quickMenu.Padding = new Thickness(5);
            quickMenu.ToolTip = "Быстрое меню разделов";
            AutomationProperties.SetAutomationId(quickMenu, "ReferenceNavigation");
            AutomationProperties.SetName(quickMenu, "Разделы");
            referenceNavigation = StudioMenu(quickMenu);
            referenceNavigation.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.F11 && RouteMouseResetKey(true, Keyboard.Modifiers)) e.Handled = true;
                else HandleSectionShortcut(e, key);
            };
            referenceNavigation.PreviewKeyUp += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.F11 && RouteMouseResetKey(false, Keyboard.Modifiers)) e.Handled = true;
            };
            quickMenu.ContextMenu = referenceNavigation;
            quickMenu.Click += delegate { referenceNavigation.IsOpen = true; };
            var brandGroup = Stack(true);
            brandGroup.Children.Add(brandButton);
            brandGroup.Children.Add(quickMenu);
            grid.Children.Add(brandGroup);

            var version = ReferenceLabel("v" + WindowsAppUpdates.DisplayVersion, 12, Ui.Brush("#B6A9C5"), false);
            version.FontFamily = new FontFamily("Consolas");
            version.Margin = new Thickness(8, 0, 0, 0);
            version.VerticalAlignment = VerticalAlignment.Center;
            version.HorizontalAlignment = HorizontalAlignment.Left;
            Grid.SetColumn(version, 1);
            AutomationProperties.SetAutomationId(version, "HeaderVersion");
            AutomationProperties.SetName(version, "Версия " + WindowsAppUpdates.DisplayVersion);
            grid.Children.Add(version);

            var trailing = Stack(true);
            trailing.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(trailing, 2);
            referenceLayout = ReferenceLabel("", 12, Ui.Brush("#FCF8FF"), true);
            referenceLayout.HorizontalAlignment = HorizontalAlignment.Center;
            referenceLayout.VerticalAlignment = VerticalAlignment.Center;
            var language = new Border { Child = referenceLayout, MinWidth = 34, Height = 24,
                Padding = new Thickness(5, 0, 5, 0), CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1), BorderBrush = Ui.Brush("#473A54"),
                Margin = new Thickness(2, 0, 7, 0),
                ToolTip = "Раскладка Windows. Для переключения нажмите Win + пробел." };
            AutomationProperties.SetAutomationId(referenceLayout, "HeaderKeyboardLayout");
            trailing.Children.Add(language);
            trailing.Children.Add(BuildUpdateBadge());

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
            referenceHeader = new Border { Height = ReferenceCaptionHeight + 1, BorderBrush = ReferenceEdge, BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(27, 0, 14, 0), Child = grid };
            referenceHeader.SizeChanged += delegate
            {
                bool compact = referenceHeader.ActualWidth < 900;
                referenceHeader.Padding = new Thickness(compact ? 12 : 27, 0, compact ? 9 : 14, 0);
            };
            ApplyReferenceAppearance();
            return referenceHeader;
        }

        private static readonly Dictionary<Key, string> SectionShortcuts = new Dictionary<Key, string> {
            { Key.D0, DashboardPage }, { Key.D1, LivePage }, { Key.D2, TypingPage },
            { Key.D3, EditorPage }, { Key.D6, HotkeysPage }
        };

        private static string SectionGesture(string target)
        {
            foreach (var pair in SectionShortcuts)
                if (pair.Value == target) return "Alt+" + (pair.Key - Key.D0);
            return null;
        }

        private bool HandleSectionShortcut(KeyEventArgs e, Key input)
        {
            string destination;
            if (Keyboard.Modifiers != ModifierKeys.Alt || !SectionShortcuts.TryGetValue(input, out destination))
                return false;
            e.Handled = true;
            if (!e.IsRepeat)
            {
                if (referenceNavigation.IsOpen) referenceNavigation.IsOpen = false;
                NavigateReference(destination);
            }
            return true;
        }

        private void NavigateReference(string destination)
        {
            if (selectionRunning) { LeaveSelection(); if (selectionRunning) return; }
            if (active) FinishSession();
            if (active) return;
            if (destination == HotkeysPage) OpenHotkeys();
            else ShowPage(destination);
        }

        private void UpdateReferenceHeader()
        {
            referenceNavigation.Items.Clear();
            string[] keys = { LivePage, TypingPage, HotkeysPage, ProgressPage };
            string[] titles = { "Live", "Печать", HotkeysPage, ProgressPage };
            string[] icons = { "practice", "learn", "keys", "progress" };
            for (int index = 0; index < keys.Length; index++)
            {
                string target = keys[index];
                var item = MenuAction(referenceNavigation, titles[index], delegate { NavigateReference(target); }, icons[index], SectionGesture(target));
                string currentPage = page == TypingPage || page == HotkeysPage ? practiceCatalog : page;
                if (page == EditorPage && shortcutEditorSource) currentPage = HotkeysPage;
                bool selected = target == currentPage || target == LivePage &&
                    (page == ConfigurePage || page == LiveExamPage || page == CirclePage || page == SelectionPage || page == SerialPage);
                item.FontWeight = selected ? FontWeights.Bold : FontWeights.Normal;
                item.Background = selected ? Ui.Brush("#30223D") : Brushes.Transparent;
                AutomationProperties.SetName(item, titles[index]);
                AutomationProperties.SetAutomationId(item, "ReferenceNav-" + icons[index]);
                AutomationProperties.SetItemStatus(item, selected ? "Текущий раздел" : "");
            }
            referenceNavigation.Items.Add(StudioMenuSeparator());
            var plan = MenuAction(referenceNavigation, PlanPage, delegate { NavigateReference(PlanPage); }, "route");
            AutomationProperties.SetAutomationId(plan, "ReferenceNav-plan");
            var course = MenuAction(referenceNavigation, "Обучение Python · От словаря к dataclass", OpenPythonCourse);
            AutomationProperties.SetAutomationId(course, "ReferenceNav-dataclass");
            var settings = MenuAction(referenceNavigation, "Настройки", delegate { NavigateReference(SettingsPage); }, "gear");
            AutomationProperties.SetAutomationId(settings, "ReferenceNav-settings");
            var editor = MenuAction(referenceNavigation, "Редактор упражнений", delegate { NavigateReference(EditorPage); }, "edit", SectionGesture(EditorPage));
            AutomationProperties.SetAutomationId(editor, "ReferenceNav-editor");
            referenceNavigation.Items.Add(StudioMenuSeparator());
            referenceUpdateItem = MenuAction(referenceNavigation, UpdatesPage, OpenUpdatesFromMenu, "refresh");
            AutomationProperties.SetAutomationId(referenceUpdateItem, "ReferenceNav-updates");
            var version = new TextBlock {
                Text = "Версия " + WindowsAppUpdates.DisplayVersion, FontSize = 12,
                Foreground = MenuGesture, Margin = new Thickness(11, 5, 11, 4)
            };
            var footer = new DockPanel();
            var back = new TextBlock { Text = "Главная · " + SectionGesture(DashboardPage), FontSize = 12,
                Foreground = MenuGesture, Margin = new Thickness(11, 5, 11, 4) };
            DockPanel.SetDock(back, Dock.Right);
            footer.Children.Add(back);
            footer.Children.Add(version);
            var versionRow = new MenuItem { Header = footer, Style = StudioMenuItemStyle(),
                IsEnabled = false, Focusable = false, IsHitTestVisible = false };
            AutomationProperties.SetName(versionRow, version.Text);
            AutomationProperties.SetAutomationId(versionRow, "ReferenceNav-version");
            referenceNavigation.Items.Add(versionRow);
            RefreshUpdateBadge();
            UpdateHeaderLayout();
        }

        private void UpdateHeaderLayout()
        {
            string layout = KnownNativeLessonLayout(KeyboardLayout(0));
            referenceLayout.Text = string.IsNullOrEmpty(layout) ? "—" : layout;
            AutomationProperties.SetName(referenceLayout, "Текущая раскладка Windows: " + referenceLayout.Text);
        }

        private void ApplyReferenceAppearance()
        {
            wallpaper.RefreshVisibility();
            if (referenceHeader != null) referenceHeader.Background = Ui.Brush("#100D17");
            if (referenceHome != null)
                referenceHome.Background = Brushes.Transparent;
        }

        private Button ReferenceHeaderButton(string name, string glyph, Action action)
        {
            var b = ReferenceButton(action, 7);
            b.Content = ReferenceIcon(glyph, glyph == "minimize" || glyph == "maximize" || glyph == "close" ? 13 : 20, color: Ui.Brush("#C5BBD4"));
            b.Width = 29; b.Height = 31;
            b.Background = Brushes.Transparent; b.BorderThickness = new Thickness(0);
            b.Margin = new Thickness(2, 0, 0, 0);
            AutomationProperties.SetName(b, name);
            b.ToolTip = name;
            AutomationProperties.SetAutomationId(b, "StudioWindow-" + glyph);
            string field = glyph == "minimize" ? "restrictMouseMinimize" : glyph == "maximize" ? "restrictMouseMaximize" : "restrictMouseClose";
            GuardMouseButton(b, field);
            return b;
        }

        private TextBlock dashboardUpdateStatus;
        private string dashboardChoice = TypingPage;
        private string utilityReturn = DashboardPage;

        private void RefreshDashboardUpdate()
        {
            if (dashboardUpdateStatus == null || page != DashboardPage) return;
            switch (updates.State)
            {
                case "available": dashboardUpdateStatus.Text = "Доступна версия " + updates.Target; break;
                case "ready": dashboardUpdateStatus.Text = "Готово к перезапуску"; break;
                case "checking": dashboardUpdateStatus.Text = "Проверяем…"; break;
                case "downloading": dashboardUpdateStatus.Text = "Загружаем…"; break;
                case "verifying": dashboardUpdateStatus.Text = "Проверяем архив…"; break;
                case "installing": dashboardUpdateStatus.Text = "Устанавливаем…"; break;
                case "current": dashboardUpdateStatus.Text = Environment.GetEnvironmentVariable("NABIRASHKA_UPDATE_OFFLINE") == "1" ? "Проверить версию" : "Установлена последняя версия"; break;
                case "error": case "launch-error": dashboardUpdateStatus.Text = "Подробнее"; break;
                default: dashboardUpdateStatus.Text = "Проверить версию"; break;
            }
        }

        private static FrameworkElement DashboardArt(string kind, Brush accent)
        {
            var canvas = new Canvas { Width = 140, Height = 82, HorizontalAlignment = HorizontalAlignment.Right, IsHitTestVisible = false };
            Action<double, double, double, double, double, double> rect = delegate(double x, double y, double w, double h, double opacity, double radius)
            {
                var shape = new Rectangle { Width = w, Height = h, RadiusX = radius, RadiusY = radius, Fill = accent, Opacity = opacity };
                Canvas.SetLeft(shape, x); Canvas.SetTop(shape, y); canvas.Children.Add(shape);
            };
            if (kind == "typing")
            {
                rect(4, 10, 132, 64, .2, 8);
                for (int row = 0; row < 3; row++) for (int col = 0; col < 7; col++)
                {
                    double x = 12 + col * 17, y = 18 + row * 14;
                    rect(x, y + 2, 13, 10, .2, 3);
                    rect(x, y, 13, 10, row == 1 && (col == 2 || col == 4) ? .95 : .48, 3);
                }
                rect(43, 61, 54, 6, .72, 3);
            }
            else if (kind == "shortcuts")
            {
                rect(8, 20, 63, 49, .35, 7); rect(8, 15, 63, 49, .92, 7);
                rect(88, 20, 42, 49, .35, 7); rect(88, 15, 42, 49, .92, 7);
                var ctrl = ReferenceLabel("Ctrl", 19, Ui.Brush("#26182F"), true);
                Canvas.SetLeft(ctrl, 20); Canvas.SetTop(ctrl, 26); canvas.Children.Add(ctrl);
                var c = ReferenceLabel("C", 22, Ui.Brush("#26182F"), true);
                Canvas.SetLeft(c, 102); Canvas.SetTop(c, 24); canvas.Children.Add(c);
                var plus = ReferenceLabel("+", 16, accent, true); Canvas.SetLeft(plus, 75); Canvas.SetTop(plus, 28); canvas.Children.Add(plus);
            }
            else
            {
                rect(9, 8, 122, 67, .23, 7); rect(9, 8, 122, 15, .72, 7);
                foreach (double x in new[] { 18.0, 26.0, 34.0 })
                {
                    var dot = new Ellipse { Width = 4, Height = 4, Fill = Ui.Brush("#193329"), Opacity = .8 };
                    Canvas.SetLeft(dot, x-2); Canvas.SetTop(dot, 13); canvas.Children.Add(dot);
                }
                rect(20, 31, 38, 4, .85, 2); rect(28, 41, 62, 4, .55, 2);
                rect(28, 51, 43, 4, .85, 2); rect(20, 61, 73, 4, .45, 2); rect(100, 30, 20, 30, .22, 3);
            }
            return canvas;
        }

        private FrameworkElement BuildDashboard()
        {
            var pageContent = Stack();
            pageContent.Margin = new Thickness(32, 44, 32, 35);
            pageContent.MaxWidth = 1120;
            var title = ReferenceLabel("Что будем тренировать?", 34, ReferenceText, true);
            title.Margin = new Thickness(0, 0, 0, 26); pageContent.Children.Add(title);
            var cards = new UniformGrid { Columns = 1 }; pageContent.Children.Add(cards);
            var mainCards = new List<Button>();
            Button preferredCard = null;
            Action<string, string, string, string, string, Brush, Brush, Brush> addMain = delegate(string kind, string caption, string detail, string hint, string destination, Brush fill, Brush edge, Brush accent)
            {
                var card = ArcadeCard(delegate { NavigateReference(destination); });
                card.Margin = new Thickness(0, 0, 14, 14);
                card.MinHeight = 208; card.Padding = new Thickness(19);
                ModeCard(card, fill, edge);
                var body = Stack();
                var top = new Grid(); top.ColumnDefinitions.Add(new ColumnDefinition()); top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var kicker = new Border { BorderThickness = new Thickness(1), BorderBrush = edge,
                    Child = ReferenceLabel(hint, 12, accent, true), Padding = new Thickness(7, 3, 7, 3),
                    CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Top,
                    HorizontalAlignment = HorizontalAlignment.Left };
                top.Children.Add(kicker); var art = DashboardArt(kind, accent); Grid.SetColumn(art, 1); top.Children.Add(art); body.Children.Add(top);
                var heading = ReferenceLabel(caption, 21, ReferenceText, true); heading.Margin = new Thickness(0, 8, 0, 0); body.Children.Add(heading);
                var description = ReferenceLabel(detail, 13, ReferenceMuted, false); description.Margin = new Thickness(0, 6, 0, 0); body.Children.Add(description);
                var action = ReferenceLabel("Открыть  →", 13, accent, true); action.Margin = new Thickness(0, 19, 0, 0); body.Children.Add(action);
                card.Content = body; AutomationProperties.SetName(card, caption + ". " + detail);
                AutomationProperties.SetAcceleratorKey(card, hint);
                AutomationProperties.SetAutomationId(card, "Dashboard-" + kind); mainCards.Add(card); cards.Children.Add(card);
                if (destination == dashboardChoice) preferredCard = card;
            };
            addMain("typing", "Печать", "Слова, тексты и код на двух раскладках", "Alt+2", TypingPage, WarmPanel, WarmEdge, WarmAccent);
            addMain("shortcuts", "Горячие клавиши", "Команды для редактора, браузера и системы", "Alt+6", HotkeysPage, LilacPanel, LilacEdge, LilacAccent);
            addMain("live", "Live", "Файлы, браузер, редактор и терминал", "Alt+1", LivePage, ArcadePassFill, ArcadePassEdge, ArcadeMint);
            var section = ReferenceLabel("ЕЩЁ В NABIRASHKA", 11, ReferenceAccent, true);
            section.Margin = new Thickness(0, 20, 0, 11); pageContent.Children.Add(section);
            var utilities = new UniformGrid { Columns = 1 }; pageContent.Children.Add(utilities);
            Action<string, string, string, string> addUtility = delegate(string caption, string detail, string icon, string destination)
            {
                var card = ArcadeCard(delegate { NavigateReference(destination); });
                card.Margin = new Thickness(0, 0, 10, 10); card.Padding = new Thickness(12); card.MinHeight = 68;
                var face = new Grid(); face.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                face.ColumnDefinitions.Add(new ColumnDefinition()); face.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var image = ReferenceIcon(icon, 23, color: ReferenceAccent); image.Margin = new Thickness(0, 0, 10, 0); face.Children.Add(image);
                var labels = Stack(); Grid.SetColumn(labels, 1);
                labels.Children.Add(ReferenceLabel(caption, 13, ReferenceText, true));
                var subtitle = ReferenceLabel(detail, 12, ReferenceMuted, false); subtitle.Margin = new Thickness(0, 3, 0, 0); labels.Children.Add(subtitle);
                if (destination == UpdatesPage) dashboardUpdateStatus = subtitle;
                face.Children.Add(labels); var arrow = ReferenceLabel("↗", 13, ReferenceAccent, true); Grid.SetColumn(arrow, 2); face.Children.Add(arrow);
                card.Content = face; AutomationProperties.SetName(card, caption); AutomationProperties.SetAutomationId(card, "Dashboard-" + destination);
                utilities.Children.Add(card);
                if (destination == dashboardChoice) preferredCard = card;
            };
            addUtility("Прогресс", "Ваши результаты", "progress", ProgressPage);
            addUtility("Настройки", "Под себя", "gear", SettingsPage);
            addUtility("Редактор упражнений", "Свои задания", "edit", EditorPage);
            addUtility("Обновления", "Проверить версию", "refresh", UpdatesPage);
            RefreshDashboardUpdate();

            var scroll = new ScrollViewer { Content = pageContent, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            ApplyLiveScrollStyle(scroll);
            Action reflow = delegate
            {
                double viewport = scroll.ViewportWidth > 0 ? scroll.ViewportWidth : scroll.ActualWidth;
                double width = Math.Min(pageContent.MaxWidth, viewport - pageContent.Margin.Left - pageContent.Margin.Right);
                // Fix row membership before WPF rounds the cell edges to device pixels.
                // Independently rounded card widths could otherwise wrap the last card.
                cards.Columns = width >= 735 ? 3 : width >= 490 ? 2 : 1;
                utilities.Columns = width >= 760 ? 4 : width >= 390 ? 2 : 1;
            };
            scroll.SizeChanged += delegate { reflow(); };
            scroll.ScrollChanged += delegate(object sender, ScrollChangedEventArgs args)
            {
                if (args.ViewportWidthChange != 0) reflow();
            };
            scroll.Loaded += delegate
            {
                reflow();
                if (page != DashboardPage || center.Content != scroll || referenceNavigation.IsOpen) return;
                var chosen = preferredCard ?? mainCards[0];
                chosen.Focus();
                chosen.BringIntoView();
            };
            AutomationProperties.SetAutomationId(scroll, "Dashboard"); AutomationProperties.SetName(scroll, "Главный экран");
            return scroll;
        }

        private FrameworkElement BuildReferenceHome()
        {
            var catalog = Request("lab-catalog", "desktopProfile", labDesktopProfile, "menuOnly", true);
            legacyLiveTraining = catalog.B("legacyTraining");
            var classes = catalog.Items("classes").Where(UsesSelectedDesktop).ToArray();
            var selection = catalog.D("selection");
            var distinctConfirmed = new HashSet<string>(library.Items("liveSkills").Where(item => item.B("confirmed")).Select(item => item.S("key")));
            var main = new Grid { Background = Brushes.Transparent };
            referenceHome = main;

            var pageContent = Stack();
            pageContent.Margin = new Thickness(32, 20, 32, 24);
            pageContent.MaxWidth = 1120;
            var profile = BuildDesktopProfileChoice(delegate { center.Content = BuildReferenceHome(); });
            pageContent.Children.Add(profile);
            var headline = TerminalHeading(legacyLiveTraining ? "Практика без мыши" : "Практика с клавиатурой");
            AutomationProperties.SetAutomationId(headline, "HomeTitle");
            headline.Margin = new Thickness(0, 0, 0, legacyLiveTraining ? 15 : 4);
            pageContent.Children.Add(headline);
            if (!legacyLiveTraining)
            {
                var premise = ReferenceLabel("Выберите среду. Счётчики показывают, сколько заданий пройдено целиком.", 13, ReferenceMuted, false);
                premise.TextWrapping = TextWrapping.Wrap; premise.Margin = new Thickness(0, 0, 0, 15);
                pageContent.Children.Add(premise);
            }

            serialEntryButton = null;
            Button serialEntry = null;
            if (!legacyLiveTraining && catalog.D("serial").Exists)
            {
                serialEntry = ReferenceButton(OpenSerial, 7);
                serialEntryButton = serialEntry;
                serialEntry.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                serialEntry.Background = ReferenceField; serialEntry.BorderBrush = ReferenceEdge; serialEntry.BorderThickness = new Thickness(1);
                serialEntry.Padding = new Thickness(15, 10, 15, 10); serialEntry.Margin = new Thickness(0, 0, 0, 14);
                var serialEntryContent = new DockPanel();
                var serialArrow = ReferenceLabel("→", 20, ReferenceAccent, true); DockPanel.SetDock(serialArrow, Dock.Right); serialEntryContent.Children.Add(serialArrow);
                var serialEntryText = new StackPanel();
                var serialCard = catalog.D("serial").D("entry");
                string serialTitle = serialCard.S("title", SerialPage);
                string serialDetail = serialCard.S("detail", "Чикаго, 1984 · Вымышленная история");
                serialEntryText.Children.Add(ReferenceLabel(serialTitle, 16, ReferenceText, true));
                serialEntryText.Children.Add(ReferenceLabel(serialDetail, 12, ReferenceMuted, false));
                serialEntryContent.Children.Add(serialEntryText); serialEntry.Content = serialEntryContent;
                AutomationProperties.SetAutomationId(serialEntry, "LiveSerial");
                AutomationProperties.SetName(serialEntry, serialTitle);
                AutomationProperties.SetHelpText(serialEntry, serialDetail);
            }
            var grid = new Grid();
            pageContent.Children.Add(grid);
            var cards = new List<FrameworkElement>();
            var density = new List<Action<bool>>();
            foreach (var item in classes)
            {
                string app = item.S("id");
                string[] shortcuts = item.Items("shortcuts").Select(x => x.S("id")).Where(x => x.Length > 0).Distinct().ToArray();
                var learned = new HashSet<string>(item.Items("learnedShortcutIds").Select(id => id.Value()));
                int completed = shortcuts.Count(id => learned.Contains(id) || distinctConfirmed.Contains("lab/" + app + "/" + id));
                int percent = shortcuts.Length > 0 ? (int)Math.Round(completed * 100.0 / shortcuts.Length) : 0;
                Action<bool> applyDensity;
                var card = BuildReferenceCard(item, percent, completed, shortcuts.Length, app == labApp, selection, out applyDensity);
                density.Add(applyDensity);
                var tile = new Grid();
                tile.Children.Add(card);
                if (!legacyLiveTraining && !item.B("available"))
                {
                    card.IsEnabled = false;
                    card.Focusable = false;
                    var lockBadge = ReferenceLabel("🔒  Скоро", 12, ReferenceMuted, true);
                    lockBadge.HorizontalAlignment = HorizontalAlignment.Right;
                    lockBadge.VerticalAlignment = VerticalAlignment.Top;
                    lockBadge.Margin = new Thickness(0, 12, 12, 0);
                    lockBadge.IsHitTestVisible = false;
                    tile.Children.Add(lockBadge);
                    AutomationProperties.SetHelpText(card, "Тренировка пока недоступна");
                    cards.Add(tile);
                    continue;
                }
                if (!legacyLiveTraining) { cards.Add(tile); continue; }
                var settings = ReferenceButton(delegate { OpenLiveConfigure(app); }, 6);
                settings.Content = ReferenceIcon("gear", 21, color: ReferenceAccent);
                settings.HorizontalAlignment = HorizontalAlignment.Right;
                settings.VerticalAlignment = VerticalAlignment.Top;
                settings.Width = settings.Height = 34;
                settings.Padding = new Thickness(3);
                settings.Margin = new Thickness(0, 7, 7, 0);
                settings.Background = ReferenceField;
                settings.ToolTip = "Настроить занятие · " + item.S("title");
                AutomationProperties.SetName(settings, (string)settings.ToolTip);
                AutomationProperties.SetAutomationId(settings, "LiveConfigure-" + app);
                tile.Children.Add(settings);
                cards.Add(tile);
            }

            if (serialEntry != null) cards.Insert(Math.Min(2, cards.Count), serialEntry);
            if (cards.Count > 0)
            {
                if (legacyLiveTraining)
                {
                var circle = ArcadeCard(delegate { ShowPage(CirclePage); });
                var circleDetail = ReferenceLabel(legacyLiveTraining ? "Чередуйте задания из выбранных сред." : "🔒  Скоро", 14, ReferenceMuted, false);
                var circleBody = Stack();
                circleBody.Children.Add(ArcadeCardHeader(CirclePage, "circle", large: true));
                circleDetail.Margin = new Thickness(0, 10, 0, 0);
                circleBody.Children.Add(circleDetail);
                circle.Content = circleBody;
                AutomationProperties.SetName(circle, CirclePage);
                AutomationProperties.SetAutomationId(circle, "OpenPersonalCircle");
                cards.Add(circle);
                }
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
                        double gap = compact ? 6 : 9;
                        card.Margin = new Thickness(gap, 0, gap, gap * 2);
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
                    pageContent.Margin = compact ? new Thickness(20, 11, 20, 12) : new Thickness(32, 20, 32, 24);
                    headline.FontSize = compact ? 27 : 34;
                    headline.LineHeight = headline.FontSize * 1.26;
                    headline.Margin = new Thickness(0, 0, 0, legacyLiveTraining ? (compact ? 9 : 15) : (compact ? 3 : 5));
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

            if (!legacyLiveTraining)
            {
                var aircheck = ActionButton("Архив 1987  ·  Запись WGN  ·  Найдите три кадра", OpenLiveAircheck);
                aircheck.HorizontalAlignment = HorizontalAlignment.Left;
                aircheck.Margin = new Thickness(9, 2, 0, 0);
                AutomationProperties.SetAutomationId(aircheck, "LiveAircheck");
                AutomationProperties.SetHelpText(aircheck, "Хроника двух перерывов в эфире и покадровый просмотр записи WGN");
                pageContent.Children.Add(aircheck);
            }

            var scroll = new ScrollViewer { Content = pageContent, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            ApplyLiveScrollStyle(scroll);
            main.Children.Add(scroll);
            AutomationProperties.SetAutomationId(scroll, "HomeDashboard");
            AutomationProperties.SetName(scroll, legacyLiveTraining ? "Практика без мыши" : "Практика с клавиатурой");
            ApplyReferenceAppearance();
            return main;
        }

        private static string CourseProgress(Data course, Data selection)
        {
            if (!course.B("available")) return "Скоро появится";
            var app = course.S("id");
            var parts = new List<string>();
            Action<string, IEnumerable<Data>> add = delegate(string title, IEnumerable<Data> source)
            {
                var items = source.Where(item => item.B("available")).ToArray();
                if (items.Length > 0)
                    parts.Add(title + " " + items.Count(item => item.D("best").Exists) + "/" + items.Length);
            };
            if (app == "terminal") add("С нуля", course.Items("terminalLessons"));
            add(parts.Count == 0 ? "Тренировки" : "Практика", course.Items("assignments"));
            if (app == "code") add("Навыки", selection.Items("lessons"));
            return string.Join(" · ", parts);
        }

        private Button BuildReferenceCard(Data course, int percent, int completed, int total, bool selected, Data selection, out Action<bool> applyDensity)
        {
            string app = course.S("id"), title = course.S("title"), summary = course.S("description");
            var heading = ArcadeCardHeader(title, app, large: true);
            heading.Margin = new Thickness(0, 0, 37, 0);
            var description = ReferenceLabel(summary, 13, ReferenceMuted, false);
            description.Margin = new Thickness(0, 8, 0, 7);

            var footer = Stack();
            string publicProgress = legacyLiveTraining ? "" : CourseProgress(course, selection);
            var progress = Label(!legacyLiveTraining ? publicProgress :
                completed > 0 ? "Освоено " + completed + " из " + total : PresetCount(total), 12, ReferenceMuted);
            progress.Margin = new Thickness(0, 0, 0, 5);
            footer.Children.Add(progress);
            var meter = new LiveArcadeRail { Progress = percent / 100.0, Visibility = legacyLiveTraining && percent > 0 ? Visibility.Visible : Visibility.Collapsed };
            footer.Children.Add(meter);

            var button = ArcadeCard(delegate { LaunchLiveCard(app); }, selected);
            applyDensity = delegate(bool compact)
            {
                button.Padding = compact ? new Thickness(12, 9, 12, 9) : new Thickness(14, 12, 14, 12);
                meter.Height = compact ? 4 : 6;
            };
            button.Content = CatalogCardFace(heading, description, footer);
            AutomationProperties.SetName(button, title + ". " + summary + " " + (legacyLiveTraining ? "Прогресс: " + percent + "%" : publicProgress) + ".");
            AutomationProperties.SetAutomationId(button, "HomeClass-" + app);
            button.ToolTip = legacyLiveTraining ? "Подтверждено сочетаний в текущей раскладке: " + completed + " из " + total + ". Открыть тренировку." : publicProgress + ". Открыть каталог.";
            return button;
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
            return LiveArcadeStyle.Backdrop();
        }

        private static Button ReferenceButton(Action action, double radius, bool arcade = false)
        {
            var b = new Button { HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
            if (action != null) b.Click += delegate { action(); };
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            var template = new ControlTemplate(typeof(Button));
            var borderType = arcade ? typeof(LiveArcadeCardBorder) : typeof(Border);
            var frame = new FrameworkElementFactory(borderType, "ReferenceFocusFrame");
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
            var ring = new FrameworkElementFactory(borderType, "FocusOutline");
            ring.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            ring.SetValue(Border.IsHitTestVisibleProperty, false);
            ring.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            layers.AppendChild(ring);
            template.VisualTree = layers;
            var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            over.Setters.Add(new Setter(Border.BorderBrushProperty, arcade ? LiveArcadeStyle.Aqua : LivePalette.Paint("#737684", "#8B91A1"), "FocusOutline"));
            template.Triggers.Add(over);
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, arcade ? LiveArcadeStyle.Aqua : ReferenceAccent, "FocusOutline"));
            template.Triggers.Add(focus);
            var press = new Trigger { Property = Button.IsPressedProperty, Value = true };
            press.Setters.Add(new Setter(UIElement.OpacityProperty, .84, "ReferenceFocusFrame"));
            template.Triggers.Add(press);
            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .5));
            template.Triggers.Add(disabled);
            b.Template = template;
            return b;
        }

        internal static string ShortcutCategoryIcon(string category)
        {
            switch (category) { case "VS Code": return "code"; case "Chrome": return "chrome";
                case "Windows": return "windows"; case "Терминал": return "terminal"; default: return "keys"; }
        }

        internal static FrameworkElement ReferenceIcon(string icon, double size, Thickness? margin = null, Brush color = null)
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
                case "circle":
                    stroke("M 38,17 A 16,16 0 0 0 10,15 L 7,22 M 7,11 V 22 H 18 M 10,31 A 16,16 0 0 0 38,33 L 41,26 M 30,26 H 41 V 37", ReferenceAccent, 3.5); break;
                case "brand":
                    stroke("M 15,13 L 5,24 15,34 M 33,13 L 43,24 33,34 M 29,9 L 19,39", white, 5.3); break;
                case "broadcast":
                    fill("M20,19 H28 V29 H20 Z", white);
                    stroke("M15,13 L10,19 V29 L15,35 M33,13 L38,19 V29 L33,35 M9,6 L3,15 V33 L9,42 M39,6 L45,15 V33 L39,42", white, 3.2); break;
                case "calendar":
                    stroke("M7,11 H41 V40 H7 Z M7,20 H41 M15,6 V15 M33,6 V15 M14,27 H20 M26,27 H32", white, 3.3); break;
                case "windows":
                    fill("M6,6 H23 V23 H6 Z M25,6 H42 V23 H25 Z M6,25 H23 V42 H6 Z M25,25 H42 V42 H25 Z", Ui.Brush("#6FC9FF"));
                    break;
                case "ubuntu":
                    var orange = Ui.Brush("#FF8415");
                    stroke("M 13,13 A 15,15 0 0 1 33,12 M 37,19 A 15,15 0 0 1 33,35 M 27,39 A 15,15 0 0 1 9,29", orange, 5.7);
                    circle(35, 6, 4.7, orange); circle(37, 40, 4.7, orange); circle(4.7, 23, 4.7, orange);
                    break;
                case "chrome":
                case "code":
                    // Same official, un-tinted instructional artwork as GTK.
                    var logoName = icon == "code" ? "vscode" : "chrome";
                    var logo = new BitmapImage();
                    using (var stream = typeof(LiveStudio).Assembly.GetManifestResourceStream("TouchTyping.Category." + logoName + ".png"))
                    {
                        if (stream == null) throw new InvalidOperationException("Отсутствует значок категории: " + logoName);
                        logo.BeginInit();
                        logo.CacheOption = BitmapCacheOption.OnLoad;
                        logo.StreamSource = stream;
                        logo.EndInit();
                    }
                    logo.Freeze();
                    drawing.Children.Add(new ImageDrawing(logo, new Rect(2, 2, 44, 44)));
                    break;
                case "terminal": stroke("M 7,12 L 20,24 7,36 M 24,36 L 41,36", white, 4.5); break;
                case "workday": stroke("M 8,16 H 40 Q 42,16 42,19 V 35 Q 42,38 39,38 H 9 Q 6,38 6,35 V 19 Q 6,16 8,16 Z M 16,16 V 10 Q 16,7 19,7 H 29 Q 32,7 32,10 V 16", LivePalette.Paint("#FF91CE", "#236442"), 3.8); break;
                case "home": stroke("M 5,23 L 24,7 43,23 M 10,20 L 10,41 19,41 19,29 29,29 29,41 38,41 38,20", white, 3.8); break;
                case "browser-tabs":
                    stroke("M6,9 H42 V39 H6 Z M6,19 H42 M20,9 V19 M31,9 V19 M15,28 H31", white, 3.2); break;
                case "window-stack":
                    stroke("M7,15 H33 V40 H7 Z M14,8 H41 V33 H33 M7,23 H33", white, 3.2); break;
                case "taskbar":
                    stroke("M6,12 H42 V36 H6 Z M13,24 H17 M22,24 H26 M31,24 H35", white, 3.2); break;
                case "direction":
                    stroke("M24,8 V40 M8,24 H40 M18,14 L24,8 L30,14 M18,34 L24,40 L30,34 M14,18 L8,24 L14,30 M34,18 L40,24 L34,30", white, 3.2); break;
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
                case "refresh":
                    stroke("M 40,20 A 16,16 0 1 0 38,33 M 40,9 V 20 H 29", white, 3.6); break;
                case "history":
                    stroke("M 7,9 V 40 H 41 M 14,12 H 38 V 34 H 14 Z M 20,19 H 32 M 20,26 H 30", white, 3.2); break;
                case "digits":
                    stroke("M 11,19 H 37 M 9,29 H 35 M 20,10 L 15,39 M 32,10 L 27,39", white, 3.2); break;
                case "document":
                    stroke("M 11,5 H 29 L 38,14 V 43 H 11 Z M 29,5 V 14 H 38 M 17,22 H 31 M 17,29 H 31 M 17,36 H 27", white, 3.2); break;
                case "words":
                    stroke("M 8,14 H 24 M 31,14 H 39 M 8,24 H 18 M 25,24 H 39 M 8,34 H 25 M 32,34 H 39", white, 3.4); break;
                case "number-row":
                    stroke("M 5,14 H 43 V 34 H 5 Z M 18,14 V 34 M 30,14 V 34 M 9,24 H 14 M 22,24 H 26 M 34,24 H 39", white, 3); break;
                case "words-digits":
                    stroke("M 9,29 L 15,15 L 21,29 M 12,24 H 18 M 30,17 Q 37,12 39,18 Q 41,21 31,28 H 40", white, 3.2); break;
                case "punctuation":
                    stroke("M 16,10 V 26 M 29,14 Q 32,7 38,11 Q 44,16 37,21 Q 34,23 34,26", white, 3.5);
                    circle(16, 36, 2.2, white); circle(34, 36, 2.2, white); break;
                case "code-practice":
                    stroke("M 15,14 L 6,24 L 15,34 M 32,14 L 41,24 L 32,34 M 27,10 L 21,38", white, 3.5); break;
                case "code-assist":
                    stroke("M 16,10 H 13 V 18 Q 13,23 9,24 Q 13,25 13,30 V 38 H 16 M 32,10 H 35 V 18 Q 35,23 39,24 Q 35,25 35,30 V 38 H 32 M 20,24 H 28 M 24,20 V 28", white, 3.2); break;
                case "language":
                    stroke("M 7,15 H 38 M 31,8 L 38,15 31,22 M 41,32 H 10 M 17,25 L 10,32 17,39", white, 3.2); break;
                case "progress": stroke("M 10,40 V 29 M 22,40 V 19 M 34,40 V 7", white, 5.9); break;
                case "edit":
                    stroke("M 7,41 L 10,30 34,6 42,14 18,38 Z M 28,12 L 36,20 M 26,41 H 42", white, 3.6);
                    break;
                case "gear":
                    stroke("M20,5 H28 L29,11 L33,13 L39,11 L43,18 L38,22 V26 L43,30 L39,37 L33,35 L29,37 L28,43 H20 L19,37 L15,35 L9,37 L5,30 L10,26 V22 L5,18 L9,11 L15,13 L19,11 Z", white, 3.2);
                    stroke("M30,24 A6,6 0 1 1 18,24 A6,6 0 1 1 30,24", white, 3.2);
                    break;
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
