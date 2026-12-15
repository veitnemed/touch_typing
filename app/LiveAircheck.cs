using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Media;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private void OpenLiveAircheck()
        {
            var window = new AircheckWindow(uiScale.Percent) { Owner = this };
            window.ShowDialog();
        }
        private void OpenLiveAircheckFromPause(Button origin, Func<bool> stillPaused)
        {
            if (!stillPaused()) return;
            OpenLiveAircheck();
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                if (stillPaused() && origin != null && origin.IsVisible) origin.Focus();
            }));
        }
    }

    // The archive is a self-contained teaching source; it never touches mission progress.
    internal sealed class AircheckWindow : Window
    {
        private static readonly Brush Back = B("#0d1117"), Panel = B("#161b22"), Ink = B("#e6edf3"),
            Muted = B("#9ba9b7"), Accent = B("#d0bce8"), Line = B("#303b47");
        private readonly Image picture = new Image { Stretch = Stretch.Uniform, SnapsToDevicePixels = true };
        private readonly TextBlock position = Text("", 13, Ink), lesson = Text("", 13, Accent),
            task = Text("", 19, Ink, true), feedback = Text("", 13, Muted),
            explanation = Text("", 12, Muted), status = Text("", 12, Muted), playbackNotice = Text("", 13, B("#e9b786"));
        private readonly Button play = MakeButton("▶  Воспроизвести"), mark = MakeButton("Отметить · Enter"),
            again = MakeButton("Повторить"), close = MakeButton("Закрыть · Esc");
        private readonly StackPanel milestones = new StackPanel();
        private readonly AircheckGraph graph = new AircheckGraph();
        private readonly Expander exercise = new Expander { Header = "Задание по записи · необязательно", Foreground = Ink };
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        private readonly Stopwatch watch = new Stopwatch();
        private FileStream source;
        private ZipArchive archive;
        private SoundPlayer sound;
        private MemoryStream soundStream;
        private int[] times, audio, luma, targets;
        private string[] titles, tasks, notes;
        private int frame, stage, misses, playbackStartMs, durationMs, playGeneration;
        private bool playing, ready, starting, closed;
        private string recap;
        private readonly List<Dictionary<string, object>> chronicle = new List<Dictionary<string, object>>();
        private readonly Button chronicleTab = MakeButton("Хроника"), recordTab = MakeButton("Запись WGN"),
            returnToNote = MakeButton("←  К заметке");
        private readonly StackPanel chronicleStory = new StackPanel { MaxWidth = 1040, Margin = new Thickness(14, 8, 14, 36), HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly List<TextBlock> noteTitles = new List<TextBlock>();
        private readonly List<StackPanel> noteSections = new List<StackPanel>();
        private Grid chroniclePage, recordPage;
        private ScrollViewer chronicleScroll;
        private FrameworkElement frameOrigin;
        private int entryIndex;
        private bool showingChronicle = true;

        internal AircheckWindow(int scalePercent = 0)
        {
            Title = "Эфирная копия · WGN 09";
            Background = Back; Foreground = Ink; FontFamily = new FontFamily("Segoe UI");
            Width = Math.Min(1120, SystemParameters.WorkArea.Width - 40);
            Height = Math.Min(740, SystemParameters.WorkArea.Height - 40);
            MinWidth = Math.Min(720, SystemParameters.WorkArea.Width - 20);
            MinHeight = Math.Min(500, SystemParameters.WorkArea.Height - 20);
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            AutomationProperties.SetAutomationId(this, "LiveAircheckWindow");
            Build();
            var scale = new InterfaceScale(this, (FrameworkElement)Content, false);
            scale.SetPercent(scalePercent);
            Action scaleInfo = delegate { AutomationProperties.SetHelpText(this, "requested=" + scale.Percent + "; fitted=" + scale.Factor.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)); };
            ((FrameworkElement)Content).SizeChanged += delegate { scaleInfo(); };
            ContentRendered += delegate { scaleInfo(); };
            PreviewKeyDown += OnKey;
            Deactivated += delegate { StopPlayback(); };
            Closed += delegate { closed = true; StopPlayback(); if (archive != null) archive.Dispose(); if (source != null) source.Dispose(); };
            timer.Tick += delegate { AdvancePlayback(); };
            try
            {
                OpenArchive(); ready = true;
                graph.SetData(times, audio, luma); graph.Seek += delegate(int index) { Seek(index); };
                RenderFrame(); Refresh();
            }
            catch (Exception ex)
            {
                ready = false;
                if (archive != null) { archive.Dispose(); archive = null; }
                if (source != null) { source.Dispose(); source = null; }
                lesson.Text = "АРХИВ НЕДОСТУПЕН";
                task.Text = "Не удалось открыть эфирную копию";
                feedback.Text = "Проверьте, что файл aircheck/wgn09.air находится рядом с приложением.";
                playbackNotice.Text = "Запись недоступна. Хронику можно читать отдельно.";
                explanation.Text = ex.Message;
                play.IsEnabled = mark.IsEnabled = again.IsEnabled = graph.Focusable = false;
                exercise.IsExpanded = true;
            }
            LoadChronicle(); ShowView(true);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { if (!closed && showingChronicle && noteTitles.Count > 0) noteTitles[0].Focus(); }));
        }

        private static Brush B(string value) { return (Brush)new BrushConverter().ConvertFromString(value); }
        private static TextBlock Text(string value, double size, Brush color, bool bold = false)
        {
            return new TextBlock { Text = value, FontSize = size, Foreground = color,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
        }
        private static Button MakeButton(string label)
        {
            var button = new Button { Content = label, Foreground = Ink, Background = B("#212b36"), BorderBrush = Line,
                Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 8, 8), Cursor = Cursors.Hand };
            return button;
        }
        private static Button MakeTextButton(string label)
        {
            var button = MakeButton(label); button.Foreground = Accent; button.Background = Brushes.Transparent;
            button.BorderBrush = Brushes.Transparent; button.Padding = new Thickness(0, 5, 0, 5); return button;
        }
        private void Build()
        {
            var outer = new Grid { Margin = new Thickness(24, 18, 24, 18) };
            outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            outer.RowDefinitions.Add(new RowDefinition());
            Content = outer;
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 14), LastChildFill = false };
            AutomationProperties.SetAutomationId(close, "AircheckClose"); close.Click += delegate { Close(); };
            close.Margin = new Thickness(12, 0, 0, 0); DockPanel.SetDock(close, Dock.Right); header.Children.Add(close);
            var label = Text("Архив · 1987", 20, Ink, true);
            label.Margin = new Thickness(0, 0, 20, 0); label.VerticalAlignment = VerticalAlignment.Center; header.Children.Add(label);
            AutomationProperties.SetAutomationId(chronicleTab, "AircheckChronicleTab"); chronicleTab.Click += delegate { if (frameOrigin != null && !showingChronicle) ReturnToNote(); else ShowView(true); }; header.Children.Add(chronicleTab);
            AutomationProperties.SetAutomationId(recordTab, "AircheckRecordTab"); recordTab.Click += delegate { ShowView(false); }; header.Children.Add(recordTab);
            outer.Children.Add(header);
            var pages = new Grid(); Grid.SetRow(pages, 1); outer.Children.Add(pages);
            chroniclePage = BuildChronicle(); pages.Children.Add(chroniclePage);
            var body = new Grid(); recordPage = body; pages.Children.Add(body);
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.7, GridUnitType.Star), MinWidth = 330 });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 250 });

            var left = new Grid();
            left.RowDefinitions.Add(new RowDefinition());
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(82) });
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            body.Children.Add(left);
            var monitor = new Border { Background = Brushes.Black, ClipToBounds = true, Child = picture };
            AutomationProperties.SetAutomationId(picture, "AircheckFrame");
            AutomationProperties.SetName(picture, "Кадр архивной записи");
            left.Children.Add(monitor);
            var timeLine = new DockPanel { Margin = new Thickness(0, 8, 0, 5) };
            var legend = new StackPanel { Orientation = Orientation.Horizontal };
            legend.Children.Add(Text("ЗВУК", 10, B("#80aeca"), true));
            legend.Children.Add(Text("   /   ", 10, Muted));
            legend.Children.Add(Text("ЯРКОСТЬ", 10, B("#c9a773"), true));
            DockPanel.SetDock(legend, Dock.Right); timeLine.Children.Add(legend); AutomationProperties.SetAutomationId(position, "AircheckPosition");
            timeLine.Children.Add(position); Grid.SetRow(timeLine, 1); left.Children.Add(timeLine);
            graph.Height = 76; graph.Focusable = true; graph.Cursor = Cursors.Hand;
            AutomationProperties.SetName(graph, "Шкала записи WGN. Стрелки меняют кадр, пробел включает воспроизведение");
            AutomationProperties.SetAutomationId(graph, "AircheckTimeline");
            AutomationProperties.SetName(graph, "Шкала звука и яркости; щёлкните для перехода");
            Grid.SetRow(graph, 2); left.Children.Add(graph);
            var transport = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            AutomationProperties.SetAutomationId(play, "AircheckPlay");
            play.Click += delegate { TogglePlayback(); }; transport.Children.Add(play);
            var previous = MakeButton("‹  Кадр"); AutomationProperties.SetAutomationId(previous, "AircheckPrevious");
            previous.Click += delegate { Seek(frame - 1); }; transport.Children.Add(previous);
            var next = MakeButton("Кадр  ›"); AutomationProperties.SetAutomationId(next, "AircheckNext");
            next.Click += delegate { Seek(frame + 1); }; transport.Children.Add(next);
            Grid.SetRow(transport, 3); left.Children.Add(transport);

            var right = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = new StackPanel(), Focusable = false };
            Grid.SetColumn(right, 2); body.Children.Add(right);
            var side = (StackPanel)right.Content;
            AutomationProperties.SetAutomationId(returnToNote, "AircheckReturnToNote");
            returnToNote.Visibility = Visibility.Collapsed; returnToNote.HorizontalAlignment = HorizontalAlignment.Left;
            returnToNote.Click += delegate { ReturnToNote(); }; side.Children.Add(returnToNote);
            var content = new StackPanel();
            exercise.Content = content;
            AutomationProperties.SetAutomationId(exercise, "AircheckExercise"); side.Children.Add(exercise);
            var mediaSummary = new StackPanel { Margin = new Thickness(0, 18, 0, 0) };
            var date = Text("Чикаго · 22 ноября 1987", 15, Ink, true); AutomationProperties.SetAutomationId(date, "AircheckMediaSummary"); date.Margin = new Thickness(0, 0, 0, 8); mediaSummary.Children.Add(date);
            var channel = Text("Запись WGN-TV, канал 9", 14, B("#d3dae2"), true); channel.Margin = new Thickness(0, 0, 0, 8); mediaSummary.Children.Add(channel);
            var medium = Text("Копия с VHS. Время на шкале отсчитывается от начала файла.", 14, B("#c3cdd6"));
            medium.Margin = new Thickness(0, 0, 0, 14); mediaSummary.Children.Add(medium);
            mediaSummary.Children.Add(Text("← →  кадр  ·  Shift + ← →  30 кадров\nSpace  воспроизвести / пауза\nEnter  открыть задание", 12, Muted));
            side.Children.Add(mediaSummary);
            Action fitSummary = delegate { mediaSummary.Visibility = !exercise.IsExpanded && right.ActualHeight >= 330 ? Visibility.Visible : Visibility.Collapsed; };
            exercise.Expanded += delegate { fitSummary(); }; exercise.Collapsed += delegate { fitSummary(); };
            right.SizeChanged += delegate { fitSummary(); }; right.Loaded += delegate { fitSummary(); };
            playbackNotice.Margin = new Thickness(0, 10, 0, 0); AutomationProperties.SetAutomationId(playbackNotice, "AircheckPlaybackNotice"); side.Children.Add(playbackNotice);
            lesson.Margin = new Thickness(0, 2, 0, 10); AutomationProperties.SetAutomationId(lesson, "AircheckLesson"); content.Children.Add(lesson);
            task.Margin = new Thickness(0, 0, 0, 12); AutomationProperties.SetAutomationId(task, "AircheckTask"); content.Children.Add(task);
            feedback.Margin = new Thickness(0, 0, 0, 12); AutomationProperties.SetAutomationId(feedback, "AircheckFeedback");
            AutomationProperties.SetLiveSetting(feedback, AutomationLiveSetting.Polite); content.Children.Add(feedback);
            AutomationProperties.SetAutomationId(mark, "AircheckMark"); mark.Click += delegate { MarkFrame(); }; content.Children.Add(mark);
            var separator = new Border { Height = 1, Background = Line, Margin = new Thickness(0, 12, 0, 14) }; content.Children.Add(separator);
            content.Children.Add(milestones);
            explanation.Margin = new Thickness(0, 14, 0, 0); content.Children.Add(explanation);
            status.Margin = new Thickness(0, 12, 0, 0); content.Children.Add(status);
            var actions = new WrapPanel { Margin = new Thickness(0, 18, 0, 0) };
            AutomationProperties.SetAutomationId(again, "AircheckRestart"); again.Click += delegate { Restart(); }; actions.Children.Add(again);
            content.Children.Add(actions);
            var attribution = Text("Источник: Wikimedia Commons / FuzzyMemories.tv", 11, Muted);
            attribution.Margin = new Thickness(0, 12, 0, 0); side.Children.Add(attribution);
        }
        private Grid BuildChronicle()
        {
            var page = new Grid();
            chronicleScroll = new ScrollViewer { Content = chronicleStory, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, CanContentScroll = false };
            AutomationProperties.SetAutomationId(chronicleScroll, "AircheckChronicleScroll");
            chronicleScroll.ScrollChanged += delegate { TrackVisibleNote(); };
            page.Children.Add(chronicleScroll); return page;
        }
        private static string NoteId(string prefix, int note)
        { return note == 0 ? prefix : prefix + "-" + note; }
        private static string ReferenceId(string prefix, int note, int source)
        { return prefix + (note == 0 ? "-" : "-" + note + "-") + source; }
        private void TrackVisibleNote()
        {
            if (!showingChronicle || chronicleScroll == null || noteTitles.Count == 0) return;
            int current = 0;
            for (int i = 0; i < noteTitles.Count; i++)
            {
                try { if (noteTitles[i].TranslatePoint(new Point(0, 0), chronicleScroll).Y <= 45) current = i; else break; }
                catch (InvalidOperationException) { return; }
            }
            entryIndex = current;
        }
        private void JumpNote(int direction)
        {
            if (noteTitles.Count == 0) return;
            var focus = Keyboard.FocusedElement as DependencyObject;
            int focused = noteTitles.IndexOf(focus as TextBlock), owner = -1;
            for (DependencyObject node = focus; node != null; )
            {
                owner = noteSections.IndexOf(node as StackPanel);
                if (owner >= 0) break;
                node = node is Visual || node is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
            }
            if (focused >= 0)
            {
                try
                {
                    double y = noteTitles[focused].TranslatePoint(new Point(0, 0), chronicleScroll).Y;
                    if (y < 0 || y >= chronicleScroll.ViewportHeight) owner = -1;
                }
                catch (InvalidOperationException) { owner = -1; }
            }
            int current = owner >= 0 ? owner : entryIndex;
            int target = Math.Max(0, Math.Min(noteTitles.Count - 1, current + direction));
            entryIndex = target; noteTitles[target].Focus();
            if (target == 0) chronicleScroll.ScrollToTop();
            else if (target < noteSections.Count)
            {
                try
                {
                    double top = noteSections[target].TransformToAncestor(chronicleStory).Transform(new Point(0, 0)).Y;
                    chronicleScroll.ScrollToVerticalOffset(Math.Max(0, top - 8));
                }
                catch (InvalidOperationException) { noteSections[target].BringIntoView(new Rect(0, 0, 1, 24)); }
            }
        }
        private static string ChroniclePath()
        {
            string installed = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "aircheck", "chronicle.json");
            if (File.Exists(installed)) return installed;
            foreach (string start in new[] { Environment.CurrentDirectory, AppDomain.CurrentDomain.BaseDirectory })
            {
                var dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    string candidate = Path.Combine(dir.FullName, "app", "assets", "aircheck", "chronicle.json");
                    if (File.Exists(candidate)) return candidate;
                    dir = dir.Parent;
                }
            }
            return installed;
        }
        private const int ChronicleLimit = 64 * 1024;
        private static string NoteValue(Dictionary<string, object> item, string key)
        {
            object value;
            return item != null && item.TryGetValue(key, out value) ? value as string ?? "" : "";
        }
        private static bool ValidText(Dictionary<string, object> item, string key, int limit = 140)
        {
            string value = NoteValue(item, key);
            return !String.IsNullOrWhiteSpace(value) && value.Length <= limit && value.IndexOf('\0') < 0;
        }
        private static bool ValidSourceUrl(string text)
        {
            Uri link;
            return text.Length <= 1024 && !text.Any(c => c == '\\' || Char.IsWhiteSpace(c) || Char.IsControl(c)) &&
                   Uri.TryCreate(text, UriKind.Absolute, out link) && link.Scheme == Uri.UriSchemeHttps &&
                   link.UserInfo.Length == 0 && !String.IsNullOrEmpty(link.Host) && link.IsDefaultPort;
        }
        private static List<Dictionary<string, object>> NoteReferences(Dictionary<string, object> item)
        {
            var sources = new List<Dictionary<string, object>>(); object raw;
            var items = item != null && item.TryGetValue("references", out raw) ? raw as IList : null;
            if (items == null)
            {
                if (ValidText(item, "source") && ValidSourceUrl(NoteValue(item, "url")))
                    sources.Add(new Dictionary<string, object> { { "source", item["source"] }, { "url", item["url"] }, { "status", NoteValue(item, "status") } });
                return sources;
            }
            foreach (var value in items.Cast<object>().Take(12))
            {
                var entry = value as Dictionary<string, object>;
                if (!ValidText(entry, "source") || !ValidText(entry, "status", 80) ||
                    (entry.ContainsKey("url") && !ValidSourceUrl(NoteValue(entry, "url"))) ||
                    (entry.ContainsKey("note") && !ValidText(entry, "note", 1024))) continue;
                sources.Add(entry);
            }
            return sources;
        }
        private static List<Dictionary<string, object>> ParseChronicle(string json)
        {
            var valid = new List<Dictionary<string, object>>();
            if (String.IsNullOrEmpty(json) || json.Length > ChronicleLimit || Encoding.UTF8.GetByteCount(json) > ChronicleLimit) return valid;
            try
            {
                var data = new JavaScriptSerializer { MaxJsonLength = ChronicleLimit }.Deserialize<Dictionary<string, object>>(json);
                object raw; var items = data != null && data.TryGetValue("entries", out raw) ? raw as IList : null;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                if (items != null) foreach (var item in items.Cast<object>().Take(64))
                {
                    var note = item as Dictionary<string, object>;
                    if (!ValidText(note, "title") || !ValidText(note, "body", 1024)) continue;
                    bool legacy = !note.ContainsKey("references") && ValidText(note, "source") && ValidSourceUrl(NoteValue(note, "url"));
                    if (!legacy && (!ValidText(note, "id") || !ValidText(note, "place") || !ValidText(note, "when") || !ValidText(note, "status"))) continue;
                    if (note.ContainsKey("id") && !seen.Add(NoteValue(note, "id"))) continue;
                    valid.Add(note);
                }
            }
            catch (Exception ex)
            {
                if (!(ex is InvalidOperationException || ex is ArgumentException || ex is FormatException || ex is OverflowException)) throw;
                valid.Clear();
            }
            return valid;
        }
        private void LoadChronicle()
        {
            chronicle.Clear();
            try
            {
                string path = ChroniclePath();
                if (new FileInfo(path).Length <= ChronicleLimit) chronicle.AddRange(ParseChronicle(File.ReadAllText(path, Encoding.UTF8)));
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException || ex is ArgumentException)) throw;
            }
            RenderChronicle();
        }
        private void RenderChronicle()
        {
            noteTitles.Clear(); noteSections.Clear(); chronicleStory.Children.Clear(); entryIndex = 0; frameOrigin = null;
            if (chronicle.Count == 0)
            {
                var unavailable = Text("Хроника недоступна", 26, Ink, true); unavailable.Focusable = true;
                AutomationProperties.SetAutomationId(unavailable, "AircheckChronicleTitle"); noteTitles.Add(unavailable); chronicleStory.Children.Add(unavailable);
                var explanation = Text("Исторические заметки не найдены. Запись WGN можно открыть отдельно.", 16, Muted);
                explanation.Margin = new Thickness(0, 12, 0, 0); chronicleStory.Children.Add(explanation); return;
            }
            for (int index = 0; index < chronicle.Count; index++)
            {
                int noteIndex = index; var item = chronicle[index];
                var section = new StackPanel { Margin = new Thickness(0, index == 0 ? 0 : 34, 0, 10), HorizontalAlignment = HorizontalAlignment.Stretch };
                AutomationProperties.SetAutomationId(section, NoteId("AircheckChronicleSection", index)); noteSections.Add(section);
                var words = new StackPanel { MaxWidth = 660, HorizontalAlignment = HorizontalAlignment.Left };
                string meta = String.Join("  ·  ", new[] { NoteValue(item, "when"), NoteValue(item, "place"), NoteValue(item, "status") }.Where(x => x.Length > 0));
                var when = Text(meta, 13, B("#d7bc8b"), true); when.Margin = new Thickness(0, 0, 0, 9);
                AutomationProperties.SetAutomationId(when, NoteId("AircheckChronicleWhen", index)); words.Children.Add(when);
                var title = Text(NoteValue(item, "title"), index == 0 ? 27 : 24, Ink, true); title.Margin = new Thickness(0, 0, 0, 11);
                title.Focusable = true; KeyboardNavigation.SetIsTabStop(title, false);
                AutomationProperties.SetAutomationId(title, NoteId("AircheckChronicleTitle", index));
                title.GotKeyboardFocus += delegate { entryIndex = noteIndex; title.Foreground = Accent; };
                title.LostKeyboardFocus += delegate { title.Foreground = Ink; };
                noteTitles.Add(title); words.Children.Add(title);
                var body = Text(NoteValue(item, "body"), 16, B("#dce2e7")); body.LineHeight = 24; body.Margin = new Thickness(0, 0, 0, 12);
                AutomationProperties.SetAutomationId(body, NoteId("AircheckChronicleBody", index)); words.Children.Add(body);
                int selected, cover; bool hasFrame = TryFrame(item, out selected), hasCover = TryFrameValue(item, "cover", out cover);
                if (!hasCover && hasFrame) { cover = selected; hasCover = true; }
                Image image = null;
                if (hasCover)
                {
                    try
                    {
                        image = new Image { Source = ReadFrame(cover), Stretch = Stretch.Uniform, MaxWidth = 360, HorizontalAlignment = HorizontalAlignment.Left };
                        AutomationProperties.SetAutomationId(image, NoteId("AircheckChronicleFrame", index));
                        AutomationProperties.SetName(image, "Кадр " + cover + " архивной записи WGN");
                    }
                    catch (Exception ex)
                    {
                        if (!(ex is IOException || ex is InvalidDataException || ex is NotSupportedException || ex is FormatException || ex is ArgumentException)) throw;
                    }
                }
                if (hasFrame)
                {
                    int target = selected; var action = MakeTextButton("Посмотреть в записи  →"); action.HorizontalAlignment = HorizontalAlignment.Left;
                    AutomationProperties.SetAutomationId(action, NoteId("AircheckOpenFrame", index));
                    action.Click += delegate { OpenFrame(target, action); }; words.Children.Add(action);
                }
                if (image != null)
                {
                    var art = new StackPanel { Margin = new Thickness(0, 2, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
                    art.Children.Add(image); var caption = Text("Запись WGN · 22 ноября 1987", 12, Muted);
                    caption.Margin = new Thickness(0, 5, 0, 0); art.Children.Add(caption);
                    var layout = new Grid(); layout.Children.Add(words); layout.Children.Add(art);
                    bool? wide = null;
                    Action fit = delegate {
                        bool useWide = chronicleScroll.ActualWidth >= 880;
                        if (wide == useWide) return; wide = useWide;
                        layout.ColumnDefinitions.Clear(); layout.RowDefinitions.Clear();
                        if (useWide)
                        {
                            layout.ColumnDefinitions.Add(new ColumnDefinition()); layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(382) });
                            Grid.SetRow(words, 0); Grid.SetColumn(words, 0); Grid.SetRow(art, 0); Grid.SetColumn(art, 1);
                            words.Margin = new Thickness(0, 0, 24, 0); art.Margin = new Thickness(0, 0, 0, 0); image.MaxHeight = 270;
                        }
                        else
                        {
                            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                            Grid.SetRow(words, 0); Grid.SetColumn(words, 0); Grid.SetRow(art, 1); Grid.SetColumn(art, 0);
                            words.Margin = new Thickness(0); art.Margin = new Thickness(0, 8, 0, 0); image.MaxHeight = 150;
                        }
                    };
                    chronicleScroll.SizeChanged += delegate { fit(); }; layout.Loaded += delegate { fit(); }; section.Children.Add(layout);
                }
                else section.Children.Add(words);
                var sourceEntries = NoteReferences(item);
                if (sourceEntries.Count > 0)
                {
                    var referenceList = new StackPanel(); var references = new Expander { Header = "Источники · " + sourceEntries.Count,
                        Foreground = Ink, FontSize = 15, Focusable = true, Content = referenceList, MaxWidth = 660,
                        HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
                    AutomationProperties.SetAutomationId(references, NoteId("AircheckReferences", index));
                    references.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                        if (e.Key == Key.Enter && !e.IsRepeat && Keyboard.Modifiers == ModifierKeys.None &&
                            (ReferenceEquals(e.OriginalSource, references) || e.OriginalSource is System.Windows.Controls.Primitives.ToggleButton))
                        { references.IsExpanded = !references.IsExpanded; e.Handled = true; }
                    };
                    for (int sourceIndex = 0; sourceIndex < sourceEntries.Count; sourceIndex++)
                    {
                        var entry = sourceEntries[sourceIndex]; string name = NoteValue(entry, "source"), info = NoteValue(entry, "note"), category = NoteValue(entry, "status");
                        var group = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
                        if (category.Length > 0) { var tag = Text(category, 12, B("#d7bc8b"), true); tag.Margin = new Thickness(0, 0, 0, 4); group.Children.Add(tag); }
                        var heading = Text(name, 15, Ink, true); AutomationProperties.SetAutomationId(heading, ReferenceId("AircheckReference", index, sourceIndex)); group.Children.Add(heading);
                        if (info.Length > 0) { var note = Text(info, 14, B("#bdc9d2")); note.LineHeight = 21; note.Margin = new Thickness(0, 5, 0, 6); group.Children.Add(note); }
                        var commands = new WrapPanel(); string url = NoteValue(entry, "url");
                        var notice = Text("", 13, Muted); notice.Margin = new Thickness(0, 5, 0, 0);
                        AutomationProperties.SetAutomationId(notice, ReferenceId("AircheckReferenceNotice", index, sourceIndex));
                        AutomationProperties.SetLiveSetting(notice, AutomationLiveSetting.Polite);
                        if (url.Length > 0)
                        {
                            var copy = MakeTextButton("Скопировать адрес"); copy.Margin = new Thickness(0, 2, 16, 2);
                            AutomationProperties.SetAutomationId(copy, ReferenceId("AircheckReferenceCopy", index, sourceIndex));
                            AutomationProperties.SetHelpText(copy, "Скопировать адрес: " + name);
                            string savedUrl = url; copy.Click += delegate {
                                try { Clipboard.SetText(savedUrl); notice.Text = "Адрес скопирован"; }
                                catch (System.Runtime.InteropServices.ExternalException) { notice.Text = "Не удалось скопировать адрес. Попробуйте ещё раз."; }
                            }; commands.Children.Add(copy);
                        }
                        int target;
                        if (TryFrame(entry, out target))
                        {
                            int savedFrame = target; var frameLink = MakeTextButton("К кадру записи  →"); frameLink.Margin = new Thickness(0, 2, 8, 2);
                            AutomationProperties.SetAutomationId(frameLink, ReferenceId("AircheckReferenceFrame", index, sourceIndex));
                            AutomationProperties.SetHelpText(frameLink, "Открыть кадр " + target + " записи WGN");
                            frameLink.Click += delegate { OpenFrame(savedFrame, frameLink); }; commands.Children.Add(frameLink);
                        }
                        if (commands.Children.Count > 0) group.Children.Add(commands);
                        group.Children.Add(notice); referenceList.Children.Add(group);
                    }
                    section.Children.Add(references);
                }
                chronicleStory.Children.Add(section);
            }
        }
        private bool TryFrame(Dictionary<string, object> item, out int value)
        {
            return TryFrameValue(item, "frame", out value);
        }
        private bool TryFrameValue(Dictionary<string, object> item, string key, out int value)
        {
            object raw;
            value = item.TryGetValue(key, out raw) && raw is int ? (int)raw : -1;
            return ready && value >= 0 && value < times.Length;
        }
        private void ShowView(bool chronicleView)
        {
            if (chronicleView) StopPlayback();
            showingChronicle = chronicleView; chroniclePage.Visibility = chronicleView ? Visibility.Visible : Visibility.Collapsed;
            recordPage.Visibility = chronicleView ? Visibility.Collapsed : Visibility.Visible;
            chronicleTab.Background = chronicleView ? B("#344658") : B("#212b36"); recordTab.Background = chronicleView ? B("#212b36") : B("#344658");
            AutomationProperties.SetItemStatus(chronicleTab, chronicleView ? "Выбрано" : "Не выбрано");
            AutomationProperties.SetItemStatus(recordTab, chronicleView ? "Не выбрано" : "Выбрано");
            bool linked = !chronicleView && frameOrigin != null;
            returnToNote.Visibility = linked ? Visibility.Visible : Visibility.Collapsed;
            returnToNote.Content = "←  К заметке  ·  Esc";
            close.Content = linked ? "Закрыть" : "Закрыть · Esc";
            if (!chronicleView && ready) graph.Focus();
        }
        private void OpenFrame(int target, FrameworkElement origin)
        {
            if (!ready || target < 0 || target >= times.Length) return;
            frameOrigin = origin; Seek(target); ShowView(false);
        }
        private void ReturnToNote()
        {
            var origin = frameOrigin; ShowView(true); frameOrigin = null;
            if (origin != null) Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { if (origin.IsVisible) { origin.BringIntoView(); origin.Focus(); } }));
        }
        private static string ArchivePath()
        {
            string installed = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "aircheck", "wgn09.air");
            if (File.Exists(installed)) return installed;
            string[] starts = { Environment.CurrentDirectory, AppDomain.CurrentDomain.BaseDirectory };
            foreach (string start in starts)
            {
                var dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    string candidate = Path.Combine(dir.FullName, "app", "assets", "aircheck", "wgn09.air");
                    if (File.Exists(candidate)) return candidate;
                    dir = dir.Parent;
                }
            }
            throw new FileNotFoundException("Файл записи не найден.");
        }
        private static int[] IntArray(object item)
        {
            // JavaScriptSerializer returns both ArrayList and object[] for nested JSON arrays.
            var values = item as IList;
            if (values == null) throw new InvalidDataException("Неверный индекс записи.");
            return values.Cast<object>().Select(Convert.ToInt32).ToArray();
        }
        private const int MaxIndexBytes = 64 * 1024, MaxFrameBytes = 256 * 1024;
        private const int MaxAudioBytes = 35 * 24000 * 2 + 4096;
        private static byte[] ReadEntry(ZipArchiveEntry entry, int limit)
        {
            if (entry == null || entry.Length <= 0 || entry.Length > limit) throw new InvalidDataException("Размер файла записи недопустим.");
            using (var stream = entry.Open()) using (var copy = new MemoryStream())
            {
                var buffer = new byte[8192]; int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (copy.Length + read > limit) throw new InvalidDataException("Файл записи превышает допустимый размер.");
                    copy.Write(buffer, 0, read);
                }
                if (copy.Length != entry.Length) throw new InvalidDataException("Файл записи неполон.");
                return copy.ToArray();
            }
        }
        private static void ValidateWave(byte[] bytes)
        {
            if (bytes.Length <= 44 || bytes.Length > MaxAudioBytes ||
                Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" || Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE" ||
                Encoding.ASCII.GetString(bytes, 12, 4) != "fmt " || Encoding.ASCII.GetString(bytes, 36, 4) != "data" ||
                BitConverter.ToUInt32(bytes, 4) != bytes.Length - 8 || BitConverter.ToUInt32(bytes, 16) != 16 ||
                BitConverter.ToUInt16(bytes, 20) != 1 || BitConverter.ToUInt16(bytes, 22) != 1 ||
                BitConverter.ToUInt32(bytes, 24) != 24000 || BitConverter.ToUInt32(bytes, 28) != 48000 ||
                BitConverter.ToUInt16(bytes, 32) != 2 || BitConverter.ToUInt16(bytes, 34) != 16 ||
                BitConverter.ToUInt32(bytes, 40) != bytes.Length - 44 || (bytes.Length - 44) % 2 != 0 ||
                bytes.Length - 44 > 35 * 24000 * 2)
                throw new InvalidDataException("Звук записи повреждён.");
        }
        private static void ValidateTimeline(int[] time, int[] sound, int[] brightness, int count, int duration)
        {
            if (duration <= 0 || duration > 35000 || count != 995 || time == null || sound == null || brightness == null ||
                time.Length != count || sound.Length != count || brightness.Length != count ||
                time.Any(n => n < 0 || n >= duration) || sound.Any(n => n < 0 || n > 255) || brightness.Any(n => n < 0 || n > 255))
                throw new InvalidDataException("Индекс кадров повреждён.");
            for (int i = 1; i < count; i++)
                if (time[i] <= time[i - 1]) throw new InvalidDataException("Время кадров повреждено.");
        }
        private void OpenArchive()
        {
            source = File.OpenRead(ArchivePath());
            if (source.Length <= 0 || source.Length > 995L * MaxFrameBytes + MaxIndexBytes + MaxAudioBytes + 4 * 1024 * 1024)
                throw new InvalidDataException("Размер архива недопустим.");
            archive = new ZipArchive(source, ZipArchiveMode.Read, true);
            if (archive.Entries.Count != 997) throw new InvalidDataException("Состав архива недопустим.");
            var entry = archive.GetEntry("index.json");
            if (archive.Entries.Count(item => item.FullName == "index.json") != 1 || archive.Entries.Count(item => item.FullName == "audio.wav") != 1)
                throw new InvalidDataException("Запись неполная.");
            var frameEntries = archive.Entries.Where(item => item.FullName.StartsWith("frames/", StringComparison.Ordinal)).ToArray();
            if (frameEntries.Length != 995 || frameEntries.Select(item => item.FullName).Distinct(StringComparer.Ordinal).Count() != 995 ||
                frameEntries.Any(item => item.Length <= 0 || item.Length > MaxFrameBytes))
                throw new InvalidDataException("Кадры записи повреждены.");
            for (int frameIndex = 0; frameIndex < 995; frameIndex++)
                if (archive.GetEntry("frames/" + frameIndex.ToString("0000") + ".jpg") == null) throw new InvalidDataException("Кадр отсутствует в записи.");
            var soundEntry = archive.GetEntry("audio.wav");
            if (soundEntry.Length <= 44 || soundEntry.Length > MaxAudioBytes) throw new InvalidDataException("Размер звука недопустим.");
            Dictionary<string, object> index;
            using (var stream = new MemoryStream(ReadEntry(entry, MaxIndexBytes), false)) using (var reader = new StreamReader(stream, Encoding.UTF8))
                index = new JavaScriptSerializer { MaxJsonLength = MaxIndexBytes }.Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
            if (Convert.ToInt32(index["version"]) != 1) throw new InvalidDataException("Неизвестный формат записи.");
            times = IntArray(index["timeMs"]); audio = IntArray(index["audio"]); luma = IntArray(index["luma"]);
            int count = Convert.ToInt32(index["frames"]); durationMs = Convert.ToInt32(index["durationMs"]);
            ValidateTimeline(times, audio, luma, count, durationMs);
            var lessons = index["lessons"] as IList;
            if (lessons == null || lessons.Count != 3) throw new InvalidDataException("Уроки записи отсутствуют.");
            titles = new string[3]; tasks = new string[3]; notes = new string[3]; targets = new int[3];
            for (int i = 0; i < 3; i++)
            {
                var item = lessons[i] as Dictionary<string, object>;
                if (item == null) throw new InvalidDataException("Урок записи повреждён.");
                titles[i] = Convert.ToString(item["title"]); tasks[i] = Convert.ToString(item["task"]);
                notes[i] = Convert.ToString(item["note"]); targets[i] = Convert.ToInt32(item["frame"]);
                if (targets[i] < 0 || targets[i] >= count || (i > 0 && targets[i] <= targets[i - 1]))
                    throw new InvalidDataException("Метки урока повреждены.");
            }
            recap = index.ContainsKey("recap") ? Convert.ToString(index["recap"]) : "";
        }
        private BitmapSource ReadFrame(int number)
        {
            var entry = archive.GetEntry("frames/" + number.ToString("0000") + ".jpg");
            if (entry == null) throw new InvalidDataException("Кадр отсутствует в записи.");
            using (var bytes = new MemoryStream(ReadEntry(entry, MaxFrameBytes), false))
            {
                var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = bytes; image.EndInit(); image.Freeze(); return image;
            }
        }
        private void RenderFrame()
        {
            picture.Source = ReadFrame(frame);
            graph.SetPosition(frame, targets, stage);
            position.Text = FormatTime(times[frame]) + "   ·   кадр " + frame.ToString("0000") + " / " + (times.Length - 1).ToString("0000");
        }
        internal static string FormatTime(int ms)
        {
            return String.Format("{0:00}:{1:00}.{2:000}", ms / 60000, (ms / 1000) % 60, ms % 1000);
        }
        private void Refresh()
        {
            bool finished = stage >= 3;
            lesson.Text = finished ? "РАЗБОР ЗАВЕРШЁН" : "ЭТАП  " + (stage + 1) + " / 3   ·   " + titles[stage].ToUpperInvariant();
            task.Text = finished ? "Границы врезки найдены" : tasks[stage];
            mark.Visibility = finished ? Visibility.Collapsed : Visibility.Visible;
            again.Visibility = finished ? Visibility.Visible : Visibility.Collapsed;
            milestones.Children.Clear();
            for (int i = 0; i < 3; i++)
            {
                string text = (i < stage ? "✓   " : i == stage ? "●   " : "○   ") + titles[i];
                var line = Text(text, 13, i < stage ? B("#9ecab5") : i == stage ? Accent : Muted, i == stage);
                line.Margin = new Thickness(0, 0, 0, 8); milestones.Children.Add(line);
            }
            explanation.Text = finished ? "IN  " + targets[1] + "   →   OUT  " + targets[2] + "\n" +
                (String.IsNullOrWhiteSpace(recap) ? "496 кадров  ·  16,55 с" : recap) :
                "Space — воспроизвести / стоп\n← → — кадр  ·  Shift + ← → — 30 кадров\nHome / End — начало / конец";
            status.Text = finished ? "Пересмотрите запись, повторите разбор или вернитесь к тренировкам." :
                "Начало записи чёрное: первый сигнал появится раньше изображения. Щёлкните по шкале для перехода.";
            play.Content = playing ? "■  Стоп" : "▶  Воспроизвести";
            graph.SetPosition(frame, targets, stage);
        }
        private void Seek(int value)
        {
            if (!ready) return;
            StopPlayback();
            int next = Math.Max(0, Math.Min(times.Length - 1, value));
            if (next != frame)
            {
                int previous = frame; frame = next;
                try { RenderFrame(); }
                catch (Exception) { frame = previous; PlaybackProblem("Не удалось прочитать этот кадр. Выберите другой момент."); }
            }
            Refresh();
        }
        private void MarkFrame()
        {
            if (!ready || !exercise.IsExpanded || stage >= 3) return;
            StopPlayback();
            if (frame != targets[stage])
            {
                misses++;
                feedback.Foreground = B("#e9b786");
                feedback.Text = frame < targets[stage] ? "Раньше нужного момента. Продвиньтесь вперёд." : "Позже нужного момента. Вернитесь назад.";
                if (misses >= 2) feedback.Text += "  Выберите место на графике и уточните стрелками.";
                Refresh(); return;
            }
            feedback.Foreground = B("#9ecab5");
            feedback.Text = String.IsNullOrWhiteSpace(notes[stage]) ? "Метка поставлена." : notes[stage];
            stage++; misses = 0; Refresh();
        }
        private void Restart()
        {
            StopPlayback(); stage = 0; misses = 0; feedback.Text = ""; Seek(0); Refresh();
        }
        private void OnKey(object sender, KeyEventArgs e)
        {
            if (e.IsRepeat && (e.Key == Key.Enter || e.Key == Key.Space || e.Key == Key.Escape))
            { e.Handled = true; return; }
            if (e.Key == Key.Escape)
            {
                if (!showingChronicle && frameOrigin != null) ReturnToNote(); else Close();
                e.Handled = true; return;
            }
            if (showingChronicle)
            {
                if (Keyboard.Modifiers == ModifierKeys.None && (e.Key == Key.PageDown || e.Key == Key.PageUp))
                {
                    if (e.Key == Key.PageDown) chronicleScroll.PageDown(); else chronicleScroll.PageUp();
                    e.Handled = true; return;
                }
                if (!e.IsRepeat && Keyboard.Modifiers == ModifierKeys.None && (e.Key == Key.Left || e.Key == Key.Right))
                { JumpNote(e.Key == Key.Left ? -1 : 1); e.Handled = true; }
                return;
            }
            if (!ready) return;
            if (Keyboard.FocusedElement is System.Windows.Controls.Primitives.ButtonBase &&
                Keyboard.FocusedElement != mark && (e.Key == Key.Space || e.Key == Key.Enter)) return;
            if (e.Key == Key.Space) { TogglePlayback(); e.Handled = true; return; }
            if (e.Key == Key.Enter || e.Key == Key.Return)
            {
                if (!exercise.IsExpanded) exercise.IsExpanded = true;
                else if (stage < 3) MarkFrame();
                e.Handled = true; return;
            }
            if (e.Key == Key.Home || e.Key == Key.End || e.Key == Key.Left || e.Key == Key.Right)
                graph.Focus();
            if (e.Key == Key.Home) { Seek(0); e.Handled = true; return; }
            if (e.Key == Key.End) { Seek(times.Length - 1); e.Handled = true; return; }
            if (e.Key != Key.Left && e.Key != Key.Right) return;
            int direction = e.Key == Key.Left ? -1 : 1;
            Seek(frame + direction * ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 30 : 1));
            e.Handled = true;
        }
        private sealed class PreparedAudio : IDisposable
        {
            internal MemoryStream Stream;
            internal SoundPlayer Player;
            public void Dispose() { if (Player != null) Player.Dispose(); if (Stream != null) Stream.Dispose(); }
        }
        private static PreparedAudio PrepareAudio(string path, int startMs)
        {
            byte[] original;
            using (var file = File.OpenRead(path)) using (var zip = new ZipArchive(file, ZipArchiveMode.Read))
            {
                if (zip.Entries.Count(item => item.FullName == "audio.wav") != 1) throw new InvalidDataException("Звук записи отсутствует.");
                original = ReadEntry(zip.GetEntry("audio.wav"), MaxAudioBytes);
            }
            ValidateWave(original);
            int offset = Math.Min(original.Length - 44, startMs * 48); offset -= offset % 2;
            int length = original.Length - 44 - offset;
            var bytes = new byte[44 + length]; Array.Copy(original, 0, bytes, 0, 44);
            Array.Copy(original, 44 + offset, bytes, 44, length);
            Array.Copy(BitConverter.GetBytes(36 + length), 0, bytes, 4, 4);
            Array.Copy(BitConverter.GetBytes(length), 0, bytes, 40, 4);
            var prepared = new PreparedAudio();
            try
            {
                prepared.Stream = new MemoryStream(bytes, false); prepared.Player = new SoundPlayer(prepared.Stream);
                prepared.Player.Load(); return prepared;
            }
            catch { prepared.Dispose(); throw; }
        }
        private void TogglePlayback()
        {
            if (!ready) return;
            if (playing || starting) { StopPlayback(); Refresh(); return; }
            if (frame == times.Length - 1)
            {
                int previous = frame; frame = 0;
                try { RenderFrame(); }
                catch (Exception) { frame = previous; StopPlayback(); PlaybackProblem("Не удалось прочитать кадр записи."); Refresh(); return; }
            }
            int startMs = frame == 0 ? 0 : times[frame], generation = ++playGeneration;
            string path;
            try { path = ArchivePath(); }
            catch (Exception) { PlaybackProblem("Файл записи недоступен. Хронику можно читать отдельно."); Refresh(); return; }
            starting = true; play.Content = "Подготовка звука…";
            Task.Run(() => PrepareAudio(path, startMs)).ContinueWith(result => Dispatcher.BeginInvoke(new Action(delegate
            {
                PreparedAudio prepared = result.Status == TaskStatus.RanToCompletion ? result.Result : null;
                if (result.IsFaulted) { var ignored = result.Exception; }
                if (closed || generation != playGeneration || !IsActive)
                { if (prepared != null) prepared.Dispose(); return; }
                starting = false;
                if (prepared != null)
                {
                    sound = prepared.Player; soundStream = prepared.Stream;
                    try { sound.Play(); }
                    catch { DisposeSound(); PlaybackProblem("Не удалось включить звук. Можно продолжить покадровый разбор."); }
                }
                else
                {
                    PlaybackProblem("Не удалось включить звук. Можно продолжить покадровый разбор.");
                }
                playbackStartMs = startMs; watch.Restart(); playing = true; timer.Start(); Refresh();
            })));
        }
        private void AdvancePlayback()
        {
            if (!playing) return;
            long now = playbackStartMs + watch.ElapsedMilliseconds;
            // Include the tail of audio after the last decoded frame.
            if (now >= durationMs)
            {
                int previous = frame; frame = times.Length - 1;
                try { RenderFrame(); }
                catch (Exception) { frame = previous; PlaybackProblem("Не удалось прочитать последний кадр записи."); }
                StopPlayback(); Refresh(); return;
            }
            int found = Array.BinarySearch(times, (int)now);
            int current = found >= 0 ? found : Math.Max(0, ~found - 1);
            if (current != frame)
            {
                int previous = frame; frame = current;
                try { RenderFrame(); }
                catch (Exception) { frame = previous; StopPlayback(); PlaybackProblem("Не удалось прочитать кадр записи."); Refresh(); }
            }
        }
        private void PlaybackProblem(string message)
        {
            feedback.Foreground = B("#e9b786"); feedback.Text = message; playbackNotice.Text = message;
        }
        private void DisposeSound()
        {
            if (sound != null) { try { sound.Stop(); } catch (Exception) { } sound.Dispose(); sound = null; }
            if (soundStream != null) { soundStream.Dispose(); soundStream = null; }
        }
        private void StopPlayback()
        {
            playGeneration++; starting = false; timer.Stop(); watch.Stop(); playing = false; DisposeSound();
            play.Content = "▶  Воспроизвести";
        }
    }

    internal sealed class AircheckGraphPeer : FrameworkElementAutomationPeer
    {
        internal AircheckGraphPeer(AircheckGraph owner) : base(owner) { }
        protected override string GetClassNameCore() { return "AircheckGraph"; }
        protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.Custom; }
    }

    internal sealed class AircheckGraph : FrameworkElement
    {
        private int[] times, audio, luma, targets;
        private int current, stage;
        internal event Action<int> Seek;
        internal void SetData(int[] times, int[] audio, int[] luma)
        { this.times = times; this.audio = audio; this.luma = luma; InvalidateVisual(); }
        internal void SetPosition(int current, int[] targets, int stage)
        { this.current = current; this.targets = targets; this.stage = stage; InvalidateVisual(); }
        protected override AutomationPeer OnCreateAutomationPeer() { return new AircheckGraphPeer(this); }
        protected override void OnIsKeyboardFocusedChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnIsKeyboardFocusedChanged(e);
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle((Brush)new BrushConverter().ConvertFromString("#161b22"), null, new Rect(0, 0, w, h));
            if (times == null || w < 1 || h < 1) return;
            var divider = new Pen((Brush)new BrushConverter().ConvertFromString("#303b47"), 1);
            dc.DrawLine(divider, new Point(0, h / 2), new Point(w, h / 2));
            var audioPen = new Pen((Brush)new BrushConverter().ConvertFromString("#80aeca"), 1);
            var lumaPen = new Pen((Brush)new BrushConverter().ConvertFromString("#c9a773"), 1);
            int pixels = Math.Max(1, (int)w);
            for (int x = 0; x < pixels; x++)
            {
                int start = (int)((long)x * times.Length / pixels), end = Math.Max(start + 1, (int)((long)(x + 1) * times.Length / pixels));
                int a = 0, l = 0;
                for (int j = start; j < Math.Min(end, times.Length); j++) { a = Math.Max(a, audio[j]); l = Math.Max(l, luma[j]); }
                dc.DrawLine(audioPen, new Point(x, h / 2 - 3), new Point(x, h / 2 - 3 - a / 255.0 * (h / 2 - 8)));
                dc.DrawLine(lumaPen, new Point(x, h - 3), new Point(x, h - 3 - l / 255.0 * (h / 2 - 8)));
            }
            if (targets != null)
            {
                var done = new Pen((Brush)new BrushConverter().ConvertFromString("#9ecab5"), 2);
                for (int i = 0; i < Math.Min(stage, targets.Length); i++)
                { double x = w * times[targets[i]] / times[times.Length - 1]; dc.DrawLine(done, new Point(x, 0), new Point(x, 6)); }
            }
            double cursor = w * times[current] / times[times.Length - 1];
            dc.DrawLine(new Pen(Brushes.White, 1.5), new Point(cursor, 0), new Point(cursor, h));
            if (IsKeyboardFocused && w > 2 && h > 2)
                dc.DrawRectangle(null, new Pen(Brushes.Wheat, 2), new Rect(1, 1, w - 2, h - 2));
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (times == null || ActualWidth <= 0 || Seek == null) return;
            double fraction = Math.Max(0, Math.Min(1, e.GetPosition(this).X / ActualWidth));
            int ms = (int)Math.Round(fraction * times[times.Length - 1]);
            int found = Array.BinarySearch(times, ms), index = found >= 0 ? found : Math.Min(times.Length - 1, ~found);
            if (index > 0 && Math.Abs(times[index - 1] - ms) < Math.Abs(times[index] - ms)) index--;
            Focus(); Seek(index); e.Handled = true;
        }
    }
}
