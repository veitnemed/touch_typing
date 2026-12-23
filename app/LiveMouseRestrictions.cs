using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private const string MouseResetChord = "Ctrl+Shift+F11";
        private static readonly string[] MouseRestrictionFields = {
            "restrictMouseMinimize", "restrictMouseMaximize", "restrictMouseClose", "restrictMouseHome"
        };
        private readonly bool mouseRestrictionsBypassed =
            Environment.GetEnvironmentVariable("NABIRASHKA_MOUSE_UNRESTRICTED") == "1";
        private bool mouseResetPending, mouseResetHeld;
        private Dictionary<string, CheckBox> mouseRestrictionControls;

        private bool MouseRestricted(string field)
        {
            return !mouseRestrictionsBypassed && !mouseResetPending && library.B(field);
        }

        private void GuardMouseButton(Button button, string field)
        {
            // The button stays focusable and enabled for keyboard and UI Automation.
            MouseButtonEventHandler guard = delegate(object sender, MouseButtonEventArgs e)
            {
                if (e.StylusDevice == null && MouseRestricted(field)) e.Handled = true;
            };
            button.PreviewMouseDown += guard;
            button.PreviewMouseUp += guard;
        }

        private FrameworkElement BuildMouseRestrictionSettings()
        {
            var fields = Stack();
            fields.Children.Add(ArcadeCardHeader("Управление мышью", "hand-aid", ReferenceAccent));
            fields.Children.Add(ReferenceLabel("Не выполнять эти действия по клику в основном окне Набирашки. Клавиатура работает как раньше. " +
                "Панель задач, значки рабочего стола, системные меню и другие окна не меняются.", 13, ReferenceMuted, false));
            var captions = new[] { "Свернуть окно", "Развернуть или восстановить окно", "Закрыть окно", "Перейти на главную по логотипу" };
            mouseRestrictionControls = new Dictionary<string, CheckBox>();
            for (int i = 0; i < MouseRestrictionFields.Length; i++)
            {
                string field = MouseRestrictionFields[i];
                var control = new CheckBox { Content = captions[i], IsChecked = MouseRestricted(field),
                    Foreground = ReferenceText, IsEnabled = !mouseRestrictionsBypassed, Margin = new Thickness(0, 5, 0, 0) };
                AutomationProperties.SetAutomationId(control, field);
                control.Click += delegate { ChangeMouseRestriction(field, control.IsChecked == true); };
                mouseRestrictionControls.Add(field, control);
                fields.Children.Add(control);
            }
            var reset = ActionButton("Снять все ограничения · " + MouseResetChord, ResetMouseRestrictions);
            AutomationProperties.SetAutomationId(reset, "StudioMouseReset");
            reset.HorizontalAlignment = HorizontalAlignment.Left;
            fields.Children.Add(reset);
            if (mouseRestrictionsBypassed)
                fields.Children.Add(ReferenceLabel("Приложение запущено без ограничений мыши.", 13, ReferenceMuted, false));
            var card = ArcadeCardPanel(fields, new Thickness(20));
            card.Margin = new Thickness(0, 11, 0, 0);
            return card;
        }

        private void SyncMouseRestrictionControls()
        {
            if (page == SettingsPage && mouseRestrictionControls != null)
                foreach (var pair in mouseRestrictionControls) pair.Value.IsChecked = MouseRestricted(pair.Key);
        }

        private void ChangeMouseRestriction(string field, bool enabled)
        {
            if (MouseRestricted(field) == enabled) return;
            object[] payload = mouseResetPending
                ? MouseRestrictionFields.SelectMany(key => new object[] { key, key == field && enabled }).ToArray()
                : new object[] { field, enabled };
            if (SaveMouseRestrictions(payload)) mouseResetPending = false;
            SyncMouseRestrictionControls();
        }

        private bool SaveMouseRestrictions(object[] payload)
        {
            var reply = Request("settings", payload);
            if (!reply.Exists || !string.IsNullOrEmpty(engine.Notice)) return false;
            library = reply;
            return true;
        }

        private void ResetMouseRestrictions()
        {
            // Restore pointer access immediately even if the storage write fails.
            mouseResetPending = true;
            if (SaveMouseRestrictions(MouseRestrictionFields.SelectMany(key => new object[] { key, false }).ToArray()))
            {
                mouseResetPending = false;
                SetNotice("Ограничения мыши сняты.");
            }
            else SetNotice("Ограничения сняты до выхода, но сброс не сохранён. Повторите сброс в настройках.");
            SyncMouseRestrictionControls();
        }

        private bool RouteMouseResetKey(bool down, ModifierKeys modifiers)
        {
            if (!down)
            {
                bool wasHeld = mouseResetHeld;
                mouseResetHeld = false;
                return wasHeld;
            }
            if (mouseResetHeld) return true;
            if (modifiers != (ModifierKeys.Control | ModifierKeys.Shift) ||
                !(mouseResetPending || MouseRestrictionFields.Any(key => library.B(key)))) return false;
            mouseResetHeld = true;
            ResetMouseRestrictions();
            return true;
        }

        private bool RouteCapturedMouseResetKey(string key, bool down, ICollection<string> held)
        {
            if (key != "F11") return false;
            var modifiers = ModifierKeys.None;
            if (held.Contains("LCtrl") || held.Contains("RCtrl")) modifiers |= ModifierKeys.Control;
            if (held.Contains("LShift") || held.Contains("RShift")) modifiers |= ModifierKeys.Shift;
            if (held.Contains("LAlt") || held.Contains("RAlt")) modifiers |= ModifierKeys.Alt;
            if (held.Contains("LSuper") || held.Contains("RSuper")) modifiers |= ModifierKeys.Windows;
            return RouteMouseResetKey(down, modifiers);
        }
    }
}
