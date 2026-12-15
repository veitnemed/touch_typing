using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private const string SerialPage = "Второе включение";
        private bool selectionSerialRoute, selectionSerialStartedComplete;
        private bool SerialReplay
        {
            get
            {
                var story = selectionState.D("story");
                return selectionSerialRoute && (story.D("replay").Exists ? story.B("replay") : selectionSerialStartedComplete);
            }
        }
        private bool SerialChapterNewlyCompleted { get { return selectionSerialRoute && !SerialReplay && selectionState.D("story").B("complete"); } }
        private int serialPreviousDuration;
        private Button serialEntryButton;
        private bool serialFolderReturnFocus;

        private void BackFromSerial()
        {
            ReturnToLiveCatalog();
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { if (!selectionRunning && page == LivePage && serialEntryButton != null && serialEntryButton.IsVisible) serialEntryButton.Focus(); }));
        }

        private void OpenSerial()
        {
            if (active || selectionRunning || !EnsureMenuEngine()) return;
            var catalog = Request("lab-catalog", "desktopProfile", labDesktopProfile, "menuOnly", true);
            var serial = catalog.D("serial");
            if (!serial.Exists) { SetNotice("История пока недоступна. Попробуйте открыть её позже."); return; }
            page = SerialPage; beginControl = null;
            var main = new StackPanel { MaxWidth = 1120, Margin = new Thickness(24, 16, 24, 36) };
            var folder = serial.D("folder");
            var folderItems = folder.Items("items").Where(item => !String.IsNullOrWhiteSpace(item.S("title")) || !String.IsNullOrWhiteSpace(item.S("tag"))).ToArray();
            Button folderButton = null;
            var navigation = new WrapPanel();
            var back = ActionButton("‹  К списку Live", BackFromSerial);
            back.HorizontalAlignment = HorizontalAlignment.Left; back.Margin = new Thickness(0, 0, 12, 0);
            AutomationProperties.SetAutomationId(back, "SerialBack"); navigation.Children.Add(back);
            if (folderItems.Length > 0)
            {
                folderButton = ReferenceButton(delegate { OpenSerialFolder(folder); }, 3);
                folderButton.Background = Brushes.Transparent; folderButton.BorderThickness = new Thickness(0);
                folderButton.Padding = new Thickness(6, 6, 6, 6); folderButton.Content = ReferenceLabel("Папка смены →", 13, ReferenceAccent, true);
                AutomationProperties.SetAutomationId(folderButton, "SerialFolderOpen");
                AutomationProperties.SetName(folderButton, "Папка смены");
                AutomationProperties.SetHelpText(folderButton, "Собранные материалы: " + folderItems.Length);
                navigation.Children.Add(folderButton);
            }
            main.Children.Add(navigation);
            var hero = new Grid { Height = 248, Margin = new Thickness(0, 12, 0, 0), Background = Ui.Brush("#101D2D"), ClipToBounds = true };
            var photo = SerialPhoto();
            if (photo != null) hero.Background = new ImageBrush(photo) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
            var shade = new Border { Background = new LinearGradientBrush(Color.FromArgb(230, 7, 13, 23), Color.FromArgb(0, 7, 13, 23), 0), IsHitTestVisible = false };
            hero.Children.Add(shade);
            var intro = new StackPanel { Margin = new Thickness(28, 22, 0, 18), Width = 430, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            var date = ReferenceLabel(serial.S("dateline") + "  ·  Вымышленная история", 13, Ui.Brush("#D0D9E5"), true); date.TextWrapping = TextWrapping.Wrap; intro.Children.Add(date);
            var title = ReferenceLabel(serial.S("title", SerialPage), 32, Brushes.White, true); title.TextWrapping = TextWrapping.Wrap; title.Margin = new Thickness(0, 8, 0, 0);
            AutomationProperties.SetAutomationId(title, "SerialTitle"); intro.Children.Add(title);
            var lead = ReferenceLabel(serial.S("lead"), 18, Ui.Brush("#F4F2EF"), false); lead.TextWrapping = TextWrapping.Wrap; lead.Margin = new Thickness(0, 12, 0, 0);
            AutomationProperties.SetAutomationId(lead, "SerialLead"); intro.Children.Add(lead); hero.Children.Add(intro);
            hero.SizeChanged += delegate { intro.Width = Math.Max(180, Math.Min(430, hero.ActualWidth * .47)); };
            main.Children.Add(hero);
            string summary = serial.S("summary");
            if (!String.IsNullOrWhiteSpace(summary))
            {
                var text = ReferenceLabel(summary, 15, ReferenceText, false); text.TextWrapping = TextWrapping.Wrap;
                text.Margin = new Thickness(2, 15, 2, 0); AutomationProperties.SetAutomationId(text, "SerialSummary"); main.Children.Add(text);
            }
            var chapters = serial.Items("chapters").ToArray(); string current = serial.S("current");
            var currentChapter = chapters.FirstOrDefault(c => c.S("id") == current && c.B("available"));
            if (currentChapter == null) currentChapter = chapters.FirstOrDefault(c => c.B("available"));
            Button primary = null;
            var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 0) };
            if (currentChapter != null)
            {
                string id = currentChapter.S("id"); bool alreadyComplete = currentChapter.B("complete");
                string label = (serial.B("finished") ? "Повторить главу " : currentChapter.I("collected") > 0 ? "Продолжить главу " : "Начать главу ") + currentChapter.I("index");
                primary = ActionButton(label, delegate { StartSerialChapter(id, alreadyComplete); }, true);
                SerialPrimary(primary);
                primary.HorizontalAlignment = HorizontalAlignment.Left; primary.Margin = new Thickness(0, 16, 0, 16);
                AutomationProperties.SetAutomationId(primary, "SerialStart");
                AutomationProperties.SetHelpText(primary, currentChapter.S("title") + " · 10 минут"); actions.Children.Add(primary);
            }
            if (actions.Children.Count > 0) main.Children.Add(actions);
            var list = new StackPanel(); AutomationProperties.SetAutomationId(list, "SerialChapters"); main.Children.Add(list);
            var chapterRows = new System.Collections.Generic.List<Button>();
            foreach (var chapter in chapters)
            {
                string id = chapter.S("id"); bool available = chapter.B("available"), complete = chapter.B("complete");
                var row = ReferenceButton(delegate { StartSerialChapter(id, complete); }, 6);
                row.HorizontalContentAlignment = HorizontalAlignment.Stretch; row.Padding = new Thickness(12, 8, 12, 8);
                row.Margin = new Thickness(0, 0, 0, 4); row.IsEnabled = available; row.Focusable = available;
                row.Background = Brushes.Transparent; row.BorderBrush = ReferenceEdge; row.BorderThickness = new Thickness(0, 0, 0, 1);
                var content = new Grid(); content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
                content.ColumnDefinitions.Add(new ColumnDefinition()); content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var icon = SerialIcon(chapter.S("icon"), available ? ReferenceAccent : ReferenceMuted);
                icon.Width = 22; icon.Height = 22; icon.VerticalAlignment = VerticalAlignment.Center; content.Children.Add(icon);
                var body = new StackPanel(); Grid.SetColumn(body, 1);
                string heading = available ? chapter.I("index") + ".  " + chapter.S("title") : "Глава " + chapter.I("index") + " · закрыта";
                var headingText = ReferenceLabel(heading, 15, ReferenceText, true); headingText.TextWrapping = TextWrapping.Wrap; body.Children.Add(headingText);
                string sub = available ? (!String.IsNullOrWhiteSpace(chapter.S("receipt")) ? chapter.S("receipt") : chapter.S("skill")) : "";
                if (!String.IsNullOrWhiteSpace(sub)) { var subtitle = ReferenceLabel(sub, 13, ReferenceMuted, false); subtitle.TextWrapping = TextWrapping.Wrap; body.Children.Add(subtitle); }
                content.Children.Add(body);
                FrameworkElement status;
                if (available) status = ReferenceLabel(chapter.S("time") + "  ·  " + chapter.I("collected") + "/" + chapter.I("required"), 13, ReferenceMuted, false);
                else
                {
                    var locked = SerialIcon("M 7,10 L 7,7 C 7,1 17,1 17,7 L 17,10 M 5,10 L 19,10 L 19,21 L 5,21 Z", ReferenceMuted);
                    locked.Width = 14; locked.Height = 14; status = locked;
                }
                status.Margin = new Thickness(12, 0, 0, 0); status.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(status, 2); content.Children.Add(status);
                row.Content = content; AutomationProperties.SetAutomationId(row, "SerialChapter-" + chapter.I("index"));
                AutomationProperties.SetName(row, heading + (sub.Length > 0 ? ". " + sub : "") + (available ? ". " + chapter.I("collected") + " из " + chapter.I("required") : ""));
                list.Children.Add(row); chapterRows.Add(row);
            }
            var scroll = new ScrollViewer { Content = main, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            AutomationProperties.SetAutomationId(scroll, "SerialPage"); KeyboardNavigation.SetTabNavigation(scroll, KeyboardNavigationMode.Cycle);
            Action updateScale = delegate { AutomationProperties.SetHelpText(scroll, "Масштаб: " + uiScale.Factor.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)); };
            scroll.SizeChanged += delegate {
                bool compact = scroll.ActualHeight < 650;
                hero.Height = compact ? 146 : 248;
                title.FontSize = compact ? 26 : 32; lead.FontSize = compact ? 15 : 18;
                intro.Margin = compact ? new Thickness(22, 12, 0, 12) : new Thickness(28, 22, 0, 18);
                if (primary != null) primary.Margin = compact ? new Thickness(0, 10, 0, 10) : new Thickness(0, 16, 0, 16);
                foreach (var row in chapterRows) { row.Padding = compact ? new Thickness(12, 5, 12, 5) : new Thickness(12, 8, 12, 8); row.Margin = compact ? new Thickness(0, 0, 0, 1) : new Thickness(0, 0, 0, 4); }
                updateScale();
            }; updateScale();
            ApplyLiveScrollStyle(scroll); center.Content = scroll; UpdateHeader();
            bool returnToFolder = serialFolderReturnFocus; serialFolderReturnFocus = false;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate {
                if (!selectionRunning && ReferenceEquals(center.Content, scroll))
                {
                    if (returnToFolder && folderButton != null) folderButton.Focus();
                    else if (primary != null) primary.Focus(); else back.Focus();
                }
            }));
        }

        private static void SerialPrimary(Button button)
        {
            button.Background = SystemParameters.HighContrast ? SystemColors.HighlightBrush : LivePalette.Paint("#C2B2F4", "#69478E");
            button.BorderBrush = button.Background;
            button.Foreground = SystemParameters.HighContrast ? SystemColors.HighlightTextBrush : LivePalette.Paint("#160C20", "#FFFFFF");
        }

        private static FrameworkElement SerialIcon(string path, Brush ink)
        {
            try
            {
                if (String.IsNullOrWhiteSpace(path)) throw new FormatException();
                return new System.Windows.Shapes.Path { Data = Geometry.Parse(path), Stroke = ink, StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Stretch = Stretch.Uniform, IsHitTestVisible = false };
            }
            catch (Exception) { return new TextBlock { Text = "•", FontSize = 20, Foreground = ink, IsHitTestVisible = false }; }
        }

        private static BitmapSource SerialPhoto()
        {
            foreach (string relative in new[] { "web/night.jpg", "assets/web/night.jpg" })
            {
                string path = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, relative.Replace('/', System.IO.Path.DirectorySeparatorChar));
                if (!File.Exists(path)) continue;
                try { var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.UriSource = new Uri(path, UriKind.Absolute); image.EndInit(); image.Freeze(); return image; }
                catch (Exception) { }
            }
            return null;
        }

        private void StartSerialChapter(string id, bool alreadyComplete)
        {
            if (selectionRunning || String.IsNullOrWhiteSpace(id)) return;
            serialPreviousDuration = livePracticeSeconds; livePracticeSeconds = 600;
            selectionSerialRoute = true; selectionSerialStartedComplete = alreadyComplete; selectionAvailableIds.Clear();
            StartSelection(id);
            if (!selectionRunning) { selectionSerialRoute = false; livePracticeSeconds = serialPreviousDuration; }
        }
    }
}
