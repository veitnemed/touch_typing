using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private static readonly Brush ShortcutPresetFill = LivePalette.Paint("#301E2E", "#FCF2F7");
        private string lastShortcutPreset = "";
        private int lastShortcutPresetLength;
        private string shortcutPresetFocus = "";

        private FrameworkElement BuildShortcutPresets()
        {
            var root = Stack();
            var response = Request("shortcut-presets");
            if (!response.Exists)
            {
                root.Children.Add(PlumButton("Повторить загрузку наборов", delegate { ShowPage(HotkeysPage); }));
                return root;
            }
            var presets = response.Items("presets").ToArray();
            var heading = ReferenceLabel("Готовые тренировки", 20, ReferenceText, true);
            heading.Margin = new Thickness(0, 0, 0, 10);
            root.Children.Add(heading);
            root.Children.Add(ShortcutPresetGrid(presets.Where(preset => preset.B("builtin"))));
            var personal = presets.Where(preset => !preset.B("builtin")).ToArray();
            if (personal.Length > 0)
            {
                var title = ReferenceLabel("Свои наборы", 20, ReferenceText, true);
                title.Margin = new Thickness(0, 8, 0, 9);
                root.Children.Add(title);
                root.Children.Add(ShortcutPresetGrid(personal));
            }
            return root;
        }

        private static string ShortcutPresetIcon(string id)
        {
            switch (id)
            {
                case "editing": return "document";
                case "vscode": return "code-practice";
                case "browser": return "browser-tabs";
                case "desktop": return "window-stack";
                case "terminal": return "terminal";
                case "taskbar": return "taskbar";
                case "navigation": return "direction";
                case "digits": return "number-row";
                default: return "keys";
            }
        }

        private FrameworkElement ShortcutPresetGrid(IEnumerable<Data> presets)
        {
            var grid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, -9, 0) };
            grid.SizeChanged += delegate(object sender, SizeChangedEventArgs args)
            {
                if (args.WidthChanged) grid.Columns = args.NewSize.Width >= 840 ? 3 : args.NewSize.Width >= 520 ? 2 : 1;
            };
            foreach (var preset in presets)
            {
                string id = preset.S("id"), title = preset.S("title");
                var contents = Stack();
                var edit = PlumButton("Настроить", delegate { OpenShortcutPreset(preset); });
                edit.Content = ReferenceIcon("gear", 17, color: SystemParameters.HighContrast ? SystemColors.ControlTextBrush : PlumAccent);
                edit.Width = 32;
                edit.Padding = new Thickness(0);
                edit.Margin = new Thickness(8, 0, 0, 0);
                edit.VerticalAlignment = VerticalAlignment.Center;
                edit.ToolTip = "Настроить набор";
                AutomationProperties.SetName(edit, "Настроить набор «" + title + "»");
                AutomationProperties.SetAutomationId(edit, "ShortcutPresetEdit-" + id);
                var heading = new DockPanel { Height = 44 };
                DockPanel.SetDock(edit, Dock.Right);
                heading.Children.Add(edit);
                heading.Children.Add(ArcadeCardHeader(title, ShortcutPresetIcon(id), PlumAccent, trimTitle: true));
                contents.Children.Add(heading);

                var sample = preset.Items("items").Where(item => item.B("available"))
                    .Select(item => DisplayLabGesture(item.S("keys"))).Where(keys => keys.Length > 0).Take(3).ToArray();
                var preview = new Grid { Height = 53, Margin = new Thickness(0, 4, 0, 2) };
                if (sample.Length > 0)
                {
                    var keys = ArcadeGesture(sample[0], PlumAccent);
                    keys.HorizontalAlignment = HorizontalAlignment.Center;
                    keys.ToolTip = string.Join("   ·   ", sample);
                    preview.Children.Add(keys);
                }
                contents.Children.Add(preview);
                contents.Children.Add(ShortcutPresetRecord(preset));

                var start = PlumButton("Начать", delegate { StartShortcutPreset(id); }, true);
                start.HorizontalAlignment = HorizontalAlignment.Stretch;
                start.Margin = new Thickness(0, 7, 0, 0);
                start.IsEnabled = preset.I("count") > 0;
                AutomationProperties.SetName(start, "Начать тренировку «" + title + "»");
                AutomationProperties.SetAutomationId(start, "ShortcutPresetStart-" + id);
                var footer = new DockPanel();
                var pin = PinControl("preset", id, title);
                pin.IsEnabled = start.IsEnabled;
                DockPanel.SetDock(pin, Dock.Right);
                footer.Children.Add(pin);
                footer.Children.Add(start);
                contents.Children.Add(footer);
                var names = NamesButton("preset:" + id, delegate { StartShortcutPreset(id, 0, true); });
                names.IsEnabled = start.IsEnabled;
                if (!preset.B("canRecall")) names.ToolTip = "Укажите названия действий в настройке набора";
                contents.Children.Add(names);
                var card = ArcadeCardPanel(contents, fill: ShortcutPresetFill, edge: PlumEdge);
                if (preset.S("description").Length > 0) card.ToolTip = preset.S("description");
                card.Margin = new Thickness(0, 0, 9, 9);
                grid.Children.Add(card);
                if (id == shortcutPresetFocus)
                {
                    card.Loaded += delegate
                    {
                        if (id != shortcutPresetFocus) return;
                        (start.IsEnabled ? start : edit).Focus();
                        card.BringIntoView();
                        shortcutPresetFocus = "";
                    };
                }
            }
            return grid;
        }

        private static FrameworkElement ShortcutPresetRecord(Data preset)
        {
            var record = preset.D("record");
            var row = new UniformGrid { Columns = 2, MinHeight = 24 };
            double seconds = record.N("seconds");
            string time = TimeSpan.FromSeconds(seconds).ToString(seconds < 3600 ? @"mm\:ss" : @"h\:mm\:ss");
            foreach (var metric in new[] {
                new[] { "practice", "Точность", record.Exists ? Format(record.N("accuracy")) + "%" : "—" },
                new[] { "clock", "Время", record.Exists ? time : "—" }
            })
            {
                var cell = Stack(true);
                cell.HorizontalAlignment = HorizontalAlignment.Center;
                cell.Children.Add(ReferenceIcon(metric[0], 14, new Thickness(0, 0, 5, 0), PlumAccent));
                var value = ReferenceLabel(metric[2], 13, ReferenceMuted, true);
                AutomationProperties.SetAutomationId(value, "ShortcutPresetRecord-" + metric[0] + "-" + preset.S("id"));
                AutomationProperties.SetName(value, metric[1] + " " + metric[2]);
                cell.Children.Add(value);
                cell.ToolTip = record.Exists ? metric[1] + " лучшей завершённой тренировки" : "Появится после завершённой тренировки";
                row.Children.Add(cell);
            }
            return row;
        }

        private static string PresetCount(int count, string one = "сочетание", string few = "сочетания", string many = "сочетаний")
        {
            int last = count % 10;
            string suffix = count % 100 >= 11 && count % 100 <= 14 ? many :
                last == 1 ? one : last >= 2 && last <= 4 ? few : many;
            return count + " " + suffix;
        }

        private void StartShortcutPreset(string id, int previousLength = 0, bool namesOnly = false)
        {
            if ((active && practicePause == null) || !EnsureMenuEngine()) return;
            if (namesOnly)
            {
                var preset = Request("shortcut-presets").Items("presets").FirstOrDefault(item => item.S("id") == id);
                if (preset != null && !preset.B("canRecall")) { OpenShortcutPreset(preset); return; }
            }
            var answer = Request("shortcut-start", "preset", id, "fixedLength", true, "limit", previousLength, "namesOnly", namesOnly);
            if (!answer.Exists) return;
            lastShortcutPreset = id;
            lastShortcutPresetLength = answer.I("limit");
            page = HotkeysPage;
            if (practiceCatalog != PlanPage) practiceCatalog = HotkeysPage;
            StartSession(answer);
        }
    }
}
