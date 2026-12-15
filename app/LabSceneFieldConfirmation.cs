using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        private const string FieldConfirmationPrefix = "field-confirmation:";
        internal event Action<string> FieldConfirmationCommand;
        private Data fieldEditorSwitcher = Data.Empty;
        private int fieldEditorPreview = -1;

        internal void SetFieldEditorSwitcher(Data switcher, int preview)
        {
            fieldEditorSwitcher = switcher ?? Data.Empty;
            fieldEditorPreview = preview;
        }
        private bool OnFieldConfirmationHotspot(NotebookHit hit)
        {
            if (!hit.Action.StartsWith(FieldConfirmationPrefix, StringComparison.Ordinal)) return false;
            string action = hit.Action.Substring(FieldConfirmationPrefix.Length);
            if (action != "block" && FieldConfirmationCommand != null) FieldConfirmationCommand(action);
            return true;
        }
        private void DrawFieldEditorSwitcher(Data window, double width, double height)
        {
            if (!window.B("active") || !fieldEditorSwitcher.Exists || fieldEditorPreview < 0) return;
            var names = fieldEditorSwitcher.Items().Select(item => item.Value()).ToArray();
            if (names.Length == 0) return;
            int selected = Math.Max(0, Math.Min(names.Length - 1, fieldEditorPreview));
            int visible = Math.Max(1, Math.Min(names.Length, (int)Math.Max(1, (height - 82) / 30)));
            int first = Math.Max(0, Math.Min(names.Length - visible, selected - visible + 1));
            double w = Math.Max(80, Math.Min(500, width - 32)), x = Math.Max(4, (width - w) / 2), y = 44;
            double h = 40 + visible * 30;
            Rounded(x + 2, y + 3, w, h, "#66000000", 5);
            Rounded(x, y, w, h, "#252526", 5);
            context.DrawRoundedRectangle(null, new Pen(Ui.Brush("#505052"), 1), new Rect(x + .5, y + .5, Math.Max(1, w - 1), h - 1), 5, 5);
            Text("ОТКРЫТЫЕ РЕДАКТОРЫ", x + 14, y + 11, 11, "#B8C0CA", Math.Max(1, w - 28));
            for (int i = first; i < first + visible; i++)
            {
                double row = y + 36 + (i - first) * 30;
                if (i == selected) Rectangle(x + 3, row, w - 6, 28, "#094771");
                DrawCodeFileIcon(names[i], x + 12, row + 7);
                Text(names[i], x + 35, row + 6, 13, "#F1F1F0", Math.Max(1, w - 45));
            }
        }
        private void DrawFieldConfirmation(Data window, double width, double height)
        {
            var confirmation = window.D("fieldPage").D("confirmation");
            if (!window.B("active") || !confirmation.Exists || width < 50 || height < 55) return;
            string kind = confirmation.S("kind"), name = confirmation.S("name"), detail = confirmation.S("detail");
            bool cancel = confirmation.B("cancel"), browser = kind == "bookmark" && window.S("app") == "chrome";
            if (FieldConfirmationCommand != null)
                AddNotebookHit(new Rect(0, 0, width, height), FieldConfirmationPrefix + "block", null);
            if (browser)
            {
                double w = Math.Min(340, Math.Max(50, width - 20)), h = Math.Min(190, Math.Max(50, height - 90));
                double x = Math.Max(5, width - w - 12), y = Math.Min(82, Math.Max(5, height - h - 5));
                Rounded(x + 2, y + 3, w, h, "#48000000", 7); Rounded(x, y, w, h, "#F9FBFF", 7);
                context.DrawRoundedRectangle(null, new Pen(Ui.Brush("#D0D9E5"), 1), new Rect(x + .5, y + .5, Math.Max(1, w - 1), Math.Max(1, h - 1)), 7, 7);
                Text("Новая закладка", x + 16, y + 14, 16, "#243443", Math.Max(1, w - 32));
                Text("Имя", x + 16, y + 47, 11, "#697B8E", Math.Max(1, w - 32));
                Text(name, x + 16, y + 64, 13, "#263544", Math.Max(1, w - 32), 2);
                if (detail.Length > 0) Text(detail, x + 16, y + 88, 11, "#718090", Math.Max(1, w - 32));
                double buttonY = y + h - 43, buttonW = Math.Min(98, Math.Max(30, (w - 42) / 2));
                DrawFieldConfirmationButton(x + w - buttonW * 2 - 20, buttonY, buttonW, 30, "Готово", "accept", !cancel, "chrome");
                DrawFieldConfirmationButton(x + w - buttonW - 10, buttonY, buttonW, 30, "Отмена", "cancel", cancel, "chrome");
                return;
            }
            bool windows = scene.S("desktopStyle") == "win10";
            double dialogWidth = Math.Min(windows ? 430 : 440, Math.Max(50, width - 24));
            double dialogHeight = Math.Min(windows ? 176 : 200, Math.Max(50, height - 24));
            double left = (width - dialogWidth) / 2, top = (height - dialogHeight) / 2;
            if (!windows) Rectangle(0, 0, width, height, "#88000000");
            string background = windows ? "#FCFCFD" : NautilusTone("#FAFAFA", "#262626");
            string ink = windows ? "#202932" : NautilusTone("#303035", "#F3F3F2");
            Rounded(left + 2, top + 3, dialogWidth, dialogHeight, "#44000000", windows ? 1 : 12);
            Rounded(left, top, dialogWidth, dialogHeight, background, windows ? 1 : 12);
            context.DrawRoundedRectangle(null, new Pen(Ui.Brush(windows ? "#AFBAC5" : NautilusTone("#D5D5D5", "#505052")), 1),
                new Rect(left + .5, top + .5, Math.Max(1, dialogWidth - 1), Math.Max(1, dialogHeight - 1)), windows ? 1 : 12, windows ? 1 : 12);
            if (windows)
            {
                Rectangle(left, top, dialogWidth, 30, "#F0F3F7");
                Text("Удаление", left + 14, top + 7, 12, "#28323D", Math.Max(1, dialogWidth - 28));
                FilesGlyph("file", left + 19, top + 50, true);
                Text("Переместить в корзину?", left + 50, top + 46, 15, "#202932", Math.Max(1, dialogWidth - 68), 2);
                Text(name, left + 50, top + 73, 13, "#445362", Math.Max(1, dialogWidth - 68));
                if (detail.Length > 0) Text(detail, left + 50, top + 94, 11, "#6C7985", Math.Max(1, dialogWidth - 68));
            }
            else
            {
                Text("Переместить в корзину?", left + 24, top + 24, 16, ink, Math.Max(1, dialogWidth - 48), 2);
                Text(name, left + 24, top + 61, 14, ink, Math.Max(1, dialogWidth - 48), 2);
                if (detail.Length > 0) Text(detail, left + 24, top + 88, 12, NautilusTone("#77777C", "#B0B0B2"), Math.Max(1, dialogWidth - 48));
            }
            double bw = Math.Min(windows ? 85 : 130, Math.Max(28, (dialogWidth - 46) / 2)), by = top + dialogHeight - 46;
            if (windows)
            {
                DrawFieldConfirmationButton(left + dialogWidth - bw * 2 - 28, by, bw, 30, "Да", "accept", !cancel, "windows");
                DrawFieldConfirmationButton(left + dialogWidth - bw - 16, by, bw, 30, "Нет", "cancel", cancel, "windows");
            }
            else
            {
                DrawFieldConfirmationButton(left + 16, by, bw, 32, "Отмена", "cancel", cancel, "ubuntu");
                DrawFieldConfirmationButton(left + dialogWidth - bw - 16, by, bw, 32, "В корзину", "accept", !cancel, "ubuntu");
            }
        }
        private void DrawFieldConfirmationButton(double x, double y, double width, double height, string label, string action, bool selected, string style)
        {
            string fill = style == "windows" ? "#F2F4F6" : style == "chrome" ? action == "accept" ? "#1768C5" : "#E8EEF6" :
                action == "accept" ? NautilusTone("#D95C37", "#BC4C2B") : NautilusTone("#E8E8E8", "#414143");
            string ink = style == "windows" ? "#202932" : style == "chrome" && action == "cancel" ? "#315478" :
                style == "ubuntu" && action == "cancel" ? NautilusTone("#303035", "#F3F3F2") : "#F7F7F6";
            Rounded(x, y, width, height, fill, style == "windows" ? 0 : style == "chrome" ? 15 : 6);
            context.DrawRoundedRectangle(null, new Pen(Ui.Brush(selected ? (style == "windows" ? "#0078D4" : style == "chrome" ? "#226BC6" : "#E98B69") : style == "windows" ? "#AAB5BF" : "#00000000"), selected ? 2 : 1),
                new Rect(x + 1, y + 1, Math.Max(1, width - 2), Math.Max(1, height - 2)), style == "windows" ? 0 : 6, style == "windows" ? 0 : 6);
            Text(label, x + 10, y + (height - 16) / 2, 12, ink, Math.Max(1, width - 20));
            if (FieldConfirmationCommand != null) AddNotebookHit(new Rect(x, y, width, height), FieldConfirmationPrefix + action, label);
        }
    }
}
