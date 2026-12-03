using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private CheckBox ShortcutLcdOption(bool inLesson)
        {
            var option = new CheckBox {
                Content = inLesson ? "LCD" : "Пиксельный LCD в горячих клавишах",
                IsChecked = library.B("shortcutLcdStyle"), Foreground = ReferenceText,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = inLesson ? new Thickness(10, 0, 0, 0) : new Thickness(0, 0, 0, 13)
            };
            const string label = "Пиксельный LCD в горячих клавишах";
            AutomationProperties.SetAutomationId(option, inLesson ? "ShortcutLcdToggle" : "StudioShortcutLcd");
            AutomationProperties.SetName(option, label);
            option.ToolTip = label;
            RoutedEventHandler change = delegate {
                bool enabled = option.IsChecked == true;
                if (enabled == library.B("shortcutLcdStyle")) return;
                var updated = Request("settings", "shortcutLcdStyle", enabled);
                if (updated.Exists && string.IsNullOrWhiteSpace(engine.Notice)) library = updated;
                option.IsChecked = library.B("shortcutLcdStyle");
                if (inLesson)
                {
                    ApplyShortcutLcdStyle();
                    practiceBody.Focus();
                }
            };
            option.Checked += change;
            option.Unchecked += change;
            return option;
        }

        private void ApplyShortcutLcdStyle()
        {
            bool lcd = library.B("shortcutLcdStyle") && !SystemParameters.HighContrast;
            tape.ShortcutLcd = lcd;
            tape.InvalidateVisual();
            AutomationProperties.SetItemStatus(tape, lcd ? "LCD" : "Стандартный");
            practiceSurface.Background = lcd ? LivePalette.Paint("#181F1B", "#EEF0DF") : Brushes.Transparent;
            titleLabel.FontFamily = lcd ? LiveUiFont.Display : LiveUiFont.ForWeight(FontWeights.Medium);
            lessonProgress.Background = lcd ? LivePalette.Paint("#344637", "#C6D0AD") : ReferenceField;
            if (lcd) lessonProgress.Foreground = LivePalette.Paint("#D1DF9B", "#3B533A");
            else LiveArcadeStyle.ApplyProgress(lessonProgress);
        }
    }
}
