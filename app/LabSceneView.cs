using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows.Media.Imaging;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Automation.Peers;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView : FrameworkElement
    {
        private Data scene = Data.Empty;
        private string classApp = "ubuntu";
        private DrawingContext context;
        private readonly Dictionary<string, double> fieldScroll = new Dictionary<string, double>();
        private readonly Typeface regular = LiveUiFont.Typeface(FontWeights.Normal);
        private readonly Typeface mono = new Typeface("Consolas");
        private const double WidthUnits = 1200, HeightUnits = 520;

        protected override AutomationPeer OnCreateAutomationPeer()
        { return new FrameworkElementAutomationPeer(this); }

        internal LabSceneView() { ClipToBounds = true; MinHeight = 180; }
        internal bool WitnessPythonEditor { get; set; }

        internal void ResetViewport()
        {
            explorerMenu = false;
            notebookMenu = "";
            notebookViewports.Clear();
            terminalScroll.Clear();
            fieldScroll.Clear();
            terminalListStart = 0;
            previousTerminal = "";
            InvalidateVisual();
        }

        private static string QaCodeHash(string text)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text)))
                    .Replace("-", "").ToLowerInvariant();
        }

        internal string PythonEditorWitness(Data snapshot, Data editor)
        {
            if (!WitnessPythonEditor) return "";
            if (editor == null) return "";
            var tabs = editor.Items("tabs").ToArray();
            var active = tabs.ElementAtOrDefault(Math.Max(0, editor.I("activeTab"))) ?? Data.Empty;
            var disk = snapshot.D("terminal").Items("files").ToDictionary(item => item.S("path"), item => item.S("content"));
            string file, content;
            string tabState = string.Join("|", tabs.Select(item => {
                string title = item.S("title");
                string url = item.S("url");
                string saved;
                var found = disk.TryGetValue(url, out saved);
                if (!found && !url.StartsWith("/", StringComparison.Ordinal))
                    found = disk.TryGetValue("/home/student/project/" + url, out saved);
                return title + "," + QaCodeHash(item.S("body")) + "," + QaCodeHash(item.S("savedBody")) +
                    "," + (found ? QaCodeHash(saved) : "-");
            }));
            file = active.S("title");
            content = QaCodeHash(editor.S("body"));
            return editor.S("focus") + ";" + file + ";" + editor.I("bodyAnchor") + ";" + editor.I("bodyCursor") + ";" +
                content + ";" + QaCodeHash(active.S("savedBody")) + ";" + editor.S("input") + ";" +
                string.Join(",", editor.Items("matches").Select(item => item.Integer().ToString(CultureInfo.InvariantCulture))) +
                ";" + tabState;
        }

        internal string BrowserPracticeWitness(Data snapshot)
        {
            var active = snapshot.Items("windows").FirstOrDefault(item => item.B("active"));
            // The ordinary Chrome course uses the reference browser, not the browser-practice renderer.
            if (active == null || (!active.B("browserPractice") &&
                active.S("app") != "chrome" && active.S("app") != "code")) return "";
            return string.Join("|", new[] { active.S("app"), active.S("url"), active.S("focus"), active.S("input"),
                snapshot.S("clipboard"), active.S("projectName"),
                string.Join(";", active.Items("entries").Select(item => item.S("path"))),
                string.Join(";", active.Items("savedBookmarks").Select(item => item.Value())),
                active.I("item", -1).ToString(CultureInfo.InvariantCulture) });
        }

        internal void Update(Data next, string app = "ubuntu")
        {
            scene = next;
            classApp = app;
            bool examMode = scene.B("examMode");
            System.Windows.Automation.AutomationProperties.SetName(this,
                (scene.S("desktopStyle") == "win10" ? "Учебный рабочий стол Windows 10. " + Windows10StateDescription() :
                app == "chrome" ? "Учебный Chrome" : app == "code" ? "Учебный VS Code" : "Учебный рабочий стол Ubuntu") +
                ". Раскладка " + scene.S("layout") + ". " +
                string.Join(". ", scene.Items("windows").Where(w => w.B("active")).Select(w => w.S("title") + (examMode ? "" : ". " + w.S("status")))) +
                EditorCloseDescription() +
                (scene.B("gnomeWindows") ? ". Окна: " + string.Join("; ", scene.Items("windows").Select(w =>
                    w.S("app") + "=" + w.S("state") + (w.B("active") ? "*" : ""))) : "") +
                (scene.S("gnomePractice") == "workspaces" ? ". Рабочий стол " + (scene.I("workspace") + 1) +
                    " из " + scene.I("workspaceCount") + ". Размещение: " + string.Join("; ", scene.Items("windows").Select(w =>
                        w.S("app") + "@" + (w.I("workspace") + 1))) : "") +
                (scene.S("gnomePractice") == "same-app" && scene.B("switcher") ? ". Переключатель: " +
                    string.Join("; ", scene.Items("switchChoices").Select(item =>
                        scene.Items("windows").FirstOrDefault(w => w.S("id") == item.Value())).Where(w => w != null)
                        .Select(w => w.S("url").Split('/').Last())) : ""));
            System.Windows.Automation.AutomationProperties.SetHelpText(this, scene.S("terminalInput"));
            var shell = scene.D("terminal");
            var terminal = scene.Items("windows").FirstOrDefault(w => w.B("active") &&
                (w.S("app") == "terminal" || w.S("focus") == "terminal" || w.S("focus") == "reverse-search"));
            // The drawn terminal has no native text control. Expose the same request and
            // measured free space to accessibility clients as are shown on the screen.
            if (terminal != null)
            {
                var capacity = shell.Items("output").Select(item => item.Value()).Where(line =>
                    line.StartsWith("Размер архива:") || line.StartsWith("Проверен диск ")).ToArray();
                if (capacity.Length > 0) System.Windows.Automation.AutomationProperties.SetName(this,
                    System.Windows.Automation.AutomationProperties.GetName(this) + ". " + string.Join(". ", capacity));
            }
            var editor = scene.Items("windows").FirstOrDefault(w => w.B("active") && w.S("app") == "code");
            var fileSearch = scene.Items("windows").FirstOrDefault(w => w.B("active") && HasFilesSearch(w));
            string fieldStatus = terminal != null ? "cursor:" + terminal.I("cursor", -1).ToString(CultureInfo.InvariantCulture) :
                editor == null ? "" : "editor:" + editor.S("focus") + ":" + editor.I("bodyCursor", -1).ToString(CultureInfo.InvariantCulture);
            if (editor != null && (scene.B("recordedNavigation") || editor.S("terminalNotice").Length > 0 || editor.Items("terminalTabs").Any()))
            {
                if (scene.B("recordedNavigation"))
                    fieldStatus += editor.B("sidebar") ? ". Левый проводник открыт" : ". Левый проводник скрыт";
                fieldStatus += editor.B("secondarySidebar") ? ". Дополнительная боковая панель открыта" : ". Дополнительная боковая панель закрыта";
                fieldStatus += editor.B("panelMaximized") && editor.B("panel") ? ". Нижняя панель развёрнута" :
                    editor.B("panel") ? ". Нижняя панель открыта" : ". Нижняя панель закрыта";
                if (editor.B("panel")) fieldStatus += ". Терминалы: " +
                    string.Join(", ", editor.Items("terminalSessions").Select(session => session.Value()));
                string activeTerminal = editor.Items("terminalTabs").Where(t => t.B("active")).Select(t => t.S("title")).FirstOrDefault();
                if (activeTerminal != null) fieldStatus += ". Активный терминал: " + activeTerminal;
                if (editor.S("terminalNotice").Length > 0) fieldStatus += ". " + editor.S("terminalNotice");
            }
            if (terminal != null && shell.B("followingLog"))
                fieldStatus += shell.B("logIncidentArrived") ? " · Журнал обновляется, новая ошибка получена" : " · Журнал обновляется";
            if (terminal != null && terminal.D("terminalCompletion").Exists)
            {
                var completion = terminal.D("terminalCompletion");
                var options = completion.Items("options").Select(item => item.Value()).ToArray();
                var selected = options.ElementAtOrDefault(completion.I("index", -1));
                fieldStatus += options.Length == 0 ? ". Нет вариантов дополнения." :
                    ". Варианты дополнения: " + string.Join(", ", options.Take(3)) +
                    (selected == null ? "." : ". Выбрано: " + selected + ".");
            }
            if (editor != null && editor.D("sourceControl").Exists && editor.S("focus") != "terminal" &&
                (editor.S("focus") == "changes" || editor.S("focus") == "scm-message" || editor.S("focus") == "scm-menu"))
            {
                var git = editor.D("sourceControl");
                fieldStatus = "Git · " + git.S("branch") + "; индекс: " +
                    string.Join(", ",git.Items("changes").Where(c=>c.B("staged")).Select(c=>c.S("path"))) +
                    "; рабочие изменения: " + string.Join(", ",git.Items("changes").Where(c=>!c.B("staged")).Select(c=>c.S("path"))) +
                    "; последний локальный коммит: " + git.S("lastCommit") + "; фокус: " + editor.S("focus");
            }
            System.Windows.Automation.AutomationProperties.SetItemStatus(this, fieldStatus);
            if (examMode)
            {
                var focusWindow = scene.Items("windows").FirstOrDefault(w => w.B("active"));
                string description = focusWindow == null ? "" : focusWindow.S("title");
                if (editor != null)
                {
                    string focus = editor.S("focus");
                    if (editor.B("explorerActions") && (focus == "explorer" || focus == "file-name"))
                        description = ExplorerDescription(editor);
                    else if (focus == "quick-open" || focus == "palette" || focus == "symbols")
                        description = CodePickerDescription(editor);
                }
                System.Windows.Automation.AutomationProperties.SetHelpText(this, description);
            }
            else if (fileSearch != null)
            {
                System.Windows.Automation.AutomationProperties.SetHelpText(this, FilesSearchDescription(fileSearch));
                System.Windows.Automation.AutomationProperties.SetItemStatus(this, fileSearch.S("focus") == "file-search"
                    ? "Поле ввода запроса в фокусе" : "Список найденных файлов в фокусе");
            }
            else if (terminal == null && editor != null)
            {
                string focus = editor.S("focus");
                string description = editor.B("explorerActions") && (focus == "file-name" || focus == "explorer") ?
                    ExplorerDescription(editor) : focus == "code-problems" || focus == "code-quick-fix" ?
                    (focus == "code-problems" ? "Проблемы: " : "Быстрые исправления: ") +
                    string.Join("; ", editor.Items("entries").Select(item => item.S("title"))) : focus == "symbol-references" ?
                    "Использования: " + string.Join("; ", editor.Items("entries").Select(item => item.S("title"))) :
                    focus == "project-search" ? "Поиск по проекту: " + editor.S("input") :
                    focus == "project-results" ? "Поиск «" + editor.S("projectSearchQuery") + "»: " +
                    string.Join("; ", editor.Items("entries").Select(item => item.S("title"))) :
                    focus == "symbol-rename" ? "Переименовать символ: " + editor.S("input") :
                    focus == "palette" || focus == "quick-open" ? CodePickerDescription(editor) :
                    editor.S("url") == "welcome" ?
                    "Папка проекта не открыта. Ctrl+K, затем Ctrl+O — открыть папку. Ctrl+R — недавние проекты." :
                    focus == "body" && editor.D("notebook").Exists ? editor.S("url").Split('/').Last() + " · " + editor.S("notebookDescription") + " " + NbA11y :
                    editor.Items("tabs").Skip(Math.Max(0, editor.I("activeTab"))).Select(item => item.S("title")).FirstOrDefault();
                if (editor.S("url") == "welcome" && focus == "body")
                {
                    var recent = scene.D("circleProject").Items("recentProjects").Select(item => item.S("title")).ToArray();
                    if (recent.Length > 0) description += " Недавние папки: " + string.Join(", ", recent) + ".";
                }
                if (editor.B("comparisonSplit"))
                    description = (editor.I("group") == 1 ? "Активна правая область. " : "Активна левая область. ") + description;
                System.Windows.Automation.AutomationProperties.SetHelpText(this, description ?? "");
            }
            else if (terminal == null)
            {
                var files = scene.Items("windows").FirstOrDefault(w => w.B("active") && w.S("app") == "files");
                if (files != null)
                    System.Windows.Automation.AutomationProperties.SetHelpText(this, FilesLocationDescription(files));
            }
            var activeBrowser = scene.Items("windows").FirstOrDefault(w => w.B("active") && w.S("app") == "chrome");
            if (!examMode && activeBrowser != null)
            {
                var menu = activeBrowser.D("chromeMenu");
                string help;
                if (menu.Exists)
                    help = "Меню браузера. Выбрано: " + menu.Items("rows").Skip(menu.I("selected"))
                        .Select(row => row.S("title")).FirstOrDefault() + ". Стрелки выбирают пункт, Enter выполняет.";
                else if (activeBrowser.D("tabSearch").Exists || activeBrowser.D("sourceReview").Exists)
                    help = ChromeTabAccessible(activeBrowser);
                else if (activeBrowser.S("url") == "chrome://history")
                    help = ChromeHistoryAccessible(activeBrowser);
                else help = "Открытая вкладка Chrome. " + activeBrowser.Items("tabs").Skip(activeBrowser.I("activeTab"))
                    .Select(t => t.S("title")).FirstOrDefault();
                System.Windows.Automation.AutomationProperties.SetHelpText(this, help);
            }
            // A scene may use both existing QA witnesses while switching from
            // Chrome to the editor. Expose only the currently active surface.
            bool witnessBrowser = Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_BROWSER_CLONE") == "1";
            if (WitnessPythonEditor && (editor != null || !witnessBrowser))
                System.Windows.Automation.AutomationProperties.SetItemType(this, PythonEditorWitness(scene, editor));
            else if (witnessBrowser)
                System.Windows.Automation.AutomationProperties.SetItemType(this, BrowserPracticeWitness(scene));
            InvalidateVisual();
        }

        private static string CodePickerDescription(Data editor)
        {
            string focus = editor.S("focus");
            string title = focus == "palette" ? "Палитра команд" : focus == "symbols" ? "Символы файла" :
                editor.S("pickerMode") == "open-folders" ? "Открыть папку" :
                editor.S("pickerMode") == "recent-projects" ? "Недавние проекты" : "Открыть файл";
            string[] options = editor.Items("entries").Select(item => item.S("title")).ToArray();
            string selected = options.ElementAtOrDefault(Math.Max(0, editor.I("optionIndex")));
            return title + ". " + string.Join(", ", options.DefaultIfEmpty("Совпадений нет")) +
                (selected == null ? "" : ". Выбрано: " + selected + ".");
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth < 1 || ActualHeight < 1) return;
            context = dc;
            notebookHits.Clear();
            notebookTarget = null;
            notebookMenuVisible = false;
            ExplorerStartFrame();
            NotebookStartFrame(1, 0, 0);
            bool immersive = (classApp == "chrome" || classApp == "code" || classApp == "terminal") && NotebookInteractionClear() &&
                scene.Items("windows").Any(item => item.B("active") && item.S("app") == classApp && item.S("state") != "minimized");
            bool windowsImmersive = immersive && (classApp == "terminal" || classApp == "chrome" || classApp == "code" && scene.Items("windows").Any(
                item => item.B("active") && item.S("app") == "code" && item.D("notebook").Exists));
            if (scene.S("desktopStyle") == "win10" && !windowsImmersive)
            {
                DrawSimulatedWindows10(dc);
                FinishSceneFrame();
                return;
            }
            if (immersive)
            {
                DrawImmersive(dc);
                FinishSceneFrame();
                return;
            }
            double scale = Math.Min(ActualWidth / WidthUnits, ActualHeight / HeightUnits);
            NotebookStartFrame(scale, (ActualWidth - WidthUnits * scale) / 2, (ActualHeight - HeightUnits * scale) / 2);
            dc.PushTransform(new TranslateTransform((ActualWidth - WidthUnits * scale) / 2, (ActualHeight - HeightUnits * scale) / 2));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, WidthUnits, HeightUnits), 10, 10));
            DrawUbuntuGrayWallpaper(dc);
            Rectangle(0, 0, 1200, 28, "#151519");
            Text("●  Обзор", 15, 6, 11, "#EEEEF0");
            AddNotebookHit(new Rect(0, 0, 106, 28), ExplorerPrefix + "gnome-overview", "Обзор приложений и окон");
            Text(scene.S("gnomePractice") == "workspaces" ? "Ubuntu  ·  рабочий стол " +
                (scene.I("workspace") + 1) + " из " + scene.I("workspaceCount") : "Ubuntu  ·  учебный рабочий стол",
                469, 6, 11, "#CCCCD4");
            Text(scene.S("layout", "EN").ToLowerInvariant() + "    ◉    ◖)    ▰", 1080, 6, 11, "#E5E5E8");
            var windows = scene.Items("windows").Where(w => w.S("state") != "closed" && w.S("state") != "minimized" &&
                w.I("workspace") == scene.I("workspace")).OrderBy(w => w.B("active") ? 1 : 0).ToArray();
            if (scene.B("showDesktop")) windows = new Data[0];
            else if (scene.B("gnomeWindows"))
            {
                var front = windows.LastOrDefault(w => w.B("active"));
                windows = front != null && (front.S("state") == "maximized" || front.S("state") == "fullscreen")
                    ? new[] { front } : windows.Skip(Math.Max(0, windows.Length - 2)).ToArray();
            }
            else windows = ForegroundWindows(windows);
            int index = 0;
            foreach (var window in windows)
            {
                Rect bounds = Bounds(window, index++, scene.B("gnomeWindows"));
                DrawWindow(window, bounds, gnomeDesktop: true);
            }
            if (windows.Length == 0)
            {
                Text("Рабочий стол " + (scene.I("workspace") + 1), 472, 218, 26, "#F7E9F4");
                if (!scene.B("examMode")) Text("⊞ — обзор приложений", 485, 260, 14, "#CBA9C3");
            }
            NotebookWindow(new Rect(0, 0, WidthUnits, HeightUnits));
            if (scene.B("overview")) DrawOverview();
            DrawDock();
            if (scene.B("switcher")) DrawSwitcher();
            if (scene.B("screenshot")) DrawScreenshot();
            dc.Pop(); dc.Pop(); dc.Pop();
            FinishSceneFrame();
        }

        private void FinishSceneFrame()
        {
            if (!explorerMenuVisible) explorerMenu = false;
            if (!notebookMenuVisible) notebookMenu = "";
            context = null;
        }

        private void DrawImmersive(DrawingContext dc)
        {
            double width = Math.Max(classApp == "chrome" ? 350 : 420, ActualWidth);
            double scale = ActualWidth / width;
            double height = ActualHeight / scale;
            NotebookStartFrame(scale, 0, 0);
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, width, height), 10, 10));
            Rectangle(0, 0, width, height, classApp == "chrome" ? ChromeTray : CodeCanvas);
            var candidates = scene.Items("windows").Where(w =>
                (w.S("app") == classApp || classApp == "code" && w.S("app") == "vscode") &&
                w.S("state") != "closed" && w.S("state") != "minimized").ToArray();
            var window = candidates.FirstOrDefault(w => w.B("active")) ?? candidates.FirstOrDefault();
            if (window != null)
            {
                if (classApp == "terminal")
                {
                    dc.PushTransform(new TranslateTransform(0, -29));
                    DrawTerminal(window, width, height + 29, -29);
                    dc.Pop();
                }
                else DrawWindow(window, new Rect(0, 0, width, height));
            }
            else
            {
                Text(classApp == "chrome" ? "Chrome закрыт" : "VS Code закрыт", 75, height * .35, 30,
                    classApp == "chrome" ? ChromeText : "#E2E2E2", 1050);
                Text("Откройте приложение сочетанием из задания.", 75, height * .35 + 48, 16,
                    classApp == "chrome" ? ChromeIcon : "#A8B0BB", 1050);
            }
            if (scene.B("switcher")) DrawSwitcher(width, height);
            if (scene.B("screenshot")) DrawScreenshot(height, width);
            dc.Pop();
            dc.Pop();
        }

        private static Data[] ForegroundWindows(Data[] windows)
        {
            if (windows.Length < 3) return windows;
            var active = windows.LastOrDefault(w => w.B("active"));
            if (active == null) return windows.Skip(windows.Length - 2).ToArray();
            string state = active.S("state");
            if (state == "fullscreen" || state == "full" || state == "maximized" || state == "max")
                return new[] { active };
            if (state == "left" || state == "right" || state.StartsWith("snapped-", StringComparison.Ordinal))
            {
                string otherSide = state == "left" || state == "snapped-left" ? "right" : "left";
                var counterpart = windows.LastOrDefault(w => w != active &&
                    (w.S("state") == otherSide || w.S("state") == "snapped-" + otherSide));
                return counterpart == null ? new[] { active } : new[] { counterpart, active };
            }
            var behind = windows.LastOrDefault(w => w != active);
            return behind == null ? new[] { active } : new[] { behind, active };
        }

        private static Rect Bounds(Data window, int index, bool stableNormal = false)
        {
            string state = window.S("state");
            if (state == "fullscreen" || state == "full") return new Rect(0, 28, 1200, 492);
            if (state == "maximized" || state == "max") return new Rect(57, 34, 1135, 477);
            if (state == "left" || state == "snapped-left") return new Rect(61, 36, 565, 472);
            if (state == "right" || state == "snapped-right") return new Rect(627, 36, 565, 472);
            if (stableNormal)
            {
                int slot = Math.Max(0, Math.Min(1, window.I("normalSlot")));
                return new Rect(61 + 1130 * .28 * (.15 + .7 * slot), 36 + 472 * .2 * (.24 + .52 * slot),
                    1130 * .72, 472 * .8);
            }
            return window.B("active") ? new Rect(112, 50, 1035, 438) : new Rect(79 + index * 18, 40 + index * 12, 980, 430);
        }

        private void DrawDock()
        {
            string[] apps = scene.Items("dock").Select(item => item.Value()).ToArray();
            if (apps.Length == 0) return;
            var targets = scene.Items("gnomeDockTargets").Select(item => item.Value()).ToArray();
            double spacing = Math.Min(49, 466.0 / apps.Length);
            double top = (HeightUnits + 28 - apps.Length * spacing) / 2;
            Rounded(6, top, 49, apps.Length * spacing, "#E819171F", 13);
            for (int i = 0; i < apps.Length; i++)
            {
                double y = top + i * spacing;
                Icon(apps[i], 16, y + (spacing - 29) / 2, 29);
                if (scene.Items("windows").Any(w => w.S("app") == apps[i] && w.S("state") != "closed"))
                    Rectangle(9, y + (spacing - 8) / 2, 3, 8, "#F78D4D");
                if (targets.Contains(apps[i]))
                    AddNotebookHit(new Rect(6, y, 49, spacing), ExplorerPrefix + "gnome-dock", AppTitle(apps[i]), path: apps[i]);
            }
        }

        private void DrawWindow(Data window, Rect bounds, bool gnomeDesktop = false)
        {
            NotebookWindow(bounds);
            context.PushTransform(new TranslateTransform(bounds.X, bounds.Y));
            context.PushClip(new RectangleGeometry(new Rect(0, 0, bounds.Width, bounds.Height), 8, 8));
            Rounded(0, 0, bounds.Width, bounds.Height, "#252527", 8);
            string app = window.S("app");
            if (gnomeDesktop)
                AddNotebookHit(new Rect(0, 0, bounds.Width, bounds.Height), ExplorerPrefix + "gnome-focus",
                    window.B("active") ? null : "Перейти в «" + window.S("title", AppTitle(app)) + "»", path: window.S("id"));
            if (app == "code" || app == "vscode")
            {
                DrawCodeTitle(window, bounds.Width);
                if (gnomeDesktop) GnomeCaptionHits(window, bounds.Width, 97);
                DrawCode(window, bounds.Width, bounds.Height);
                DrawEditorClosePrompt(window, bounds.Width, bounds.Height);
                context.Pop(); context.Pop();
                return;
            }
            if (app == "files")
            {
                var width = bounds.Width;
                Rectangle(0, 0, width, 29, window.B("active") ? "#F6F4F2" : "#ECEAE7");
                DrawFilesCaption(window, width);
                Text("−    □", width - 76, 5, 12, "#5D5C59");
                Rounded(width - 25, 5, 18, 18, "#E3E0DD", 9);
                Text("×", width - 21, 4, 14, "#454441");
                if (gnomeDesktop) GnomeCaptionHits(window, width, 83);
                DrawFiles(window, width, bounds.Height);
                context.Pop(); context.Pop();
                return;
            }
            if (app == "chrome")
            {
                DrawChrome(window, bounds.Width, bounds.Height);
                context.Pop(); context.Pop();
                return;
            }
            Rectangle(0, 0, bounds.Width, 29, window.B("active") ? "#303034" : "#28282C");
            Text(window.S("title", AppTitle(app)), 14, 7, 11, "#F6F1FF");
            Text("—       □", bounds.Width - 89, 5, 12, "#C6C6CE");
            Rounded(bounds.Width - 26, 5, 18, 18, "#D75636", 9);
            Text("×", bounds.Width - 22, 3, 15, "#FFFFFF");
            if (gnomeDesktop) GnomeCaptionHits(window, bounds.Width, 90);
            if (app == "terminal") DrawTerminal(window, bounds.Width, bounds.Height);
            else DrawFiles(window, bounds.Width, bounds.Height);
            context.Pop(); context.Pop();
        }

        private void GnomeCaptionHits(Data window, double width, double buttonsWidth)
        {
            double size = buttonsWidth / 3;
            AddNotebookHit(new Rect(width - buttonsWidth, 0, size, 29), ExplorerPrefix + "gnome-minimize", "Свернуть", path: window.S("id"));
            AddNotebookHit(new Rect(width - size * 2, 0, size, 29), ExplorerPrefix + "gnome-maximize",
                window.S("state") == "maximized" ? "Восстановить размер" : "Развернуть", path: window.S("id"));
            AddNotebookHit(new Rect(width - size, 0, size, 29), ExplorerPrefix + "gnome-close", "Закрыть", path: window.S("id"));
        }

        private void DrawChrome(Data window, double w, double h)
        {
            var tabs = window.Items("tabs").ToArray();
            double pageTop = DrawChromeTop(window, w, tabs);
            Rectangle(0, pageTop, w, h - pageTop, "#F8F9FB");
            double pageScale = window.N("zoom", 100) / 100;
            var active = tabs.ElementAtOrDefault(window.I("activeTab"));
            string url = window.S("url");
            string body = window.S("body");
            if (body.Length == 0 && active != null) body = active.S("body");
            string title = active == null ? "Рабочие материалы" : active.S("title", "Рабочие материалы");
            var entries = window.Items("entries").ToArray();
            bool manager = url == "chrome://downloads" || url == "chrome://bookmarks";
            bool searchHome = url == "https://www.google.com/" || url == "about:blank";
            bool searchResults = url.StartsWith("https://www.google.com/search?q=", StringComparison.Ordinal);
            string status = window.S("status");
            bool showStatus = status.Length > 0 && status != "Готово";
            double bottom = h - (showStatus ? 24 : url == "chrome://history" ? 0 : 8);
            if (window.D("sourceReview").Exists)
                DrawChromeSourceReview(window, w, pageTop, bottom);
            else if (url == "chrome://history")
                DrawChromeHistory(window, w, pageTop, bottom, entries);
            else if (searchHome || searchResults)
                DrawSearchPage(window, w, pageTop, bottom, searchHome, body, entries, pageScale);
            else if (manager)
                DrawBrowserManager(window, w, pageTop, bottom, url, entries, pageScale);
            else
                DrawBrowserDocument(window, w, pageTop, bottom, url, title, body, entries, pageScale);
            if (window.S("focus") == "find")
            {
                double boxWidth = Math.Min(323, w - 24), left = w-boxWidth-12, findTop = pageTop+3;
                Rounded(left, findTop, boxWidth, 38, "#303134", 6);
                bool editingFind = window.S("focus") == "find";
                DrawChromeMark("search",left+8,findTop+11,14,ChromeIcon,"#303134");
                Field(editingFind ? window.S("input") : window.S("find"), window, left+29, findTop+10, boxWidth-86,
                    13, "#FFFFFF", 0, editingFind && window.B("active"), scrollKey: "find:" + window.S("id"), face: regular);
                Text("↑  ↓  ×", left+boxWidth-57, findTop+9, 13, ChromeIcon);
            }
            if (showStatus)
            {
                Rectangle(0, h - 24, w, 24, ChromePill);
                Text(status, 10, h - 19, 11, ChromeText, w - 20);
            }
            DrawChromeTabSearch(window, w, Math.Min(pageTop,42), h);
            DrawChromeMenu(window, w, h, pageTop);
        }

        private void DrawSearchPage(Data window, double width, double top, double bottom, bool home,
            string query, Data[] entries, double scale)
        {
            const string ink = "#202124", muted = "#5F6368";
            Rectangle(0, top, width, bottom - top, "#FFFFFF");
            double pad = Math.Min(36, width * .075);
            if (home)
            {
                double logoSize = bottom - top < 300 ? 49 : 64;
                Text("Учебный поиск", width - 124, top + 12, 11, muted, 110);
                double logoY = top + Math.Max(22, Math.Min(74, (bottom - top - 133) * .35));
                DrawGoogleWordmark(width / 2, logoY, logoSize * Math.Min(1.18, scale), true);
                double barWidth = Math.Min(584, width - pad * 2);
                double barX = (width - barWidth) / 2;
                double barY = logoY + (logoSize + 20) * Math.Min(1.18, scale);
                AddChromeSurfaceHit(window,new Rect(barX,barY,barWidth,44),"page-search","Введите поисковый запрос");
                DrawSearchBar(barX, barY, barWidth, "Поиск в Google", false);
                DrawBrowserCentered(scene.B("examMode") ? "Поиск в адресной строке" : "Начните поиск в адресной строке: Ctrl+L",
                    width / 2, barY + 54, 12, muted, barWidth);
                if (bottom - barY > 106)
                {
                    Rectangle(0, bottom - 32, width, 32, "#F1F3F4");
                    Text("Учебная копия · Интернет не используется", pad, bottom - 24, 11, muted, width - pad * 2);
                }
                return;
            }

            double left = width >= 700 ? 133 : pad;
            double barWidthResults = Math.Min(612, width - left - pad);
            if (width >= 700) DrawGoogleWordmark(pad, top + 14, 22, false);
            AddChromeSurfaceHit(window,new Rect(left,top+9,barWidthResults,40),"page-search","Изменить поисковый запрос");
            DrawSearchBar(left, top + 9, barWidthResults, query, true);
            Text("Все", left + 4, top + 55, 12, ink, 66);
            Text("Учебный поиск", left + 45, top + 55, 11, muted, barWidthResults - 45);
            Rectangle(0, top + 76, width, 1, "#EBEDF0");
            Rectangle(left + 4, top + 74, 24, 2, ink);
            double firstY = top + 86;
            if (entries.Length == 0)
            {
                Text("По этому запросу ничего не найдено", left, firstY + 6, 16, ink, barWidthResults);
                Text("Проверьте слова в запросе или попробуйте другой.", left, firstY + 34, 13, muted, barWidthResults);
                return;
            }

            double pitch = Math.Min(84, Math.Max(46, (bottom - firstY) / Math.Min(3, entries.Length)));
            int visible = Math.Max(1, (int)Math.Floor((bottom - firstY + 3) / pitch));
            int selected = window.I("item", -1);
            int start = Math.Max(0, selected - visible + 1);
            for (int i = start; i < entries.Length && i < start + visible; i++)
            {
                Data entry = entries[i];
                double rowY = firstY + (i - start) * pitch;
                AddChromeSurfaceHit(window,new Rect(left,rowY,barWidthResults,Math.Max(1,Math.Min(pitch-2,bottom-rowY))),
                    "search-result","Открыть: "+entry.S("title"),i);
                bool hasFocus = selected == i && window.S("focus") == "body";
                if (hasFocus)
                {
                    Rounded(left - 8, rowY - 3, barWidthResults + 12, pitch - 2, "#E9F1FD", 8);
                    Rectangle(left - 8, rowY + 3, 2, pitch - 14, "#1A73E8");
                }
                string path = entry.S("path");
                string host = BrowserHost(path);
                Rounded(left + 1, rowY + 2, 22, 22, "#E9EEF6", 11);
                DrawBrowserCentered(host.Length > 0 ? host.Substring(0, 1).ToUpperInvariant() : "↗",
                    left + 12, rowY + 5, 11, "#36567D", 20);
                Text(BrowserShortAddress(path), left + 33, rowY + 3, 11, muted, barWidthResults - 33);
                Text(entry.S("title"), left, rowY + 23, Math.Min(22, 18 * scale),
                    "#1A0DAB", barWidthResults);
                string detail = entry.S("detail");
                if (detail.Length == 0)
                    detail = host == "github.com" ? "Исходный код, документация и выпуски проекта." :
                        host == "docs.python.org" ? "Руководство и справочные материалы по Python." :
                        path == "https://practice.local/tutorials/touch-typing" ? "Советы и упражнения для слепой печати." : "";
                if (pitch >= 64 && detail.Length > 0)
                    Text(detail, left, rowY + 49, 12, "#4D5156", barWidthResults);
            }
        }

        private void DrawSearchBar(double x, double y, double width, string value, bool active)
        {
            Rounded(x, y, width, 39, active ? "#DADCE0" : "#DFE1E5", 20);
            Rounded(x + 1, y + 1, width - 2, 37, "#FFFFFF", 19);
            Text("⌕", x + 14, y + 7, 18, "#70757A", 22);
            Text(value, x + 43, y + 10, 14, active ? "#202124" : "#5F6368", width - 60);
        }

        private void DrawGoogleWordmark(double x, double y, double size, bool centered)
        {
            const string word = "Google";
            string[] colors = { "#4285F4", "#EA4335", "#FBBC05", "#4285F4", "#34A853", "#EA4335" };
            var wordmark = new FormattedText(word, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Medium,
                    FontStretches.Normal), size, Ui.Brush(colors[0]), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            for (int i = 1; i < word.Length; i++)
                wordmark.SetForegroundBrush(Ui.Brush(colors[i]), i, 1);
            context.DrawText(wordmark, new Point(centered ? x - wordmark.Width / 2 : x, y));
        }

        private void DrawBrowserCentered(string value, double center, double y, double size, string color, double width)
        {
            if (width <= 0) return;
            var formatted = new FormattedText(value, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                regular, size, Ui.Brush(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            formatted.MaxTextWidth = width;
            formatted.MaxLineCount = 1;
            formatted.Trimming = TextTrimming.CharacterEllipsis;
            formatted.TextAlignment = TextAlignment.Center;
            context.DrawText(formatted, new Point(center - width / 2, y));
        }

        private static string BrowserHost(string value)
        {
            Uri uri;
            return Uri.TryCreate(value, UriKind.Absolute, out uri) ? uri.Host : "";
        }

        private static string BrowserShortAddress(string value)
        {
            Uri uri;
            if (!Uri.TryCreate(value, UriKind.Absolute, out uri) || uri.Host.Length == 0) return value;
            string path = uri.AbsolutePath.Trim('/');
            return path.Length == 0 ? uri.Host : uri.Host + "  ›  " + path.Replace("/", "  ›  ");
        }

        private void DrawBrowserManager(Data window, double width, double top, double bottom, string url,
            Data[] entries, double scale)
        {
            string heading = url == "chrome://bookmarks" ? "Закладки" : "Загрузки";
            Rectangle(0, top, width, bottom - top, "#F3F6FC");
            Rectangle(0, top, width, 46, "#DCE7FC");
            Text(url == "chrome://bookmarks" ? "☆" : "↓", 18, top + 12, 18, "#29466B", 23);
            Text(heading, 54, top + 12, 18, "#202124", 170);
            double panelWidth = Math.Min(650, width - 38), panelLeft = (width - panelWidth) / 2;
            double y = top + 58, pitch = Math.Min(55, Math.Max(38, 46 * scale));
            if (entries.Length == 0)
            {
                Text("Пока ничего нет", panelLeft + 16, y + 11, 14, "#5F6368", panelWidth - 32);
                return;
            }
            int visible = Math.Max(1, (int)((bottom - y) / pitch));
            int selected = window.I("item", -1);
            if (url == "chrome://downloads")
            {
                int[] files = Enumerable.Range(0, entries.Length).Where(i => entries[i].S("kind") == "file").ToArray();
                bool canReveal = selected >= 0 && selected < entries.Length && entries[selected].S("kind") == "reveal";
                int current = Array.FindIndex(files, i => selected == i || selected == i + 1 && canReveal);
                int first = Math.Max(0, current - visible + 1);
                foreach (int i in files.Skip(first).Take(visible))
                {
                    double bw = Math.Min(148, panelWidth * .43), bx = panelLeft + panelWidth - bw - 8;
                    Rounded(panelLeft, y, panelWidth, pitch-3, "#FFFFFF", 8);
                    if (selected == i) Rounded(panelLeft+5, y+3, bx-panelLeft-10, pitch-9, "#DBE9FC", 5);
                    Text("↓", panelLeft+12, y+10, 17, "#365E98");
                    Text(entries[i].S("title"), panelLeft+36, y+4, 14, "#1A427E", bx-panelLeft-45);
                    Text("Загрузки", panelLeft+36, y+22, 11, "#5F6368", bx-panelLeft-45);
                    AddChromeSurfaceHit(window,new Rect(panelLeft,y,bx-panelLeft-3,pitch-3),"page-entry","Открыть " + entries[i].S("title"),i);
                    bool focused = selected == i + 1 && canReveal;
                    Rounded(bx, y+6, bw, pitch-16, focused ? "#1A5EA9" : "#E6EDF8", 12);
                    if (focused) Rounded(bx+2, y+8, bw-4, pitch-20, "#DBE9FC", 10);
                    Text(bw>113 ? "Показать в папке" : "В папку", bx+12, y+11, 12, "#174682", bw-20);
                    AddChromeSurfaceHit(window,new Rect(bx,y+6,bw,pitch-16),"reveal-download","Показать в папке: " + entries[i].S("title"),i);
                    y += pitch;
                }
                return;
            }
            int start = Math.Max(0, selected - visible + 1);
            Rounded(panelLeft, y, panelWidth, Math.Min(entries.Length, visible) * pitch, "#FFFFFF", 9);
            for (int i = start; i < entries.Length && i < start + visible; i++)
            {
                Data entry = entries[i];
                double rowY = y + (i - start) * pitch;
                if (i == selected) Rounded(panelLeft + 4, rowY + 2, panelWidth - 8, pitch - 4, "#DEEAFD", 6);
                Text(url == "chrome://bookmarks" ? "☆" : "↓",
                    panelLeft + 13, rowY + 11, 16, "#4B6586");
                Text(entry.S("title"), panelLeft + 42, rowY + 5, 14, "#202124", panelWidth - 58);
                Text(BrowserShortAddress(entry.S("path")), panelLeft + 42, rowY + 23, 11, "#526274", panelWidth - 58);
                AddChromeSurfaceHit(window,new Rect(panelLeft,rowY,panelWidth,pitch-2),"page-entry","Открыть " + entry.S("title"),i);
            }
        }

        private void DrawBrowserDocument(Data window, double width, double top, double bottom, string url, string title,
            string body, Data[] entries, double scale)
        {
            string host = BrowserHost(url);
            bool repository = host == "github.com", python = host == "docs.python.org";
            Uri address;
            Uri.TryCreate(url, UriKind.Absolute, out address);
            bool release = repository && address != null && address.AbsolutePath.Contains("/releases");
            string siteName = repository ? "◉  GitHub" : python ? "Python" : (host.Length > 0 ? host : "Материалы");
            string pageBg = repository ? "#FFFFFF" : python ? "#F6F7F9" : "#FAFBFC";
            string headerBg = repository ? "#F6F8FA" : python ? "#285273" : "#173640";
            if (host == "practice.local" && address != null)
            {
                string path = address.AbsolutePath;
                if (path.StartsWith("/workshop/", StringComparison.Ordinal))
                { siteName = "Мастерская  /  Отчёты"; headerBg = "#25493D"; pageBg = "#FCFCF8"; }
                else if (path.StartsWith("/handbook/", StringComparison.Ordinal))
                { siteName = "Справочник  /  Рабочие инструкции"; headerBg = "#583F3B"; pageBg = "#FCF9F5"; }
                else if (path.StartsWith("/releases/", StringComparison.Ordinal))
                { siteName = "Версии  /  Журнал изменений"; headerBg = "#3F3B5C"; pageBg = "#FAF9FE"; }
            }
            string textInk = repository ? "#1F2328" : "#263342";
            double left = Math.Min(64, width * .07);
            Rectangle(0, top, width, bottom - top, pageBg);
            Rectangle(0, top, width, 32, headerBg);
            Text(siteName, left, top + 6, 15, repository ? "#1F2328" : "#FFFFFF", width - left * 2);
            double content = top + 43, pane = width - left * 2;
            if (python && width >= 680)
            {
                Rectangle(left, content, 145, Math.Max(0, bottom - content - 5), "#E8EEF3");
                Text("Содержание", left + 12, content + 10, 13, "#234968", 121);
                Text("Документация", left + 12, content + 39, 12, "#234968", 121);
                Text("Версия Python 3", left + 12, content + 61, 11, "#536C7F", 121);
                left += 166;
                pane -= 166;
            }
            Text(title, left, content, Math.Min(31, 24 * scale), textInk, pane);
            if (repository)
            {
                Text(release ? "Релизы" : "Код", left, content + 32, 12, "#1F2328", pane);
                Rectangle(left, content + 51, pane, 1, "#D0D7DE");
                Rectangle(left, content + 49, release ? 52 : 29, 2, "#FD8C73");
                content += 20;
            }
            double bodyY = content + 39;
            if (repository)
            {
                Rounded(left, bodyY, pane, Math.Max(0, bottom - bodyY - 7), "#D0D7DE", 6);
                Rounded(left + 1, bodyY + 1, pane - 2, Math.Max(0, bottom - bodyY - 9), "#FFFFFF", 5);
                Text(release ? "◇  Заметки к выпуску" : "▤  README", left + 12, bodyY + 7, 11, "#57606A", pane - 24);
                bodyY += 28;
                left += 12;
                pane -= 24;
            }
            double lineHeight = 22 * scale;
            var lines = body.Split('\n');
            int target = window.I("bodyCursor"), offset = 0, firstLine = 0;
            bool hasSelection = window.I("bodyAnchor") != target;
            int maxLines = Math.Max(1, (int)Math.Floor((bottom - bodyY - 3) / lineHeight));
            if (hasSelection)
            {
                int targetLine = body.Take(Math.Min(body.Length, Math.Max(0, target))).Count(c => c == '\n');
                firstLine = Math.Max(0, targetLine - maxLines + 1);
            }
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (i >= firstLine && bodyY + lineHeight <= bottom - 3)
                {
                    Field(line, window, left, bodyY, pane, 14 * scale, textInk, offset, hasSelection,
                        true, face: regular);
                    bodyY += lineHeight;
                }
                offset += line.Length + 1;
            }

            double rowHeight = Math.Min(34, 29 * scale);
            int selected = window.I("item", -1);
            if (entries.Length > 0)
            {
                // Keep the keyboard-selected link visible in shallow and
                // zoomed windows rather than clipping it below the fold.
                double startY = Math.Min(bodyY + 7, bottom - rowHeight);
                if (selected >= 0)
                    startY = Math.Min(startY, Math.Max(content + 24, bottom - Math.Min(entries.Length, selected + 1) * rowHeight));
                int visible = Math.Max(1, (int)((bottom - startY + 1) / rowHeight));
                int first = Math.Max(0, selected - visible + 1);
                if (startY < bodyY + 2) Rectangle(left - 3, startY, pane + 6, bottom - startY, pageBg);
                for (int i = first; i < entries.Length && i < first + visible; i++)
                {
                    double y = startY + (i - first) * rowHeight;
                    if (selected == i && window.S("focus") == "body")
                        Rounded(left - 4, y, pane + 5, rowHeight - 2, "#D8E8FF", 5);
                    Text(entries[i].S("kind") == "download" ? "↓" : "↗", left + 4, y + 2, 13, "#365D88");
                    Text(entries[i].S("title"), left + 23, y + 2, 13 * scale, "#205496", pane - 25);
                    AddChromeSurfaceHit(window,new Rect(left,y,pane,rowHeight-2),"page-entry",entries[i].S("title"),i);
                }
            }
        }

        private static string BrowserBookmarkTitle(string url, IEnumerable<Data> tabs, IEnumerable<Data> entries)
        {
            var page = tabs.FirstOrDefault(tab => tab.S("url") == url);
            if (page != null && page.S("title").Length > 0) return page.S("title");
            var entry = entries.FirstOrDefault(item => item.S("path") == url);
            if (entry != null && entry.S("title").Length > 0) return entry.S("title");
            Uri parsed;
            if (Uri.TryCreate(url, UriKind.Absolute, out parsed) && parsed.Host.Length > 0)
            {
                string path = parsed.AbsolutePath.Trim('/');
                return path.Length > 0 ? parsed.Host + "/" + path : parsed.Host;
            }
            return url;
        }

        private void DrawCode(Data window, double w, double h)
        {
            const double tabsTop = 29, tabsHeight = 35, breadcrumbY = 70, firstRowY = 92, rowPitch = 20;
            const double activityWidth = 48;
            Rectangle(0, tabsTop, w, h - tabsTop, CodeCanvas);
            if (window.S("url") == "welcome")
            {
                DrawCodeWelcome(window, w, h);
                return;
            }
            bool split = window.B("split");
            var other = window.D("otherTab");
            bool pairedFiles = split && window.B("comparisonSplit");
            string focus = window.S("focus");
            bool sidebar = window.B("sidebar", true);
            double x = sidebar ? activityWidth + Math.Min(226, Math.Max(116, w * .20)) : activityWidth;
            DrawCodeActivity(window, activityWidth, h);
            if (sidebar) DrawCodeSidebar(window, activityWidth, x - activityWidth, h);
            double fullWidth = w;
            if (window.B("secondarySidebar") && (!pairedFiles || w >= 1050))
            {
                double panelWidth = Math.Min(238, w * .22);
                w -= panelWidth;
                Rectangle(w, tabsTop, panelWidth, h - tabsTop - 21, CodeInset);
                Rectangle(w, tabsTop, 1, h - tabsTop - 21, CodeBorder);
                Text("Дополнительная боковая панель", w + 12, tabsTop + 10, 12, CodeForeground, panelWidth - 22, 2);
            }
            if ((window.S("focus") == "changes" || window.S("focus") == "scm-message" || window.S("focus") == "scm-menu") && DrawCodeWorkingDiff(window.D("sourceControl"), x, w - x, h))
            {
                Rectangle(0, h - 21, fullWidth, 21, CodeInset);
                Text("Git · main", 11, h - 18, 11, CodeMuted, 94);
                return;
            }

            var tabs = window.Items("tabs").ToArray();
            int active = Math.Min(Math.Max(0, window.I("activeTab")), Math.Max(0, tabs.Length - 1));
            string relative = CodeRelativePath(window);
            string file = relative.Split('/').Last();
            Rectangle(x, tabsTop, w - x, tabsHeight, CodeInset);
            Rectangle(x, tabsTop + tabsHeight - 1, w - x, 1, CodeBorder);
            double editorWidth = split ? (w - x) / 2 : w - x;
            double primary = x + (split && window.I("group") == 1 ? editorWidth : 0);
            double secondary = primary == x ? x + editorWidth : x;
            bool bodyFocused = window.B("active") && focus == "body";
            if (pairedFiles)
            {
                DrawCodePaneTab(tabs.ElementAtOrDefault(active) ?? window, primary, tabsTop, editorWidth, tabsHeight, bodyFocused);
                DrawCodePaneTab(other, secondary, tabsTop, editorWidth, tabsHeight, false);
            }
            else
            {
                var widths = tabs.Select(tab => Math.Max(88, Math.Ceiling(MeasureSceneText(tab.S("title", file), 13)) + 54)).ToArray();
                double space = w - x, budget = space;
                int firstTab = 0, endTab = tabs.Length;
                if (widths.Sum() > space && tabs.Length > 1)
                {
                    budget = Math.Max(1, space - 36);
                    firstTab = active; endTab = active + 1;
                    double left = budget - widths[active];
                    while (firstTab > 0 && widths[firstTab - 1] <= left)
                        left -= widths[--firstTab];
                    while (endTab < tabs.Length && widths[endTab] <= left)
                        left -= widths[endTab++];
                }
                double tabX = x + (firstTab > 0 ? 18 : 0);
                if (firstTab > 0)
                {
                    Text("‹", x + 6, tabsTop + 6, 15, CodeMuted, 9);
                    AddEditorSurfaceHit(window, new Rect(x, tabsTop, 18, tabsHeight), "tab", "Предыдущая открытая вкладка", firstTab - 1);
                }
                if (endTab < tabs.Length)
                {
                    Text("›", w - 16, tabsTop + 6, 15, CodeMuted, 10);
                    AddEditorSurfaceHit(window, new Rect(w - 18, tabsTop, 18, tabsHeight), "tab", "Следующая открытая вкладка", endTab);
                }
                for (int i = firstTab; i < endTab; i++)
                {
                    Data tab = tabs[i];
                    string title = tab.S("title", file);
                    double tabWidth = Math.Min(budget, widths[i]);
                    bool selected = i == active;
                    Rectangle(tabX, tabsTop, tabWidth, tabsHeight - (selected ? 0 : 1), selected ? CodeCanvas : CodeInset);
                    Rectangle(tabX + tabWidth - 1, tabsTop, 1, tabsHeight, CodeBorder);
                    if (selected) Rectangle(tabX, tabsTop, tabWidth - 1, 2, CodeAccent);
                    DrawCodeFileIcon(title, tabX + 11, tabsTop + 9);
                    Text(title, tabX + 31, tabsTop + 8, 13, selected ? CodeForeground : CodeMuted, tabWidth - 50);
                    double closeArea = tabs.Length > 1 && tabWidth > 67 ? 24 : 0;
                    if ((closeArea > 0 || tab.B("modified")) && tabWidth > 67)
                        Text(tab.B("modified") ? "●" : "×", tabX + tabWidth - 19, tabsTop + 7, 13, CodeMuted, 14);
                    AddEditorSurfaceHit(window, new Rect(tabX, tabsTop, tabWidth - closeArea, tabsHeight), "tab", title, i);
                    if (closeArea > 0)
                        AddEditorSurfaceHit(window, new Rect(tabX + tabWidth - closeArea, tabsTop, closeArea, tabsHeight), "close", "Закрыть «" + title + "»", i);
                    tabX += tabWidth;
                }
            }
            string path = string.Join("  ›  ", relative.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries));
            Text(path, primary + 16, breadcrumbY - 3, 12, CodeMuted, editorWidth - 24);

            string code = window.S("body");
            if (window.S("focus") == "editor" && window.S("input").Length > 0) code = window.S("input");
            int caret = Math.Max(0, Math.Min(window.I("bodyCursor"), code.Length));
            int anchor = Math.Max(0, Math.Min(window.I("bodyAnchor"), code.Length));
            int caretLine = code.Substring(0, caret).Count(c => c == '\n');
            int caretColumn = caret - (caret == 0 ? -1 : code.LastIndexOf('\n', caret - 1));
            bool maximizedPanel = window.B("panel") && window.B("panelMaximized");
            double bottom = maximizedPanel ? tabsTop : window.B("panel") ? Math.Max(155, h * .55) : h - 22;
            int visible = maximizedPanel ? 0 : Math.Max(1, (int)((bottom - firstRowY) / rowPitch));
            if (window.D("notebook").Exists && !maximizedPanel)
                DrawNotebookPage(window, window.D("notebook"), window.S("url"), primary, firstRowY - 7, editorWidth, bottom - firstRowY + 7, true);
            else DrawCodeSourceRows(window, code, primary, firstRowY, editorWidth, visible, bodyFocused, caret, anchor);
            if (window.B("panel"))
            {
                double terminalY = bottom;
                Rectangle(x, terminalY, w - x, h - terminalY - 21, CodeInset);
                Rectangle(x, terminalY, w - x, 1, CodeBorder);
                if (scene.B("diagnosticWorkspace") && window.S("focus") != "terminal")
                {
                    Text(scene.B("examMode") ? "ПРОБЛЕМЫ" : "ПРОБЛЕМЫ · F8", x + 15, terminalY + 8, 10, "#F3CC73");
                    if (window.S("focus") != "code-quick-fix")
                        Text(window.Items("entries").Where(item => item.S("kind") == "problem")
                            .Select(item => item.S("title")).FirstOrDefault() ?? "Нет диагностик",
                            x + 15, terminalY + 30, 12, "#D1DCEB", w - x - 30);
                }
                else
                {
                    DrawCodeTerminal(window, x, terminalY, w - x, h - terminalY - 21);
                }
            }
            if (split && !maximizedPanel)
            {
                double ruleTop = pairedFiles ? tabsTop : 60;
                if (pairedFiles && !other.D("notebook").Exists)
                {
                    var segments = other.S("url").Split('/');
                    Text(string.Join("  ›  ", segments.Skip(Math.Max(0, segments.Length - 2))),
                        secondary + 16, breadcrumbY - 3, 12, CodeMuted, editorWidth - 24);
                    DrawCodeSourceRows(other, other.S("body"), secondary, firstRowY, editorWidth, visible, false);
                }
                else
                {
                    Text(other.S("title"), secondary + 14, 73, 11, "#BFD0DF", editorWidth - 28);
                    if (other.D("notebook").Exists) DrawNotebookPage(window, other.D("notebook"), other.S("url"), secondary, 94, editorWidth, bottom - 94, false);
                    else Text(other.S("body"), secondary + 18, 94, 12, "#C7D9E7", editorWidth - 32, visible, true);
                }
                Rectangle(x + editorWidth, ruleTop, 1, Math.Max(1, bottom - ruleTop), "#414854");
            }
            DrawCodeStatus(window, fullWidth, h, caretLine + 1, caretColumn, file);
            string terminalNotice = window.S("terminalNotice");
            if (terminalNotice.Length > 0 && (focus == "terminal" || focus == "body"))
            {
                double size = Math.Min(w - x - 26, Math.Ceiling(MeasureSceneText(terminalNotice, 12)) + 24);
                Rounded(w - size - 9, h - 61, size, 29, "#314044", 5);
                Text(terminalNotice, w - size + 2, h - 55, 12, CodeForeground, size - 18);
            }
            if (focus == "palette" || focus == "quick-open" || focus == "symbols")
                DrawCodePicker(window, w, h);
            else if (focus == "code-quick-fix")
            {
                var options = window.Items("entries").Select(item => item.S("title")).ToArray();
                double pw = Math.Min(500, w - 24), px = (w - pw) / 2, py = 66;
                Rounded(px, py, pw, 110, "#292B30", 7);
                Text("Быстрые исправления", px + 12, py + 8, 14, "#EEF1F8", pw - 24);
                for (int i = 0; i < options.Length; i++)
                {
                    double row = py + 32 + i * 23;
                    if (i == window.I("optionIndex")) Rounded(px + 5, row - 2, pw - 10, 22, "#234D72", 4);
                    Text(options[i], px + 12, row, 12, "#EEF1F8", pw - 24);
                }
                if (!scene.B("examMode"))
                    Text("↑↓ — выбрать   Enter — применить   Esc — закрыть", px + 12, py + 84, 10, "#B4BFCD", pw - 24);
            }
            else if (focus == "symbol-references" || focus == "symbol-rename")
            {
                bool references = focus == "symbol-references";
                var choices = references ? window.Items("entries").Select(item => item.S("title")).ToArray() : new string[0];
                int index = Math.Min(Math.Max(0, window.I("optionIndex")), Math.Max(0, choices.Length - 1));
                int shown = Math.Min(6, Math.Min(choices.Length, Math.Max(1, (int)((h - 135) / 25))));
                int start = Math.Max(0, index - shown + 1);
                double pw = Math.Min(650, w - 25), px = (w - pw) / 2, py = 66;
                Rounded(px - 1, py + 2, pw + 2, 80 + shown * 25, "#121419", 8);
                Rounded(px, py, pw, 80 + shown * 25, "#292B30", 8);
                Text(references ? "Использования · " + choices.Length : "Переименовать символ",
                    px + 13, py + 8, 14, "#EEF1F8", pw - 26);
                if (references)
                {
                    if (choices.Length == 0) Text("Использования не найдены", px + 13, py + 34, 12, "#B4BFCD", pw - 26);
                    for (int i = start; i < Math.Min(start + shown, choices.Length); i++)
                    {
                        double row = py + 35 + (i - start) * 25;
                        if (i == index) Rounded(px + 6, row - 2, pw - 12, 23, "#234D72", 4);
                        Text(choices[i], px + 13, row, 13, "#EEF1F8", pw - 26);
                    }
                }
                else
                {
                    Rounded(px + 7, py + 29, pw - 14, 24, "#1A1D23", 4);
                    Field(window.S("input"), window, px + 13, py + 32, pw - 26, 14, "#EEF1F8", 0, true);
                }
                if (!scene.B("examMode")) Text(references ? "↑↓ — выбрать   Enter — открыть   Esc — закрыть" : "Enter — переименовать   Esc — отменить",
                    px + 13, py + 57 + shown * 25, 11, "#B4BFCD", pw - 26);
            }
            else if (new[] { "clone-url", "goto-line", "find", "replace-find", "replace-with" }.Contains(focus))
            {
                string title = focus == "clone-url" ? "Git: Clone · введите HTTPS-ссылку (учебная копия)" :
                    focus == "replace-find" ? "Найти для замены" : focus == "replace-with" ? "Заменить на" :
                    focus == "goto-line" ? "Перейти к строке" : "Поиск";
                if (focus == "find" && window.S("status").StartsWith("Совпадение ", StringComparison.Ordinal))
                    title += " · " + window.S("status");
                string[] options = window.Items("entries").Select(item => item.S("title")).ToArray();
                int index = window.I("optionIndex"), shown = Math.Min(options.Length, Math.Min(6, Math.Max(1, (int)((h - 115) / 25))));
                int start = Math.Max(0, index - shown + 1);
                double pw = Math.Min(570, w - 105), px = (w - pw) / 2;
                Rounded(px, 38, pw, 60 + shown * 25, "#292B30", 6);
                Text(title, px + 13, 45, 10, "#C0C4CD", pw - 26);
                Field(window.S("input"), window, px + 13, 64, pw - 26, 14, "#FFFFFF", 0, true);
                for (int i = start; i < Math.Min(start + shown, options.Length); i++)
                {
                    double row = 94 + (i - start) * 25;
                    if (i == index) Rounded(px + 5, row - 3, pw - 10, 24, "#234D72", 3);
                    Text(options[i], px + 15, row, 13, "#EEEEF3", pw - 30);
                }
            }
        }

        private void DrawTerminal(Data window, double w, double h, double hitOffset = 0)
        {
            var terminal = scene.D("terminal");
            bool powershell = terminal.S("shell") == "powershell";
            Rectangle(0, 29, w, h - 29, powershell ? "#012456" : "#2B1028");
            string status = window.S("status");
            double used = status.Length == 0 ? h - 29 : h - 48;
            DrawTerminalBody(window, 0, 29, w, used, false, hitOffset);
            if (status.Length != 0)
            {
                Text(status, 16, h - 20, 11, powershell ? "#BCD0EE" : "#C9B3C5", w - 35);
            }
        }

        internal string CapturePng(bool activeOnly = false)
        {
            if (ActualWidth < 1 || ActualHeight < 1) return "";
            if (activeOnly)
            {
                var terminal = scene.Items("windows").FirstOrDefault(w => w.B("active") && w.S("app") == "terminal" &&
                    w.S("state") != "minimized");
                if (terminal == null) return "";
                Rect bounds = Bounds(terminal, 1);
                double scaleWindow = Math.Min(1, 500 / bounds.Width);
                var drawing = new DrawingVisual();
                using (var dc = drawing.RenderOpen())
                {
                    dc.PushTransform(new ScaleTransform(scaleWindow, scaleWindow));
                    var original = context;
                    var originalTerminalView = terminalView;
                    var originalTerminalBounds = terminalOutputBounds;
                    var originalLimit = terminalOutputLimit;
                    var originalPage = terminalOutputPage;
                    var originalFocused = terminalOutputFocused;
                    try { context = dc; DrawWindow(terminal, new Rect(0, 0, bounds.Width, bounds.Height)); }
                    finally
                    {
                        context = original;
                        terminalView = originalTerminalView;
                        terminalOutputBounds = originalTerminalBounds;
                        terminalOutputLimit = originalLimit;
                        terminalOutputPage = originalPage;
                        terminalOutputFocused = originalFocused;
                    }
                    dc.Pop();
                }
                var windowImage = new RenderTargetBitmap((int)Math.Ceiling(bounds.Width * scaleWindow),
                    (int)Math.Ceiling(bounds.Height * scaleWindow), 96, 96, PixelFormats.Pbgra32);
                windowImage.Render(drawing);
                return EncodePng(windowImage);
            }
            double scale = Math.Min(1, 500 / ActualWidth);
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(ActualWidth * scale), (int)Math.Ceiling(ActualHeight * scale),
                96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(this);
            return EncodePng(bitmap);
        }

        private static string EncodePng(BitmapSource bitmap)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = new MemoryStream())
            {
                encoder.Save(stream);
                return Convert.ToBase64String(stream.ToArray());
            }
        }

        private void DrawOverview()
        {
            Rectangle(0, 28, 1200, 492, "#EF17202B");
            Rounded(360, 51, 480, 38, "#3C4455", 18);
            Text(scene.S("search").Length == 0 ? "Поиск приложений" : scene.S("search"), 389, 61, 14, "#BEC9DA");
            if (scene.S("search").Length > 0 && scene.D("overviewApps").Exists)
            {
                var apps = scene.Items("overviewApps").ToArray();
                Rounded(339, 107, 522, 40 + Math.Max(1, apps.Length) * 46, "#282F38", 14);
                Text("Приложения", 356, 115, 12, "#B9C3D2");
                if (apps.Length == 0) Text("Совпадений нет", 356, 149, 14, "#CFD9E7");
                for (int index = 0; index < apps.Length; index++)
                {
                    double y = 140 + index * 46;
                    if (index == scene.I("overviewIndex")) Rounded(347, y, 506, 42, "#44556B", 8);
                    Icon(apps[index].S("path"), 361, y + 8, 26);
                    Text(apps[index].S("title"), 404, y + 11, 15, "#EDF2F8", 431);
                    AddNotebookHit(new Rect(347, y, 506, 42), ExplorerPrefix + "gnome-result", apps[index].S("title"), path: apps[index].S("path"));
                }
                return;
            }
            int i = 0;
            foreach (var window in scene.Items("windows").Where(w => w.S("state") != "closed" &&
                         w.I("workspace") == scene.I("workspace")).Reverse().Take(6).Reverse())
            {
                double x = 125 + i % 3 * 347, y = 132 + i / 3 * 165;
                Rounded(x, y, 312, 134, "#333A49", 10);
                Icon(window.S("app"), x + 132, y + 25, 40);
                Text(window.S("title"), x + 22, y + 90, 12, "#E4EBF5", 270);
                AddNotebookHit(new Rect(x, y, 312, 134), ExplorerPrefix + "gnome-preview", window.S("title"), path: window.S("id"));
                i++;
            }
            int count = Math.Max(2, scene.I("workspaceCount", 2));
            for (int workspace = 0; workspace < count; workspace++)
            {
                Rounded(510 + workspace * 55, 462, 42, 28, workspace == scene.I("workspace") ? "#8C77A3" : "#495062", 4);
                Text((workspace + 1).ToString(), 525 + workspace * 55, 467, 11, "#FFFFFF");
                AddNotebookHit(new Rect(510 + workspace * 55, 462, 42, 28), ExplorerPrefix + "gnome-workspace",
                    "Рабочий стол " + (workspace + 1), path: workspace.ToString());
            }
        }

        private void DrawScreenshot(double height = HeightUnits, double width = WidthUnits)
        {
            Rectangle(0, 0, width, height, "#66000000");
            context.DrawRoundedRectangle(null, new Pen(SceneInk("#F3F0F6"), 2),
                new Rect(width * 115 / 1200, 62, width * 970 / 1200, Math.Max(150, height - 160)), 5, 5);
            double panelX = Math.Max(8, width / 2 - 188), panelWidth = Math.Min(380, width - 16);
            Rounded(panelX, height - 77, panelWidth, 53, "#F4252530", 14);
            string caption = scene.B("screenshotCopied") ? "✓  Снимок скопирован в учебный буфер" :
                scene.B("examMode") ? "▣  Учебный снимок готов" : "▣  Учебный снимок готов   ·   Ctrl+C";
            Text(caption, panelX + 24, height - 59, 14, "#FFFFFF", panelWidth - 40);
        }

        private void DrawSwitcher(double width = WidthUnits, double height = HeightUnits)
        {
            var candidates = scene.Items("windows").Where(w => w.S("state") != "closed").ToArray();
            var windows = scene.Items("switchChoices").Select(id => candidates.FirstOrDefault(w => w.S("id") == id.Value()))
                .Where(w => w != null).ToArray();
            if (windows.Length == 0) return;
            int count = Math.Min(windows.Length, Math.Max(1, Math.Min(7, (int)((width - 30) / 106))));
            int selected = Array.FindIndex(windows, w => w.S("id") == scene.S("switchTarget"));
            int first = Math.Max(0, selected - count + 1);
            double col = Math.Min(124, (width - 24) / count);
            double left = (width - count * col - 16) / 2, top = (height - 126) / 2;
            Rounded(left, top, count * col + 16, 126, "#F4181B23", 15);
            for (int i = first; i < first + count; i++)
            {
                var window = windows[i];
                double x = left + 8 + (i - first) * col;
                if (i == selected) Rounded(x, top + 9, col - 3, 107, "#4F485E", 9);
                Icon(window.S("app"), x + (col - 41) / 2, top + 20, 41);
                string label = scene.S("gnomePractice") == "same-app" ? window.S("url").Split('/').Last() : window.S("title", AppTitle(window.S("app")));
                Text(label, x + 6, top + 73, 11, "#EAE5F0", col - 14, 2);
            }
        }

        private static string AppTitle(string app)
        { return app == "chrome" ? "Google Chrome" : app == "code" || app == "vscode" ? "Visual Studio Code" : app == "terminal" ? "Терминал" : "Файлы"; }

        private static readonly Geometry ChromeRed = Geometry.Parse("M 0.067,0.25 A 0.5,0.5 0 0 1 0.933,0.25 L 0.5,0.25 L 0.5,0.5 L 0.2835,0.625 Z");
        private static readonly Geometry ChromeYellow = Geometry.Parse("M 0.933,0.25 A 0.5,0.5 0 0 1 0.5,1 L 0.7165,0.625 L 0.5,0.5 L 0.5,0.25 Z");
        private static readonly Geometry ChromeGreen = Geometry.Parse("M 0.5,1 A 0.5,0.5 0 0 1 0.067,0.25 L 0.2835,0.625 L 0.5,0.5 L 0.7165,0.625 Z");

        private void Icon(string app, double x, double y, double size)
        {
            if (app == "chrome")
            {
                context.PushTransform(new TranslateTransform(x, y));
                context.PushTransform(new ScaleTransform(size, size));
                var hub = new Point(.5, .5);
                context.DrawEllipse(Ui.Brush("#EA4335"), null, hub, .5, .5);
                context.DrawGeometry(Ui.Brush("#EA4335"), null, ChromeRed);
                context.DrawGeometry(Ui.Brush("#FBBC05"), null, ChromeYellow);
                context.DrawGeometry(Ui.Brush("#34A853"), null, ChromeGreen);
                context.DrawEllipse(Ui.Brush("#E8F0FE"), null, hub, .26, .26);
                context.DrawEllipse(Ui.Brush("#1A73E8"), null, hub, .213, .213);
                context.Pop(); context.Pop();
            }
            else
            {
                Rounded(x, y, size, size, app == "code" ? "#137AB3" : app == "terminal" ? "#372039" : app == "files" ? "#D89557" : "#41404D", size * .15);
                Text(app == "code" ? "❯" : app == "terminal" ? ">_" : app == "apps" ? "⠿" : "▰", x + size * .16, y + size * .1, size * .55, "#F4F1F5");
            }
        }
        private void Rectangle(double x, double y, double w, double h, string fill)
        { context.DrawRectangle(SceneFill(fill), null, new Rect(x, y, Math.Max(0, w), Math.Max(0, h))); }
        private void Rounded(double x, double y, double w, double h, string fill, double radius)
        { context.DrawRoundedRectangle(SceneFill(fill), null, new Rect(x, y, Math.Max(0, w), Math.Max(0, h)), radius, radius); }
        private void TerminalField(Data window, double x, double y, double width)
        {
            var terminal = scene.D("terminal");
            string prompt = terminal.S("prompt", "student@ubuntu:" + terminal.S("cwd", "~").Replace("/home/student", "~") + "$ ");
            string value = scene.S("terminalInput");
            bool searching = window.S("focus") == "reverse-search";
            if (searching)
            {
                prompt = "Поиск «";
                string query = window.S("query");
                value = query + "»  ›  " + (query.Length == 0 ? "Введите фрагмент команды" :
                    value.Length == 0 ? "Нет совпадений" : value);
            }
            Field(prompt + value, window, x, y, width, 13, "#E9EFF6", -prompt.Length,
                window.B("active") && (window.S("app") == "terminal" || window.S("focus") == "terminal" || searching),
                scrollKey: "terminal:" + window.S("id") + ":" + window.S("activeTerminalId"));
        }

        private void Field(string value, Data window, double x, double y, double width, double size, string ink,
            int offset, bool focused, bool document = false, string scrollKey = null, Typeface face = null,
            bool hasLineBreak = false, string selectionFill = null)
        {
            if (width <= 0) return;
            if (face != null)
            {
                ProportionalField(value, window, x, y, width, size, ink, offset, focused, document, scrollKey, face, selectionFill);
                return;
            }
            var typeface = mono;
            var line = new FormattedText(value, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface,
                size, SceneInk(ink), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            int caret = window.I(document ? "bodyCursor" : "cursor") - offset;
            int anchor = window.I(document ? "bodyAnchor" : "anchor") - offset;
            int start = Math.Max(0, Math.Min(value.Length, Math.Min(caret, anchor)));
            int end = Math.Max(0, Math.Min(value.Length, Math.Max(caret, anchor)));
            bool drawCaret = focused && caret >= 0 && caret <= value.Length;
            double cx = 0;
            if (drawCaret && caret > 0)
            {
                var prefix = new FormattedText(value.Substring(0, caret), CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight, typeface, size, SceneInk(ink), VisualTreeHelper.GetDpi(this).PixelsPerDip);
                cx = prefix.WidthIncludingTrailingWhitespace;
            }
            context.PushClip(new RectangleGeometry(new Rect(x, y, width, size * 1.7)));
            bool selectLineBreak = focused && hasLineBreak &&
                Math.Min(caret, anchor) <= value.Length && Math.Max(caret, anchor) > value.Length;
            double lineBreakWidth = Math.Ceiling(size * .6);
            double caretMargin = selectLineBreak && caret == value.Length ? lineBreakWidth + 1 : 3;
            double shift = Math.Max(0, cx - width + caretMargin);
            if (drawCaret && scrollKey != null)
            {
                double prior;
                if (fieldScroll.TryGetValue(scrollKey, out prior))
                    shift = Math.Max(shift, Math.Min(prior, Math.Max(0, cx - 3)));
                else if (fieldScroll.Count >= 32)
                    fieldScroll.Remove(fieldScroll.Keys.First());
                fieldScroll[scrollKey] = shift;
            }
            x -= shift;
            var origin = new Point(x, y);
            if (focused && document)
            {
                foreach (Data match in window.Items("matches"))
                {
                    int mark = match.Integer() - offset, length = Math.Abs(anchor - caret);
                    int lo = Math.Max(0, mark), hi = Math.Min(value.Length, mark + length);
                    if (hi > lo) context.DrawGeometry(SceneFill("#385677"), null, line.BuildHighlightGeometry(origin, lo, hi - lo));
                }
            }
            if (focused && end > start)
            {
                context.DrawGeometry(SceneFill("#35629B"), null, line.BuildHighlightGeometry(origin, start, end - start));
                line.SetForegroundBrush(SceneInk("#FFFFFF"), start, end - start);
            }
            // A newline owns no glyph in this per-line renderer. Give the
            // selected break a cell immediately after the last visible glyph
            // (including trailing spaces), on this row only.
            if (selectLineBreak)
                Rectangle(origin.X + line.WidthIncludingTrailingWhitespace, y,
                    lineBreakWidth, Math.Max(size, line.Height), "#35629B");
            context.DrawText(line, origin);
            if (drawCaret) context.DrawRectangle(SceneInk(ink), null, new Rect(x + cx, y + 1, 1.5, size * 1.3));
            context.Pop();
        }

        private void ProportionalField(string value, Data window, double x, double y, double width, double size, string ink,
            int offset, bool focused, bool document, string scrollKey, Typeface face, string selectionFill)
        {
            int caret = window.I(document ? "bodyCursor" : "cursor") - offset;
            int anchor = window.I(document ? "bodyAnchor" : "anchor") - offset;
            bool drawCaret = focused && caret >= 0 && caret <= value.Length;
            using (var shaped = new ChromeTextLine(value, face, size, SceneInk(ink), VisualTreeHelper.GetDpi(this).PixelsPerDip))
            {
                double cx = drawCaret ? shaped.Distance(caret) : 0;
                double prior = 0;
                if (drawCaret && scrollKey != null) fieldScroll.TryGetValue(scrollKey, out prior);
                double shift = ChromeTextLine.VisibleShift(cx, width, prior);
                if (drawCaret && scrollKey != null)
                {
                    if (!fieldScroll.ContainsKey(scrollKey) && fieldScroll.Count >= 32)
                        fieldScroll.Remove(fieldScroll.Keys.First());
                    fieldScroll[scrollKey] = shift;
                }
                var origin = new Point(x - shift, y);
                context.PushClip(new RectangleGeometry(new Rect(x, y, width, size * 1.7)));
                try
                {
                    // Keep a single foreground run so selecting text never changes the shaping.
                    // Use a light highlight behind dark address/document text and retain the existing
                    // dark highlight behind the white Find text.
                    var selection = SceneFill(selectionFill ?? (ink == "#FFFFFF" ? "#35629B" : "#ADC8F0"));
                    if (focused && document)
                    {
                        int length = Math.Abs(anchor - caret);
                        foreach (Data match in window.Items("matches"))
                        {
                            int mark = match.Integer() - offset;
                            DrawProportionalBounds(shaped, origin, mark, mark + length, Ui.Brush("#C6D8F1"));
                        }
                    }
                    if (focused && caret != anchor)
                        DrawProportionalBounds(shaped, origin, Math.Min(caret, anchor), Math.Max(caret, anchor), selection);
                    shaped.Draw(context, origin);
                    if (drawCaret) context.DrawRectangle(SceneInk(ink), null, new Rect(origin.X + cx, y + 1, 1.5, size * 1.3));
                }
                finally { context.Pop(); }
            }
        }

        private void DrawProportionalBounds(ChromeTextLine shaped, Point origin, int first, int end, Brush brush)
        {
            foreach (Rect bound in shaped.Bounds(first, end))
            {
                Rect shifted = bound;
                shifted.Offset(origin.X, origin.Y);
                context.DrawRectangle(brush, null, shifted);
            }
        }

        private FormattedText SceneText(string value, double size, string ink, bool code)
        {
            return new FormattedText(value, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, code ? mono : regular,
                size, SceneInk(ink), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }

        private double MeasureSceneText(string value, double size)
        {
            return string.IsNullOrEmpty(value) ? 0 : SceneText(value, size, CodeForeground, false).WidthIncludingTrailingWhitespace;
        }

        private void Text(string value, double x, double y, double size, string ink, double width = 1200, int lines = 1, bool code = false)
        {
            if (width <= 0 || string.IsNullOrEmpty(value)) return;
            var label = SceneText(value, size, ink, code);
            label.MaxTextWidth = Math.Max(1, width);
            label.MaxLineCount = lines;
            label.Trimming = TextTrimming.CharacterEllipsis;
            context.DrawText(label, new Point(x, y));
        }
    }
}
