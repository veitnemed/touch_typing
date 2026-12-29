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

        private Button PinControl(string kind, string id, string title)
        {
            var control = PlumButton("＋", delegate
            {
                bool command = kind == "command";
                bool activeLayout = id == "Bilingual" || id == "BilingualDigits" || id == "BilingualSymbols" ||
                    id == "Digits" || id == "TopRow" || id == "WordsDigits";
                var result = Request("training-plan", "action", "pin", "kind", kind, "mode", id,
                    "title", title, "layout", activeLayout ? CurrentLayout() : TypingPracticeLayout(), "trueType", false,
                    "exam", kind == "typing" && typingExamToggle.IsChecked == true,
                    "level", command ? Math.Max(0, levelSelect.SelectedIndex) : 0,
                    "count", command ? new[] { 10, 20, 40 }[Math.Max(0, measureSelect.SelectedIndex)] : 0);
                if (result.Exists) SetNotice("В плане · " + title + "   —   Меню → Мой план");
            });
            control.MinWidth = 0;
            control.Padding = new Thickness(7, 4, 7, 4);
            control.Margin = new Thickness(3);
            control.ToolTip = "Добавить в «Мой план» с выбранными параметрами";
            AutomationProperties.SetAutomationId(control, "Pin-" + kind + "-" + id);
            AutomationProperties.SetName(control, "В план · " + title);
            return control;
        }

        private Button NamesButton(string mode, Action launch)
        {
            var names = PlumButton("Названия команд", launch);
            names.MinWidth = 0;
            names.Padding = new Thickness(6, 4, 6, 4);
            names.FontSize = 12;
            AutomationProperties.SetAutomationId(names, "Names-" + mode);
            return names;
        }

        private Grid WithPlanControls(Grid tile, Option option)
        {
            var card = (Button)tile.Children[0];
            var pad = card.Padding;
            card.MinHeight = 210;
            card.Padding = new Thickness(pad.Left, 48, pad.Right, pad.Bottom);
            bool course = IsNavigationCourse(option.Value);
            var pin = PinControl(course ? "navigation" : "typing", option.Value, option.Caption);
            pin.HorizontalAlignment = HorizontalAlignment.Left;
            pin.VerticalAlignment = VerticalAlignment.Top;
            pin.Margin = new Thickness(9, 7, 0, 0);
            ModeCard(pin, WarmPanel, WarmEdge);
            tile.Children.Add(pin);
            if (course)
            {
                var badge = Label("20 задач · " + TypingPracticeLayout(), 13,
                    SystemParameters.HighContrast ? SystemColors.WindowTextBrush : WarmAccent, true);
                badge.HorizontalAlignment = HorizontalAlignment.Right;
                badge.VerticalAlignment = VerticalAlignment.Top;
                badge.Margin = new Thickness(0, 17, 15, 0);
                badge.IsHitTestVisible = false;
                tile.Children.Add(badge);
            }
            else tile.Children.Add(PracticeDifficulty(option));
            return tile;
        }

        private Grid PlanGraphic(Data pin, Data source, bool coding)
        {
            string mode = pin.S("mode");
            bool keys = pin.S("kind") != "typing";
            var frame = new Grid { Height = 76, Margin = new Thickness(4, 5, 4, 7), ClipToBounds = true };
            bool contrast = SystemParameters.HighContrast;
            var paper = new Border { Background = contrast ? SystemColors.WindowBrush : Ui.Brush("#382D49"),
                Margin = new Thickness(3, 6, 3, 6), RenderTransformOrigin = new Point(.5, .5),
                RenderTransform = new System.Windows.Media.RotateTransform(-2) };
            frame.Children.Add(paper);
            if (keys)
            {
                var first = pin.S("kind") == "preset" && source != null ?
                    source.Items("items").FirstOrDefault(x => x.B("available")) : source;
                if (first != null)
                    frame.Children.Add(new Viewbox { Child = ArcadeGesture(DisplayLabGesture(first.S("keys")), PlumAccent),
                        StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(9) });
            }
            else
            {
                bool ru = pin.S("layout") == "RU";
                string sample = IsReadingCard(mode) ? ReadingCardSample(mode, ru) : ru ? "у старой пристани" : "by the old pier";
                var text = ReferenceLabel(coding ? "● ● ●\n01  " + (mode.StartsWith("Git") ? "git status" : "cfg.fs = 8800") : sample,
                    coding ? 14 : 19, ReferenceText, true);
                text.FontFamily = coding ? LiveArcadeStyle.Mono : new System.Windows.Media.FontFamily("Georgia");
                text.TextWrapping = TextWrapping.NoWrap;
                text.TextTrimming = TextTrimming.CharacterEllipsis;
                text.VerticalAlignment = VerticalAlignment.Center;
                var sheet = new Border { Child = text, Padding = new Thickness(10, 2, 10, 2),
                    Background = contrast ? SystemColors.WindowBrush : Ui.Brush(coding ? "#181420" : "#514063"),
                    BorderBrush = PlumEdge, BorderThickness = new Thickness(1), Margin = new Thickness(7, 8, 7, 6),
                    CornerRadius = new CornerRadius(coding ? 6 : 0), RenderTransformOrigin = new Point(.5, .5),
                    RenderTransform = new System.Windows.Media.RotateTransform(coding ? 0 : 1) };
                frame.Children.Add(sheet);
            }
            return frame;
        }

        private Button PlanAction(string caption, string id, Action action, bool primary = false)
        {
            var button = PlumButton(caption, action, primary);
            button.Padding = new Thickness(6, 4, 6, 4);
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
                root.Children.Add(LibraryNote("План пока пуст. Нажмите + на карточке тренировки."));
            var presets = pins.Any(x => x.S("kind") == "preset") ?
                Request("shortcut-presets").Items("presets").Where(x => x.I("count") > 0).ToArray() : new Data[0];
            var skills = library.Items("skills").Select(x => x.D("skill")).Where(x => !x.B("hidden")).ToArray();
            var grid = new Grid();
            root.Children.Add(grid);
            for (int i = 0; i < pins.Length; i++)
            {
                var pin = pins[i];
                string kind = pin.S("kind"), mode = pin.S("mode");
                int level = pin.I("level"), volume = pin.I("volume");
                var source = (kind == "preset" ? presets : skills).FirstOrDefault(x => x.S("id") == mode);
                bool ready = kind == "typing" || kind == "navigation" || source != null;
                string title = (source == null ? pin.S("title") : source.S("title"));
                string description = kind == "preset" ? "Набор · " + volume : "Команда · " +
                    (level == 0 ? "Авто" : PythonDifficultyNames[level-1]) + " · " + volume;
                if (kind == "navigation") description = "Навигация · " + pin.S("layout") + " · 20 заданий";
                if (kind == "typing")
                    description = "Печать · " + (mode == "CodeMixed" ? "RU / EN" : pin.S("layout")) + " · " + PythonDifficultyNames[level] +
                        (volume == 5 ? " · без лимита" : " · " + (volume+1) + " цикл.") +
                        (pin.B("trueType") ? " · True Type" : pin.B("exam") ? " · Экзамен" : "") +
                        (pin.I("seconds") == 30 ? " · 30 с" : pin.I("seconds") > 0 ? " · " + pin.I("seconds") / 60 + " мин" : "") +
                        (mode == "CodeAssist" ? " · " + pin.S("codeLibrary") : "");
                bool git = mode == "GitBasics" || mode == "GitAdvanced";
                bool coding = git || mode == "Project" || mode.StartsWith("Code");
                var body = Stack();
                var header = new DockPanel();
                var actions = new DockPanel { LastChildFill = true };
                body.Children.Add(header);
                foreach (string action in new[] { "remove", "down", "up" })
                {
                    string caption = action == "up" ? "↑" : action == "down" ? "↓" : "−";
                    var move = PlanAction(caption, action + "-" + i, delegate {
                        if (Request("training-plan", "action", action, "key", pin.S("key")).Exists)
                            ShowPage(PlanPage);
                    });
                    move.MinWidth = 34;
                    move.MinHeight = 34;
                    move.IsEnabled = action == "up" ? i > 0 : action == "down" ? i+1 < pins.Length : true;
                    move.ToolTip = action == "up" ? "Выше" : action == "down" ? "Ниже" : "Убрать";
                    AutomationProperties.SetName(move, move.ToolTip + " · " + title);
                    DockPanel.SetDock(move, Dock.Right);
                    (action == "remove" ? header : actions).Children.Add(move);
                }
                if (kind != "preset" && kind != "navigation")
                {
                    var choices = kind == "typing" ? PythonDifficultyNames : new[] { "Авто" }.Concat(PythonDifficultyNames).ToArray();
                    var picker = Select("Сложность · " + title, choices, level, 114);
                    AutomationProperties.SetAutomationId(picker, "Plan-level-" + i);
                    picker.SelectionChanged += delegate {
                        if (picker.SelectedIndex < 0 || picker.SelectedIndex == level) return;
                        if (Request("training-plan", "action", "level", "key", pin.S("key"), "level", picker.SelectedIndex).Exists)
                            ShowPage(PlanPage);
                        else picker.SelectedIndex = level;
                    };
                    DockPanel.SetDock(picker, Dock.Right);
                    header.Children.Add(picker);
                }
                var badge = ReferenceLabel((i+1).ToString("00") + (coding ? "  КОД" : kind == "typing" ? "  ПЕЧАТЬ" : kind == "navigation" ? "  НАВИГАЦИЯ" : "  КЛАВИШИ"), 11, PlumAccent, true);
                badge.VerticalAlignment = VerticalAlignment.Center;
                header.Children.Add(badge);
                var heading = ReferenceLabel(title, 17, ReferenceText, true);
                var detail = ReferenceLabel(ready ? description : "Недоступно в каталоге", 13, ReferenceMuted, false);
                foreach (var label in new[] { heading, detail })
                {
                    label.ToolTip = label.Text;
                    label.TextWrapping = TextWrapping.NoWrap;
                    label.TextTrimming = TextTrimming.CharacterEllipsis;
                    body.Children.Add(label);
                }
                var graphic = PlanGraphic(pin, source, coding);
                body.Children.Add(graphic);
                var launch = Stack(true);
                actions.Children.Add(new Viewbox { Child = launch, StretchDirection = StretchDirection.DownOnly,
                    HorizontalAlignment = HorizontalAlignment.Left, Height = 42 });
                var start = PlanAction("Начать", "start-" + i, delegate {
                    if (kind == "typing")
                    {
                        plannedTyping = pin;
                        StartTypingAttempt(mode, level, volume, pin.I("seconds"), pin.B("exam"), pin.B("trueType"));
                    }
                    else if (kind == "navigation") { navigationFromPlan = true; StartSelection(mode, navigationLayout: pin.S("layout", "EN")); }
                    else if (kind == "preset") StartShortcutPreset(mode, volume);
                    else StartShortcutSeries(new[] { source }, Math.Max(0, level-1), level == 0, false, volume);
                }, true);
                start.IsEnabled = ready;
                AutomationProperties.SetName(start, "Начать " + title);
                launch.Children.Add(start);
                if (kind == "typing" && mode != "CodeAssist" && !IsNavigationShorts(mode))
                    launch.Children.Add(PlanAction("True Type", "true-" + i, delegate {
                        plannedTyping = pin;
                        StartTypingAttempt(mode, level, volume, pin.I("seconds"), false, true);
                    }));
                else if (ready && kind != "typing" && kind != "navigation" && (kind == "preset" || source.B("canRecall")))
                {
                    var names = NamesButton(kind + ":" + mode, delegate {
                        if (kind == "preset") StartShortcutPreset(mode, volume, true);
                        else StartShortcutSeries(new[] { source }, Math.Max(0, level-1), level == 0, false, volume, true);
                    });
                    names.IsEnabled = ready;
                    launch.Children.Add(names);
                }
                body.Children.Add(actions);
                grid.Children.Add(ArcadeCardPanel(body, new Thickness(10), fill: PlumPanel, edge: PlumEdge));
            }
            ArrangeTypingCards(grid, false, 3, true);
            return Scroll(root);
        }
    }
}
