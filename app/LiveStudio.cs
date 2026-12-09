using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio : Window
    {
        private const string HomePage = "Главная";
        private const string LivePage = "Live";
        private const string ConfigurePage = "Настроить Live";
        private const string LiveExamPage = "Экзамены Live";
        private const string TypingPage = "Печать";
        private const string HotkeysPage = "Горячие клавиши";
        private const string CirclePage = "Мой круг";
        private const string ProgressPage = "Прогресс";
        private const string EditorPage = "Редактор";
        private const string SettingsPage = "Настройки";
        private const string UpdatesPage = "Обновления";

        private static readonly Brush Ink = LiveArcadeStyle.Ink;
        private static readonly Brush Dim = LiveArcadeStyle.Muted;
        private static readonly Brush Accent = LiveArcadeStyle.Violet;
        private static Brush Card { get { return ReferencePanel; } }
        private static Brush Edge { get { return ReferenceEdge; } }
        private static readonly Brush Night = LiveArcadeStyle.Void;
        private static readonly Brush Error = LiveArcadeStyle.Rose;
        private static readonly Brush PrimaryFill = SystemParameters.HighContrast ? SystemColors.HighlightBrush : LivePalette.Paint("#C2B2F4", "#BDEBDC");
        private static readonly Brush PrimaryInk = SystemParameters.HighContrast ? SystemColors.HighlightTextBrush : Ui.Brush("#160C20");

        private PracticeEngineClient engine;
        private readonly TypingSessionController typingSession;
        private readonly bool verifyMode;
        private readonly ContentControl center = new ContentControl
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch
        };
        private readonly TextBlock notice = Label("");
        private readonly DispatcherTimer timer;
        private readonly HashSet<string> pressed = new HashSet<string>();
        private Data library = Data.Empty, state = Data.Empty;
        private HwndSource nativeWindow;
        private LabKeyboardCapture systemTypingCapture;
        private const string SystemTypingMode = "SystemHotkeys";
        private string page = LivePage;
        private bool active, paused;
        private bool closeAccepted;
        private string selectedSkill = "", selectedTyping = "";
        private string selectedGroup = "";
        private int selectedLiveKind, selectedLiveLevel, selectedMeasure, selectedTypingLevel, selectedTime, selectedCycleChoice;

        private FocusTape tape;
        private LiveArcadePulse practicePulse, practiceAlarm;
        private ProgressBar lessonProgress;
        private LiveKeyboard keyboard;
        private Viewbox sessionKeyboardAid;
        private TextBlock timerLabel, timerWaitingHint, sceneLabel, feedback, keyHints, titleLabel;
        private const string WaitingForInputHint = "Отсчёт начнётся с первого верного символа";
        private Button keyboardControl, handsControl, mistakeControl, pauseControl, stopControl;
        private string lastTypedKey = "", lastMissedKey = "";
        private bool nativeTypingNumEnter;
        private ComboBox groupSelect, taskSelect, kindSelect, levelSelect, measureSelect;
        private ComboBox typingSelect, typingLevel, typingTime, typingCycles;
        private CheckBox typingExamToggle;
        private bool lastTypingExam, lastTrueType;
        private string typingReviewSource;
        private double practiceOriginScroll;
        private string practiceOriginButton;
        private bool IsPracticeExam { get { return state.B("examMode") || state.B("isExam"); } }
        private string typingCatalogSection;
        private string typingCourseLanguage;
        private string typingAttemptLanguage;
        private TextBlock typingCounter, typingLayoutCue, typingExamCriteria, shortcutReviewStage;
        private bool typingSuppressText;
        private sealed class TypingRow
        {
            internal string Mode, Name, RoundProgress, Band;
            internal Button Button;
            internal TextBlock Accuracy, Seconds, Separator;
            internal FrameworkElement Metrics;
        }
        private readonly List<TypingRow> typingRows = new List<TypingRow>();
        private Button beginControl;
        private Data[] groupSkills = new Data[0];

        public LiveStudio(string initial, bool verify, bool captureHome = false)
        {
            verifyMode = verify;
            typingSession = new TypingSessionController(action => Dispatcher.BeginInvoke(DispatcherPriority.Input, action),
                PresentTyping, ReportTypingTransport);
            engine = CreateLessonEngine();
            Title = "Nabirashka";
            Width = captureHome ? 1006 : 1280;
            Height = captureHome ? 863 : 750;
            MinWidth = 748;
            MinHeight = 540;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = ReferenceHomeSurface();
            WindowState = captureHome ? WindowState.Normal : WindowState.Maximized;
            FontFamily = LiveUiFont.Sans;
            customLiveChrome = !verify || captureHome;
            if (customLiveChrome) ConfigureLiveChrome();
            Foreground = Ink;
            UseLayoutRounding = true;
            Content = BuildShell();
            ContentRendered += delegate { WindowsAppUpdates.SignalWindowReady(); updates.OnStartup(verify); };
            Closed += delegate { updates.Dispose(); };
            SourceInitialized += delegate
            {
                nativeWindow = PresentationSource.FromVisual(this) as HwndSource;
                if (nativeWindow != null)
                {
                    nativeWindow.AddHook(NativeInput);
                    ComponentDispatcher.ThreadFilterMessage += FilterTypingPhysical;
                }
            };
            Activated += delegate
            {
                ResolveFocusPause(true);
                RefreshTypingPaint();
                if (practicePause != null && !practicePause.IsKeyboardFocusWithin) practiceResume.Focus();
                if (!active && (page == HotkeysPage || page == LivePage || page == HomePage)) RefreshLayoutIfChanged();
            };
            Deactivated += delegate
            {
                if (cancelShortcutPresetCapture != null) cancelShortcutPresetCapture();
                typingPaintArmedKey = Key.None;
                PauseOnDeactivation();
                RefreshTypingPaint();
            };
            Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (closeAccepted) return;
                if (active)
                {
                    if (labActive)
                    {
                        LeaveLab();
                        closeAccepted = true;
                        return;
                    }
                    if (page == TypingPage)
                    {
                        e.Cancel = true;
                        if (!typingSession.Starting) CloseTypingFromWindow();
                        return;
                    }
                    PauseSession();
                    if (!ConfirmActiveClose()) { e.Cancel = true; return; }
                    var saved = Request("shortcut-result");
                    if (!saved.Exists || !string.IsNullOrWhiteSpace(engine.Notice))
                    {
                        e.Cancel = true;
                        string problem = notice.Text.Length > 0 ? notice.Text : "Не удалось завершить занятие. Оно осталось на паузе.";
                        SetNotice(problem);
                        ShowStudioDialog("Ошибка завершения", problem, "Хорошо", false);
                        return;
                    }
                    StopLabCapture();
                    timer.Stop();
                    pressed.Clear();
                    labActive = active = paused = false;
                    closeAccepted = true;
                }
                else if (page == HotkeysPage && beginControl != null)
                    e.Cancel = !ShowStudioDialog("Закрыть тренажёр?", "", "Закрыть", true);
            };
            Closed += delegate
            {
                StopLabCapture();
                StopSystemTypingCapture();
                foreach (var pool in voices.Values)
                    foreach (var player in pool) player.Close();
                DismissTypingRecovery();
                timer.Stop();
                ComponentDispatcher.ThreadFilterMessage -= FilterTypingPhysical;
                if (nativeWindow != null && !nativeWindow.IsDisposed) nativeWindow.RemoveHook(NativeInput);
                typingSession.AbandonStart(CurrentLayout());
                typingSession.Reset();
                engine.Dispose();
            };
            PreviewKeyDown += OnKeyDown;
            PreviewKeyUp += OnKeyUp;
            PreviewTextInput += OnText;
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
            timer.Tick += delegate { Tick(); };
            var initialLibrary = Request("configure", "platform", "windows", "layout", CurrentLayout(), "freshAttempts", true);
            if (!initialLibrary.Exists)
            {
                engine.Dispose();
                throw new InvalidOperationException(notice.Text);
            }
            library = initialLibrary;
            HydrateDesktopProfile(initialLibrary);
            ShowPage(string.IsNullOrEmpty(initial) ? LivePage : initial);
        }

        private bool ConfirmActiveClose()
        {
            const string detail = "Текущая попытка завершится. В следующий раз задание начнётся с первого шага.";
            return ShowStudioDialog("Завершить занятие?", detail, "Завершить и закрыть", true, "LabExit");
        }

        private bool ShowStudioDialog(string title, string detail, string action, bool canCancel, string id = "Studio")
        {
            var dialog = new Window {
                Owner = this, Title = title, Width = 430, MaxHeight = SystemParameters.WorkArea.Height,
                SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false, FontFamily = LiveUiFont.Sans, Background = ReferencePanel, Foreground = Ink
            };
            AutomationProperties.SetAutomationId(dialog, id + "Dialog");
            var panel = Stack();
            panel.Children.Add(Label(title, 22, Ink, true));
            if (!string.IsNullOrEmpty(detail))
            {
                var note = Label(detail, 14, Dim);
                note.Margin = new Thickness(0, 8, 0, 0);
                panel.Children.Add(note);
            }
            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
            var accept = ActionButton(action, delegate { dialog.DialogResult = true; }, true);
            Button initial = accept;
            if (canCancel)
            {
                var cancel = ActionButton("Отмена", delegate { dialog.DialogResult = false; });
                AutomationProperties.SetAutomationId(cancel, id + "Cancel");
                cancel.IsCancel = true;
                initial = cancel;
                actions.Children.Add(cancel);
            }
            AutomationProperties.SetAutomationId(accept, id + "Save");
            accept.Margin = new Thickness(0);
            actions.Children.Add(accept);
            panel.Children.Add(actions);
            var frame = ArcadeCardPanel(panel, new Thickness(20));
            frame.Margin = new Thickness(12);
            dialog.Content = Scroll(frame);
            dialog.Loaded += delegate { initial.Focus(); };
            return dialog.ShowDialog() == true;
        }

        private UIElement BuildShell()
        {
            var root = new DockPanel();
            var header = BuildReferenceHeader();
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);
            notice.Foreground = Error;
            notice.Margin = new Thickness(24, 4, 24, 3);
            notice.Visibility = Visibility.Collapsed;
            AutomationProperties.SetLiveSetting(notice, AutomationLiveSetting.Polite);
            DockPanel.SetDock(notice, Dock.Bottom);
            root.Children.Add(notice);
            var surface = new Grid();
            surface.Children.Add(wallpaper);
            surface.Children.Add(center);
            surface.Children.Add(themeTransition);
            themeSurface = surface;
            StateChanged += delegate
            {
                if (WindowState == WindowState.Minimized) themeTransition.Cancel();
                RefreshTypingPaint();
            };
            root.Children.Add(surface);
            return root;
        }

        private readonly SceneWallpaper wallpaper = new SceneWallpaper();
        private readonly LiveThemeTransition themeTransition = new LiveThemeTransition();
        private Grid themeSurface;

        private void UpdateHeader()
        {
            ApplyStudioTheme();
            UpdateReferenceHeader();
            if (!active)
            {
                wallpaper.SetScene(page == LiveExamPage ? DeskSceneKind.ExamCatalog : DeskSceneKind.None);
                wallpaper.SetMotion(page == LiveExamPage && TypingSceneMotionEnabled);
            }
            else if (labActive) wallpaper.SetScene(LabArtworkScene(), true);
            else if (page == HotkeysPage) wallpaper.SetScene(DeskSceneKind.Shortcuts, true);
            else if (page == TypingPage)
            {
                var code = state.D("code");
                var scene = state.B("isExam") ? DeskSceneKind.Exam :
                    !code.Exists ? DeskSceneKind.Text :
                    code.S("syntax") == "shell" ? DeskSceneKind.Git : DeskSceneKind.Code;
                wallpaper.SetScene(scene, true);
            }
        }

        private DeskSceneKind LabArtworkScene()
        {
            if (InLiveExam) return DeskSceneKind.Shortcuts;
            string app = state.S("app", labApp);
            return app == "code" ? DeskSceneKind.Code : app == "terminal" ? DeskSceneKind.Git :
                app == "chrome" ? DeskSceneKind.Text : DeskSceneKind.Shortcuts;
        }

        private void SetNotice(string message)
        {
            notice.Text = message;
            notice.Visibility = message.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private PracticeEngineClient CreateLessonEngine()
        {
            var client = new PracticeEngineClient(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                "engine", "TouchTyping.Engine.exe"), verifyMode);
            try { client.CheckProtocol(); }
            catch { client.Dispose(); throw; }
            return client;
        }

        private bool EnsureMenuEngine()
        {
            if (!engine.NeedsReconnect) return true;
            // Start a clean transport without replaying a possibly accepted write.
            try
            {
                var replacement = CreateLessonEngine();
                var previous = engine;
                typingSession.Reset();
                engine = replacement;
                previous.Dispose();
                var fresh = Request("configure", "platform", "windows", "layout", CurrentLayout(), "freshAttempts", true);
                if (!fresh.Exists || !string.IsNullOrWhiteSpace(engine.Notice)) return false;
                library = fresh;
                HydrateDesktopProfile(fresh);
                return true;
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is InvalidOperationException ||
                    error is System.ComponentModel.Win32Exception || error is UnauthorizedAccessException)) throw;
                SetNotice("Не удалось запустить учебный движок: " + error.Message);
                return false;
            }
        }

        private object[] EngineFields(string command, params object[] fields)
        {
            bool typingStart = command == "typing-start" || command == "typing-continue" || command == "typing-review-start";
            bool shortcutStart = command == "shortcut-start" || command == "shortcut-review-start";
            if (typingStart) fields = fields.Concat(new object[] { "pauseOnError", true }).ToArray();
            if (command == "inspect" || shortcutStart || command == "lab-start" || typingStart)
                fields = fields.Concat(new object[] { "physicalHands", true }).ToArray();
            if (command == "configure" || command == "inspect" || shortcutStart || command == "lab-start" ||
                command == "lab-native-layout" || typingStart || ((command == "typing-physical" || command == "lab-key") &&
                    Array.IndexOf(fields, "RAlt") >= 0))
            {
                // Old/custom HKLs may use AltGr or an IME. Don't recommend
                // right Alt for a system chord unless it is a known layout.
                var nativeLayout = Native.ActiveLayout();
                fields = fields.Concat(new object[] { "rightAltMode", nativeLayout == Layout.Russian || nativeLayout == Layout.English
                    ? "alt" : "unknown" }).ToArray();
            }
            return fields;
        }

        private Data Request(string command, params object[] fields)
        {
            try
            {
                var reply = engine.Call(command, EngineFields(command, fields));
                SetNotice(engine.Notice);
                return reply;
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is InvalidOperationException || error is ArgumentException)) throw;
                SetNotice(error.Message);
                return Data.Empty;
            }
        }

        private string CurrentLayout()
        {
            return (KeyboardLayout(0).ToInt64() & 0x3ff) == 0x19 ? "RU" : "EN";
        }

        private void RefreshLibrary()
        {
            var next = Request("library");
            if (next.Exists) { library = next; HydrateDesktopProfile(next); }
        }

        private void RefreshLayoutIfChanged()
        {
            string layout = CurrentLayout();
            if (library.S("layout") == layout) return;
            var next = Request("configure", "platform", "windows", "layout", layout, "freshAttempts", true);
            if (!next.Exists) return;
            library = next;
            HydrateDesktopProfile(next);
            if (center.Content != null) ShowPage(page);
        }

        private void ShowPage(string next)
        {
            if (active) return;
            if (typingSession.Starting)
            {
                typingSession.AbandonStart(CurrentLayout());
                StopSystemTypingCapture();
            }
            typingSession.Reset();
            referenceHeader.Visibility = Visibility.Visible;
            SetReferenceLessonCaption(false);
            MinWidth = 748;
            MinHeight = 540;
            typingAttemptLanguage = null;
            page = next == HomePage ? LivePage : next;
            practiceCatalog = page;
            practiceOriginScroll = 0;
            practiceOriginButton = null;
            if (page != EditorPage) shortcutEditorSource = false;
            var updated = Request("configure", "platform", "windows", "layout", CurrentLayout(), "freshAttempts", true);
            if (updated.Exists) { library = updated; HydrateDesktopProfile(updated); }
            UpdateHeader();
            switch (page)
            {
                case ConfigurePage: beginControl = null; center.Content = BuildLiveConfigure(); break;
                case LiveExamPage: beginControl = null; center.Content = BuildLiveExamCatalog(); break;
                case TypingPage: center.Content = BuildTyping(); break;
                case HotkeysPage: center.Content = BuildShortcutCatalog(); break;
                case ProgressPage: beginControl = null; center.Content = BuildKeyProgress(); break;
                case EditorPage: center.Content = BuildEditor(); break;
                case SettingsPage: beginControl = null; center.Content = BuildStudioSettings(); break;
                case UpdatesPage: beginControl = null; center.Content = BuildUpdatesPage(); break;
                case ComponentsPage: beginControl = null; center.Content = BuildComponentsPage(); break;
                case CirclePage: beginControl = null; center.Content = BuildPersonalCircle(); break;
                default: beginControl = null; center.Content = BuildReferenceHome(); break;
            }
        }

        private void OpenTypingSet(string id, bool trueType = false)
        {
            var origin = center.Content as ScrollViewer;
            double offset = origin == null ? 0 : origin.VerticalOffset;
            selectedTyping = id;
            typingCatalogSection = "free";
            ShowPage(TypingPage);
            var option = typingSelect.Items.OfType<Option>().FirstOrDefault(item => item.Value == id);
            if (option == null) return;
            typingSelect.SelectedItem = option;
            StartTyping(trueType);
            if (active)
            {
                practiceCatalog = EditorPage;
                practiceOriginScroll = offset;
                practiceOriginButton = (trueType ? "TypingSetTrueType-" : "TypingSetLaunch-") + id;
            }
        }

        private void BindPracticeOptions(string scope, ComboBox selector, Dictionary<string, ComboBox> controls)
        {
            bool changing = false;
            Data options = Data.Empty;
            Action restore = delegate
            {
                string mode = Get(selector);
                if (string.IsNullOrEmpty(mode)) return;
                options = Request("mode-options", "scope", scope, "mode", mode);
                if (!options.Exists) return;
                changing = true;
                try
                {
                    foreach (var pair in controls)
                        pair.Value.SelectedIndex = options.I(pair.Key);
                }
                finally { changing = false; }
            };
            selector.SelectionChanged += delegate { restore(); };
            foreach (var entry in controls)
            {
                var field = entry;
                field.Value.SelectionChanged += delegate
                {
                    if (changing || !options.Exists || field.Value.SelectedIndex < 0) return;
                    var saved = Request("mode-options", "scope", scope, "mode", Get(selector),
                        field.Key, field.Value.SelectedIndex);
                    if (saved.Exists && string.IsNullOrWhiteSpace(engine.Notice)) options = saved;
                    else
                    {
                        changing = true;
                        field.Value.SelectedIndex = options.I(field.Key);
                        changing = false;
                    }
                };
            }
            restore();
        }

        private string Technique()
        { return library.B("rightHandChord", true) ? "Ctrl и Shift справа" : "Ctrl справа, Shift слева"; }

        private static CheckBox PracticeExamOption(string id)
        {
            var option = new CheckBox { Content = "Экзамен", Foreground = ReferenceText,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0),
                ToolTip = "Подсказка после трёх ошибок на шаге. Третья подсказка завершает экзамен." };
            AutomationProperties.SetAutomationId(option, id);
            return option;
        }

        private static string PracticeExamProgress(Data model)
        {
            return "Подсказки: " + model.I("examHintsUsed") + "/3  ·  " + (model.B("examHint") ? "Подсказка открыта" :
                "Ошибки на шаге: " + model.I("examStepErrors") + "/3");
        }

        private FrameworkElement BuildTyping()
        {
            var root = PagePanel();
            root.MaxWidth = 1512;
            var practiceOptions = Stack();
            var catalog = library.D("typing");
            var items = catalog.Items("modes").Where(item => !IsShortcutTypingMode(item.S("id")))
                .GroupBy(item => item.S("id")).Select(g => g.First())
                .Select(item => new Option(item.S("id"), item.S("title"))).ToList();
            var lessons = catalog.Items("lessons").ToArray();
            var course = lessons.Where(item => item.S("group").Length > 0 && !IsReadingCard(item.S("id"))).ToArray();
            var reading = lessons.Where(item => IsReadingCard(item.S("id"))).ToArray();
            if (typingCatalogSection == null)
                typingCatalogSection = course.Length == 0 ? "free" : "lessons";
            items.AddRange(catalog.Items("projects").Select(item => new Option(item.S("id"), item.S("title"))));
            items.AddRange(catalog.Items("sets").Select(item => new Option(item.S("id"), item.S("title"))));
            items.AddRange(lessons.Where(item => item.S("group").Length == 0 && !IsReadingCard(item.S("id")))
                .Select(item => new Option(item.S("id"), "Урок · " + item.S("title"))));
            items.AddRange(course.Concat(reading).Select(item => new Option(item.S("id"), item.S("title") + " · " + item.S("language"))));
            items = items.GroupBy(item => item.Value).Select(group => group.First()).ToList();
            typingSelect = Select("Урок", items.ToArray(), selectedTyping, 305);
            typingLevel = Select("Сложность", PythonDifficultyNames, selectedTypingLevel, 145);
            typingTime = Select("Таймер", new[] { "Без таймера", "1 минута", "3 минуты", "5 минут", "10 минут" }, selectedTime, 135);
            string[] cycleOptions = { "1 цикл", "2 цикла", "3 цикла", "4 цикла", "5 циклов", "Без конца" };
            typingCycles = Select("Объём занятия", cycleOptions, selectedCycleChoice, 140);
            AutomationProperties.SetAutomationId(typingSelect, "TypingMode");
            AutomationProperties.SetAutomationId(typingLevel, "TypingLevel");
            AutomationProperties.SetAutomationId(typingTime, "TypingTime");
            AutomationProperties.SetAutomationId(typingCycles, "TypingCycles");
            typingExamToggle = PracticeExamOption("TypingExamMode");
            beginControl = null;
            var settingsTitle = Label("Параметры занятия", 14, ReferenceText, true);
            var summary = Label("", 13, ReferenceMuted);
            summary.Margin = new Thickness(0, 8, 0, 8);
            summary.VerticalAlignment = VerticalAlignment.Center;
            Action describe = delegate {
                int index = Math.Max(0, typingCycles.SelectedIndex);
                string mode = Get(typingSelect);
                typingExamToggle.IsEnabled = mode != "CodeAssist";
                if (!typingExamToggle.IsEnabled) typingExamToggle.IsChecked = false;
                settingsTitle.Text = "Параметры занятия  ·  " + typingLevel.SelectedItem + "  ·  " + cycleOptions[index];
                settingsTitle.ToolTip = "Настройки упражнения «" + typingSelect.SelectedItem + "»";
                string volumeNote = "";
                if (mode.StartsWith("lesson:reading-", StringComparison.Ordinal))
                    volumeNote = "  ·  от 600 знаков в тексте";
                else if (index < 5 && IsTerminalTypingMode(mode))
                    volumeNote = "  ·  команды Git целиком";
                else if (index < 5 && IsCodeTypingMode(mode))
                    volumeNote = "  ·  целые фрагменты Python";
                else if (index < 5 && !mode.StartsWith("lesson:", StringComparison.Ordinal))
                    volumeNote = "  ·  350–550 знаков в цикле";
                summary.Text = typingSelect.SelectedItem + "  ·  " +
                    (index == 5 ? "Бесконечная печать" : cycleOptions[index]) + "  ·  " +
                    new[] { "без таймера", "1 мин", "3 мин", "5 мин", "10 мин" }[Math.Max(0, typingTime.SelectedIndex)] +
                    volumeNote +
                    (mode == "Bilingual" ? "  ·  " + new[] { "буквы", "слова", "фразы" }[Math.Max(0, typingLevel.SelectedIndex)] : "");
            };
            typingSelect.SelectionChanged += delegate { describe(); };
            typingLevel.SelectionChanged += delegate { describe(); };
            typingCycles.SelectionChanged += delegate { describe(); };
            typingTime.SelectionChanged += delegate { describe(); };
            describe();
            var settings = new WrapPanel();
            var volume = Stack(); ConfigureField(volume, "Объём", typingCycles); settings.Children.Add(volume);
            var difficulty = Stack(); ConfigureField(difficulty, "Сложность", typingLevel); settings.Children.Add(difficulty);
            var duration = Stack(); ConfigureField(duration, "Таймер", typingTime); settings.Children.Add(duration);
            var allSettings = Stack();
            allSettings.Children.Add(summary);
            allSettings.Children.Add(settings);
            allSettings.Children.Add(typingExamToggle);

            var expander = ArcadeSection(settingsTitle, allSettings);
            expander.Margin = new Thickness(0, 12, 0, 0);
            AutomationProperties.SetAutomationId(expander, "TypingParameters");
            practiceOptions.Children.Add(expander);
            BindPracticeOptions("typing", typingSelect, new Dictionary<string, ComboBox> {
                { "level", typingLevel }, { "length", typingCycles }, { "timer", typingTime } });
            var allOptions = items.ToDictionary(item => item.Value);
            root.Children.Add(BuildTypingCatalog(course, reading, allOptions, practiceOptions));
            typingLevel.SelectionChanged += delegate
            {
                SynchronizePythonDifficulty();
                RefreshTypingRecords();
            };
            typingTime.SelectionChanged += delegate { RefreshTypingRecords(); };
            typingCycles.SelectionChanged += delegate { RefreshTypingRecords(); };
            RefreshTypingRecords();
            return Scroll(root);
        }

        private Grid BuildTypingGrid(IEnumerable<Option> options, bool python = false)
        {
            var grid = new Grid();
            foreach (var item in options)
            {
                var option = item;
                var entry = new TypingRow { Mode = option.Value, Name = TypingPracticeName(option) };
                var control = ArcadeCard(delegate { typingSelect.SelectedItem = option; StartTyping(); });
                entry.Button = control;
                AutomationProperties.SetAutomationId(control, "TypingRow-" + entry.Mode);
                control.MinHeight = 131;
                control.Padding = new Thickness(15, 14, 15, 13);
                var heading = ArcadeCardHeader(entry.Name, TypingCardIcon(entry.Mode), WarmAccent, titleColor: MenuCaption);
                control.Content = TypingCardFace(heading, entry, false, true);
                control.GotKeyboardFocus += delegate { typingSelect.SelectedItem = option; };
                var tile = TypingCardWithMode(control, option, true);
                grid.Children.Add(python ? WithPythonDifficulty(tile, option) : tile);
                typingRows.Add(entry);
            }
            ArrangeTypingCards(grid, true, maximum: python ? 3 : 4);
            return grid;
        }

        private static string TypingPracticeName(Option option)
        {
            switch (option.Value)
            {
                case "Bilingual": return "RU / EN";
                case "BilingualDigits": return "RU / EN · цифры";
                case "BilingualSymbols": return "RU / EN · спецсимволы";
                default: return option.Caption;
            }
        }

        private void ArrangeTypingCards(Grid grid, bool course, int maximum = 4)
        {
            Action<double> arrange = delegate(double width)
            {
                int columns = Math.Min(maximum, course ? (width >= 880 ? 4 : width >= 675 ? 3 : width >= 450 ? 2 : 1)
                    : (width >= 995 ? 4 : width >= 775 ? 3 : width >= 500 ? 2 : 1));
                if (grid.ColumnDefinitions.Count == columns) return;
                grid.ColumnDefinitions.Clear();
                grid.RowDefinitions.Clear();
                for (int i = 0; i < columns; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
                for (int i = 0; i < grid.Children.Count; i++)
                {
                    var card = (FrameworkElement)grid.Children[i];
                    if (i % columns == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    double gap = 12;
                    card.Margin = new Thickness(0, 0, i % columns != columns - 1 ? gap : 0, gap);
                    Grid.SetColumn(card, i % columns);
                    Grid.SetRow(card, i / columns);
                }
            };
            arrange(ActualWidth - 80);
            grid.SizeChanged += delegate { arrange(grid.ActualWidth); };
        }

        private void RefreshTypingRecords()
        {
            if (typingRows.Count == 0) return;
            var selected = Tuple.Create(Math.Max(0, typingLevel.SelectedIndex), Math.Max(0, typingCycles.SelectedIndex),
                Math.Max(0, typingTime.SelectedIndex));
            var recordGroups = new Dictionary<Tuple<int, int, int>, Data>();
            string layout = CurrentLayout(), selectedMode = Get(typingSelect);
            var timerSeconds = new[] { 0, 60, 180, 300, 600 };
            foreach (var row in typingRows)
            {
                var options = selected;
                if (row.Mode != selectedMode && pythonDifficulty.ContainsKey(row.Mode))
                {
                    var stored = Request("mode-options", "scope", "typing", "mode", row.Mode);
                    options = Tuple.Create(Math.Max(0, Math.Min(2, stored.I("level"))),
                        Math.Max(0, Math.Min(5, stored.I("length"))),
                        Math.Max(0, Math.Min(timerSeconds.Length - 1, stored.I("timer"))));
                }
                Data records;
                if (!recordGroups.TryGetValue(options, out records))
                {
                    int volume = options.Item2;
                    records = Request("typing-records", "level", options.Item1, "cycles", volume == 5 ? 0 : volume + 1,
                        "infinite", volume == 5, "seconds", timerSeconds[options.Item3], "layout", layout, "courseOverview", true);
                    recordGroups.Add(options, records);
                }
                var record = records.D(row.Mode);
                bool known = record.D("accuracy").Exists;
                bool hasTime = record.D("seconds").Exists;
                if (row.Metrics != null) row.Metrics.Visibility = known || hasTime ? Visibility.Visible : Visibility.Collapsed;
                row.Band = record.S("band");
                if (row.RoundProgress == null)
                    ModeCard(row.Button, WarmPanel, row.Mode == Get(typingSelect) ? WarmAccent : WarmEdge);
                else SetArcadeCardTone(row.Button, row.Band, IsReadingCard(row.Mode), row.RoundProgress != null && row.Mode == Get(typingSelect));
                row.Accuracy.Foreground = SystemParameters.HighContrast ? SystemColors.WindowTextBrush :
                    !known ? ReferenceMuted : row.RoundProgress != null ? ReferenceText :
                    row.Band == "green" ? WarmGoodInk : row.Band == "red" ? WarmRetryInk : WarmAccent;
                row.Accuracy.Text = known ? record.S("accuracyLabel") : "";
                row.Accuracy.Visibility = known ? Visibility.Visible : Visibility.Collapsed;
                int secs = (int)record.N("seconds");
                row.Seconds.Text = hasTime ? (secs / 60).ToString("00") + ":" + (secs % 60).ToString("00") : "";
                row.Seconds.Visibility = hasTime ? Visibility.Visible : Visibility.Collapsed;
                row.Separator.Visibility = known && hasTime ? Visibility.Visible : Visibility.Collapsed;
                string note = row.Name + "." + (known ? " Лучшая точность: " + row.Accuracy.Text + "." : "") +
                    (hasTime ? " Активное время этой попытки: " + row.Seconds.Text + "." : "") +
                    (!known && !hasTime ? " Нет завершённых сопоставимых попыток." : "") +
                    (record.B("legacy") ? " Из прежней версии, параметры не записаны." : "") +
                    (row.RoundProgress != null ? " " + row.RoundProgress : "");
                row.Button.ToolTip = note;
                AutomationProperties.SetName(row.Button, note);
            }
        }

        private void StartLive()
        {
            if (active || !EnsureMenuEngine()) return;
            selectedGroup = Get(groupSelect);
            selectedSkill = Get(taskSelect);
            selectedLiveKind = Math.Max(0, kindSelect.SelectedIndex);
            selectedLiveLevel = Math.Max(0, levelSelect.SelectedIndex);
            selectedMeasure = Math.Max(0, measureSelect.SelectedIndex);
            var skills = selectedLiveKind == 2 ? library.Items("skills").Select(entry => entry.D("skill")).Where(entry => !entry.B("hidden"))
                : selectedLiveKind == 1 ? groupSkills.AsEnumerable() : groupSkills.Where(entry => entry.S("id") == selectedSkill);
            StartShortcutSeries(skills, Math.Max(0, selectedLiveLevel - 1), selectedLiveLevel == 0, selectedLiveKind == 2,
                new[] { 10, 20, 40 }[selectedMeasure]);
        }

        private void StartShortcutSeries(IEnumerable<Data> skills, int level, bool adaptive, bool studied, int limit)
        {
            var ids = skills.Select(entry => entry.S("id")).ToArray();
            var answer = Request("shortcut-start", "ids", ids,
                "level", level, "auto", adaptive, "studied", studied, "limit", limit);
            if (answer.Exists)
            {
                lastShortcutPreset = "";
                lastShortcutIds = ids; lastShortcutLevel = level; lastShortcutAdaptive = adaptive;
                lastShortcutStudied = studied; lastShortcutLimit = limit;
                page = HotkeysPage;
                practiceCatalog = HotkeysPage;
                StartSession(answer);
            }
        }

        private bool AcquireSystemTypingCapture()
        {
            if (!IsActive || nativeWindow == null || nativeWindow.IsDisposed)
            {
                SetNotice("Захват системных клавиш недоступен. Можно выбрать обычные горячие клавиши.");
                return false;
            }
            try
            {
                if (systemTypingCapture == null)
                    systemTypingCapture = new LabKeyboardCapture(nativeWindow.Handle, Dispatcher, ReceiveSystemTypingKey);
                else
                    systemTypingCapture.Resume();
                return true;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                StopSystemTypingCapture();
                SetNotice("Windows не разрешила захват. Занятие Win/Super не запущено.");
                return false;
            }
        }

        private void StopSystemTypingCapture()
        {
            if (systemTypingCapture == null) return;
            systemTypingCapture.Dispose();
            systemTypingCapture = null;
        }

        private void ReceiveSystemTypingKey(int vk, int scan, bool extended, bool down, bool repeat, string value, IntPtr inputLayout)
        {
            if (!active || paused || labActive) return;
            string key = ScanKey(scan, extended, vk);
            if (key.Length == 0) return;
            if (HandlePaintActivation(PaintActivationKey(key), down, repeat, !pressed.Any(IsModifier))) return;
            if (page == HotkeysPage) { HandleLiveKey(key, down, repeat, value); return; }
            if (page != TypingPage || !state.B("requiresSystemCapture")) return;
            if (InTypingRecovery && IsModifier(key))
            {
                if (down) pressed.Add(key); else pressed.Remove(key);
            }
            if (HandleTypingRecoveryKey(key, down, repeat, !pressed.Any(IsModifier))) return;
            if (down && HandleControls(key, repeat)) return;
            if (!SendTypingPhysical(key, down) && down && active && !paused)
            {
                string control = key == "Enter" || key == "NumEnter" ? "\n" : key == "Tab" ? "\t" : key == "Backspace" ? "\b" : null;
                if (control != null) Type(control);
                else if (value.Length == 1 && !char.IsControl(value[0])) Type(value);
            }
        }

        private void StartTyping(bool trueType = false)
        {
            if (active || typingSession.Starting || !EnsureMenuEngine()) return;
            selectedTyping = Get(typingSelect);
            selectedTypingLevel = Math.Max(0, typingLevel.SelectedIndex);
            selectedTime = Math.Max(0, typingTime.SelectedIndex);
            selectedCycleChoice = Math.Max(0, typingCycles.SelectedIndex);
            StartTypingAttempt(selectedTyping, selectedTypingLevel, selectedCycleChoice, new[] { 0, 60, 180, 300, 600 }[selectedTime],
                !trueType && typingExamToggle.IsChecked == true, trueType: trueType);
        }

        private void StartTypingAttempt(string mode, int level, int volume, int seconds, bool examMode = false,
            bool trueType = false)
        {
            if (IsShortcutTypingMode(mode) || typingSession.Starting || typingSession.Ending || !EnsureMenuEngine()) return;
            if (mode == "CodeAssist") examMode = trueType = false;
            const string command = "typing-start";
            var fields = EngineFields(command, "cycles", volume == 5 ? 0 : volume + 1,
                "infinite", volume == 5, "mode", mode, "level", level,
                "round", -1, "seconds", seconds, "layout", CurrentLayout(), "examMode", examMode, "trueType", trueType,
                "codeLibrary", library.S("typingCodeLibrary", "python"));
            typingSession.Start(engine, command, fields, answer =>
            {
                selectedTyping = mode;
                selectedTypingLevel = level;
                selectedCycleChoice = volume;
                lastTypingExam = answer.B("isExam");
                lastTrueType = answer.B("trueType");
                selectedTime = Math.Max(0, Array.IndexOf(new[] { 0, 60, 180, 300, 600 }, seconds));
                var origin = center.Content as ScrollViewer;
                if (origin != null)
                {
                    practiceOriginScroll = origin.VerticalOffset;
                    practiceCatalog = page;
                    practiceOriginButton = mode.StartsWith("exam:", StringComparison.Ordinal) ? "TypingExam-" + mode :
                        (trueType ? "TypingTrueType-" : "TypingRow-") + mode;
                }
                page = TypingPage;
                typingAttemptLanguage = "EN";
                StartSession(answer);
            }, StopSystemTypingCapture);
        }

        private void StartMistakeReview(string sourceId, bool system)
        {
            if ((active && practicePause == null) || typingSession.Starting || typingSession.Ending || !EnsureMenuEngine()) return;
            if (system && !AcquireSystemTypingCapture()) return;
            const string command = "typing-review-start";
            typingSession.Start(engine, command, EngineFields(command, "sourceId", sourceId,
                "layout", CurrentLayout(), "systemCapture", system), response =>
            {
                typingReviewSource = sourceId;
                page = TypingPage;
                typingAttemptLanguage = "EN";
                StartSession(response);
            }, StopSystemTypingCapture);
        }

        private void StartShortcutReview(string session = "")
        {
            if ((active && practicePause == null) || !EnsureMenuEngine()) return;
            var response = Request("shortcut-review-start", "session", session);
            if (response.Exists) StartSession(response);
        }

        private void StartSession(Data data)
        {
            bool typing = page == TypingPage;
            if (typing) typingSession.Bind(engine, data);
            else typingSession.Reset();
            bool coding = typing && data.D("code").Exists;
            bool shell = coding && data.D("code").S("syntax") == "shell";
            DismissPracticePause();
            DismissTypingRecovery();
            ResetWorkoutPaint();
            ResetTypingEffectAudio();
            focusPauseSession = null;
            active = true;
            paused = false;
            typingSuppressText = false;
            pressed.Clear();
            typingRecoveryKeys.Clear();
            lastTypedKey = lastMissedKey = "";
            nativeTypingNumEnter = false;
            state = data;
            UpdateHeader();
            var root = new Grid { Margin = typing ? new Thickness(27, 16, 27, 6) : new Thickness(24, 12, 24, 6) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            if (typing && !coding)
                root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(.14, GridUnitType.Star) });
            var topRows = Stack();
            var bottomRows = Stack();
            Grid.SetRow(bottomRows, 2);
            root.Children.Add(topRows);
            root.Children.Add(bottomRows);
            if (coding)
            {
                var heading = TerminalHeading(shell ? "Практика Git" : "Практика кода");
                AutomationProperties.SetAutomationId(heading, "CodePracticeTitle");
                heading.FontSize = 34;
                if (!SystemParameters.HighContrast) heading.Foreground = shell ? CodePracticeTape.ProgressAccent(0, true) : WarmAccent;
                heading.Margin = new Thickness(0, 0, 0, 11);
                topRows.Children.Add(heading);
            }
            timerLabel = Label("00:00", 17, Ink, true);
            if (!typing) timerLabel.FontFamily = LiveArcadeStyle.Mono;
            AutomationProperties.SetAutomationId(timerLabel, "PracticeClock");
            var clockRow = Stack(true);
            clockRow.VerticalAlignment = VerticalAlignment.Center;
            timerWaitingHint = Label(WaitingForInputHint, 13, ReferenceMuted);
            timerWaitingHint.Margin = new Thickness(0, 0, 10, 0);
            timerWaitingHint.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetAutomationId(timerWaitingHint, "PracticeWaitingForInput");
            if (!typing) clockRow.Children.Add(timerWaitingHint);
            clockRow.Children.Add(timerLabel);
            typingCounter = Label("", 15, ReferenceText, true);
            typingCounter.Margin = new Thickness(10, 0, 0, 0);
            AutomationProperties.SetAutomationId(typingCounter, page == TypingPage ? "TypingCount" : "ShortcutCount");
            clockRow.Children.Add(typingCounter);
            root.MaxWidth = 1620;
            if (page == HotkeysPage) root.MaxWidth = 1140;
            var toolbar = new DockPanel { Margin = new Thickness(0, 0, 0, typing ? 13 : 10) };
            if (typing) toolbar.MinHeight = 34;
            var operations = Stack(true);
            operations.VerticalAlignment = VerticalAlignment.Center;
            if (typing && !coding)
            {
                operations.HorizontalAlignment = HorizontalAlignment.Center;
                operations.Margin = new Thickness(0, 7, 0, 0);
                AutomationProperties.SetAutomationId(operations, "TypingSessionActions");
            }
            else
            {
                DockPanel.SetDock(operations, Dock.Right);
                toolbar.Children.Add(operations);
            }
            pauseControl = typing ? TypingControl("Пауза", "Ⅱ", TogglePause, PracticeWhite) : PlumButton("Пауза", TogglePause);
            AutomationProperties.SetAutomationId(pauseControl, "PracticePause");
            stopControl = typing ? TypingControl("Завершить", "⚐", FinishAndReturn, LiveArcadeStyle.Rose) :
                PlumButton("Завершить", FinishSession);
            if (typing && !SystemParameters.HighContrast) stopControl.BorderBrush = LiveArcadeStyle.Rose;
            AutomationProperties.SetAutomationId(stopControl, "PracticeStop");
            operations.Children.Add(pauseControl);
            operations.Children.Add(stopControl);
            titleLabel = Label("", typing ? 18 : 20, Ink, true);
            titleLabel.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetAutomationId(titleLabel, page == TypingPage ? "TypingLayoutLabel" : "ShortcutInstruction");
            titleLabel.TextTrimming = TextTrimming.CharacterEllipsis;
            titleLabel.TextWrapping = TextWrapping.NoWrap;
            if (typing)
            {
                DockPanel.SetDock(clockRow, Dock.Right);
                toolbar.Children.Add(clockRow);
            }
            toolbar.Children.Add(titleLabel);
            topRows.Children.Add(toolbar);
            tape = null;
            codeTape = null;
            var tapeMargin = new Thickness(0, 3, 0, 6);
            if (coding)
            {
                var viewport = new CodePracticeTape { Height = 205, Margin = tapeMargin };
                codeTape = viewport;
                topRows.Children.Add(viewport);
                root.SizeChanged += delegate
                {
                    viewport.Height = Math.Max(205, Math.Min(328, root.ActualHeight * .42));
                };
            }
            else
            {
                tape = new FocusTape { Margin = tapeMargin, Accent = typing ? LiveArcadeStyle.Violet : PlumAccent,
                    TypingRibbon = typing, Keycaps = !typing };
                AutomationProperties.SetAutomationId(tape, typing ? "TypingTape" : "ShortcutTape");
                if (!typing)
                {
                    tape.KeycapFace = PlumAccent;
                    tape.ChordSurface = PlumPanel;
                }
                topRows.Children.Add(tape);
            }
            var details = new DockPanel { Margin = new Thickness(0, typing ? 6 : 5, typing ? 0 : 4, typing ? 8 : 5) };
            if (!typing)
            {
                DockPanel.SetDock(clockRow, Dock.Right);
                details.Children.Add(clockRow);
            }
            codeSplashControl = null;
            if (coding)
            {
                codeSplashControl = BuildCodeSplashControl();
                DockPanel.SetDock(codeSplashControl, Dock.Right);
                details.Children.Add(codeSplashControl);
            }
            typingLayoutCue = Label("", 15, ReferenceAccent, true);
            typingLayoutCue.TextWrapping = TextWrapping.NoWrap;
            typingLayoutCue.TextTrimming = TextTrimming.CharacterEllipsis;
            typingLayoutCue.Height = 22;
            AutomationProperties.SetAutomationId(typingLayoutCue, "TypingLayoutCue");
            lessonProgress = new ProgressBar { Height = typing ? 10 : 8, Minimum = 0, Maximum = 1,
                Background = coding ? (shell ? LivePalette.Paint("#28423D", "#CFE5DC") : LivePalette.Paint("#362B35", "#E6D8E6")) :
                    typing ? LivePalette.Paint("#332448", "#E0D6F2") : ReferenceField,
                Foreground = coding ? CodePracticeTape.ProgressAccent(0, shell) : typing ? PracticeWhite : ReferenceAccent,
                BorderThickness = new Thickness(0),
                Template = coding ? CodeProgressTemplate() : ReferenceProgressTemplate(), VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, typing ? 0 : 20, 0) };
            if (page == TypingPage) AutomationProperties.SetAutomationId(lessonProgress, "TypingSessionBar");
            details.Children.Add(lessonProgress);
            topRows.Children.Add(details);
            shortcutReviewStage = null;
            if (!typing && data.D("shortcutReview").Exists)
            {
                shortcutReviewStage = ReferenceLabel("", 14, PlumAccent, true);
                shortcutReviewStage.Margin = new Thickness(0, 3, 0, 5);
                AutomationProperties.SetAutomationId(shortcutReviewStage, "ShortcutReviewStage");
                topRows.Children.Add(shortcutReviewStage);
            }
            typingExamCriteria = null;
            if (data.B("examTimed"))
            {
                typingExamCriteria = ReferenceLabel("", 14, ReferenceText, true);
                typingExamCriteria.Margin = new Thickness(0, 3, 0, 5);
                AutomationProperties.SetAutomationId(typingExamCriteria, "TypingExamCriteria");
                topRows.Children.Add(typingExamCriteria);
            }
            if (page == TypingPage)
            {
                var cueRow = new Grid { Height = 27 };
                var layoutHint = new Grid { VerticalAlignment = VerticalAlignment.Center };
                layoutHint.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                layoutHint.ColumnDefinitions.Add(new ColumnDefinition());
                layoutHint.Children.Add(ReferenceIcon("keyboard-aid", 23, new Thickness(0, 0, 10, 0), PracticeWhite));
                Grid.SetColumn(typingLayoutCue, 1);
                layoutHint.Children.Add(typingLayoutCue);
                cueRow.Children.Add(layoutHint);
                topRows.Children.Add(cueRow);
            }
            feedback = Label("", 13, Dim);
            feedback.TextWrapping = TextWrapping.NoWrap;
            feedback.TextTrimming = TextTrimming.CharacterEllipsis;
            feedback.Margin = new Thickness(1, 7, 0, 0);
            feedback.Height = 21;
            if (coding) AutomationProperties.SetAutomationId(feedback, "CodePracticeHint");
            topRows.Children.Add(feedback);
            sceneLabel = Label("", 13, Ink);
            sceneLabel.FontFamily = Ui.Mono.FontFamily;
            sceneLabel.TextWrapping = TextWrapping.NoWrap;
            sceneLabel.TextTrimming = TextTrimming.CharacterEllipsis;
            sceneLabel.Height = 24;
            topRows.Children.Add(sceneLabel);
            keyboard = new LiveKeyboard { Width = typing ? 1000 : 950, IsHitTestVisible = false,
                PracticeBoard = typing, ShortcutBoard = !typing };
            AutomationProperties.SetAutomationId(keyboard, page == TypingPage ? "TypingKeyboard" : "ShortcutKeyboard");
            var typingAid = new Viewbox { Child = keyboard, Stretch = Stretch.Uniform, MaxHeight = 344,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch };
            sessionKeyboardAid = typingAid;
            if (!data.B("isExam"))
            {
                Grid.SetRow(typingAid, 1);
                root.Children.Add(typingAid);
            }
            var aids = Stack(true);
            aids.Margin = new Thickness(0, typing ? 4 : 10, 0, 0);
            aids.HorizontalAlignment = HorizontalAlignment.Center;
            keyboardControl = typing ? TypingControl("Клавиатура", "keyboard-aid", delegate { ToggleHint(true); }, PracticeWhite) :
                PlumButton("Клавиатура", delegate { ToggleHint(true); });
            handsControl = typing ? TypingControl("Руки", "hand", delegate { ToggleHint(false); }, PracticeWhite) :
                PlumButton("Руки", delegate { ToggleHint(false); });
            mistakeControl = typing ? TypingControl("Ошибки", "⚠", ToggleMistakeHint, PracticeWhite) :
                PlumButton("Ошибки", ToggleMistakeHint);
            string aidPrefix = typing ? "Typing" : "Shortcut";
            AutomationProperties.SetAutomationId(aids, aidPrefix + "AidActions");
            AutomationProperties.SetAutomationId(keyboardControl, aidPrefix + "ToggleKeyboard");
            AutomationProperties.SetAutomationId(handsControl, aidPrefix + "ToggleHands");
            AutomationProperties.SetAutomationId(mistakeControl, aidPrefix + "ToggleMistakes");
            foreach (var button in new[] { keyboardControl, handsControl, mistakeControl })
                aids.Children.Add(button);
            if (typing && !data.B("isExam") && !data.B("trueType")) aids.Children.Add(BuildTypingErrorPauseControl());
            if (!data.B("isExam")) bottomRows.Children.Add(aids);
            typingPaintControl = BuildTypingPaintControl(shortcut: !typing);
            if (data.B("isExam")) operations.Children.Insert(0, typingPaintControl);
            else aids.Children.Add(typingPaintControl);
            if (typing && !coding) bottomRows.Children.Add(operations);
            keyHints = Label("", 12, Dim);
            keyHints.TextAlignment = TextAlignment.Center;
            keyHints.Margin = new Thickness(0, 4, 0, 0);
            bottomRows.Children.Add(keyHints);
            practiceBody = root;
            practiceSurface = new Grid { Background = Brushes.Transparent };
            var frame = new Grid { MaxWidth = 1670, Margin = new Thickness(10, 4, 10, 4) };
            practicePulse = new LiveArcadePulse { BackdropField = true };
            frame.Children.Add(practicePulse);
            frame.Children.Add(root);
            practiceAlarm = null;
            if (typing && data.B("trueType"))
            {
                practiceAlarm = new LiveArcadePulse { TrueType = true, AlarmOnly = true };
                AutomationProperties.SetAutomationId(practiceAlarm, "TypingErrorAlarm");
                AutomationProperties.SetName(practiceAlarm, "Плавная подсветка ошибки True Type");
                frame.Children.Add(practiceAlarm);
                frame.LayoutUpdated += delegate { ProtectTypingRibbon(); };
            }
            practiceSurface.Children.Add(frame);
            CreateWorkoutPaint(practiceSurface, root, keyboard, topRows, operations, aids, keyHints);
            center.Content = practiceSurface;
            root.Focusable = true;
            root.Focus();
            RenderState(data);
            if (active) timer.Start();
            if (typing && active && !IsActive) PauseOnDeactivation();
        }

        private static readonly Brush PracticeWhite = SystemParameters.HighContrast ? SystemColors.WindowTextBrush :
            LivePalette.Paint("#F1E8FF", "#5843A7");

        private static Button TypingControl(string caption, string glyph, Action action, Brush border)
        {
            var button = ReferenceButton(action, 5, true);
            button.BorderBrush = border;
            button.BorderThickness = new Thickness(1.5);
            button.Background = SystemParameters.HighContrast ? SystemColors.WindowBrush : LivePalette.Paint("#0A0810", "#FFFFFF");
            button.Foreground = Ink;
            button.MinHeight = 34;
            button.Padding = new Thickness(10, 3, 10, 3);
            button.Margin = new Thickness(0, 0, 9, 0);
            SetTypingControlCaption(button, caption, glyph);
            return button;
        }

        private static void SetTypingControlCaption(Button button, string caption, string glyph)
        {
            var row = Stack(true);
            if (glyph == "keyboard-aid")
                row.Children.Add(ReferenceIcon(glyph, 18, new Thickness(0, 0, 6, 0), button.BorderBrush));
            else if (glyph == "hand" || glyph == "dumbbell")
                row.Children.Add(new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse(glyph == "hand"
                        ? "M 4,16 L 1,11 L 2,9 L 5,11 L 5,3 Q 6,1 7,3 L 7,7 L 8,1 Q 9,0 10,1 L 10,7 L 11,2 Q 12,1 13,2 L 13,8 L 14,4 Q 15,3 16,4 L 16,11 Q 15,15 13,16 Z"
                        : "M 3,2 H 6 V 12 H 3 Z M 13,2 H 16 V 12 H 13 Z M 6,7 H 13 M 1,5 V 9 M 18,5 V 9"),
                    Stroke = button.BorderBrush,
                    StrokeThickness = 1.4,
                    Width = 17,
                    Height = 17,
                    Stretch = Stretch.Uniform,
                    Margin = new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
            else if (!string.IsNullOrEmpty(glyph))
            {
                var symbol = Label(glyph, 17, button.BorderBrush, true);
                symbol.FontFamily = new FontFamily("Segoe UI Symbol");
                symbol.Margin = new Thickness(0, 0, 6, 0);
                symbol.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(symbol);
            }
            var title = Label(caption, 13, Ink, true);
            title.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(title);
            button.Content = row;
            AutomationProperties.SetName(button, caption);
        }

        private void Tick()
        {
            ResolveFocusPause(false);
            if (!active || paused) return;
            if (labActive)
            {
                var snapshot = Request("lab-state");
                if (snapshot.Exists) RenderLab(snapshot);
                return;
            }
            if (page == TypingPage)
                typingSession.Poll(CurrentLayout());
            else
            {
                var reply = Request("shortcut-state");
                if (reply.Exists) state = reply;
                RenderClock();
            }
        }

        private void RenderClock()
        {
            bool countdown = state.B("examTimed");
            int seconds = Math.Max(0, state.I(countdown ? "examRemainingSeconds" : "seconds"));
            timerLabel.Text = (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
            bool waiting = state.B("waitingForInput") && !paused;
            timerWaitingHint.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
            timerLabel.ToolTip = waiting ? WaitingForInputHint : countdown ? "До конца экзамена" : "Активное время";
            AutomationProperties.SetHelpText(timerLabel, (string)timerLabel.ToolTip);
        }

        private bool LayoutStep
        {
            get
            {
                string kind = state.D("skill").S("action");
                return kind == "layout" || kind == "layout-back";
            }
        }

        private void RenderState(Data incoming, bool submittedCodeLine = false, string inputKey = "")
        {
            bool command = page == HotkeysPage || state.S("expectedKind") == "command";
            string previousKey = state.S("key");
            if (page == TypingPage)
            {
                if (incoming.B("correct", true) || paused || incoming.D("errorPause").Exists) lastMissedKey = "";
                else if (incoming.I("errors") > state.I("errors")) lastMissedKey = inputKey.Length == 0 ? lastTypedKey : inputKey;
            }
            state = incoming;
            ApplyStudioTheme();
            if (!paused && page == HotkeysPage && state.B("needsSystem") && state.S("inputMode") == "waiting")
            {
                // System chords must be handled before the desktop consumes them.
                bool captured = AcquireSystemTypingCapture();
                if (!captured && IsPracticeExam)
                {
                    PauseSession();
                    SetNotice("Для экзамена разрешите захват системных клавиш и продолжите занятие.");
                    return;
                }
                string mode = captured ? "exact" : "substitute";
                var reply = Request("shortcut-input-mode", "mode", mode, "stepToken", state.I("stepToken"));
                if (reply.Exists) state = reply;
                pressed.Clear();
            }
            if (page == HotkeysPage && !state.B("needsSystem") && systemTypingCapture != null)
                StopSystemTypingCapture();
            if (state.B("finished"))
            {
                if (page == TypingPage && (state.B("isExam") ? state.B("examPassed") :
                    state.I("progressTotal") > 0 && state.I("progressDone") >= state.I("progressTotal") ||
                    state.I("timeLimit") > 0 && state.I("seconds") >= state.I("timeLimit")))
                    CompleteTypingEffectAudio();
                EndPracticeSession(true);
                return;
            }
            UpdateTypingRecovery();
            bool hotkeys = page == HotkeysPage;
            bool finite = hotkeys || state.B("progressVisible");
            int done = state.I(hotkeys ? "solved" : "progressDone");
            int total = state.I(hotkeys ? "limit" : "progressTotal");
            int timeLimit = state.I("timeLimit");
            double fraction = finite ? (double)done / Math.Max(1, total) :
                timeLimit > 0 ? (double)state.I("seconds") / timeLimit : (done % 40) / 40.0;
            int mistakes = hotkeys ? state.D("score").I("count") - state.D("score").I("correct") : state.I("errors");
            bool trueType = !hotkeys && state.B("trueType");
            bool coding = codeTape != null;
            var codeAccent = coding ? CodePracticeTape.ProgressAccent(fraction, state.D("code").S("syntax") == "shell") : null;
            var accent = hotkeys ? PlumAccent : coding ? codeAccent : LiveArcadeStyle.TypingAccent(fraction);
            if (!hotkeys && tape != null) tape.Accent = accent;
            practicePulse.TrueType = trueType;
            practicePulse.TypingPalette = !hotkeys;
            UpdateTypingEffectAudio(done, mistakes, paused);
            bool suppressEffects = paused || !TypingVisualEffectsEnabled;
            bool hit = practicePulse.Refresh(done, mistakes, fraction, command, hotkeys || coding || suppressEffects);
            if (practiceAlarm != null)
            {
                ProtectTypingRibbon();
                practiceAlarm.Refresh(done, mistakes, fraction, false, suppressEffects, state.S("trueTypeInput").Length > 0);
            }
            wallpaper.SetMotion(!paused && TypingSceneMotionEnabled && durationPicker == null && !InTypingRecovery);
            if (hit && page == TypingPage) keyboard.Spark(previousKey, accent);
            else if (suppressEffects) keyboard.Spark(null);
            typingLayoutCue.Visibility = page == TypingPage ? Visibility.Visible : Visibility.Collapsed;
            if (page == HotkeysPage) PaintLive();
            else PaintTyping();
            if (coding) PaintCodePractice(submittedCodeLine, codeAccent);
            RenderClock();
            keyboardControl.ToolTip = "Клавиатура · " + DisplayLabGesture(HintKey());
            handsControl.ToolTip = "Руки · " + DisplayLabGesture(HandKey());
            mistakeControl.ToolTip = hotkeys ? "Подсвечивать ошибочную клавишу в сочетаниях из двух клавиш" :
                "Подсвечивать ошибочную клавишу красным";
            bool keys = library.B("showKeys", true), keyAids = page != TypingPage || keys;
            keyboardControl.Opacity = keys ? 1 : .55;
            handsControl.IsEnabled = mistakeControl.IsEnabled = keyAids;
            handsControl.Opacity = keyAids && library.B("showHands", true) ? 1 : .55;
            mistakeControl.Opacity = keyAids && library.B("showMistakeKey", true) ? 1 : .55;
            AutomationProperties.SetItemStatus(mistakeControl,
                keyAids && library.B("showMistakeKey", true) ? "Включено" : "Выключено");
            string pauseCaption = paused ? "Продолжить" : "Пауза";
            if (hotkeys) pauseControl.Content = pauseCaption;
            else if (AutomationProperties.GetName(pauseControl) != pauseCaption)
                SetTypingControlCaption(pauseControl, pauseCaption, paused ? "▷" : "Ⅱ");
            pauseControl.ToolTip = (paused ? "Продолжить" : "Пауза") + " · " + DisplayLabGesture(PauseKey());
            stopControl.ToolTip = hotkeys ? "Завершить · " + DisplayLabGesture(EndKey()) :
                "Завершить и вернуться. Посмотреть результат · " + DisplayLabGesture(EndKey());
            if (IsPracticeExam) stopControl.ToolTip = "Завершить экзамен";
            keyboardControl.Visibility = handsControl.Visibility = mistakeControl.Visibility =
                IsPracticeExam ? Visibility.Collapsed : Visibility.Visible;
            AutomationProperties.SetName(keyboardControl, (string)keyboardControl.ToolTip);
            AutomationProperties.SetName(handsControl, (string)handsControl.ToolTip);
            feedback.Visibility = feedback.Text.Length > 0 ? Visibility.Visible :
                (coding || hotkeys) && !IsPracticeExam ? Visibility.Hidden : Visibility.Collapsed;
            keyHints.Visibility = keyHints.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (sessionKeyboardAid != null)
                sessionKeyboardAid.Visibility = !IsPracticeExam && (keys || keyAids && library.B("showHands"))
                    ? Visibility.Visible : Visibility.Collapsed;
            if (page == HotkeysPage)
            {
                typingCounter.Text = state.I("solved") + "/" + state.I("limit");
                lessonProgress.Value = (double)state.I("solved") / Math.Max(1, state.I("limit"));
            }
            else
            {
                lessonProgress.Visibility = finite || timeLimit > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (lessonProgress.Visibility == Visibility.Visible) lessonProgress.Value = fraction;
                typingCounter.Text = finite ? state.I("progressDone") + "/" + state.I("progressTotal") :
                    "Набрано: " + state.I("progressDone");
                int cycle = state.I("cycle", 1);
                var lengths = state.Items("cycleLengths").Select(value => value.Integer()).ToArray();
                string scope = finite && cycle > 0 && cycle <= lengths.Length ? "Цикл " + cycle + " из " +
                    lengths.Length + ". " + lengths[cycle - 1] + " действий в цикле." : "Принятые действия без конечной цели.";
                if (state.B("isExam")) scope = "Набрано " + state.I("progressDone") + " из " + state.I("progressTotal") + " знаков.";
                if (!state.B("isExam"))
                {
                    var current = state.Items("keyTimings").FirstOrDefault(item => item.S("key") == state.S("expected"));
                    if (current != null) scope += " Текущая клавиша: " + TypingTimingText(current) + ".";
                }
                typingCounter.ToolTip = scope;
                AutomationProperties.SetHelpText(typingCounter, scope);
            }
            RefreshTypingPaint();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(RefreshTypingPaint));
            lessonProgress.Foreground = state.B("isReview") && tape != null ? tape.CursorFill : accent;
        }

        private void PaintTyping()
        {
            string category = state.S("mode").StartsWith("lesson:", StringComparison.Ordinal) ? "Уроки" : TypingPage;
            titleLabel.Text = category + "  ›  " +
                (state.S("wantedLayout") == "RU" ? "Русская" : "Английская") + " раскладка  ›  " + state.S("title", TypingPage);
            bool reading = state.S("mode").StartsWith("lesson:reading-", StringComparison.Ordinal);
            if (reading) titleLabel.Text = state.S("source", state.S("title"));
            if (state.B("isReview") && state.S("source").Length > 0) titleLabel.Text += "  ·  " + state.S("source");
            bool bilingual = state.B("bilingual") || state.S("mode") == "Bilingual";
            bool exam = state.B("isExam");
            if (bilingual || exam) titleLabel.Text = state.S("title");
            if (state.B("isReview"))
            {
                int stage = Math.Max(1, state.I("reviewStage"));
                int total = Math.Max(stage, state.I("reviewTotalStages", 3));
                titleLabel.Text = "Разбор ошибок " + stage + "/" + total + "  ›  " + state.S("source", state.S("title"));
            }
            if (state.B("trueType")) titleLabel.Text += "  ·  True Type";
            titleLabel.ToolTip = titleLabel.Text;
            string wanted = state.S("wantedLayout");
            bool switchNeeded = wanted.Length > 0 && wanted != KnownNativeLessonLayout(KeyboardLayout(0));
            typingLayoutCue.Foreground = PracticeWhite;
            typingLayoutCue.Text = wanted.Length == 0 ? "" :
                switchNeeded ? "Переключите раскладку: " + wanted : "Печатайте в раскладке " + wanted;
            bool correctionRequired = state.B("trueTypeBlocked");
            if (correctionRequired) typingLayoutCue.Text = "Backspace · вернитесь к ошибке";
            bool command = state.S("expectedKind") == "command";
            var targets = state.Items("expectedTargets").ToList();
            if (tape != null)
            {
                var before = state.S("before");
                var after = state.S("after");
                int count = correctionRequired ? 0 : Math.Min(after.Length, command ? state.S("expectedDisplay").Length : 1);
                tape.PhysicalTargets = command ? targets.Select(item => item.S("key")).ToArray() : null;
                tape.OpeningCorrection = state.B("waitingForInput") && state.S("trueTypeInput").Length > 0;
                tape.Update(TapeText(Tail(before, 90)), correctionRequired ? "⌫" : TapeText(after.Substring(0, count)),
                    TapeText(after.Substring(count, Math.Min(after.Length - count, 90))), !state.B("trueType") && !state.B("correct", true), command,
                    TapeText(state.S("trueTypeInput")), TapeText(state.S("trueTypeTarget")));
                AutomationProperties.SetAcceleratorKey(tape, command ?
                    string.Join("+", targets.Select(item => item.S("key"))) : "");
            }
            feedback.Foreground = Dim;
            if (exam)
            {
                if (typingExamCriteria != null)
                {
                    typingExamCriteria.Text = "Ошибок осталось " + state.I("examErrorsRemaining") + " из " + state.I("errorLimit") +
                        "  ·  Темп от " + state.I("minimumCpm") + " зн/мин";
                    feedback.Text = keyHints.Text = "";
                    feedback.Visibility = Visibility.Collapsed;
                    sceneLabel.Visibility = Visibility.Collapsed;
                    return;
                }
                string hint = state.B("examHint") ? string.Join(" + ", state.Items("expectedKeys").Select(item => item.Value())) : "";
                if (hint.Length == 0 && state.B("examHint"))
                    hint = string.Join(" + ", new[] { state.S("modifier"), state.S("key") }.Where(key => key.Length > 0));
                feedback.Text = string.Join("  ·  ", new[] { state.S("examAction"), DisplayLabGesture(hint),
                    PracticeExamProgress(state) }.Where(part => part.Length > 0));
                sceneLabel.Visibility = Visibility.Collapsed;
                keyHints.Text = state.I("requiredAccuracy") > 0 ? "Для зачёта нужна точность " + state.I("requiredAccuracy") + "%" : "";
                return;
            }
            bool showKeys = library.B("showKeys", true), showHands = showKeys && library.B("showHands", true);
            feedback.Text = command ? state.S("expectedNote") : showKeys && !showHands ? state.S("handHint") : "";
            sceneLabel.Visibility = Visibility.Collapsed;
            keyHints.Text = "";
            feedback.ToolTip = feedback.Text;
            if (targets.Count == 0)
            {
                if (state.S("key").Length > 0) targets.Add(Target(state.S("key"), state.I("finger", -1)));
                string modifier = state.S("modifier");
                if (modifier.Length > 0) targets.Add(Target(modifier, modifier == "LShift" ? 0 : 7));
            }
            keyboard.Update(library.Items("keyboard"), state.S("wantedLayout", CurrentLayout()), targets,
                state.Items("held").Select(item => item.Value()), showKeys && library.B("showMistakeKey", true) ? lastMissedKey : "",
                showKeys, showHands, state.B("typedActions"),
                library.S("keyboardProfile", "matebook-d16"), library.S("fnMode", "hotkeys"), library.B("monochromeKeyboard"));
        }

        private void PaintLive()
        {
            var skill = state.D("skill");
            titleLabel.Text = skill.S("title", HotkeysPage);
            if (shortcutReviewStage != null) shortcutReviewStage.Text = ShortcutReviewPosition(state.D("shortcutReview"));
            string presetTitle = state.S("presetTitle");
            titleLabel.ToolTip = HotkeysPage + "  ›  " + (presetTitle.Length > 0 ? presetTitle : skill.S("group"));
            if (practiceBody != null) practiceBody.VerticalAlignment = library.B("showKeys") || library.B("showHands") ?
                VerticalAlignment.Stretch : VerticalAlignment.Center;
            string original = state.S("targetKeys"), effective = state.S("inputKeys", original);
            bool substitute = state.S("inputMode") == "substitute";
            bool exam = state.B("examMode"), revealed = state.B("examHint");
            var targets = state.D("guide").Items("steps").Skip(exam ? 0 : state.I("step")).FirstOrDefault();
            string shown = targets != null && effective.Length > 0 && state.I("tier") != 2 ?
                string.Join("+", targets.Items().Select(item => item.S("key"))) : effective;
            string target = DisplayLabGesture(shown);
            string upcoming = "";
            if (exam)
            {
                target = !revealed ? "Нажмите по памяти" : skill.S("action") == "reboot" ? state.S("examHintText") + " → Enter" : target;
            }
            else if (LayoutStep)
            {
                effective = state.S("activity") == "layout-after" ? original : "A";
                target = DisplayLabGesture(effective);
                upcoming = state.S("activity") == "layout-after" ? " → A" : " → " + DisplayLabGesture(original) + " → A";
            }
            else if (skill.S("action") == "reboot") target = "reboot";
            else if (skill.S("character").Length > 0) target = skill.S("character");
            else if (target.Length == 0) target = "Подготовка";
            else
            {
                string[] steps = skill.S("keys").Split(new[] { " → " }, StringSplitOptions.RemoveEmptyEntries);
                if (state.I("step") + 1 < steps.Length) upcoming = " → " + DisplayLabGesture(steps[state.I("step") + 1]);
            }
            tape.PlainShortcut = (exam && !revealed) || target == "Подготовка";
            tape.PhysicalTargets = exam && !revealed ? null : shown.Split('+');
            tape.Update("", target, upcoming, state.S("feedback") == "error");
            feedback.Foreground = state.S("feedback") == "error" ? Error : Dim;
            feedback.Text = exam ? PracticeExamProgress(state) : state.S("status", "").Length > 0 ? state.S("status") : skill.S("note");
            if (!paused && state.Items("held").Any())
                feedback.Text += (feedback.Text.Length > 0 ? "   ·   " : "") + "Нажато " +
                    string.Join(" + ", state.Items("held").Select(item => ShortcutKeycap.Key(item.Value(), null).Label));
            string scene = SceneText(state.D("verifiedScene").Exists && state.S("status").Length > 0 ?
                state.D("verifiedScene") : state.D("scene"));
            if (substitute)
                scene = "Учебная замена: " + DisplayLabGesture(original) + " → " + DisplayLabGesture(effective) + (scene.Length == 0 ? "" : "   ·   " + scene);
            sceneLabel.Text = scene;
            // These fixed-height status lines may change with every accepted or held key.
            // Keep their space in a guided lesson so the keyboard beneath stays in place.
            sceneLabel.Visibility = scene.Length > 0 ? Visibility.Visible : exam ? Visibility.Collapsed : Visibility.Hidden;

            var keys = LayoutStep && state.S("activity") != "layout-after" ? new[] { Target("A", 0) } :
                targets == null ? new Data[0] : targets.Items().ToArray();
            if (state.I("tier") == 2 && !LayoutStep && !substitute) keys = new Data[0];
            IEnumerable<string> heldKeys = LayoutStep || skill.S("action") == "reboot" ?
                pressed.AsEnumerable() : state.Items("held").Select(item => item.Value());
            keyboard.Update(library.Items("keyboard"), "EN", keys, paused ? Enumerable.Empty<string>() : heldKeys,
                !paused && !exam && library.B("showMistakeKey", true) ? state.S("highlightMistakeKey") : "",
                library.B("showKeys", true), library.B("showHands", true), true,
                library.S("keyboardProfile", "matebook-d16"), library.S("fnMode", "hotkeys"), true);
            keyHints.Text = LayoutStep ? "Проверка по символу с физической клавиши A" : "";
        }

        private static Data Target(string key, int finger)
        { return new Data(new Dictionary<string, object> { { "key", key }, { "finger", finger } }); }

        private static string SceneText(Data scene)
        {
            string action = scene.S("action");
            switch (action)
            {
                case "screenshot":
                case "screenshot-copy":
                    return scene.B("captured") ? (scene.S("clipboard").Length > 0 ? "Снимок в учебном буфере" : "Учебный снимок готов")
                        : "Учебный снимок ещё не сделан";
                case "window-close": return scene.B("window") ? "Учебное окно открыто" : "Учебное окно закрыто";
                case "window-full": return scene.B("fullscreen") ? "Учебное окно во весь экран" : "Учебное окно в обычном режиме";
                case "window-max": return scene.B("maximized") ? "Учебное окно развёрнуто" : "Учебное окно в обычном режиме";
                case "reboot": return "$ " + scene.S("entry") + (scene.B("rebooted") ? "   ·   учебная команда принята" : "");
                case "terminal-open": return scene.B("terminal") ? "Учебный терминал открыт" : "Учебный терминал закрыт";
                case "copy":
                case "paste":
                case "transfer":
                case "cut":
                    return "Терминал: " + scene.S("body") + (scene.S("clipboard").Length > 0 ? "   ·   Учебный буфер: " + scene.S("clipboard") : "");
                default:
                    var tabs = scene.Items("tabs").Select(item => item.Value()).ToArray();
                    var selected = scene.I("active");
                    return tabs.Length == 0 ? "" : string.Join("  /  ", tabs.Select((tab, index) => selected == index ? "[" + tab + "]" : tab));
            }
        }

        private void ToggleHint(bool keys)
        {
            if (IsPracticeExam || !keys && page == TypingPage && !library.B("showKeys", true)) return;
            var reply = Request("settings", keys ? "keys" : "hands", !library.B(keys ? "showKeys" : "showHands", true));
            if (reply.Exists)
            {
                library = reply;
                if (practiceBody != null && !paused) practiceBody.Focus();
                RenderState(state);
            }
        }

        private void ToggleMistakeHint()
        {
            if (IsPracticeExam || page == TypingPage && !library.B("showKeys", true)) return;
            var reply = Request("settings", "mistakeKeys", !library.B("showMistakeKey", true));
            if (reply.Exists)
            {
                library = reply;
                if (practiceBody != null && !paused) practiceBody.Focus();
                RenderState(state);
            }
        }

        private string EndKey()
        {
            return page == HotkeysPage && (state.S("inputKeys").Split('+').Contains("F10") || HandKey() == "F10") ||
                page == TypingPage && TypingWantsPhysical("F10") ? "F12" : "F10";
        }

        private string HintKey()
        { return page == HotkeysPage && state.S("inputKeys").Split('+').Contains("F4") ? "F9" : "F4"; }

        private string HandKey()
        { return page == HotkeysPage && state.S("inputKeys").Split('+').Contains("F7") ? "F10" : "F7"; }

        private string PauseKey()
        {
            return page == HotkeysPage && state.S("exitKey") == "F12" || page == TypingPage && TypingWantsPhysical("Esc")
                ? PracticePauseAlternate() : "Esc";
        }

        private string PracticePauseAlternate()
        {
            return page == HotkeysPage && state.S("inputKeys").Split('+').Contains("F8") ||
                page == TypingPage && TypingWantsPhysical("F8") ? "F6" : "F8";
        }

        private void TogglePause()
        {
            if (!active || page == TypingPage && (typingSession.Starting || typingSession.Ending)) return;
            if (!paused) { PauseSession(); return; }
            if (page == TypingPage && typingSession.HasPending("typing-resume")) return;
            bool system = page == TypingPage && state.B("requiresSystemCapture");
            if ((system || page == HotkeysPage && state.B("needsSystem") && state.S("inputMode") == "exact") && !AcquireSystemTypingCapture()) return;
            pressed.Clear();
            if (page == TypingPage)
            {
                typingSession.Snapshot("typing-resume", new object[] { "layout", CurrentLayout(), "systemCapture", system },
                    ResumeTypingView, delegate
                    {
                        if (systemTypingCapture != null) systemTypingCapture.Suspend(suppressRepeats: true);
                        if (active) ShowPracticePause();
                    });
                return;
            }
            var next = Request("shortcut-resume");
            if (next.Exists) ResumePracticeView(next);
            else if (systemTypingCapture != null) systemTypingCapture.Suspend(suppressRepeats: true);
        }

        private void ResumePracticeView(Data next)
        {
            paused = false;
            DismissPracticePause();
            RenderState(next);
            if (active && page == TypingPage && !InTypingRecovery && practiceBody != null) practiceBody.Focus();
        }

        private void ResumeTypingView(Data next)
        {
            if (IsActive) { ResumePracticeView(next); return; }
            // The input picker or another window may have taken focus again
            // between queuing the resume and receiving the engine's reply.
            state = next;
            paused = false;
            PauseSession();
        }

        private void PauseSession()
        {
            if (!active || (paused && focusPauseSession == null)) return;
            focusPauseSession = null;
            paused = true;
            if (systemTypingCapture != null) systemTypingCapture.Suspend(suppressRepeats: true);
            pressed.Clear();
            if (page == TypingPage)
            {
                RenderState(state);
                if (!active) return;
                ShowPracticePause();
                typingSession.Snapshot("typing-pause", new object[] { "layout", CurrentLayout() }, snapshot => RenderState(snapshot));
                return;
            }
            var next = Request("shortcut-pause");
            if (next.Exists) state = next;
            RenderState(state);
            if (active) ShowPracticePause();
        }

        private void FinishSession() { EndPracticeSession(true); }

        private void FinishAndReturn() { EndPracticeSession(true, returnToOrigin: page == TypingPage); }

        private void ReturnToPracticeCatalog()
        {
            double offset = practiceOriginScroll;
            string buttonId = practiceOriginButton;
            ShowPage(practiceCatalog);
            var view = center.Content as ScrollViewer;
            if (view == null) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                if (!ReferenceEquals(center.Content, view)) return;
                view.ScrollToVerticalOffset(offset);
                if (buttonId == null) return;
                view.UpdateLayout();
                var button = FindPracticeButton(view, buttonId);
                if (button != null) button.Focus();
            }));
        }

        private static Button FindPracticeButton(DependencyObject root, string id)
        {
            var button = root as Button;
            if (button != null && AutomationProperties.GetAutomationId(button) == id) return button;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var found = FindPracticeButton(VisualTreeHelper.GetChild(root, i), id);
                if (found != null) return found;
            }
            return null;
        }

        private void EndPracticeSession(bool showResult, bool returnToOrigin = false)
        {
            if (labActive) { FinishLab(); return; }
            if (!active || page == TypingPage && (typingSession.Starting || typingSession.Ending)) return;
            var backdrop = center.Content as FrameworkElement;
            ClearPracticeView();
            if (page == TypingPage)
                typingSession.Finish(CurrentLayout(), showResult, reply =>
                    CompletePracticeResult(reply == null ? Data.Empty : reply.Value, backdrop, showResult, returnToOrigin));
            else CompletePracticeResult(Request("shortcut-result"), backdrop, showResult, returnToOrigin);
        }

        private void ClearPracticeView()
        {
            focusPauseSession = null;
            StopSystemTypingCapture();
            active = false;
            paused = false;
            DismissPracticePause();
            DismissTypingRecovery();
            typingExamCriteria = null;
            shortcutReviewStage = null;
            DismissDurationPicker();
            practicePulse = practiceAlarm = null;
            codeTape = null;
            codeSplashControl = null;
            ResetWorkoutPaint();
            if (practiceBody != null) practiceBody.IsEnabled = false;
            practiceBody = null;
            practiceSurface = null;
            pressed.Clear();
            timer.Stop();
            UpdateHeader();
        }

        private void CompletePracticeResult(Data results, FrameworkElement backdrop, bool showResult, bool returnToOrigin)
        {
            string message = notice.Text;
            typingSession.Reset();
            center.Content = null;
            if (showResult && results.Exists && !returnToOrigin)
            {
                center.Content = BuildResult(results, backdrop);
            }
            else ReturnToPracticeCatalog();
            if (message.Length != 0) SetNotice(message);
        }

        private Grid BuildResult(Data result, FrameworkElement backdrop)
        {
            bool live = page == HotkeysPage;
            var score = result.D(live ? "score" : "state");
            int seconds = live ? result.I("seconds") : score.I("seconds");
            int count = live ? result.I("solved") : score.I("count");
            double speed = live ? count * 60.0 / Math.Max(1, seconds) : score.N("cpm");
            var series = result.Items("series").ToArray();
            double?[] tempo;
            double[] errors;
            if (live)
            {
                tempo = series.Select(point => point.Exists && point.Number() > 0
                    ? (double?)(60000.0 / point.Number()) : null).ToArray();
                errors = series.Select(point => point.Exists ? 0.0 : 1.0).ToArray();
            }
            else
            {
                tempo = series.Select(point => (double?)point.N("speed")).ToArray();
                int previous = 0;
                errors = series.Select(point =>
                {
                    int current = point.I("errors");
                    int difference = Math.Max(0, current - previous);
                    previous = current;
                    return (double)difference;
                }).ToArray();
            }
            return BuildPracticeResult(backdrop, score, seconds, count, speed, tempo, errors, live, result.S("presetTitle"),
                live ? result : score);
        }

        private void RepeatStudioPractice()
        {
            if (page == HotkeysPage)
            {
                if (state.D("shortcutReview").Exists)
                {
                    StartShortcutReview();
                    return;
                }
                if (lastShortcutPreset.Length > 0)
                {
                    StartShortcutPreset(lastShortcutPreset, lastShortcutPresetLength);
                    return;
                }
                var items = library.Items("skills").Select(entry => entry.D("skill")).Where(item => lastShortcutIds.Contains(item.S("id")));
                StartShortcutSeries(items, lastShortcutLevel, lastShortcutAdaptive, lastShortcutStudied, lastShortcutLimit);
            }
            else StartTypingAttempt(selectedTyping, selectedTypingLevel, selectedCycleChoice,
                new[] { 0, 60, 180, 300, 600 }[selectedTime], lastTypingExam, trueType: lastTrueType);
        }

        private static string ShortcutReviewPosition(Data review)
        {
            return "Этап " + review.I("stage") + " из " + review.I("stages") + "  ·  " + review.I("stageSolved") + "/" + review.I("stageLimit");
        }

        private Grid BuildPracticeResult(FrameworkElement backdrop, Data score, int seconds, int count,
            double speed, double?[] tempo, double[] errors, bool shortcuts, string presetTitle, Data examState)
        {
            var root = new Grid { Background = Brushes.Transparent };
            if (backdrop != null && LivePalette.IsLight)
            {
                backdrop.IsHitTestVisible = false;
                backdrop.IsEnabled = false;
                root.Children.Add(backdrop);
                root.Children.Add(new Border { Background = LivePalette.Paint("#D008050C", "#C8D3E2DE") });
            }
            bool countsActions = shortcuts || score.B("hasCommands");
            string countTitle = shortcuts ? "Выполнено" : countsActions ? "Действия" : "Знаки";
            int misses = shortcuts ? Math.Max(0, score.I("count") - score.I("correct")) : score.I("errors");
            string prefix = shortcuts ? "Shortcut" : "Typing";
            var card = Stack();
            bool exam = examState.B("examMode") || examState.B("isExam");
            var heading = ReferenceLabel(exam ? ExamVerdict(examState.B("finished"), examState.B("examPassed")) : "Результат", 29, ReferenceText, true);
            AutomationProperties.SetAutomationId(heading, "PracticeResult");
            AutomationProperties.SetHelpText(heading, countTitle + " " + count + ". Ошибки " + misses + ".");
            card.Children.Add(heading);
            string name = shortcuts ? (presetTitle.Length > 0 ? presetTitle : "Сочетания") : score.S("title", TypingPage);
            if (shortcuts && examState.D("shortcutReview").Exists)
                name = "Работа над ошибками  ·  " + ShortcutReviewPosition(examState.D("shortcutReview"));
            if (!shortcuts && score.B("isReview"))
            {
                int stage = Math.Max(1, score.I("reviewStage"));
                int total = Math.Max(stage, score.I("reviewTotalStages", 3));
                name = "Этап " + stage + "/" + total + "  ·  " + name;
            }
            if (exam)
            {
                if (examState.B("examTimed"))
                {
                    string failure = examState.S("examFailureReason");
                    if (failure == "time") name += "  ·  Время истекло";
                    if (failure == "errors") name += "  ·  Превышен лимит ошибок";
                }
                else
                {
                    name += "  ·  Подсказки: " + examState.I("examHintsUsed") + "/3";
                    if (examState.I("examHintsUsed") == 3) name += "  ·  Лимит подсказок исчерпан";
                }
            }
            var subtitle = ReferenceLabel(name, 15, ReferenceMuted, false);
            subtitle.Margin = new Thickness(0, 3, 0, 14);
            card.Children.Add(subtitle);
            int threshold = score.I("requiredAccuracy");
            if (exam && (threshold > 0 || examState.B("examTimed")))
            {
                double shortfall = Math.Max(0, threshold - score.N("accuracy"));
                string comparison = examState.B("examTimed") ? "Темп от " + examState.I("minimumCpm") +
                    " зн/мин  ·  Ошибок " + misses + " из " + examState.I("errorLimit") :
                    "Точность " + score.S("accuracyLabel") + "  ·  Порог " + threshold + "%";
                if (examState.B("finished") && shortfall > 0)
                    comparison += "  ·  Не хватило " + shortfall.ToString("0.##", CultureInfo.CurrentCulture) + " п. п.";
                var text = ReferenceLabel(comparison, 17,
                    SystemParameters.HighContrast ? SystemColors.WindowTextBrush : WarmAccent, true);
                AutomationProperties.SetAutomationId(text, "PracticeResultThreshold");
                var thresholdCard = ArcadeCardPanel(text, new Thickness(12, 9, 12, 9), 8, WarmPanel, WarmEdge);
                thresholdCard.Margin = new Thickness(0, 0, 0, 14);
                card.Children.Add(thresholdCard);
            }
            if (!shortcuts && score.B("isReview"))
            {
                var penalty = ReferenceLabel("После ошибки обязательная пауза не менее 2 с", 12, ReferenceMuted, false);
                penalty.Margin = new Thickness(0, -6, 0, 12);
                card.Children.Add(penalty);
            }
            var metrics = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, -9, 14) };
            metrics.Children.Add(ReferenceResultMetric("time", "Время", (seconds / 60).ToString("00") + ":" +
                (seconds % 60).ToString("00"), ""));
            metrics.Children.Add(ReferenceResultMetric("count", countTitle, count.ToString(), ""));
            if (!shortcuts && score.D("textWpm").Exists)
                metrics.Children.Add(ReferenceResultMetric("speed", "Слов/мин", Format(score.N("textWpm")),
                    Format(score.N("textCpm")) + " зн/мин", "Одно условное слово — пять знаков."));
            else
                metrics.Children.Add(ReferenceResultMetric("speed", "Скорость", Format(speed), "действий/мин"));
            metrics.Children.Add(ReferenceResultMetric("accuracy", "Точность", shortcuts ? Format(score.N("accuracy")) + "%" : score.S("accuracyLabel"), ""));
            card.Children.Add(metrics);
            if (shortcuts)
            {
                var shortcutMistakes = examState.Items("shortcutMistakes").Take(3).ToArray();
                if (shortcutMistakes.Length > 0)
                {
                    var summary = Stack();
                    summary.Margin = new Thickness(0, 0, 0, 12);
                    var caption = ReferenceLabel("Частые промахи", 15, ReferenceText, true);
                    AutomationProperties.SetAutomationId(caption, "ShortcutMistakeSummary");
                    summary.Children.Add(caption);
                    foreach (var mistake in shortcutMistakes)
                        summary.Children.Add(ReferenceLabel(mistake.S("title") + "  ·  " + DisplayLabGesture(mistake.S("keys")) +
                            "  ·  Ошибок " + mistake.I("errors"), 13, ReferenceMuted, false));
                    card.Children.Add(summary);
                }
            }
            else if (misses > 0) card.Children.Add(ResultErrorBars(score, misses));
            else if (!shortcuts && count > 0 && score.B("finished"))
            {
                var clean = ReferenceLabel("Ни одной ошибки", 15, SystemParameters.HighContrast ? SystemColors.WindowTextBrush : WarmAccent, true);
                clean.Margin = new Thickness(0, 0, 0, 10);
                card.Children.Add(clean);
            }
            if (!shortcuts)
            {
                var slowKeys = score.Items("slowKeys").Take(2).ToArray();
                var slowPairs = score.Items("slowPairs").Take(1).ToArray();
                if (slowKeys.Length + slowPairs.Length > 0)
                {
                    string summary = "Медленно: " + string.Join("  ·  ", slowKeys.Select(item => TypingTimingBrief(item))
                        .Concat(slowPairs.Select(item => TypingTimingBrief(item, "pair"))));
                    var focus = ReferenceLabel(summary, 13, ReferenceMuted, false);
                    focus.Margin = new Thickness(0, 0, 0, 10);
                    card.Children.Add(focus);
                }
            }
            var details = ArcadeSection(ReferenceLabel("Разбор попытки", 15, ReferenceText, true), null);
            if (!SystemParameters.HighContrast)
            {
                details.Background = WarmPanel;
                details.BorderBrush = WarmEdge;
            }
            details.Focusable = true;
            referenceErrorReview = null;
            AutomationProperties.SetAutomationId(details, prefix + "ErrorReview");
            AutomationProperties.SetName(details, "Разбор попытки");
            var review = Stack();
            if (shortcuts)
                review.Children.Add(ReferenceLabel("Ошибки · " + misses, 14, ReferenceMuted, false));
            var confusions = shortcuts ? new Data[0] : score.Items("confusions").ToArray();
            if (confusions.Length > 0)
            {
                var confusionTitle = ReferenceLabel("Путаница клавиш · ожидалось → введено", 13, ReferenceText, true);
                confusionTitle.Margin = new Thickness(0, 10, 0, 4);
                review.Children.Add(confusionTitle);
                foreach (var item in confusions)
                    review.Children.Add(ReferenceLabel(item.S("layout") + " · " +
                        TypingTimingSymbol(item.S("expected")) + " → " + TypingTimingSymbol(item.S("typed")) +
                        " · ×" + item.I("count"), 12, ReferenceMuted, false));
            }
            if (tempo.Length > 0)
            {
                review.Children.Add(new LiveResultChart(tempo, errors) { Height = 130, Margin = new Thickness(0, 4, 0, 0) });
                review.Children.Add(ReferenceLabel("Скорость и ошибки по ходу занятия", 12, ReferenceMuted, false));
            }
            if (!shortcuts)
            {
                var timings = score.Items("keyTimings").ToArray();
                if (timings.Length > 0)
                {
                    var timingTitle = ReferenceLabel("Время по клавишам · медиана между принятыми нажатиями", 13, ReferenceText, true);
                    timingTitle.Margin = new Thickness(0, 10, 0, 4);
                    review.Children.Add(timingTitle);
                    foreach (var item in timings)
                        review.Children.Add(ReferenceLabel(TypingTimingText(item), 12, ReferenceMuted, false));
                }
                var pairs = score.Items("slowPairs").ToArray();
                if (pairs.Length > 0)
                {
                    var pairTitle = ReferenceLabel("Медленные связки", 13, ReferenceText, true);
                    pairTitle.Margin = new Thickness(0, 10, 0, 4);
                    review.Children.Add(pairTitle);
                    foreach (var item in pairs)
                        review.Children.Add(ReferenceLabel(TypingTimingText(item, "pair"), 12, ReferenceMuted, false));
                }
            }
            if (review.Children.Count > 0)
            {
                referenceErrorReview = details;
                details.Expanded += delegate { details.Content = review; };
                details.Collapsed += delegate { details.Content = null; };
                var reviewFrame = ArcadeCardPanel(details, new Thickness(10), 10, WarmPanel, WarmEdge);
                reviewFrame.Margin = new Thickness(0, 0, 0, 14);
                card.Children.Add(reviewFrame);
            }
            bool corrected = score.B("isReview") || score.B("isHistory");
            string nextRound = score.S("nextReviewId");
            bool followUp = nextRound.Length > 0, offered = shortcuts ? examState.B("reviewAvailable") : followUp || score.B("reviewAvailable");
            Button corrective = null;
            if (shortcuts && offered)
            {
                corrective = ReferenceResultAction("Работа над ошибками", delegate { StartShortcutReview(examState.S("session")); },
                    "ShortcutStartReview", 2, true);
                corrective.Margin = new Thickness(0, 0, 0, 8);
                corrective.ToolTip = "40 сочетаний за три этапа";
                card.Children.Add(corrective);
            }
            else if (offered)
            {
                string sourceId = followUp ? nextRound : score.S("attemptId");
                string caption = followUp ? score.S("nextReviewCaption") : "Работа над ошибками";
                corrective = ReferenceResultAction(caption, delegate {
                    StartMistakeReview(sourceId, score.B(followUp ? "nextReviewRequiresCapture" : "reviewRequiresCapture"));
                }, followUp ? "TypingNextReview" : "TypingStartReview", 2, true);
                corrective.Margin = new Thickness(0, 0, 0, 8);
                corrective.ToolTip = followUp ? "Следующий этап того же объёма. Повторите трудные клавиши и связки." :
                    "Три этапа по трудным клавишам и связкам этой попытки";
                card.Children.Add(corrective);
            }
            var actions = new UniformGrid { Margin = new Thickness(0, 0, -8, 0) };
            bool catalogExam = exam && score.S("mode").StartsWith("exam:", StringComparison.Ordinal);
            bool retryExam = catalogExam && !examState.B("examPassed");
            var choose = ReferenceResultAction(catalogExam ? "К экзаменам" : practiceCatalog == HotkeysPage ? "К сочетаниям" :
                practiceCatalog == EditorPage ? "В редактор" : "К урокам",
                ReturnToPracticeCatalog, prefix + "Choose", retryExam ? 0 : 2, true);
            actions.Children.Add(choose);
            Button repeat = null;
            if (!corrected)
            {
                repeat = ReferenceResultAction("Начать сначала", RepeatStudioPractice, prefix + "Repeat", retryExam || shortcuts && !offered ? 2 : 0, true);
                actions.Children.Add(repeat);
            }
            actions.Columns = actions.Children.Count;
            card.Children.Add(actions);
            var primary = shortcuts ? corrective ?? repeat ?? choose : retryExam ? repeat ?? choose : choose;
            beginControl = primary;
            var scroll = new ScrollViewer { Content = ArcadeCardPanel(card, new Thickness(20), 12, WarmPanel, WarmEdge),
                MaxWidth = 735, Margin = new Thickness(16), VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Stretch, Focusable = false,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            ApplyLiveScrollStyle(scroll);
            root.Children.Add(scroll);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            { if (ReferenceEquals(center.Content, root)) primary.Focus(); }));
            return root;
        }

        private static string TypingTimingSymbol(string value)
        {
            string symbol = value == "·" || value == " " ? "Пробел" :
                value.Replace(" ", "␣").Replace("\n", "↵").Replace("\t", "⇥");
            return symbol.Length == 0 ? "—" : symbol;
        }

        private static string TypingTimingBrief(Data item, string field = "key")
        {
            int median = item.I("medianMs");
            return TypingTimingSymbol(item.S(field)) + " " + (median > 0 ? median + " мс" : "нет замера");
        }

        private static string TypingTimingText(Data item, string field = "key")
        {
            return TypingTimingSymbol(item.S(field)) + " · " +
                (item.I("medianMs") > 0 ? item.I("medianMs") + " мс" : "нет замера") +
                " · замеров: " + item.I("count") + " · ошибок: " + item.I("errors");
        }

        private static FrameworkElement ResultErrorBars(Data score, int total)
        {
            var rows = score.Items("errorBars").Take(3).ToArray();
            var content = Stack();
            var chartTitle = ReferenceLabel("Ошибки · " + total, 14, ReferenceText, true);
            AutomationProperties.SetAutomationId(chartTitle, "TypingErrorBars");
            AutomationProperties.SetHelpText(chartTitle, string.Join(", ", rows.Select(row => row.S("symbol") + " · " + row.I("count"))));
            content.Children.Add(chartTitle);
            foreach (var row in rows)
            {
                var line = new Grid { Margin = new Thickness(0, 5, 0, 0) };
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(98) });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
                var label = ReferenceLabel(row.S("symbol"), 13, ReferenceText, false);
                label.TextWrapping = TextWrapping.NoWrap;
                label.TextTrimming = TextTrimming.CharacterEllipsis;
                line.Children.Add(label);
                double fraction = Math.Max(0, Math.Min(1, row.N("count") / total));
                var track = new Grid
                {
                    Height = 6, VerticalAlignment = VerticalAlignment.Center
                };
                track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(fraction, GridUnitType.Star) });
                track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - fraction, GridUnitType.Star) });
                var trough = new Border { Background = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : WarmEdge, CornerRadius = new CornerRadius(3) };
                Grid.SetColumnSpan(trough, 2);
                track.Children.Add(trough);
                track.Children.Add(new Border { Background = SystemParameters.HighContrast ? SystemColors.HighlightBrush : WarmAccent, CornerRadius = new CornerRadius(3) });
                Grid.SetColumn(track, 1);
                line.Children.Add(track);
                var count = ReferenceLabel(row.I("count").ToString(), 13, ReferenceText, true);
                count.TextAlignment = TextAlignment.Right;
                Grid.SetColumn(count, 2);
                line.Children.Add(count);
                line.ToolTip = row.S("symbol") + " · " + row.I("count") + " из " + total;
                content.Children.Add(line);
            }
            var frame = ArcadeCardPanel(content, new Thickness(12, 9, 12, 9), 9, WarmPanel, WarmEdge);
            frame.Margin = new Thickness(0, 0, 0, 10);
            return frame;
        }

        private static BitmapSource ResultIcon(string name)
        {
            var source = new BitmapImage();
            using (var stream = typeof(LiveStudio).Assembly.GetManifestResourceStream("TouchTyping.Result." + name + ".png"))
            {
                if (stream == null) throw new InvalidOperationException("Отсутствует значок результата: " + name);
                source.BeginInit();
                source.CacheOption = BitmapCacheOption.OnLoad;
                source.StreamSource = stream;
                source.EndInit();
            }
            source.Freeze();
            return source;
        }

        private static void AddTrend(Panel panel, string title, double?[] points, Brush color)
        {
            var line = Label(title, 13, Dim);
            line.Margin = new Thickness(0, 14, 0, 3);
            panel.Children.Add(line);
            panel.Children.Add(new LiveTrend(points, color));
        }

        private static void AddMistakes(Panel panel, string title, IEnumerable<Data> records)
        {
            string summary = string.Join("  ·  ", records.Select(item => LiveKeyboard.Title(item.S("key")) + " ×" + item.I("count")));
            if (summary.Length == 0) return;
            var mistakes = Label(title + "   " + summary, 13, Dim);
            mistakes.Margin = new Thickness(0, 9, 0, 0);
            panel.Children.Add(mistakes);
        }

        private static void AddMetric(Panel list, string name, string value)
        {
            var card = Stack();
            card.Children.Add(Label(name, 12, Dim));
            card.Children.Add(Label(value, 24, Ink, true));
            var frame = ArcadeCardPanel(card, new Thickness(11, 6, 11, 7), 7);
            frame.MinWidth = 121;
            frame.Margin = new Thickness(0, 0, 8, 8);
            list.Children.Add(frame);
        }

        private static string Format(double value) { return value.ToString("0.#", CultureInfo.CurrentCulture); }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (cancelShortcutPresetCapture != null) return;
            Key input = e.Key == Key.System ? e.SystemKey : e.Key;
            if (durationPicker != null)
            {
                RouteDurationPickerKey(e, input, true);
                return;
            }
            if (!active)
            {
                if (page == ConfigurePage && Keyboard.Modifiers == ModifierKeys.None && input == Key.F5 &&
                    beginControl != null && beginControl.IsEnabled)
                {
                    var picker = Keyboard.FocusedElement as ComboBox;
                    if (picker == null || !picker.IsDropDownOpen)
                    {
                        beginControl.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                        e.Handled = true;
                    }
                    return;
                }
                if (HandleReferenceResultKey(input)) { e.Handled = true; return; }
                if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0 && (input == Key.D1 || input == Key.D2 || input == Key.D3 || input == Key.D6))
                {
                    e.Handled = true;
                    if (input == Key.D6) OpenHotkeys();
                    else ShowPage(new[] { LivePage, TypingPage, EditorPage }[input - Key.D1]);
                }
                else if (Keyboard.Modifiers == ModifierKeys.None && (input == Key.F5 ||
                    (input == Key.Space && !(Keyboard.FocusedElement is ComboBox) && !(Keyboard.FocusedElement is TextBoxBase) &&
                    (!(Keyboard.FocusedElement is ButtonBase) || Keyboard.FocusedElement == beginControl))) &&
                    beginControl != null && beginControl.IsEnabled && beginControl.IsVisible && (page == LivePage || page == HotkeysPage || page == TypingPage))
                {
                    e.Handled = true;
                    beginControl.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                }
                return;
            }
            string key = PhysicalKey(input);
            if (practicePause != null) { HandlePracticePauseKey(e, input, key); return; }
            if (HandlePaintActivation(input, true, e.IsRepeat, Keyboard.Modifiers == ModifierKeys.None))
            {
                e.Handled = true;
                return;
            }
            if (key.Length == 0) return;
            if (WindowsOwnsGesture(key)) { e.Handled = input == Key.Space; return; }
            if (!labActive && page == TypingPage && HandleTypingRecoveryKey(key, true, e.IsRepeat, Keyboard.Modifiers == ModifierKeys.None))
            { e.Handled = true; return; }
            if (labActive)
            {
                e.Handled = true;
                if (paused && !e.IsRepeat && input == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
                { BackFromLab(); return; }
                if (labDecisionOverlay != null && ReferenceEquals(center.Content, labDecisionOverlay))
                {
                    if (input == Key.F4 && Keyboard.Modifiers == ModifierKeys.Alt) { e.Handled = false; return; }
                    var focused = Keyboard.FocusedElement as Button;
                    if (!e.IsRepeat && input == Key.Tab &&
                        (Keyboard.Modifiers == ModifierKeys.None || Keyboard.Modifiers == ModifierKeys.Shift))
                    {
                        labDecisionArmedButton = null;
                        (focused == labDecisionContinue ||
                            focused == null && Keyboard.Modifiers == ModifierKeys.Shift
                            ? labDecisionFinish : labDecisionContinue).Focus();
                    }
                    else if (!e.IsRepeat && Keyboard.Modifiers == ModifierKeys.None &&
                        (input == Key.Enter || input == Key.Space) &&
                        (focused == labDecisionContinue || focused == labDecisionFinish))
                    {
                        labDecisionArmedButton = focused;
                        labDecisionArmedKey = input;
                    }
                    return;
                }
                if (paused && !e.IsRepeat)
                {
                    if (labSavePending)
                    {
                        if (Keyboard.Modifiers == ModifierKeys.None &&
                            ((Keyboard.FocusedElement is Button &&
                              AutomationProperties.GetAutomationId((Button)Keyboard.FocusedElement) == "LabRetrySave" &&
                              (key == "Enter" || key == "Space")) || key == LabEndKey())) FinishLab();
                        return;
                    }
                    if (Keyboard.Modifiers == ModifierKeys.None)
                    {
                        var button = Keyboard.FocusedElement as Button;
                        string buttonId = button == null ? "" : AutomationProperties.GetAutomationId(button);
                        if ((key == "Space" || key == "Enter") &&
                            (buttonId == "LabPauseRetryStep" || buttonId == "LabPauseRestart" ||
                             buttonId == "LabPauseFinish" || buttonId == "LabPauseBack" ||
                             buttonId == "PracticeSideAnimation"))
                        {
                            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                            return;
                        }
                        if (key == "Space") { ResumeLab(); return; }
                        if (key == LabPauseAlternate()) { ResumeLab(); return; }
                        if (key == LabEndKey()) { FinishLab(); return; }
                    }
                    // Tab moves among the visible pause actions; Enter on Continue does nothing.
                    if (input == Key.Tab && (Keyboard.Modifiers == ModifierKeys.None || Keyboard.Modifiers == ModifierKeys.Shift))
                        e.Handled = false;
                }
                return;
            }
            if (page == HotkeysPage)
            {
                int vk = KeyInterop.VirtualKeyFromKey(input);
                e.Handled = HandleLiveKey(key, true, e.IsRepeat, Translated(vk, 0));
                return;
            }
            // The native message filter already sent scan code + extended bit.
            // Routed TextComposition, not the physical ID, supplies printable text.
            if (nativeWindow == null && state.B("typedActions") && !paused &&
                !IsStandaloneTypingControl(key) && SendTypingPhysical(key, true)) { e.Handled = true; return; }
            if (!IsModifier(key))
            {
                lastTypedKey = key == "Enter" && nativeTypingNumEnter ? "NumEnter" : key;
                nativeTypingNumEnter = false;
            }
            if (!TypingWantsPhysical(key) && HandleControls(key, e.IsRepeat)) { e.Handled = true; return; }
            if (paused) { e.Handled = true; return; }
            var modifiers = Keyboard.Modifiers;
            var code = state.D("code");
            if (code.B("assisted"))
            {
                if (modifiers == ModifierKeys.None && key == "Tab")
                {
                    e.Handled = true;
                    if (!e.IsRepeat) Type("\t");
                    return;
                }
                // The next suggestion list may still be in the typing queue.
                // The engine ignores arrows when there is no active list.
                string edit = modifiers == ModifierKeys.None && (key == "Right" || key == "Backspace" ||
                    key == "Up" || key == "Down") ? key :
                    modifiers == ModifierKeys.Shift && key == "Tab" ? "Dedent" : "";
                if (edit.Length > 0)
                {
                    e.Handled = true;
                    if (e.IsRepeat && edit == "Right") return;
                    typingSession.Input("typing-code-edit", key, "", new object[] { "key", edit, "layout", CurrentLayout() });
                    return;
                }
            }
            string value = (key == "Enter" || key == "NumEnter") ? "\n" : key == "Tab" ? "\t" : key == "Backspace" ? "\b" : null;
            if (value != null && (codeTape == null || modifiers == ModifierKeys.None))
            {
                e.Handled = true;
                Type(value);
            }
        }

        private void OnKeyUp(object sender, KeyEventArgs e)
        {
            if (!active) return;
            Key input = e.Key == Key.System ? e.SystemKey : e.Key;
            if (HandlePaintActivation(input, false, false, Keyboard.Modifiers == ModifierKeys.None))
            {
                e.Handled = true;
                return;
            }
            if (durationPicker != null)
            {
                RouteDurationPickerKey(e, input, false);
                return;
            }
            if (practicePause != null)
            {
                e.Handled = true;
                if (armedPauseAction != null && input == armedPauseKey)
                {
                    var action = armedPauseAction;
                    armedPauseAction = null;
                    if (Keyboard.Modifiers == ModifierKeys.None && Keyboard.FocusedElement == action)
                        action.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                }
                return;
            }
            if (page == TypingPage)
            {
                if (HandleTypingRecoveryKey(PhysicalKey(input), false, false, Keyboard.Modifiers == ModifierKeys.None && !WindowsKeyHeld()))
                { e.Handled = true; return; }
                if (nativeWindow == null && !paused && state.B("typedActions"))
                    SendTypingPhysical(PhysicalKey(input), false);
                return;
            }
            if (labActive)
            {
                if (labDecisionOverlay != null && ReferenceEquals(center.Content, labDecisionOverlay))
                {
                    e.Handled = true;
                    if (labDecisionArmedButton != null && input == labDecisionArmedKey)
                    {
                        var button = labDecisionArmedButton;
                        labDecisionArmedButton = null;
                        if (Keyboard.FocusedElement == button && Keyboard.Modifiers == ModifierKeys.None)
                            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    }
                }
                return;
            }
            if (page != HotkeysPage) return;
            string key = PhysicalKey(input);
            if (key.Length > 0) e.Handled = HandleLiveKey(key, false, false, "");
        }

        private void OnText(object sender, TextCompositionEventArgs e)
        {
            if (!active || page != TypingPage) return;
            e.Handled = true;
            if (typingPaintArmedKey != Key.None) return;
            if (!paused && !(state.B("typedActions") && typingSuppressText) &&
                (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0 &&
                !string.IsNullOrEmpty(e.Text) && e.Text.Length == 1 && !char.IsControl(e.Text[0])) Type(e.Text);
        }

        private void Type(string value)
        {
            if (InTypingRecovery) return;
            bool correcting = value == "\b" && state.B("trueType");
            if (!correcting && (state.B("bilingual") || state.S("mode") == "Bilingual" || state.B("isExam")) &&
                KnownNativeLessonLayout(KeyboardLayout(0)) == null) return;
            typingSession.Input("typing-key", lastTypedKey, value,
                new object[] { "text", value, "layout", CurrentLayout(), "physicalKey", lastTypedKey });
        }

        private bool HandleControls(string key, bool repeat)
        {
            if (pressed.Any(IsModifier) || (Keyboard.Modifiers & (ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Windows)) != 0)
                return false;
            if (!paused && codeSplashControl != null && key == "F6" && Keyboard.Modifiers == ModifierKeys.None)
            {
                if (!repeat) codeSplashControl.IsChecked = codeSplashControl.IsChecked != true;
                return true;
            }
            if (paused && key == "Space") { if (!repeat) TogglePause(); return true; }
            if (IsPracticeExam)
            {
                if (key != "Esc" || PauseKey() != "Esc") return false;
                if (!repeat) TogglePause();
                return true;
            }
            if (key == EndKey()) { if (!repeat) FinishSession(); return true; }
            if (key == PauseKey() || key == PracticePauseAlternate()) { if (!repeat) TogglePause(); return true; }
            if (key == HintKey()) { if (!repeat) ToggleHint(true); return true; }
            if (key == HandKey()) { if (!repeat) ToggleHint(false); return true; }
            return false;
        }

        private bool HandleLiveKey(string key, bool down, bool repeat, string value)
        {
            if ((down || !pressed.Contains(key)) && WindowsOwnsGesture(key)) return false;
            if (down && HandleControls(key, repeat)) return true;
            if (LayoutStep && key != "A" && !IsPracticeExam) return false;
            if (paused || state.S("inputMode") == "waiting") return true;
            if (down ? repeat || !pressed.Add(key) : !pressed.Remove(key)) return !LayoutStep;
            bool bareSpace = WorkoutBareSpace(key, down);
            var reply = Request("shortcut-key", "key", key, "pressed", down, "text", value);
            if (reply.Exists)
            {
                RecordWorkoutPaint(reply, WorkoutPaintInput.Shortcuts, bareSpace);
                RenderState(reply);
            }
            return true;
        }

        private bool TypingWantsPhysical(string key)
        {
            return !paused && state.S("expectedKind") == "command" &&
                state.Items("expectedKeys").Any(token => token.Value() == key);
        }

        private bool IsStandaloneTypingControl(string key)
        {
            return !TypingWantsPhysical(key) && !pressed.Any(IsModifier) &&
                Keyboard.Modifiers == ModifierKeys.None &&
                (IsPracticeExam ? key == "Esc" : key == EndKey() || key == PauseKey() || key == PracticePauseAlternate() || key == HintKey() || key == HandKey());
        }

        private bool SendTypingPhysical(string key, bool down)
        {
            if (key.Length == 0) return false;
            if (down) pressed.Add(key); else pressed.Remove(key);
            if (down) lastTypedKey = key;
            bool consume = typingSession.Physical(key, EngineFields("typing-physical", "key", key, "pressed", down, "layout", CurrentLayout()));
            if (down && !IsModifier(key)) typingSuppressText = consume;
            return consume;
        }

        private void FilterTypingPhysical(ref MSG msg, ref bool handled)
        {
            if (handled || nativeWindow == null || nativeWindow.IsDisposed || msg.hwnd != nativeWindow.Handle ||
                !IsActive || !active || labActive || page != TypingPage || paused || InTypingRecovery)
                return;
            int message = msg.message;
            if (message != 0x100 && message != 0x101 && message != 0x104 && message != 0x105) return;
            bool down = message == 0x100 || message == 0x104;
            long code = msg.lParam.ToInt64();
            int vk = msg.wParam.ToInt32(), scan = (int)((code >> 16) & 0xff);
            bool extended = (code & (1L << 24)) != 0;
            // WPF reports both Enter switches as Key.Return in its routed event.
            if (down) nativeTypingNumEnter = scan == 0x1c && extended;
            if (!state.B("typedActions")) return;
            string key = scan == 0 ? PhysicalKey(KeyInterop.KeyFromVirtualKey(vk)) : ScanKey(scan, extended, vk);
            if (key.Length == 0) return;
            if (WantsPaintActivation(PaintActivationKey(key), Keyboard.Modifiers == ModifierKeys.None)) return;
            if ((down || !pressed.Contains(key)) && WindowsOwnsGesture(key)) return;
            if (down && SuppressTypingRecoveryRepeat(key, (code & (1L << 30)) != 0)) { handled = true; return; }
            if (down && IsStandaloneTypingControl(key)) { typingSuppressText = false; return; }

            // WPF preprocesses keys before the HwndSource window procedure.
            // Score the physical stroke here, so it cannot swallow the first
            // printable key after a chord using that previous stroke's flag.
            // Unconsumed events still produce text through Windows and OnText.
            handled = SendTypingPhysical(key, down);
        }

        private IntPtr NativeInput(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == 0x51 && focusPauseSession != null && lParam != layoutBeforeDeactivation)
                sawLayoutPicker = true;
            if (message == 0x51)
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate {
                    UpdateHeaderLayout();
                    if (active && !paused && !labActive && page == TypingPage) Tick();
                }));
            if (message == 0x51 && labActive)
                QueueLabNativeLayout(lParam);
            if (message == 0x51 && !active && page == TypingPage && typingRows.Count > 0)
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate {
                    if (!active && page == TypingPage) RefreshTypingRecords();
                }));
            if (message == 0x51 && !active && (page == HotkeysPage || page == HomePage || page == LivePage))
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    if (!active && (page == HotkeysPage || page == HomePage || page == LivePage)) RefreshLayoutIfChanged();
                }));
            if (!active || labActive || paused) return IntPtr.Zero;
            long code = lParam.ToInt64();
            if (page == HotkeysPage && message == 0x112 && (wParam.ToInt32() & 0xfff0) == 0xf060)
            {
                // A delivered Alt+F4 is exercised inside the scene only.
                handled = true;
                return IntPtr.Zero;
            }
            if (!IsActive || page != HotkeysPage || systemTypingCapture != null) return IntPtr.Zero;
            if (message != 0x100 && message != 0x101 && message != 0x104 && message != 0x105) return IntPtr.Zero;
            bool down = message == 0x100 || message == 0x104;
            int vk = wParam.ToInt32(), scan = (int)((code >> 16) & 0xff);
            string key = scan == 0 ? PhysicalKey(KeyInterop.KeyFromVirtualKey(vk)) : ScanKey(scan, (code & (1L << 24)) != 0, vk);
            if (key.Length == 0) return IntPtr.Zero;
            if (WantsPaintActivation(PaintActivationKey(key), Keyboard.Modifiers == ModifierKeys.None)) return IntPtr.Zero;
            handled = HandleLiveKey(key, down, (code & (1L << 30)) != 0, down ? Translated(vk, scan) : "");
            return IntPtr.Zero;
        }

        internal static bool IsModifier(string key)
        {
            return key.StartsWith("L", StringComparison.Ordinal) || key.StartsWith("R", StringComparison.Ordinal)
                ? key.Length > 1 && new[] { "Shift", "Super", "Alt", "Ctrl" }.Contains(key.Substring(1)) : false;
        }

        private static string ScanKey(int scan, bool extended, int vk)
        {
            if (scan == 0x1d) return extended ? "RCtrl" : "LCtrl";
            if (scan == 0x38 && vk != 0xa2 && vk != 0xa3) return extended ? "RAlt" : "LAlt";
            if (scan == 0x2a) return "LShift";
            if (scan == 0x36) return "RShift";
            if (scan == 0x5b) return "LSuper";
            if (scan == 0x5c) return "RSuper";
            if (vk == 0x2c) return "Print";
            if (extended && scan == 0x1c) return "NumEnter";
            if (!extended && scan >= 0x47 && scan <= 0x53)
            {
                string pad = "789-456+1230.";
                char digit = pad[scan - 0x47];
                if (char.IsDigit(digit)) return "NumPad" + digit;
                return digit == '+' ? "NumAdd" : digit == '-' ? "NumSubtract" : "NumDecimal";
            }
            if (!extended)
            {
                if (scan >= 0x02 && scan <= 0x0d) return "1234567890-="[scan - 0x02].ToString();
                if (scan >= 0x10 && scan <= 0x1b) return "QWERTYUIOP[]"[scan - 0x10].ToString();
                if (scan >= 0x1e && scan <= 0x29) return "ASDFGHJKL;'\x0060"[scan - 0x1e].ToString();
                if (scan >= 0x2c && scan <= 0x35) return "ZXCVBNM,./"[scan - 0x2c].ToString();
                if (scan == 0x2b) return "\\";
            }
            return PhysicalKey(KeyInterop.KeyFromVirtualKey(vk));
        }

        internal static string PhysicalKey(Key input)
        {
            if (input >= Key.D0 && input <= Key.D9) return (input - Key.D0).ToString();
            if (input >= Key.A && input <= Key.Z || input >= Key.F1 && input <= Key.F24) return input.ToString();
            if (input >= Key.NumPad0 && input <= Key.NumPad9) return "NumPad" + (input - Key.NumPad0);
            switch (input)
            {
                case Key.Escape: return "Esc";
                case Key.Back: return "Backspace";
                case Key.Return: return "Enter";
                case Key.Space: return "Space";
                case Key.LeftShift: return "LShift";
                case Key.RightShift: return "RShift";
                case Key.LeftCtrl: return "LCtrl";
                case Key.RightCtrl: return "RCtrl";
                case Key.LeftAlt: return "LAlt";
                case Key.RightAlt: return "RAlt";
                case Key.LWin: return "LSuper";
                case Key.RWin: return "RSuper";
                case Key.PrintScreen: return "Print";
                case Key.Apps: return "Menu";
                case Key.Pause: return "Pause";
                case Key.Scroll: return "ScrollLock";
                case Key.NumLock: return "NumLock";
                case Key.Add: return "NumAdd";
                case Key.Subtract: return "NumSubtract";
                case Key.Multiply: return "NumMultiply";
                case Key.Divide: return "NumDivide";
                case Key.Decimal: return "NumDecimal";
                case Key.OemMinus: return "-";
                case Key.OemPlus: return "=";
                case Key.OemOpenBrackets: return "[";
                case Key.OemCloseBrackets: return "]";
                case Key.OemPipe: return "\\";
                case Key.OemSemicolon: return ";";
                case Key.OemQuotes: return "'";
                case Key.OemTilde: return "\x0060";
                case Key.OemComma: return ",";
                case Key.OemPeriod: return ".";
                case Key.OemQuestion: return "/";
                // WPF also names these enum values Prior and Next.
                case Key.PageUp: return "PageUp";
                case Key.PageDown: return "PageDown";
                case Key.Tab:
                case Key.Left:
                case Key.Right:
                case Key.Down:
                case Key.Up:
                case Key.Home:
                case Key.End:
                case Key.Insert:
                case Key.Delete:
                case Key.CapsLock: return input.ToString();
                default: return "";
            }
        }

        private static string Translated(int vk, int scan)
        {
            if (vk == 13) return "\n";
            if (vk == 8) return "\b";
            if (vk == 9) return "\t";
            var keyboard = new byte[256];
            if (!GetKeyboardState(keyboard)) return "";
            var output = new StringBuilder(8);
            int result = ToUnicodeEx((uint)vk, (uint)scan, keyboard, output, output.Capacity, 4, KeyboardLayout(0));
            return result > 0 && result <= output.Length ? output.ToString(0, result) : "";
        }

        [DllImport("user32.dll", EntryPoint = "GetKeyboardLayout")]
        private static extern IntPtr KeyboardLayout(uint thread);
        [DllImport("user32.dll")]
        private static extern bool GetKeyboardState([Out] byte[] state);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, StringBuilder output, int size, uint flags, IntPtr layout);

        internal static string DisplayGesture(string gesture)
        {
            return string.Join(" → ", gesture.Split(new[] { " → " }, StringSplitOptions.None)
                .Select(chord => string.Join(" + ", chord.Split('+').Select(LiveKeyboard.Title))));
        }

        private static string TapeText(string value) { return value.Replace("\r", "").Replace("\n", "↵").Replace("\t", "⇥"); }
        private static string Tail(string value, int count) { return value.Length > count ? value.Substring(value.Length - count) : value; }

        private static StackPanel Stack(bool horizontal = false)
        { return new StackPanel { Orientation = horizontal ? Orientation.Horizontal : Orientation.Vertical }; }

        private static TextBlock Label(string text, double size = 14, Brush color = null, bool bold = false)
        {
            return new TextBlock { Text = text, FontSize = size, FontFamily = bold ? LiveUiFont.ForWeight(FontWeights.Medium) : LiveUiFont.Sans, Foreground = color ?? Ink,
                FontWeight = bold ? FontWeights.Medium : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, LineHeight = size * 1.28 };
        }

        private static Button ActionButton(string text, Action handler, bool primary = false)
        {
            var button = ReferenceButton(handler, 7);
            button.Content = text;
            button.BorderThickness = new Thickness(1);
            button.Background = primary ? PrimaryFill : Card;
            button.Foreground = primary ? PrimaryInk : Ink;
            button.BorderBrush = primary ? PrimaryFill : Edge;
            button.MinHeight = 32;
            button.FontSize = 13;
            button.FontWeight = FontWeights.Medium;
            button.FontFamily = LiveUiFont.ForWeight(FontWeights.Medium);
            button.Padding = new Thickness(9, 4, 9, 4);
            button.Margin = new Thickness(0, 0, 6, 0);
            return button;
        }

        private static StackPanel PagePanel(string title = "", string summary = "")
        {
            var root = Stack();
            root.Margin = new Thickness(24, 22, 24, 20);
            root.MaxWidth = 1130;
            if (title.Length > 0)
            {
                var heading = TerminalHeading(title);
                heading.Margin = new Thickness(0, 0, 0, summary.Length == 0 ? 14 : 0);
                root.Children.Add(heading);
            }
            if (summary.Length > 0)
            {
                var sub = Label(summary, 14, Dim);
                sub.TextAlignment = TextAlignment.Center;
                sub.Margin = new Thickness(0, 3, 0, 16);
                root.Children.Add(sub);
            }
            return root;
        }

        private static ScrollViewer Scroll(FrameworkElement content)
        {
            var viewer = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            ApplyLiveScrollStyle(viewer);
            return viewer;
        }

        private sealed class Option
        {
            internal readonly string Value, Caption;
            internal Option(string value, string caption) { Value = value; Caption = caption; }
            public override string ToString() { return Caption; }
        }

        private static ComboBox Select(string name, Option[] options, string value, double width)
        {
            var combo = new ComboBox
            {
                Width = width, Height = 34, Margin = new Thickness(0, 0, 7, 0), ItemsSource = options,
                SelectedIndex = Pick(options, value), FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center,
                FontFamily = LiveUiFont.Sans, Background = ReferenceField, Foreground = ReferenceText, BorderBrush = Edge,
                Template = LiveSelectTemplate(), ItemContainerStyle = LiveSelectItemStyle(), MaxDropDownHeight = 216
            };
            AutomationProperties.SetName(combo, name);
            return combo;
        }

        private static ComboBox Select(string name, string[] options, int index, double width)
        {
            var combo = Select(name, options.Select((item, position) => new Option(position.ToString(), item)).ToArray(), index.ToString(), width);
            return combo;
        }

        private static int Pick(Option[] options, string key)
        {
            if (options.Length == 0) return -1;
            return Math.Max(0, Array.FindIndex(options, option => option.Value == key));
        }

        private static string Get(ComboBox box)
        { return box.SelectedItem is Option ? ((Option)box.SelectedItem).Value : ""; }
    }
}
