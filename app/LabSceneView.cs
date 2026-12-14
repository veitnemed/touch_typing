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
        private Data storyClock = Data.Empty;
        private string classApp = "ubuntu";
        private DrawingContext context;
        private readonly Dictionary<string, double> fieldScroll = new Dictionary<string, double>();
        private readonly Typeface regular = LiveUiFont.Typeface(FontWeights.Normal);
        private readonly Typeface mono = new Typeface("Consolas");
        private const double WidthUnits = 1200, HeightUnits = 520;

        protected override AutomationPeer OnCreateAutomationPeer()
        { return new FrameworkElementAutomationPeer(this); }

        internal LabSceneView() { ClipToBounds = true; MinHeight = 180; FieldGridColumns = 1; }
        internal bool WitnessPythonEditor { get; set; }
        internal bool FieldFinished { get; set; }
        internal int FieldGridColumns { get; private set; }

        internal void ResetViewport()
        {
            explorerMenu = false;
            fieldRibbonKind = ""; fieldRibbonPage = 0; fieldRibbonLastIndex = -1;
            notebookMenu = "";
            notebookViewports.Clear();
            terminalScroll.Clear();
            fieldTerminalWheelOverride = false; fieldTerminalHistory = -1; fieldTerminalZoom = int.MinValue; fieldTerminalOutputStamp = "";
            fieldScroll.Clear();
            webViewports.Clear(); webScrollIds.Clear(); webBounds = Rect.Empty; webActiveKey = "";
            dossierPositions.Clear(); dossierBounds = Rect.Empty; activeDossierKey = "";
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

        internal void Update(Data next, string app = "ubuntu", Data story = null)
        {
            scene = next;
            storyClock = story ?? Data.Empty;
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
            if (scene.D("presentationApp").Exists) UpdateFieldAccessibility();
            if (storyClock.Exists && FieldClockVisible)
                System.Windows.Automation.AutomationProperties.SetName(this,
                    System.Windows.Automation.AutomationProperties.GetName(this) + ". Время истории: " + StoryClockText(false));
            InvalidateVisual();
        }

        // This mirrors the scene renderer: immersive app views do not paint an OS bar.
        internal bool FieldClockVisible
        {
            get
            {
                if (standaloneNotebook.Exists) return false;
                bool immersive = (classApp == "chrome" || classApp == "code" || classApp == "terminal") && NotebookInteractionClear() &&
                    scene.Items("windows").Any(item => item.B("active") && item.S("app") == classApp && item.S("state") != "minimized");
                if (classApp == "terminal" && scene.D("terminalWindow").Exists && !scene.D("terminalWindow").B("maximized", true) && NotebookInteractionClear()) return true;
                bool windowsImmersive = immersive && (scene.D("presentationApp").Exists || classApp == "terminal" || classApp == "chrome" || classApp == "code" && scene.Items("windows").Any(
                    item => item.B("active") && item.S("app") == "code" && item.D("notebook").Exists));
                if (scene.S("desktopStyle") == "win10" && !windowsImmersive) return scene.D("presentationApp").Exists;
                return !immersive && scene.D("presentationApp").Exists;
            }
        }

        // The active shift sheet already prints this exact clock in its issue.
        internal bool FieldDocumentShowsStoryTime(string time)
        {
            if (String.IsNullOrWhiteSpace(time)) return false;
            var active = scene.Items("windows").FirstOrDefault(w => w.B("active") && w.S("app") == "chrome" && w.S("state") != "minimized");
            if (active == null) return false;
            var page = active.D("fieldPage"); var dossier = page.D("dossier");
            if (page.D("web").Exists || page.S("role") != "review" || page.S("kind") != "chrome" || !dossier.Exists) return false;
            // Find, the browser menu and bookmark confirmation occupy the right
            // side of the page, where the issue clock is painted.
            if (active.S("focus") == "find" || active.D("chromeMenu").Items("rows").Any() || page.D("confirmation").Exists) return false;
            DossierPosition position;
            if (dossierPositions.TryGetValue(FieldWebKey(active), out position) && position.Identity == dossier.S("brand") + "|" + dossier.S("issue") + "|" + dossier.S("title") && position.Offset > (position.Height < 390 ? 10 : 16))
                return false;
            return System.Text.RegularExpressions.Regex.IsMatch(dossier.S("issue"),
                @"(?<!\d)" + System.Text.RegularExpressions.Regex.Escape(time) + @"(?!\d)");
        }

        private string StoryClockText(bool dateOnly)
        {
            DateTime date;
            string raw = storyClock.S("date");
            string formatted = DateTime.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
                ? date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) : "";
            return dateOnly ? formatted : String.Join("  ", new[] { storyClock.S("time"), formatted }.Where(x => !String.IsNullOrWhiteSpace(x)));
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
            fieldMailBounds = Rect.Empty;
            notebookHits.Clear();
            notebookTarget = null;
            notebookMenuVisible = false;
            ExplorerStartFrame();
            NotebookStartFrame(1, 0, 0);
            if (standaloneNotebook.Exists) { DrawStandaloneNotebook(); FinishSceneFrame(); return; }
            bool immersive = (classApp == "chrome" || classApp == "code" || classApp == "terminal") && NotebookInteractionClear() &&
                scene.Items("windows").Any(item => item.B("active") && item.S("app") == classApp && item.S("state") != "minimized");
            bool windowsImmersive = immersive && (scene.D("presentationApp").Exists || classApp == "terminal" || classApp == "chrome" || classApp == "code" && scene.Items("windows").Any(
                item => item.B("active") && item.S("app") == "code" && item.D("notebook").Exists));
            if (classApp == "terminal" && scene.D("terminalWindow").Exists && !scene.D("terminalWindow").B("maximized", true) && NotebookInteractionClear())
            {
                DrawFieldTerminalDesktop(dc);
                FinishSceneFrame();
                return;
            }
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
            if (scene.D("presentationApp").Exists) DrawFieldGnomeBar();
            else
            {
                Rectangle(0, 0, 1200, 28, "#151519");
                Text("●  Обзор", 15, 6, 11, "#EEEEF0");
                AddNotebookHit(new Rect(0, 0, 106, 28), ExplorerPrefix + "gnome-overview", "Обзор приложений и окон");
                Text(scene.S("gnomePractice") == "workspaces" ? "Ubuntu  ·  рабочий стол " +
                    (scene.I("workspace") + 1) + " из " + scene.I("workspaceCount") : "Ubuntu  ·  учебный рабочий стол",
                    469, 6, 11, "#CCCCD4");
                Text(scene.S("layout", "EN").ToLowerInvariant() + "    ◉    ◖)    ▰", 1080, 6, 11, "#E5E5E8");
            }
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
            if (scene.D("presentationApp").Exists) DrawFieldGnomeDock(); else DrawDock();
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
                    if (scene.D("terminalWindow").Exists) DrawFieldTerminal(window, width, height);
                    else { dc.PushTransform(new TranslateTransform(0, -29)); DrawTerminal(window, width, height + 29, -29); dc.Pop(); }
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
                DrawFieldEditorSwitcher(window, bounds.Width, bounds.Height);
                context.Pop(); context.Pop();
                return;
            }
            if (app == "files")
            {
                if (window.D("fieldPage").Exists && scene.S("desktopStyle") != "win10")
                {
                    DrawFieldNautilus(window, bounds.Width, bounds.Height, gnomeDesktop);
                    DrawFieldConfirmation(window, bounds.Width, bounds.Height);
                    context.Pop(); context.Pop();
                    return;
                }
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
                if (scene.D("presentationApp").Exists)
                {
                    DrawFieldWindowPreview(window, new Rect(x + 6, y + 5, 300, 103));
                    Icon(window.S("app"), x + 10, y + 111, 16);
                    Text(FieldWindowTitle(window), x + 32, y + 111, 12, "#E4EBF5", 267);
                }
                else
                {
                    Icon(window.S("app"), x + 132, y + 25, 40);
                    Text(window.S("title"), x + 22, y + 90, 12, "#E4EBF5", 270);
                }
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
            if (scene.D("presentationApp").Exists && scene.S("desktopStyle") == "win10")
            {
                DrawFieldWindowsSwitcher(windows, width, height);
                return;
            }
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
