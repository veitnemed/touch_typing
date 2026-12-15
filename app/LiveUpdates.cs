using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace TouchTypingStudio
{
    // The bundled engine owns release discovery, validation and the atomic install.
    // This client belongs to the window so navigating away cannot restart a transfer.
    internal sealed class WindowsAppUpdates : IDisposable
    {
        private static readonly string ApplicationPath = Assembly.GetExecutingAssembly().Location;
        internal static readonly string Current = ExecutableVersion(ApplicationPath);
        internal static readonly string DisplayVersion = ProductVersion(ApplicationPath);
        private static readonly bool Preview = DisplayVersion != Current;
        private static readonly string Engine = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "engine", "TouchTyping.Engine.exe");
        internal string State { get; private set; }
        internal string Target { get; private set; }
        internal string Message { get; private set; }
        internal double Received { get; private set; }
        internal double Total { get; private set; }
        internal bool RetryDownload { get; private set; }
        internal event Action Changed;
        private CancellationTokenSource pending;
        private bool disposed, autoChecked;

        internal WindowsAppUpdates() { State = Preview ? "preview" : "idle"; }

        private static string ExecutableVersion(string path)
        {
            var file = FileVersionInfo.GetVersionInfo(path);
            return new Version(file.FileMajorPart, file.FileMinorPart, file.FileBuildPart).ToString(3);
        }

        private static string ProductVersion(string path)
        {
            string version = (FileVersionInfo.GetVersionInfo(path).ProductVersion ?? "").Split('+')[0];
            return version.StartsWith(Current + "-beta.", StringComparison.Ordinal) ? version : Current;
        }

        internal static bool IsolatedStartup(bool verify)
        {
            return verify || Environment.GetCommandLineArgs().Contains("--qa") ||
                !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_DATA_ROOT")) ||
                !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NABIRASHKA_DEV_PROFILE")) ||
                Environment.GetEnvironmentVariable("NABIRASHKA_QA_NO_HANDOFF") == "1";
        }

        private const string HandoffVariable = "NABIRASHKA_WINDOW_READY";
        private static string EventName(Guid ticket) { return @"Local\Nabirashka-window-" + ticket.ToString("N"); }
        private static EventWaitHandle parentReady;
        internal static bool IsHandoff { get { return parentReady != null; } }

        internal static void AcceptHandoff()
        {
            string value = Environment.GetEnvironmentVariable(HandoffVariable);
            if (value == null) return;
            Environment.SetEnvironmentVariable(HandoffVariable, null);
            Guid ticket;
            if (!Guid.TryParseExact(value, "N", out ticket)) return;
            try { parentReady = EventWaitHandle.OpenExisting(EventName(ticket)); }
            catch (WaitHandleCannotBeOpenedException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal static void SignalWindowReady()
        {
            if (parentReady == null) return;
            parentReady.Set();
            parentReady.Dispose();
            parentReady = null;
        }

        private static async Task<Data> Command(string arguments, Action<Data> progress, CancellationToken token)
        {
            var start = new ProcessStartInfo(Engine, "--app-update " + arguments) {
                WorkingDirectory = Path.GetDirectoryName(Engine), UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8
            };
            using (var child = Process.Start(start))
            using (token.Register(delegate {
                try { if (!child.HasExited) child.Kill(); } catch (InvalidOperationException) { } catch (Win32Exception) { }
            }))
            {
                child.StandardInput.Close();
                var json = new JavaScriptSerializer();
                Data last = Data.Empty;
                string line;
                while ((line = await child.StandardOutput.ReadLineAsync().ConfigureAwait(false)) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    token.ThrowIfCancellationRequested();
                    last = new Data(json.DeserializeObject(line));
                    if (last.S("state") == "error") throw new IOException(last.S("message", "Не удалось выполнить обновление."));
                    if (progress != null) progress(last);
                }
                token.ThrowIfCancellationRequested();
                child.WaitForExit();
                if (child.ExitCode != 0 || !last.Exists)
                    throw new IOException("Служба обновлений завершила работу. Попробуйте ещё раз.");
                return last;
            }
        }

        private static string QuoteArgument(string value)
        {
            var text = new StringBuilder("\"");
            int slashes = 0;
            foreach (char ch in value)
            {
                if (ch == '\\') { slashes++; continue; }
                text.Append('\\', ch == '"' ? slashes * 2 + 1 : slashes);
                text.Append(ch);
                slashes = 0;
            }
            return text.Append('\\', slashes * 2).Append('"').ToString();
        }

        private static void StopChild(Process child)
        {
            try { if (!child.HasExited) child.Kill(); } catch (InvalidOperationException) { } catch (Win32Exception) { }
        }

        private static Process LaunchWhenReady(Data reply, string[] arguments, CancellationToken token)
        {
            string path = reply.S("entry"), version = reply.S("version");
            Version target;
            if (reply.S("state") != "ready" || !Version.TryParse(version, out target) ||
                target <= new Version(Current) || !Path.IsPathRooted(path) || !File.Exists(path) ||
                ExecutableVersion(path) != version) return null;
            var start = new ProcessStartInfo(path, string.Join(" ", arguments.Select(QuoteArgument))) {
                WorkingDirectory = Path.GetDirectoryName(path), UseShellExecute = false
            };
            Guid ticket = Guid.NewGuid();
            start.EnvironmentVariables[HandoffVariable] = ticket.ToString("N");
            using (var ready = new EventWaitHandle(false, EventResetMode.ManualReset, EventName(ticket)))
            {
                token.ThrowIfCancellationRequested();
                var next = Process.Start(start);
                bool accepted = false;
                try
                {
                    var watch = Stopwatch.StartNew();
                    while (watch.Elapsed < TimeSpan.FromSeconds(25) && !next.HasExited)
                    {
                        token.ThrowIfCancellationRequested();
                        // Only the new main window signals this event, after ContentRendered.
                        // An engine subprocess, crash dialog or startup probe cannot acknowledge it.
                        if (!ready.WaitOne(80)) continue;
                        if (next.WaitForExit(250)) break;
                        token.ThrowIfCancellationRequested();
                        accepted = true;
                        return next;
                    }
                    return null;
                }
                finally
                {
                    if (!accepted) { StopChild(next); next.Dispose(); }
                }
            }
        }

        internal static bool ForwardInstalled(string[] arguments)
        {
            if (Preview) return false;
            string local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            if (string.IsNullOrWhiteSpace(local) || !Path.IsPathRooted(local))
                local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!File.Exists(Path.Combine(local, "Nabirashka", "updates", "current.json"))) return false;
            try
            {
                using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60)))
                {
                    var installed = Command("resolve " + Current, null, timeout.Token).GetAwaiter().GetResult();
                    using (var next = LaunchWhenReady(installed, arguments, timeout.Token)) return next != null;
                }
            }
            catch (Exception ex) { if (!ExpectedFailure(ex)) throw; return false; }
        }

        private static bool ExpectedFailure(Exception ex)
        {
            return ex is IOException || ex is Win32Exception || ex is UnauthorizedAccessException ||
                ex is InvalidOperationException || ex is ArgumentException || ex is OperationCanceledException;
        }

        private void Notify()
        {
            var changed = Changed;
            if (!disposed && changed != null) changed();
        }

        internal bool CanCancel { get { return pending != null && (State == "checking" || State == "downloading"); } }
        internal bool Busy { get { return pending != null; } }
        internal void Cancel() { if (CanCancel) pending.Cancel(); }
        internal void Check() { Run(false, false); }
        internal void Download() { Run(true, false); }
        internal void OnStartup(bool verify)
        {
            if (Preview || autoChecked || IsolatedStartup(verify) || Environment.GetEnvironmentVariable("NABIRASHKA_UPDATE_OFFLINE") == "1" ||
                !File.Exists(Engine)) return;
            autoChecked = true;
            Run(false, true);
        }

        private async void Run(bool download, bool quiet)
        {
            if (Preview || pending != null || disposed) return;
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NABIRASHKA_DEV_PROFILE")))
            {
                State = "error";
                Message = "Обновления доступны в стабильной сборке.";
                Notify();
                return;
            }
            string target = Target;
            if (download && string.IsNullOrEmpty(target)) return;
            var ui = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            using (var userCancel = new CancellationTokenSource())
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(userCancel.Token))
            {
                pending = userCancel;
                RetryDownload = download;
                timeout.CancelAfter(TimeSpan.FromSeconds(download ? 510 : 35));
                State = download ? "downloading" : "checking";
                Message = "";
                Received = Total = 0;
                Notify();
                try
                {
                    // Await without blocking the dispatcher; individual progress events are
                    // ordered and bounded even if the user switches pages while downloading.
                    Action<Data> progress = row => {
                        string phase = row.S("state");
                        if (phase != "downloading" && phase != "verifying" && phase != "installing") return;
                        if (ui.HasShutdownStarted || disposed) return;
                        ui.Invoke(delegate {
                            if (disposed || userCancel.IsCancellationRequested) return;
                            State = phase;
                            if (phase == "downloading") { Received = row.N("received"); Total = row.N("total"); }
                            Notify();
                        });
                    };
                    Data reply = await Command(download ? "download " + Current + " " + target : "check " + Current,
                        download ? progress : null, timeout.Token);
                    if (disposed) return;
                    string state = reply.S("state");
                    Version reported;
                    if (!Version.TryParse(reply.S("version"), out reported) || reported.Revision >= 0 || reported.Build < 0 ||
                        (download ? state != "ready" : state != "current" && state != "available") ||
                        (state != "current" && reported <= new Version(Current)))
                        throw new IOException("Служба обновлений вернула неизвестный результат.");
                    State = state;
                    Target = state == "current" ? "" : reported.ToString(3);
                }
                catch (Exception ex)
                {
                    if (!ExpectedFailure(ex)) throw;
                    if (disposed) return;
                    if (userCancel.IsCancellationRequested) State = string.IsNullOrEmpty(Target) ? "idle" : "available";
                    else
                    {
                        State = quiet ? "idle" : "error";
                        Message = timeout.IsCancellationRequested ? "Истекло время ожидания. Проверьте подключение и повторите." :
                            ex is Win32Exception ? "Служба обновлений недоступна. Проверьте папку engine рядом с программой." : ex.Message;
                    }
                }
                finally { pending = null; Notify(); }
            }
        }

        internal async void Restart(Func<bool> mayRestart, Action close)
        {
            if (Busy || disposed || (State != "ready" && State != "launch-error") || !mayRestart()) return;
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60)))
            {
                pending = timeout;
                State = "restarting";
                Notify();
                try
                {
                    var reply = await Command("resolve " + Current, null, timeout.Token);
                    if (disposed || !mayRestart()) return;
                    string[] arguments = Environment.GetCommandLineArgs().Skip(1).ToArray();
                    using (var next = await Task.Run(() => LaunchWhenReady(reply, arguments, timeout.Token)))
                    {
                        if (next == null) throw new IOException("Новая версия не смогла открыть основное окно. Можно продолжить в версии " + Current + ".");
                        if (disposed || !mayRestart()) { StopChild(next); return; }
                        close();
                    }
                }
                catch (Exception ex)
                {
                    if (!ExpectedFailure(ex)) throw;
                    if (!disposed) { State = "launch-error"; Message = ex.Message; }
                }
                finally
                {
                    pending = null;
                    if (State == "restarting") State = "ready";
                    Notify();
                }
            }
        }

        public void Dispose()
        {
            disposed = true;
            if (pending != null) pending.Cancel();
        }
    }

    internal sealed class AppUpdateCard : Border
    {
        private readonly WindowsAppUpdates model;
        private readonly Func<bool> mayRestart, allowMotion;
        private readonly Action close;
        private readonly TextBlock status, detail, transfer;
        private readonly Button action, secondary;
        private readonly ProgressBar progress;
        private bool moving;

        internal AppUpdateCard(WindowsAppUpdates model, Func<bool> mayRestart, Action close, Func<bool> allowMotion = null)
        {
            this.model = model;
            this.mayRestart = mayRestart;
            this.close = close;
            this.allowMotion = allowMotion;
            bool contrast = SystemParameters.HighContrast;
            Background = contrast ? SystemColors.WindowBrush : LiveStudio.ArcadePanelFill;
            BorderBrush = contrast ? SystemColors.WindowTextBrush : LiveStudio.ArcadePanelEdge;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(10);
            Padding = new Thickness(22, 18, 22, 17);
            Margin = new Thickness(0, 12, 0, 0);
            var content = new StackPanel();
            Child = content;
            var meta = Copy("Nabirashka  " + WindowsAppUpdates.DisplayVersion + "   /   Windows x64", 13, LiveArcadeStyle.Muted);
            meta.FontFamily = LiveArcadeStyle.Mono;
            string revision = Environment.GetEnvironmentVariable("NABIRASHKA_BUILD_SHA");
            string stamp = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BUILD_SHA");
            if (string.IsNullOrEmpty(revision) && File.Exists(stamp)) revision = File.ReadAllText(stamp).Trim();
            if (!string.IsNullOrEmpty(revision)) meta.ToolTip = revision;
            content.Children.Add(meta);
            status = Copy("", 24, LiveArcadeStyle.Ink);
            status.Margin = new Thickness(0, 6, 0, 3);
            status.FontWeight = FontWeights.SemiBold;
            status.Focusable = true;
            KeyboardNavigation.SetIsTabStop(status, false);
            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.IsRepeat && (e.Key == Key.Enter || e.Key == Key.Space)) e.Handled = true;
            };
            AutomationProperties.SetAutomationId(status, "AppUpdateStatus");
            AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
            content.Children.Add(status);
            detail = Copy("", 14, LiveArcadeStyle.Muted);
            detail.Margin = new Thickness(0, 3, 0, 4);
            content.Children.Add(detail);
            progress = TransferBar(contrast);
            content.Children.Add(progress);
            transfer = Copy("", 14, LiveArcadeStyle.Ink);
            transfer.FontFamily = LiveArcadeStyle.Mono;
            transfer.Margin = new Thickness(0, 0, 0, 4);
            AutomationProperties.SetAutomationId(transfer, "AppUpdateTransfer");
            content.Children.Add(transfer);
            var controls = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            action = Ui.Button("", MainAction, true);
            secondary = Ui.Button("", delegate { if (model.CanCancel) model.Cancel(); else model.Check(); });
            action.Background = contrast ? SystemColors.HighlightBrush : LivePalette.Paint("#CEAFF3", "#67449D");
            action.Foreground = contrast ? SystemColors.HighlightTextBrush : LivePalette.Paint("#251637", "#FFFFFF");
            action.BorderBrush = action.Background;
            secondary.Background = Background;
            secondary.Foreground = LiveArcadeStyle.Ink;
            secondary.BorderBrush = BorderBrush;
            AutomationProperties.SetAutomationId(action, "AppUpdateAction");
            AutomationProperties.SetAutomationId(secondary, "AppUpdateCancel");
            controls.Children.Add(action);
            controls.Children.Add(secondary);
            content.Children.Add(controls);
            Loaded += delegate { model.Changed += Refresh; Refresh(); };
            Unloaded += delegate { model.Changed -= Refresh; SetMotion(false); };
            Refresh();
        }

        private static TextBlock Copy(string text, int size, Brush color)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = color, FontFamily = LiveUiFont.Sans,
                TextWrapping = TextWrapping.Wrap };
        }

        private static ProgressBar TransferBar(bool contrast)
        {
            var fill = new LinearGradientBrush { StartPoint = new Point(0, .5), EndPoint = new Point(1, .5) };
            fill.GradientStops.Add(LivePalette.Stop("#8ADFE8", "#13768B", 0));
            fill.GradientStops.Add(LivePalette.Stop("#C49AFF", "#7851AE", .65));
            fill.GradientStops.Add(LivePalette.Stop("#F3C8FB", "#A44293", 1));
            var bar = new ProgressBar { Height = 14, Minimum = 0, Maximum = 100, Margin = new Thickness(0, 12, 0, 6),
                Foreground = contrast ? SystemColors.HighlightBrush : (Brush)fill,
                Background = contrast ? SystemColors.WindowBrush : LivePalette.Paint("#30263D", "#E1D9EC") };
            AutomationProperties.SetName(bar, "Загрузка обновления");
            AutomationProperties.SetAutomationId(bar, "AppUpdateProgress");
            var template = new ControlTemplate(typeof(ProgressBar));
            var frame = new FrameworkElementFactory(typeof(Border));
            frame.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            if (contrast)
            {
                frame.SetValue(Border.BorderBrushProperty, SystemColors.WindowTextBrush);
                frame.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            }
            var track = new FrameworkElementFactory(typeof(Grid), "PART_Track");
            var indicator = new FrameworkElementFactory(typeof(Border), "PART_Indicator");
            indicator.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Left);
            indicator.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            indicator.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.ForegroundProperty));
            if (!contrast) indicator.SetValue(EffectProperty, new DropShadowEffect { BlurRadius = 9, ShadowDepth = 0,
                Color = Color.FromRgb(164, 109, 230), Opacity = .72 });
            track.AppendChild(indicator);
            frame.AppendChild(track);
            template.VisualTree = frame;
            bar.Template = template;
            return bar;
        }

        private void MainAction()
        {
            if (model.State == "ready" || model.State == "launch-error") model.Restart(mayRestart, close);
            else if (model.State == "available" || model.State == "error" && model.RetryDownload) model.Download();
            else model.Check();
        }

        private void SetMotion(bool enabled)
        {
            if (moving == enabled) return;
            moving = enabled;
            var animation = enabled ? new DoubleAnimation(.83, 1, TimeSpan.FromSeconds(1.4)) {
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever } : null;
            progress.BeginAnimation(OpacityProperty, animation);
        }

        private void Refresh()
        {
            string state = model.State, version = model.Target;
            string title = "Обновление программы", description = "", button = "Проверить обновления";
            switch (state)
            {
                case "preview": title = "Предварительная версия"; description = "Предварительные версии устанавливаются вручную со страницы выпуска."; break;
                case "checking": title = "Ищем новый выпуск…"; break;
                case "current": title = "Установлена актуальная версия"; break;
                case "available": title = "Доступна версия " + version; button = "Обновить"; break;
                case "downloading": title = "Скачиваем версию " + version; break;
                case "verifying": title = "Проверяем целостность архива…"; break;
                case "installing": title = "Устанавливаем версию " + version; break;
                case "restarting": title = "Открываем версию " + version + "…"; break;
                case "launch-error": title = "Не удалось перезапустить"; description = model.Message; button = "Повторить запуск"; break;
                case "ready": title = "Версия " + version + " готова"; description = "Перезапустите Nabirashka, когда вам удобно."; button = "Перезапустить"; break;
                case "error": title = "Обновление не завершено"; description = model.Message; button = "Повторить"; break;
            }
            bool stageChanged = status.Text != title;
            status.Text = title;
            detail.Text = description;
            detail.Visibility = description.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            bool downloading = state == "downloading", measured = downloading && model.Total > 0;
            progress.Visibility = measured ? Visibility.Visible : Visibility.Collapsed;
            transfer.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
            double percent = model.Total > 0 ? Math.Min(100, model.Received * 100 / model.Total) : 0;
            progress.Value = percent;
            var culture = CultureInfo.GetCultureInfo("ru-RU");
            string received = (model.Received / 1000000).ToString("0.0", culture);
            transfer.Text = measured ? Math.Floor(percent).ToString(culture) + "%  ·  " + received + " из " +
                (model.Total / 1000000).ToString("0.0", culture) + " МБ" : model.Received > 0 ? received + " МБ" : "Подключаемся…";
            SetMotion(IsLoaded && measured && LiveArcadeStyle.AnimationEnabled && (allowMotion == null || allowMotion()));
            bool newCheck = (state == "launch-error" || state == "error" && model.RetryDownload) && !model.Busy;
            if ((model.Busy && action.IsKeyboardFocused) ||
                (secondary.IsKeyboardFocused && !model.CanCancel && !newCheck))
                status.Focus();
            action.Content = button;
            action.IsEnabled = !model.Busy;
            action.Visibility = state == "preview" || model.Busy && state != "ready" ? Visibility.Collapsed : Visibility.Visible;
            secondary.Content = newCheck ? "Проверить версию" : "Отменить";
            secondary.Visibility = model.CanCancel || newCheck ? Visibility.Visible : Visibility.Collapsed;
            if (!model.Busy && status.IsKeyboardFocused && action.IsVisible) action.Focus();
            if (stageChanged && IsLoaded && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            {
                var peer = UIElementAutomationPeer.CreatePeerForElement(status);
                if (peer != null) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        }
    }

    internal sealed partial class LiveStudio
    {
        private readonly WindowsAppUpdates updates = new WindowsAppUpdates();
        private Button updateBadge;

        private void OpenUpdates() { if (!active) NavigateReference(UpdatesPage); }
        private void OpenUpdatesFromMenu()
        {
            if (active) return;
            OpenUpdates();
            if (updates.State == "available") updates.Download();
            else if (updates.State == "ready") updates.Restart(delegate { return !active && page == UpdatesPage; }, Close);
            else if (updates.State == "idle" || updates.State == "current") updates.Check();
        }
        private AppUpdateCard NewUpdateCard()
        {
            return new AppUpdateCard(updates, delegate { return !active && (page == UpdatesPage || page == SettingsPage); },
                Close, delegate { return TypingVisualEffectsEnabled; });
        }
        private FrameworkElement BuildUpdatesPage()
        {
            var panel = PagePanel("Обновления");
            panel.MaxWidth = 850;
            panel.Children.Add(NewUpdateCard());
            return Scroll(panel);
        }

        private Button BuildUpdateBadge()
        {
            updateBadge = ReferenceButton(OpenUpdates, 6);
            AutomationProperties.SetAutomationId(updateBadge, "AppUpdateBadge");
            updateBadge.Padding = new Thickness(8, 3, 8, 3);
            updateBadge.Margin = new Thickness(5, 0, 2, 0);
            updateBadge.FontSize = 12;
            updateBadge.Foreground = Ui.Brush("#FCF8FF");
            updateBadge.Background = Ui.Brush("#25202E");
            updateBadge.BorderBrush = Ui.Brush("#473A54");
            updateBadge.Height = 27;
            updates.Changed += RefreshUpdateBadge;
            RefreshUpdateBadge();
            return updateBadge;
        }

        private void RefreshUpdateBadge()
        {
            if (referenceUpdateItem != null)
            {
                string action = "";
                switch (updates.State)
                {
                    case "preview": action = "Установка вручную"; break;
                    case "idle": case "current": action = "Проверить"; break;
                    case "available": action = "Обновить до " + updates.Target; break;
                    case "ready": action = "Перезапустить"; break;
                    case "checking": action = "Проверяем…"; break;
                    case "downloading": action = "Загружаем…"; break;
                    case "verifying": action = "Проверяем архив…"; break;
                    case "installing": action = "Устанавливаем…"; break;
                    case "restarting": action = "Перезапускаем…"; break;
                    case "error": case "launch-error": action = "Подробнее"; break;
                }
                referenceUpdateItem.IsEnabled = !active;
                referenceUpdateItem.ToolTip = action;
                AutomationProperties.SetItemStatus(referenceUpdateItem, action);
            }
            if (updateBadge == null) return;
            string state = updates.State;
            bool visible = !string.IsNullOrEmpty(updates.Target);
            updateBadge.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (!visible) return;
            string status = state == "ready" ? "Готово" : updates.Busy ? "Обновление" : "Новая версия";
            string caption = status + " " + updates.Target;
            updateBadge.Content = caption;
            updateBadge.IsEnabled = !active;
            updateBadge.ToolTip = active ? "Обновления доступны после занятия" : "Открыть обновления";
            AutomationProperties.SetName(updateBadge, caption);
        }
    }
}
