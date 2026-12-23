using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private const string PlanPage = "Мой план";
        private Data plannedTyping;

        private Button PinControl(string kind, string id, string title, bool alternate = false)
        {
            var control = PlumButton(alternate ? "＋ True Type" : "В план", delegate
            {
                bool command = kind == "command";
                bool activeLayout = id == "Bilingual" || id == "BilingualDigits" || id == "BilingualSymbols" ||
                    id == "Digits" || id == "TopRow" || id == "WordsDigits";
                var result = Request("training-plan", "action", "pin", "kind", kind, "mode", id,
                    "title", title, "layout", activeLayout ? CurrentLayout() : TypingPracticeLayout(), "trueType", alternate,
                    "exam", kind == "typing" && typingExamToggle.IsChecked == true,
                    "level", command ? Math.Max(0, levelSelect.SelectedIndex) : 0,
                    "count", command ? new[] { 10, 20, 40 }[Math.Max(0, measureSelect.SelectedIndex)] : 0);
                if (result.Exists) SetNotice("В плане · " + title + "   —   Меню → Мой план");
            });
            control.MinWidth = 0;
            control.Padding = new Thickness(7, 4, 7, 4);
            control.Margin = new Thickness(3);
            control.ToolTip = "Добавить в «Мой план» с выбранными параметрами";
            AutomationProperties.SetAutomationId(control, "Pin-" + kind + "-" + id + (alternate ? "-true" : ""));
            AutomationProperties.SetName(control, "В план · " + title + (alternate ? " · True Type" : ""));
            return control;
        }

        private FrameworkElement WithPlanControls(FrameworkElement card, Option option)
        {
            var panel = Stack();
            panel.Children.Add(card);
            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            actions.Children.Add(PinControl("typing", option.Value, option.Caption));
            if (option.Value != "CodeAssist")
                actions.Children.Add(PinControl("typing", option.Value, option.Caption, true));
            panel.Children.Add(actions);
            return panel;
        }

        private Button PlanAction(string caption, string id, Action action)
        {
            var button = PlumButton(caption, action);
            button.MinWidth = 0;
            button.Margin = new Thickness(3);
            AutomationProperties.SetAutomationId(button, "Plan-" + id);
            return button;
        }

        private FrameworkElement BuildPlan()
        {
            var root = PagePanel(PlanPage);
            root.MaxWidth = 1040;
            var links = new WrapPanel();
            links.Children.Add(PlanAction("Практика печати", "typing", delegate {
                typingCatalogSection = "free";
                ShowPage(TypingPage);
            }));
            links.Children.Add(PlanAction("Горячие клавиши", "keys", OpenHotkeys));
            root.Children.Add(links);
            var result = Request("training-plan");
            if (!result.Exists) return Scroll(root);
            var pins = result.Items("pins").ToArray();
            if (pins.Length == 0)
                root.Children.Add(LibraryNote("План пока пуст. В каталоге нажмите «В план» под нужным упражнением."));
            var presets = pins.Any(x => x.S("kind") == "preset") ?
                Request("shortcut-presets").Items("presets").Where(x => x.I("count") > 0).ToArray() : new Data[0];
            var skills = library.Items("skills").Select(x => x.D("skill")).Where(x => !x.B("hidden")).ToArray();
            for (int i = 0; i < pins.Length; i++)
            {
                var pin = pins[i];
                string kind = pin.S("kind"), mode = pin.S("mode");
                int level = pin.I("level"), volume = pin.I("volume");
                var source = (kind == "preset" ? presets : skills).FirstOrDefault(x => x.S("id") == mode);
                bool ready = kind == "typing" || source != null;
                string title = (i+1) + ". " + (source == null ? pin.S("title") : source.S("title"));
                string description = kind == "preset" ? "Набор · " + volume : "Команда · " +
                    (level == 0 ? "Авто" : PythonDifficultyNames[level-1]) + " · " + volume;
                if (kind == "typing")
                    description = "Печать · " + (mode == "CodeMixed" ? "RU / EN" : pin.S("layout")) + " · " + PythonDifficultyNames[level] +
                        (volume == 5 ? " · без лимита" : " · " + (volume+1) + " цикл.") +
                        (pin.B("trueType") ? " · True Type" : pin.B("exam") ? " · Экзамен" : "") +
                        (pin.I("seconds") == 30 ? " · 30 с" : pin.I("seconds") > 0 ? " · " + pin.I("seconds") / 60 + " мин" : "") +
                        (mode == "CodeAssist" ? " · " + pin.S("codeLibrary") : "");
                var row = new DockPanel { Margin = new Thickness(0, 10, 0, 10) };
                var actions = Stack(true);
                DockPanel.SetDock(actions, Dock.Right);
                row.Children.Add(actions);
                foreach (string action in new[] { "up", "down", "remove" })
                {
                    string caption = action == "up" ? "↑" : action == "down" ? "↓" : "Убрать";
                    var move = PlanAction(caption, action + "-" + i, delegate {
                        if (Request("training-plan", "action", action, "key", pin.S("key")).Exists)
                            ShowPage(PlanPage);
                    });
                    move.IsEnabled = action == "up" ? i > 0 : action == "down" ? i+1 < pins.Length : true;
                    AutomationProperties.SetName(move, (action == "up" ? "Выше" : action == "down" ? "Ниже" : caption) + " · " + title);
                    actions.Children.Add(move);
                }
                var start = PlanAction("Начать", "start-" + i, delegate {
                    if (kind == "typing")
                    {
                        plannedTyping = pin;
                        StartTypingAttempt(mode, level, volume, pin.I("seconds"), pin.B("exam"), pin.B("trueType"));
                    }
                    else if (kind == "preset") StartShortcutPreset(mode, volume);
                    else StartShortcutSeries(new[] { source }, Math.Max(0, level-1), level == 0, false, volume);
                });
                start.IsEnabled = ready;
                AutomationProperties.SetName(start, "Начать " + title);
                actions.Children.Add(start);
                var detail = Stack();
                detail.Children.Add(ReferenceLabel(title, 17, ReferenceText, true));
                detail.Children.Add(ReferenceLabel(ready ? description : "Недоступно в каталоге", 14, ReferenceMuted, false));
                row.Children.Add(detail);
                root.Children.Add(row);
                root.Children.Add(new Separator());
            }
            return Scroll(root);
        }
    }
}
