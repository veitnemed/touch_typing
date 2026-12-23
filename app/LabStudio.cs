using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private bool labActive;
        private static readonly int[] LabActionLimits = { 0, 20, 40, 60, 100 };
        private static readonly int[] LabTimeLimits = { 0, 180, 600 };
        private int lastLabLimit, lastLabTimer;
        private string lastLabMission = "";
        private string lastLabRouteKind = "";
        private int lastLabRuntimeActions, lastLabRuntimeSeconds;
        private bool lastLabAdaptiveGuide;
        private Button labHint;
        private Button labDecisionContinue, labDecisionFinish, labDecisionArmedButton;
        private Key labDecisionArmedKey;
        private TextBlock labDecisionError;
        private FrameworkElement labDecisionOverlay;
        private string labApp = "ubuntu", labMode = "sandbox";
        private int labLevel;
        private string labDesktopProfile = "ubuntu";
        private Button labDesktopUbuntuChoice, labDesktopWindowsChoice;

        private string LessonDesktopProfile
        { get { return labApp == "windows" || labApp == "workday" || labApp == "terminal" ? labDesktopProfile : "ubuntu"; } }

        private void HydrateDesktopProfile(Data settings)
        {
            if (!settings.Exists || !string.IsNullOrWhiteSpace(engine.Notice)) return;
            string id = settings.S("desktopProfile");
            if ((id != "ubuntu" && id != "windows") || id == labDesktopProfile) return;
            if (labApp == "ubuntu" || labApp == "windows") labApp = id;
            labDesktopProfile = id;
            lastLabMission = "";
            lastLabRouteKind = "";
        }

        private FrameworkElement BuildDesktopProfileChoice(Action redraw)
        {
            var group = new UniformGrid { Rows = 1 };
            labDesktopUbuntuChoice = DesktopProfileButton("Ubuntu", "ubuntu", redraw);
            labDesktopWindowsChoice = DesktopProfileButton("Windows", "windows", redraw);
            group.Children.Add(labDesktopUbuntuChoice);
            group.Children.Add(labDesktopWindowsChoice);
            var selector = FilterPill(group, "Учебная система Live");
            selector.HorizontalAlignment = HorizontalAlignment.Right;
            selector.ToolTip = "Система симулятора определяет сочетания клавиш и задания Live.";
            AutomationProperties.SetAutomationId(selector, "LabDesktopProfileSelector");
            return selector;
        }

        private Button DesktopProfileButton(string label, string id, Action redraw)
        {
            bool selected = labDesktopProfile == id;
            Button button = null;
            button = FilterPillButton(label, delegate
            {
                if (labDesktopProfile == id) return;
                var updated = Request("settings", "desktopProfile", id);
                if (!updated.Exists || !string.IsNullOrWhiteSpace(engine.Notice) || updated.S("desktopProfile") != id)
                {
                    if (string.IsNullOrWhiteSpace(notice.Text))
                        SetNotice("Не удалось сохранить выбор системы. Повторите действие.");
                    button.Focus();
                    return;
                }
                library = updated;
                HydrateDesktopProfile(updated);
                redraw();
                var next = id == "windows" ? labDesktopWindowsChoice : labDesktopUbuntuChoice;
                if (next != null) next.Focus();
            }, 83);
            SetTypingLanguageState(button, selected);
            AutomationProperties.SetAutomationId(button, "LabDesktopProfile-" + id);
            AutomationProperties.SetName(button, label + (selected ? ", выбрано" : ", выбрать для практики"));
            AutomationProperties.SetItemStatus(button, selected ? "Выбрано" : "");
            button.ToolTip = "Тренировать сочетания и рабочий стол " + label + " в симуляции";
            return button;
        }

        private bool UsesSelectedDesktop(Data item)
        {
            string target = item.S("desktopProfile");
            return target.Length == 0 || target == labDesktopProfile;
        }
        private LabSceneView labDesktop;
        private Border labGuide;
        private FrameworkElement pausedLabView;
        private LabKeyboardCapture labCapture;
        private readonly HashSet<string> labViewportKeys = new HashSet<string>();
        private readonly string labQaNavigationTrace = Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_NAV_TRACE");
        private int labNativeLayoutGeneration;
        private string labNativeLayout;
        private TextBlock labTask, labKeys, labStatus;
        private Button labPause, labFinish, labKeyAid, labHandAid, labMistakeAid;
        private Button labEnglishInput;
        private string labInputProblem;

        private bool legacyLiveTraining;

        private void LaunchLiveCard(string app)
        {
            if (!legacyLiveTraining) { labApp = app; OpenSelectionCatalog(); return; }
            if (active || !EnsureMenuEngine()) return;
            labApp = app;
            var options = Request("mode-options", "scope", "live", "mode", LiveOptionId);
            if (!options.Exists) return;
            labLevel = options.I("level");
            int guide = options.I("variant", 2);
            labMode = guide == 1 ? "drill" : "sandbox";
            string mission = options.S("mission");
            StartLabAttempt(mission, mission.Length == 0 ? "course" : "mission", !options.B("configured"),
                actionOverride: LabActionLimits[options.I("length")], timeOverride: LabTimeLimits[options.I("timer")],
                adaptiveGuide: guide == 2);
        }

        private void ReturnToLiveCatalog()
        {
            ShowPage(LivePage);
        }

        private bool labSavePending, labExplicitFinishPending;
        private bool lastLabExam;
        private bool InLiveExam { get { return lastLabExam; } }

        private void StartLabAttempt(string mission, string routeKind = "",
            bool defaultBudget = false, int? actionOverride = null, int? timeOverride = null, bool adaptiveGuide = false,
            bool examMode = false, string desktopOverride = null, string guidanceOverride = null)
        {
            if (!legacyLiveTraining) return;
            if (active || !EnsureMenuEngine()) return;
            if (Keyboard.Modifiers != ModifierKeys.None)
            {
                SetNotice("Отпустите модификаторы, затем запустите упражнение.");
                return;
            }
            int actions = actionOverride ?? LabActionLimits[lastLabLimit];
            int seconds = timeOverride ?? LabTimeLimits[lastLabTimer];
            int testSeconds;
            if (verifyMode && seconds > 0 && int.TryParse(Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_SOFT_FINISH_SECONDS"), out testSeconds))
                seconds = Math.Max(1, Math.Min(seconds, testSeconds));
            string guidance = string.IsNullOrEmpty(guidanceOverride) ? (labMode == "drill" ? "independent" : "guided") : guidanceOverride;
            string desktop = routeKind == "circle" ? "windows" : string.IsNullOrEmpty(desktopOverride) ? labDesktopProfile : desktopOverride;
            var fields = new List<object> {
                "desktopProfile", desktop, "app", labApp, "mode", labMode, "level", labLevel,
                "guidance", guidance, "mission", mission, "singleSession", true,
                "softFinish", true, "combinedLimits", true, "nativeEnglishInput", true, "explicitTransitions", true
            };
            if (routeKind.Length > 0) fields.AddRange(new object[] { "routeKind", routeKind });
            if (examMode) fields.AddRange(new object[] { "examMode", true });
            if (adaptiveGuide) fields.AddRange(new object[] { "adaptiveGuide", true });
            if (!examMode && (adaptiveGuide || routeKind == "circle" || routeKind == "recorded-loop")) fields.AddRange(new object[] { "learningCycle", true });
            if (!defaultBudget) fields.AddRange(new object[] { "seconds", seconds, "actionLimit", actions });
            int seed;
            if (verifyMode && int.TryParse(Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_SEED"), out seed))
                fields.AddRange(new object[] { "seed", seed });
            var initial = Request("lab-start", fields.ToArray());
            if (!initial.Exists || initial.B("startBlocked"))
            {
                if (string.IsNullOrWhiteSpace(notice.Text))
                    SetNotice(initial.S("saveError", "Не удалось открыть занятие. Повторите запуск."));
                return;
            }
            page = LivePage;
            labSavePending = labExplicitFinishPending = false;
            labInputProblem = "";
            lastLabMission = initial.S("mission");
            lastLabRouteKind = initial.S("routeKind");
            lastLabExam = examMode || initial.B("examMode") || lastLabRouteKind == "exam";
            lastLabRuntimeActions = initial.I("actionLimit");
            lastLabRuntimeSeconds = initial.I("timeLimit");
            lastLabAdaptiveGuide = initial.B("adaptiveGuide");
            ResetWorkoutPaint();
            labActive = active = true;
            paused = true;
            state = initial;
            pressed.Clear();
            UpdateHeader();
            ResetTypingEffectAudio();
            center.Content = lastLabRouteKind == "exam" ? BuildLiveExamSession(initial) : MakeReferenceLesson();
            ((FrameworkElement)center.Content).Focus();
            labNativeLayoutGeneration++;
            labNativeLayout = KnownNativeLessonLayout(KeyboardLayout(0));
            // A restarted process can use a different Windows layout than
            // the draft. Preserve a deliberate virtual layout in that case.
            initial = SyncLabNativeLayout(labNativeLayout, false) ?? initial;
            RenderLab(initial);
            ResumeLab();
        }

        private void ToggleLabAid(bool keys)
        {
            var next = Request("settings", keys ? "liveKeys" : "liveHands", !library.B(keys ? "liveShowKeys" : "liveShowHands"));
            if (next.Exists && string.IsNullOrWhiteSpace(engine.Notice))
            {
                library = next;
                RenderLab(state);
            }
        }

        private void ToggleLabMistake()
        {
            var next = Request("settings", "mistakeKeys", !library.B("showMistakeKey", true));
            if (next.Exists) { library = next; RenderLab(state); }
        }

        private string LabPauseKey()
        { return state.B("sceneUsesEscape") || state.D("task").S("keys").Split('+').Contains("Esc") ? LabPauseAlternate() : "Esc"; }
        private string LabPauseAlternate()
        { return state.D("scene").B("diagnosticWorkspace") || state.D("task").S("keys").Split('+').Contains("F8") ? "F6" : "F8"; }
        private string LabEndKey()
        { return state.D("task").S("keys").Split('+').Contains("F10") ? "F9" : "F10"; }

        private static string KnownNativeLessonLayout(IntPtr hkl)
        {
            switch (hkl.ToInt64() & 0x3ff)
            {
                case 0x09: return "EN";
                case 0x19: return "RU";
                default: return null;
            }
        }

        private Data SyncLabNativeLayout(string layout, bool takeOver)
        {
            if (layout == null) return null;
            var next = Request("lab-native-layout", "layout", layout, "takeOver", takeOver);
            return next.Exists ? next : null;
        }

        private void SelectLabEnglishInput()
        {
            if (!labActive || paused || !IsActive || labEnglishInput.Visibility != Visibility.Visible) return;
            labInputProblem = Native.ActivateEnglishInput();
            if (labInputProblem.Length == 0)
            {
                var next = SyncLabNativeLayout("EN", true);
                if (next != null)
                {
                    labNativeLayout = "EN";
                    RenderLab(next);
                }
            }
            else RenderLab(state);
            labDesktop.Focus();
        }

        private void QueueLabNativeLayout(IntPtr hkl)
        {
            var layout = KnownNativeLessonLayout(hkl);
            if (layout == null) return;
            int generation = labNativeLayoutGeneration;
            // Keep delivery ordered with low-level scan-code callbacks, while
            // leaving WM_INPUTLANGCHANGE itself free of engine calls.
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                if (!labActive || labNativeLayoutGeneration != generation) return;
                ObserveLabNativeLayout(layout);
            }));
        }

        private void ObserveLabNativeLayout(string layout)
        {
            if (layout == null || layout == labNativeLayout) return;
            var next = SyncLabNativeLayout(layout, true);
            if (next == null) return;
            labNativeLayout = layout;
            if (!labSavePending && !next.B("finished")) RenderLab(next);
        }

        private void ResumeLab()
        {
            if (labSavePending || state.B("limitDecisionPending") || state.B("transitionPending")) return;
            if (!labActive || !IsActive || (!paused && labCapture != null)) return;
            ObserveLabNativeLayout(KnownNativeLessonLayout(KeyboardLayout(0)));
            if (Keyboard.Modifiers != ModifierKeys.None)
            {
                labStatus.Text = "Отпустите модификаторы, затем нажмите «Продолжить».";
                return;
            }
            try
            {
                if (labCapture == null)
                {
                    labCapture = new LabKeyboardCapture(new WindowInteropHelper(this).Handle, Dispatcher, CaptureLabKey);
                    labCapture.Suspend();
                }
                var next = Request("lab-resume");
                if (!next.Exists)
                {
                    if (labDecisionOverlay != null) labDecisionError.Text = notice.Text;
                    return;
                }
                if (next.B("paused") || next.B("finished"))
                {
                    labCapture.Suspend();
                    RenderLab(next);
                    return;
                }
                RestorePausedLabView();
                labCapture.Resume();
                paused = false;
                pressed.Clear();
                RenderLab(next);
                if (labActive && !paused) timer.Start();
            }
            catch (Win32Exception)
            {
                StopLabCapture();
                paused = true;
                wallpaper.SetMotion(false);
                RefreshTypingPaint();
                const string problem = "Захват клавиш недоступен. Нажмите «Продолжить», чтобы повторить.";
                if (labDecisionOverlay != null) labDecisionError.Text = problem;
                else if (labPauseNotice != null)
                {
                    labPauseNotice.Text = problem;
                    labPauseNotice.Visibility = Visibility.Visible;
                }
                else
                {
                    labStatus.Text = problem;
                    labStatus.Foreground = Error;
                }
            }
        }

        private void StopLabCapture()
        {
            if (labCapture != null) labCapture.Dispose();
            labCapture = null;
            labViewportKeys.Clear();
        }

        private void PauseLab()
        {
            if (labCapture != null) labCapture.Suspend(suppressRepeats: true);
            if (labSavePending) return;
            if (!labActive || paused) return;
            paused = true;
            wallpaper.SetMotion(false);
            RefreshTypingPaint();
            pressed.Clear();
            labViewportKeys.Clear();
            if (labDesktop != null) labDesktop.DismissWorkbenchMenu();
            var next = Request("lab-pause");
            if (next.Exists) RenderLab(next);
            if (!labActive || labSavePending || state.B("limitDecisionPending") || state.B("transitionPending")) return;
            if (state.B("finishingMission")) { ShowLabDecisionOverlay(true); return; }
            pausedLabView = center.Content as FrameworkElement;
            center.Content = null;
            center.Content = BuildLabPause(pausedLabView);
        }

        private void RestorePausedLabView()
        {
            if (pausedLabView == null) return;
            var overlay = center.Content as Grid;
            if (overlay != null) overlay.Children.Remove(pausedLabView);
            center.Content = null;
            pausedLabView.IsHitTestVisible = true;
            pausedLabView.IsEnabled = true;
            center.Content = pausedLabView;
            pausedLabView = null;
            labPauseNotice = null;
            labDecisionOverlay = null;
            labDecisionArmedButton = null;
            ((FrameworkElement)center.Content).Focus();
        }

        private void ToggleLabPause()
        { if (paused) ResumeLab(); else PauseLab(); }

        private void RetryLabStep(Button resume)
        {
            if (!labActive || !paused || labSavePending || !state.B("canRetryStep")) return;
            var next = Request("lab-retry-step");
            if (next.Exists) RenderLab(next);
            if (labPauseNotice == null) return;
            bool restored = next.Exists && next.B("paused") && next.B("canRetryStep");
            if (restored)
            {
                labDesktop.ResetViewport();
                if (referenceHelpOpen) CloseReferenceLessonHelp();
                resume.Focus();
            }
            string problem = next.S("saveError");
            if (problem.Length == 0) problem = engine.Notice;
            labPauseNotice.Text = !string.IsNullOrWhiteSpace(problem) ? problem :
                restored ? next.S("status") : "Не удалось восстановить шаг. Повторите попытку.";
            labPauseNotice.Visibility = Visibility.Visible;
        }

        private void ApplyLabNotebookCommand(string command, int cell, int offset)
        {
            if (!labActive || paused || !IsActive || referenceHelpOpen || state.B("limitDecisionPending")) return;
            var next = Request("lab-notebook-action", "action", command, "cell", cell, "offset", offset);
            if (next.Exists) RenderLab(next);
        }

        private void ApplyLabExplorerCommand(string command, string path)
        {
            if (!labActive || paused || !IsActive || referenceHelpOpen || state.B("limitDecisionPending")) return;
            var next = Request("lab-explorer-action", "action", command, "path", path);
            if (next.Exists) RenderLab(next);
        }

        private void ApplyLabChromeSurfaceCommand(string action, string owner, int slot)
        {
            if (!labActive || paused || !IsActive || referenceHelpOpen || state.B("limitDecisionPending")) return;
            var next = Request("lab-browser-surface-action", "action", action, "owner", owner, "slot", slot);
            if (next.Exists) RenderLab(next);
        }

        private void ApplyLabBrowserHistoryCommand(string action, string path)
        {
            if (!labActive || paused || !IsActive || referenceHelpOpen || state.B("limitDecisionPending")) return;
            var next = Request("lab-browser-history-focus", "action", action, "path", path);
            if (next.Exists) RenderLab(next);
        }

        private void ApplyLabBrowserTabCommand(string action, string index)
        {
            if (!labActive || paused || !IsActive || referenceHelpOpen || state.B("limitDecisionPending")) return;
            var next = Request("lab-browser-tab-search", "action", action, "index", index);
            if (next.Exists) RenderLab(next);
        }

        private static bool LabEditingRepeat(string key)
        {
            switch (key)
            {
                case "Left": case "Right": case "Up": case "Down":
                case "Home": case "End": case "PageUp": case "PageDown":
                case "Backspace": case "Delete": return true;
                default: return false;
            }
        }

        private void CaptureLabKey(int vk, int scan, bool extended, bool down, bool nativeRepeat, string value, IntPtr inputLayout)
        {
            if (!labActive || paused || !IsActive) return;
            string key = ScanKey(scan, extended, vk);
            if (RouteCapturedMouseResetKey(key, down, pressed)) return;
            if (HandlePaintActivation(PaintActivationKey(key), down, nativeRepeat, !pressed.Any(IsModifier))) return;
            if (state.S("routeKind") == "exam")
            {
                if (key.Length == 0 || nativeRepeat || (down ? !pressed.Add(key) : !pressed.Remove(key))) return;
                if (down && key == "Esc" && !state.B("sceneUsesEscape") && !pressed.Any(IsModifier)) { PauseLab(); return; }
                QueueLabKey(WorkoutBareSpace(key, down), "key", key, "pressed", down);
                return;
            }
            // Only targeted QA runs expose these physical navigation keys, never typed text.
            if (verifyMode && down &&
                (labQaNavigationTrace == "workspace" && (vk == 0x21 || vk == 0x22) ||
                 labQaNavigationTrace == "terminal" && (vk == 0x24 || vk == 0x27) ||
                 labQaNavigationTrace == "workday-keypad" && scan == 0x47))
            {
                var cachedModifiers = new[] { "LSuper", "RSuper", "LShift", "RShift", "LCtrl", "RCtrl", "LAlt", "RAlt" };
                var label = "VK=" + vk.ToString("X2") + " scan=" + scan.ToString("X2") +
                    " extended=" + extended + " key=" + key +
                    " held=" + string.Join("+", cachedModifiers.Where(pressed.Contains));
                AutomationProperties.SetItemStatus(labStatus, label);
            }
            if (key.Length == 0) return;
            bool repeat = down && (nativeRepeat || pressed.Contains(key));
            if (repeat)
            {
                if (InLiveExam || !pressed.Contains(key) || (!LabEditingRepeat(key) && (string.IsNullOrEmpty(value) || value.Any(char.IsControl)))) return;
            }
            else if (down ? !pressed.Add(key) : !pressed.Remove(key)) return;
            // A workbench menu owns its input, including keys without an action.
            // Pair consumed keydowns with keyups even when the menu has since closed.
            if (down)
            {
                if (!repeat) labViewportKeys.Remove(key);
                if (!InLiveExam && !referenceHelpOpen && !state.B("editorClosePending") &&
                    ((!pressed.Any(k => IsModifier(k) && k != "LShift" && k != "RShift") &&
                      labDesktop.NotebookViewportKey(key, pressed.Contains("LShift") || pressed.Contains("RShift"))) ||
                     labDesktop.HasLocalWorkbenchMenu))
                {
                    labViewportKeys.Add(key);
                    return;
                }
                if (labViewportKeys.Contains(key)) return;
            }
            else if (labViewportKeys.Remove(key)) return;
            if (down && !repeat && !pressed.Any(IsModifier))
            {
                if (key == "F3" && labEnglishInput.Visibility == Visibility.Visible) { SelectLabEnglishInput(); return; }
                if (InLiveExam && key == "Esc" && !state.B("sceneUsesEscape")) { PauseLab(); return; }
                if (!InLiveExam && key == "F2" && state.D("commandTheory").Exists && !state.D("task").S("keys").Split('+').Contains("F2"))
                { ToggleReferenceTerminalTheory(); return; }
                if (!InLiveExam && key == "F1" && !state.D("task").S("keys").Split('+').Contains("F1"))
                { OpenReferenceLessonHelp(); return; }
                if (!InLiveExam && key == "Esc" && referenceHelpOpen) { CloseReferenceLessonHelp(); return; }
                if (!InLiveExam && (key == LabPauseKey() || key == LabPauseAlternate())) { PauseLab(); return; }
                if (!InLiveExam && key == LabEndKey()) { FinishLab(); return; }
                if (!InLiveExam && key == "F4" && !state.D("task").S("keys").Split('+').Contains("F4")) { ToggleLabAid(true); return; }
                if (!InLiveExam && key == "F7" && !state.D("task").S("keys").Split('+').Contains("F7")) { ToggleLabAid(false); return; }
            }
            bool bareSpace = WorkoutBareSpace(key, down);
            QueueLabKey(bareSpace, "key", key, "pressed", down, "nativeLayout", KnownNativeLessonLayout(inputLayout) ?? "",
                "text", key == "Print" && down
                ? labDesktop.CapturePng(state.D("scene").B("debugDay") && (pressed.Contains("LAlt") || pressed.Contains("RAlt"))) : value ?? "");
        }

        private void QueueLabKey(bool bareSpace, params object[] fields)
        {
            QueuePracticeInput("lab-key", next =>
            {
                if (!labActive || !next.Exists) return;
                RecordWorkoutPaint(next, WorkoutPaintInput.Live, bareSpace);
                RenderLab(next);
            }, false, fields);
        }

        private void RenderLab(Data next)
        {
            // A displayed hint belongs to that step. Do not let an open
            // help surface expose the answer to a later recall exercise.
            bool completedPrevious = referenceHelpOpen && state != null && state.Exists && next.I("solved") > state.I("solved");
            state = next;
            if (state.B("finished") || state.B("examFailed")) { FinishLab(); return; }
            if (completedPrevious) CloseReferenceLessonHelp();
            paused = state.B("paused");
            wallpaper.SetScene(LabArtworkScene(), true);
            wallpaper.SetMotion(!paused && !state.B("transitionPending") && !state.B("limitDecisionPending") &&
                !referenceHelpOpen && TypingSceneMotionEnabled);
            RefreshTypingPaint();
            if (state.S("routeKind") == "exam") { RenderLiveExam(); return; }
            bool sceneCompleted = state.B("transitionPending");
            if (state.B("limitDecisionPending") || sceneCompleted)
            {
                if (labCapture != null) labCapture.Suspend(suppressRepeats: sceneCompleted);
                timer.Stop();
                pressed.Clear();
            }
            int remaining = state.I("remaining"), seconds = state.I("timeLimit");
            timerLabel.Visibility = seconds > 0 || state.B("finishingMission") ? Visibility.Visible : Visibility.Collapsed;
            timerLabel.Text = state.B("finishingMission") ? "Дорабатываем миссию" :
                (remaining / 60).ToString("00") + ":" + (remaining % 60).ToString("00");
            timerLabel.ToolTip = state.B("finishingMission") ? "Ограничение снято до конца текущей миссии." :
                "Оставшееся время";
            int actionLimit = state.I("actionLimit");
            AutomationProperties.SetHelpText(timerLabel, actionLimit > 0 ?
                state.I("solved") + " из " + actionLimit + " действий" : "Оставшееся время");
            if (verifyMode)
                AutomationProperties.SetItemType(labTask, state.S("scenario") + "    ·    " + state.S("phase") +
                    "\nВыполнено " + state.I("solved"));
            var task = state.D("task");
            bool examMode = InLiveExam;
            bool guided = !examMode && state.B("showGuide", true);
            var sceneEditor = state.D("scene").Items("windows").FirstOrDefault(w => w.B("active") && w.S("focus") == "palette");
            bool findingCommand = guided && sceneEditor != null && task.S("id") == "palette-choose" && task.S("text").Length > 0 &&
                !sceneEditor.Items("entries").Skip(Math.Max(0, sceneEditor.I("optionIndex"))).Take(1).Any(item => item.S("title") == task.S("text"));
            string coachPrompt = state.S("coachPrompt"), coachReason = state.S("coachReason");
            labTask.Text = guided || examMode ? task.S("title") : coachPrompt.Length > 0 ? coachPrompt : state.S("phase");
            if (findingCommand) labTask.Text = "Найдите команду «" + task.S("text") + "»";
            if (guided && PickingProjectFolder(task)) labTask.Text = "Выберите папку «" + task.S("text") + "»";
            string objectives = coachPrompt.Length > 0 ? coachReason :
                string.Join("\n", state.Items("objectives").Select(item => item.Value())) +
                (coachReason.Length > 0 ? "\n" + coachReason : "");
            labTask.ToolTip = examMode ? null : (state.S("desktopProfile", LessonDesktopProfile) == "windows" ? "Windows 10" : "Ubuntu") + " · " + state.S("scenario") +
                "\n" + objectives;
            labKeys.ToolTip = guided ? task.S("hint") : "";
            AutomationProperties.SetHelpText(labKeys, guided ? task.S("physicalKeys", task.S("keys")) : "");
            AutomationProperties.SetHelpText(labTask, guided ? task.S("text") : "");
            // A WPF TextBlock with empty HelpText falls back to its tooltip.
            // Keep QA input metadata separate from visible/accessibility hints.
            if (verifyMode && !examMode)
            {
                string keys = task.S("keys"), text = task.S("text");
                // Many navigation tasks carry the target row's title in Text;
                // it describes the destination and must not be typed.
                string id = task.S("id");
                AutomationProperties.SetItemStatus(labKeys,
                    keys.Length > 0 && (id == "quick-choose" || id == "save") ? text : "");
                AutomationProperties.SetItemStatus(labTask,
                    keys.Length > 0 ? "keys:" + keys : text.Length > 0 ? "text:" + text : "none:");
            }
            labDesktop.Update(state.D("scene"), labApp);
            if (HasNotebookHandoffWitness(state))
                AutomationProperties.SetItemType(labDesktop, NotebookHandoffWitness(state));
            string status = state.S("status").Replace("LSuper", "⊞").Replace("RSuper", "⊞ прав.").Replace("Super", "⊞");
            string held = string.Join(" + ", state.Items("held").Select(key => LiveKeyboard.Title(key.Value())));
            bool needsEnglish = !paused && !sceneCompleted && state.S("feedback") == "layout" &&
                KnownNativeLessonLayout(KeyboardLayout(0)) == "RU";
            labEnglishInput.Visibility = needsEnglish ? Visibility.Visible : Visibility.Collapsed;
            if (!needsEnglish) labInputProblem = "";
            labStatus.Text = sceneCompleted ? "Все действия сценария выполнены" : paused ? "Пауза · пробел — продолжить" :
                needsEnglish ? (string.IsNullOrEmpty(labInputProblem) ? "Переключи раскладку на EN" : labInputProblem) :
                examMode ? LiveExamNotice(state) :
                state.B("waitingForInput") ? WaitingForInputHint :
                (status.Length > 0 ? status : "Нажмите сочетание из задания") + (held.Length > 0 ? "   ·   Нажато " + held : "");
            labStatus.Foreground = state.S("feedback") == "error" ? Error : state.S("feedback") == "good" ? Ui.Brush("#A6D8B0") : Dim;
            labStatus.ToolTip = needsEnglish ? labStatus.Text : null;
            UpdateReferenceLesson(task);
            if (findingCommand) referenceKeysFrame.Visibility = Visibility.Hidden;
            else if (guided && sceneEditor != null && task.S("id") == "palette-choose") referenceKeysFrame.Visibility = Visibility.Visible;
            SetReferenceLessonAction(labPause, paused ? "Продолжить · пробел" : "Пауза · " + (examMode ? "Esc" : DisplayLabGesture(LabPauseKey())));
            var pauseGlyph = labPause.Content as TextBlock;
            if (pauseGlyph != null)
            {
                bool showAlternate = !examMode && !paused && LabPauseKey() != "Esc";
                pauseGlyph.Text = paused ? "▶" : showAlternate ? "Ⅱ " + LabPauseKey() : "Ⅱ";
                pauseGlyph.FontSize = showAlternate ? 15 : 25;
            }
            SetReferenceLessonAction(labFinish, "Результат · " + DisplayLabGesture(LabEndKey()));
            labKeyAid.ToolTip = "Показать или скрыть клавиатуру · " + DisplayLabGesture("F4");
            labHandAid.ToolTip = "Показать или скрыть руки · " + DisplayLabGesture("F7");
            var guide = examMode ? null : state.D("guide").Items("steps").FirstOrDefault();
            var exerciseLayout = state.D("scene").S("layout") == "RU" ? "RU" : "EN";
            var guideTargets = guide == null || findingCommand ? Enumerable.Empty<Data>() : guide.Items();
            keyboard.Update(library.Items("keyboard"), exerciseLayout,
                guideTargets, examMode ? Enumerable.Empty<string>() : state.Items("held").Select(key => key.Value()),
                !examMode && library.B("showMistakeKey", true) && state.S("feedback") == "error" ? state.S("lastKey") : "",
                !examMode && library.B("liveShowKeys"), !examMode && library.B("liveShowHands"), true,
                library.S("keyboardProfile", "matebook-d16"), library.S("fnMode", "hotkeys"), library.B("monochromeKeyboard"));
            AutomationProperties.SetItemType(labGuide, "Раскладка клавиатуры: " + exerciseLayout);
            labKeyAid.Opacity = library.B("liveShowKeys") ? 1 : .5;
            labHandAid.Opacity = library.B("liveShowHands") ? 1 : .5;
            labMistakeAid.Opacity = library.B("showMistakeKey", true) ? 1 : .5;
            UpdateReferenceGuideVisibility();
            if (sceneCompleted || state.B("limitDecisionPending")) ShowLabDecisionOverlay(false);
        }

        private void ShowLabDecisionOverlay(bool extensionPause)
        {
            bool sceneCompleted = state.B("transitionPending");
            if (labDecisionOverlay != null && ReferenceEquals(center.Content, labDecisionOverlay))
            {
                labDecisionError.Text = state.S("saveError");
                return;
            }
            RestorePausedLabView();
            pausedLabView = center.Content as FrameworkElement;
            center.Content = null;
            var overlay = new Grid { Background = Night };
            if (pausedLabView != null)
            {
                pausedLabView.IsHitTestVisible = false;
                pausedLabView.IsEnabled = false;
                overlay.Children.Add(pausedLabView);
                overlay.Children.Add(new Border { Background = sceneCompleted ? Ui.Brush("#380C1218") :
                    extensionPause ? PauseWash : Ui.Brush("#C30C1218") });
            }
            var card = Stack();
            // The engine latches which limit actually won (a late UI timer
            // repaint must not turn an actions-first outcome into a timeout).
            string cause = state.S("limitReached");
            bool timerReached = cause == "timer" || cause.Length == 0 && state.I("timeLimit") > 0 && state.I("remaining") == 0;
            var title = Label(sceneCompleted ? "Сценарий завершён" : extensionPause ? "Миссия на паузе" :
                timerReached ? "Время вышло" : "Лимит действий достигнут", 19, Ink, true);
            title.Focusable = true;
            AutomationProperties.SetAutomationId(title, sceneCompleted ? "LabSceneComplete" : extensionPause ? "LabExtensionPause" : "LabLimitChoice");
            card.Children.Add(title);
            string nextTitle = state.S("transitionNextTitle");
            var detail = Label(sceneCompleted ? state.S("scenario") + (nextTitle.Length == 0 ? "" : "\nДалее — " + nextTitle) :
                extensionPause ? "Продолжите с текущего шага или завершите занятие." :
                "Можно завершить занятие сейчас или доделать текущую миссию. Введённый текст останется на месте.", 13, Dim);
            detail.TextWrapping = TextWrapping.Wrap;
            detail.Margin = new Thickness(0, 8, 0, 12);
            card.Children.Add(detail);
            labDecisionError = Label(state.S("saveError"), 13, Error);
            labDecisionError.TextWrapping = TextWrapping.Wrap;
            card.Children.Add(labDecisionError);
            var actions = new WrapPanel();
            labDecisionFinish = ActionButton("Завершить", FinishLab);
            AutomationProperties.SetAutomationId(labDecisionFinish, sceneCompleted ? "LabSceneFinish" : "LabLimitFinish");
            labDecisionContinue = ActionButton(sceneCompleted ? "Следующий сценарий" : extensionPause ? "Продолжить" : "Доработать миссию", delegate
            {
                if (Keyboard.Modifiers != ModifierKeys.None) return;
                if (sceneCompleted)
                {
                    var reply = Request("lab-advance-scene");
                    if (!reply.Exists || reply.B("transitionPending"))
                    {
                        if (reply.Exists) RenderLab(reply);
                        labDecisionError.Text = !string.IsNullOrEmpty(reply.S("saveError")) ? reply.S("saveError") :
                            string.IsNullOrWhiteSpace(notice.Text) ? "Не удалось открыть следующий сценарий. Повторите попытку." : notice.Text;
                        return;
                    }
                    RestorePausedLabView();
                    RenderLab(reply);
                    if (!labActive || state.B("limitDecisionPending")) return;
                }
                else if (!extensionPause)
                {
                    var reply = Request("lab-limit-choice", "choice", "continue");
                    if (!reply.Exists)
                    {
                        labDecisionError.Text = notice.Text;
                        return;
                    }
                    RenderLab(reply);
                    if (reply.B("limitDecisionPending")) return;
                }
                ResumeLab();
            }, true);
            AutomationProperties.SetAutomationId(labDecisionContinue, sceneCompleted ? "LabSceneContinue" : "LabLimitContinue");
            actions.Children.Add(labDecisionFinish);
            actions.Children.Add(labDecisionContinue);
            card.Children.Add(actions);
            var panel = ReferenceLessonPanel(card, new Thickness(24), 14);
            panel.MaxWidth = 470;
            panel.Margin = new Thickness(16);
            panel.HorizontalAlignment = HorizontalAlignment.Center;
            panel.VerticalAlignment = sceneCompleted ? VerticalAlignment.Bottom : VerticalAlignment.Center;
            overlay.Children.Add(panel);
            labDecisionOverlay = overlay;
            center.Content = overlay;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                if (!ReferenceEquals(center.Content, overlay)) return;
                if (sceneCompleted) labDecisionContinue.Focus(); else title.Focus();
            }));
        }

        private string DisplayLabGesture(string raw)
        {
            string shown = DisplayGesture(raw);
            if (library.S("keyboardProfile") != "matebook-d16") return shown;
            if (library.S("fnMode", "hotkeys") == "hotkeys")
                shown = Regex.Replace(shown, @"(?<!\w)F(?:1[0-2]|[1-9])(?!\d)", match => "Fn + " + match.Value);
            if (raw.Split('+').Contains("Print"))
                shown = shown.Replace("PrtSc", library.S("fnMode", "hotkeys") == "hotkeys" ?
                    "F11 / PrtSc" : "Fn + F11 / PrtSc");
            return shown;
        }

        private bool TrySaveLab()
        {
            StopLabCapture();
            timer.Stop();
            paused = true;
            wallpaper.SetMotion(false);
            RefreshTypingPaint();
            pressed.Clear();
            var saved = Request("lab-stop");
            if (saved.Exists && saved.B("saved") && string.IsNullOrWhiteSpace(engine.Notice))
            {
                labSavePending = false;
                return true;
            }
            labSavePending = true;
            string problem = string.IsNullOrWhiteSpace(notice.Text) ?
                "Не удалось сохранить занятие. Проверьте, доступна ли папка профиля, и повторите." :
                notice.Text;
            ShowLabSaveRetry(problem);
            return false;
        }

        private void ShowLabSaveRetry(string problem)
        {
            RestorePausedLabView();
            pausedLabView = center.Content as FrameworkElement;
            center.Content = null;
            var overlay = new Grid { Background = Ui.Brush("#1D2430") };
            if (pausedLabView != null)
            {
                pausedLabView.IsHitTestVisible = false;
                pausedLabView.IsEnabled = false;
                overlay.Children.Add(pausedLabView);
                overlay.Children.Add(new Border { Background = Ui.Brush("#C30C1218") });
            }
            var card = Stack();
            var heading = Label("Занятие пока не сохранено", 18, Ink, true);
            AutomationProperties.SetAutomationId(heading, "LabSaveError");
            card.Children.Add(heading);
            var detail = Label(problem, 13, Ink);
            detail.TextWrapping = TextWrapping.Wrap;
            detail.Margin = new Thickness(0, 8, 0, 12);
            card.Children.Add(detail);
            var retry = ActionButton("Повторить сохранение", FinishLab, true);
            AutomationProperties.SetAutomationId(retry, "LabRetrySave");
            card.Children.Add(ActionButton(LabBackTitle, BackFromLab, false));
            card.Children.Add(retry);
            var panel = ReferenceLessonPanel(card, new Thickness(24), 14);
            panel.MaxWidth = 470;
            panel.Margin = new Thickness(16);
            panel.HorizontalAlignment = HorizontalAlignment.Center;
            panel.VerticalAlignment = VerticalAlignment.Center;
            overlay.Children.Add(panel);
            center.Content = overlay;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            { if (ReferenceEquals(center.Content, overlay)) retry.Focus(); }));
        }

        private void FinishLab()
        {
            if (!labActive) return;
            string route = state.S("routeKind");
            if (!InLiveExam && route != "recorded-loop" && (!state.B("finished") || labExplicitFinishPending))
            {
                // Let the server freeze its clock and decide whether the cap was
                // reached. The previous UI snapshot can be stale by one tick.
                StopLabCapture();
                timer.Stop();
                paused = true;
                wallpaper.SetMotion(false);
                RefreshTypingPaint();
                pressed.Clear();
                labExplicitFinishPending = true;
                var next = Request("lab-limit-choice", "choice", "finish");
                if (next.Exists) state = next;
                if (!next.Exists || !next.B("finished") || !next.B("saved") || !string.IsNullOrWhiteSpace(engine.Notice))
                {
                    labSavePending = true;
                    ShowLabSaveRetry(string.IsNullOrWhiteSpace(notice.Text) ?
                        "Не удалось сохранить результат. Повторите сохранение." : notice.Text);
                    return;
                }
                labExplicitFinishPending = labSavePending = false;
            }
            else if (!TrySaveLab()) return;
            var result = Request("lab-result");
            labActive = active = paused = false;
            ResetWorkoutPaint();
            pressed.Clear();
            timer.Stop();
            UpdateHeader();
            beginControl = null;
            RestorePausedLabView();
            var backdrop = center.Content as FrameworkElement;
            center.Content = null;
            if (result.Exists) center.Content = MakeReferenceLabResult(result, backdrop);
            else ReturnToLabSelection();
        }

        private void BackFromLab()
        {
            LeaveLab();
            ReturnToLabSelection();
        }

        private void ReturnToLabSelection()
        {
            if (lastLabRouteKind == "circle") ShowPage(CirclePage);
            else if (lastLabRouteKind == "exam") ShowPage(LiveExamPage);
            else ReturnToLiveCatalog();
        }

        private string LabBackTitle
        {
            get { return lastLabRouteKind == "circle" ? "К кругу" :
                lastLabRouteKind == "exam" ? "К экзаменам" : "В каталог"; }
        }

        private void LeaveLab()
        {
            StopLabCapture();
            timer.Stop();
            pressed.Clear();
            Request("lab-leave");
            labSavePending = labExplicitFinishPending = false;
            labActive = active = paused = false;
            ResetWorkoutPaint();
            RestorePausedLabView();
        }

        private void RestartLab()
        {
            if (labActive) LeaveLab();
            StartLabAttempt(lastLabRouteKind == "course" || lastLabRouteKind == "exam" ? "" : lastLabMission, lastLabRouteKind,
                actionOverride: lastLabRuntimeActions, timeOverride: lastLabRuntimeSeconds, adaptiveGuide: lastLabAdaptiveGuide,
                examMode: lastLabExam);
        }

    }
}
