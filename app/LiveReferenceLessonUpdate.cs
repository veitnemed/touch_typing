using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private void UpdateReferenceLesson(Data task)
        {
            bool circle = state.S("routeKind") == "circle";
            bool recorded = state.S("routeKind") == "recorded-loop";
            if (recorded)
                lessonContext.Text = state.S("scenario") + "   ·   Круг " + (state.I("recordedLaps") + 1);
            else if (circle)
            {
                string track = state.S("circleTrack");
                string topic = track == "chrome" ? "Chrome" : track == "code" ? "VS Code" : "Окна Windows";
                lessonContext.Text = "Мой круг  /  " + topic + "   ·   " + state.S("scenario") +
                    "   ·   Пройдено за занятие: " + state.I("circleCompleted");
            }
            else lessonContext.Text = state.S("scenario");
            if (InLiveExam) lessonContext.Text = "Экзамен  /  " + lessonContext.Text;
            int count = state.I("scenarioLength"), step = state.I("scenarioStep");
            bool boundedCourse = state.S("routeKind") == "course" && state.I("actionLimit") > 0;
            int total = boundedCourse ? state.I("actionLimit") : count;
            int completed = Math.Max(0, Math.Min(total, state.I(boundedCourse ? "solved" : "scenarioCompletedGoals")));
            referenceScenarioProgress.Maximum = Math.Max(1, total);
            referenceScenarioProgress.Value = completed;
            UpdateLiveArcade(completed, total);
            referenceScenarioProgress.Visibility = total > 0 ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetName(referenceScenarioProgress,
                (boundedCourse ? "Прогресс занятия: " : "Прогресс задания: ") + completed + " из " + total);
            UpdateReferenceKeycaps(task, count, step);
            DrawReferenceTerminalTheory();
            if (referenceHelpOpen) DrawReferenceLessonHelp(task);
        }

        private void UpdateLiveArcade(int completed, int total)
        {
            LiveArcadeStyle.ApplyProgress(referenceScenarioProgress);
            referenceLabPulse.Refresh(state.I("solved", completed), state.I("errors"),
                (double)completed / Math.Max(1, total), true, paused || state.B("limitDecisionPending") || state.B("transitionPending"));
        }

        private bool PickingProjectFolder(Data task)
        {
            if (task.S("id") != "circle-folder-open") return false;
            var editor = state.D("scene").Items("windows").FirstOrDefault(w => w.B("active") && w.S("pickerMode") == "open-folders");
            return editor != null && !editor.Items("entries").Skip(Math.Max(0, editor.I("optionIndex"))).Take(1)
                .Any(item => string.Equals(task.S("text"), item.S("title"), StringComparison.OrdinalIgnoreCase));
        }

        private void UpdateReferenceKeycaps(Data task, int count, int step)
        {
            string raw = InLiveExam ? state.S("examHintKeys") : task.S("physicalKeys", task.S("keys"));
            string text = InLiveExam ? state.S("examHintText") : task.S("text");
            bool guided = InLiveExam ? raw.Length > 0 || text.Length > 0 : state.B("showGuide", true) || referenceHelpOpen;
            var steps = raw.Split(new[] { " → " }, StringSplitOptions.None);
            bool folderSelection = !InLiveExam && guided && PickingProjectFolder(task);
            string shown = !guided ? "" : folderSelection ? "↑ / ↓" : raw.Length > 0 ? string.Join(" → ", steps.Select(chord =>
                string.Join(" + ", chord.Split('+').Select(LessonCap)))) :
                task.S("id").StartsWith("open-") ? "⊞  →  " + text + "  →  Enter" :
                task.S("id") == "command/delivery-read-match" ? (state.S("desktopProfile") == "windows" ? "Get-Content" : "cat") + " [CSV]" :
                task.S("id") == "command/filter-incident" ? "grep [ID] app.log" :
                task.S("id") == "command/powershell-incident" ? "Select-String [ID] sync.log" :
                text;
            string signature = (guided ? "guided:" : "independent:") + shown + "|" + raw + "|" + step + "/" + count;
            if (signature == referenceKeySignature) return; // Input and timer ticks should not rebuild visual children.
            referenceKeySignature = signature;
            labKeys.ToolTip = InLiveExam ? null : folderSelection ? "Выберите папку стрелками или введите часть её имени." :
                guided && raw.Length > 0 && DisplayLabGesture(raw) != shown ? DisplayLabGesture(raw) : null;
            string accessible = folderSelection ? "Стрелки вверх и вниз" : raw.Length == 0 || !guided ? shown : string.Join(" → ", steps.Select(chord =>
                string.Join(" + ", chord.Split('+').Select(token => ArrowName(token) ?? EditorPhysicalLabel(token)))));
            AutomationProperties.SetName(labKeys, accessible + (count > 0 ? "   ·   шаг " + step + "/" + count : ""));
            referenceKeysFrame.Visibility = guided && shown.Length > 0 ? Visibility.Visible : Visibility.Hidden;
            if (!guided || raw.Length == 0)
            {
                labKeys.Text = shown;
                return;
            }
            labKeys.Inlines.Clear();
            for (int stepIndex = 0; stepIndex < steps.Length; stepIndex++)
            {
                if (stepIndex > 0) labKeys.Inlines.Add(new Run(" → "));
                string[] keys = steps[stepIndex].Split('+');
                for (int i = 0; i < keys.Length; i++)
                {
                    if (i > 0) labKeys.Inlines.Add(new Run(" + "));
                    var chip = new Border { Child = ReferenceLabel(folderSelection ? shown : LessonCap(keys[i]), 17, ReferenceText, true),
                        ToolTip = InLiveExam ? null : folderSelection ? "Стрелки вверх и вниз" : ArrowName(keys[i]) ?? EditorPhysicalLabel(keys[i]),
                        Padding = new Thickness(9, 2, 9, 2), CornerRadius = new CornerRadius(2),
                        BorderThickness = new Thickness(1), BorderBrush = LivePalette.Paint("#678C82", "#83AB9C"),
                        Background = ReferencePrimary };
                    labKeys.Inlines.Add(new InlineUIContainer(chip) { BaselineAlignment = BaselineAlignment.Center });
                }
            }
        }

        private void UpdateReferenceGuideVisibility()
        {
            if (labGuide == null) return;
            bool keys = library.B("liveShowKeys"), hands = library.B("liveShowHands");
            bool allows = keys || hands;
            labGuide.Visibility = allows && !referenceHelpOpen && !InLiveExam ? Visibility.Visible : Visibility.Collapsed;
            string aidName = keys && hands ? "Клавиатура и положение рук" :
                keys ? "Клавиатура" : hands ? "Положение рук" : "Учебные подсказки скрыты";
            string keyLabels = keyboard == null ? null : keyboard.ReferenceAidDescription;
            AutomationProperties.SetName(labGuide, keys && !string.IsNullOrWhiteSpace(keyLabels) ?
                aidName + ". " + keyLabels : aidName);
            AutomationProperties.SetItemStatus(labGuide, (keys ? "keyboard" : "no-keyboard") +
                ";" + (hands ? "hands" : "no-hands"));
            // Keep the work surface primary. A short but intrinsically wide rail
            // lays out keycaps at native size instead of shrinking a 1050-DIP canvas.
            var lesson = center.Content as FrameworkElement;
            double lessonHeight = lesson != null ? lesson.ActualHeight : ActualHeight;
            labGuide.Height = Math.Max(100, Math.Min(keys ? 180 : 165, lessonHeight * (keys ? .26 : .23)));
        }

        private void ToggleReferenceTerminalTheory()
        {
            if (InLiveExam || !state.D("commandTheory").Exists || !labActive || paused || labSavePending || state.B("limitDecisionPending")) return;
            commandTheoryChoice = commandTheoryRail.Visibility != Visibility.Visible;
            DrawReferenceTerminalTheory();
            labDesktop.Focus();
        }

        private void DrawReferenceTerminalTheory()
        {
            var card = state.D("commandTheory");
            bool expanded = commandTheoryChoice ?? state.B("showGuide", true);
            bool available = card.Exists && !InLiveExam;
            referenceTheory.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
            commandTheoryRail.Visibility = available && expanded ? Visibility.Visible : Visibility.Collapsed;
            if (!available) { commandTheorySignature = null; return; }
            var signature = card.S("shell") + "|" + card.S("title") + "|" + card.S("why") + "|" + card.S("observe") + "|" + expanded;
            if (signature == commandTheorySignature) return;
            commandTheorySignature = signature;
            commandTheoryShell.Text = "ТЕОРИЯ   /   " + card.S("shell");
            commandTheoryTitle.Text = card.S("title");
            commandTheoryWhy.Text = card.S("why");
            commandTheoryObserve.Text = card.S("observe");
            commandTheoryToggleText.Text = expanded ? "Скрыть теорию" : "Теория";
            SetReferenceLessonAction(referenceTheory, commandTheoryToggleText.Text + " · " + DisplayLabGesture("F2"));
            commandTheoryScroll.ScrollToTop();
        }

        private void OpenReferenceLessonHelp()
        {
            if (InLiveExam || !labActive || paused || labSavePending) return;
            if (referenceHelpOpen) { CloseReferenceLessonHelp(); return; }
            referenceHelpOpen = true;
            if (!state.B("showGuide", true))
            {
                var next = Request("lab-hint");
                if (next.Exists) RenderLab(next);
            }
            DrawReferenceLessonHelp(state.D("task"));
            UpdateReferenceKeycaps(state.D("task"), state.I("scenarioLength"), state.I("scenarioStep"));
            UpdateReferenceGuideVisibility();
        }

        private void DrawReferenceLessonHelp(Data task)
        {
            const string noHelp = "Выполните текущее действие в рабочей области.";
            referenceHelpText.Text = "Подсказка · " + (state.B("showGuide", true) ? task.S("hint", noHelp) : state.S("phase", noHelp)) +
                "\n" + string.Join(" · ", state.Items("objectives").Select(value => value.Value())) +
                (state.D("guide").S("note").Length == 0 ? "" : "\n" + state.D("guide").S("note"));
            referenceHintPanel.Visibility = Visibility.Visible;
        }

        private void CloseReferenceLessonHelp()
        {
            referenceHelpOpen = false;
            referenceHintPanel.Visibility = Visibility.Collapsed;
            UpdateReferenceKeycaps(state.D("task"), state.I("scenarioLength"), state.I("scenarioStep"));
            UpdateReferenceGuideVisibility();
            var lesson = center.Content as FrameworkElement;
            if (lesson != null) lesson.Focus();
        }
    }
}
