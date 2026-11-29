using System;
using System.Linq;
using System.Windows;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        private static readonly string[] EditorCloseChoices = { "Сохранить", "Не сохранять", "Отмена" };

        private void AddEditorSurfaceHit(Data window, Rect rect, string action, string label, int slot = -1)
        {
            if (EditorSurfaceCommand != null && window.B("active") && !scene.B("editorControlsLocked"))
                AddNotebookHit(rect, EditorPrefix + action, label, slot, path: window.S("id"));
        }

        private string EditorCloseDescription()
        {
            var active = scene.Items("windows").FirstOrDefault(w => w.B("active"));
            if (active == null) return "";
            var dialog = active.D("editorClose");
            return dialog.Exists ? ". Сохранить изменения в «" + dialog.S("title") + "»? Выбрано: " +
                EditorCloseChoices[Math.Max(0, Math.Min(EditorCloseChoices.Length - 1, dialog.I("selected")))] +
                ". Enter подтверждает, Esc отменяет." : "";
        }

        private void DrawEditorClosePrompt(Data window, double width, double height)
        {
            var dialog = window.D("editorClose");
            if (!dialog.Exists) return;
            const double panelHeight = 128;
            double panel = Math.Min(392, width - 18), left = (width - panel) / 2;
            double top = Math.Max(33, (height + 29 - panelHeight) / 2);
            Rectangle(0, 29, width, height - 29, "#AA101820");
            AddEditorSurfaceHit(window, new Rect(0, 29, width, height - 29), "block", "Сохранение изменений");
            Rounded(left, top, panel, panelHeight, CodeBorder, 8);
            Rounded(left + 1, top + 1, panel - 2, panelHeight - 2, CodeInset, 7);
            Text("Сохранить изменения?", left + 14, top + 10, 16, CodeForeground, panel - 28);
            Text(dialog.S("title"), left + 14, top + 36, 13, CodeMuted, panel - 28);
            const double gap = 6;
            double button = (panel - 40) / 3;
            for (int i = 0; i < EditorCloseChoices.Length; i++)
            {
                double bx = left + 14 + i * (button + gap);
                Rounded(bx, top + 63, button, 30, i == dialog.I("selected") ? CodeSelection : CodeCanvas, 5);
                Text(EditorCloseChoices[i], bx + 9, top + 69, 12, CodeForeground, button - 17);
                AddEditorSurfaceHit(window, new Rect(bx, top + 63, button, 30), "close-choice", EditorCloseChoices[i], i);
            }
            Text("← →   выбрать     Enter   подтвердить     Esc   отменить", left + 14, top + 103, 11, CodeMuted, panel - 28);
        }

        private void DrawEditorProjectSearch(Data window, double x, double width, double h)
        {
            bool focused = window.S("focus") == "project-search", active = window.B("active");
            string query = window.S(focused ? "input" : "projectSearchQuery");
            Rounded(x + 9, 64, width - 18, 26, focused && active ? CodeAccent : CodeBorder, 4);
            Rounded(x + 10, 65, width - 20, 24, CodeCanvas, 3);
            if (focused && active)
                Field(query, window, x + 15, 69, width - 30, 12, CodeForeground, 0, true, face: regular);
            if (query.Length == 0 || !focused || !active)
                Text(query.Length == 0 ? "Искать в файлах" : query, x + 15, 69, 12,
                    query.Length == 0 ? CodeMuted : CodeForeground, width - 30);
            AddEditorSurfaceHit(window, new Rect(x + 9, 64, width - 18, 26), "search", "Искать в файлах");
            var results = window.Items("searchResults").Select(item => item.Value()).ToArray();
            int selected = window.S("focus") == "project-results" ? window.I("optionIndex") : -1;
            Text(string.IsNullOrWhiteSpace(query) ? "Введите запрос" : "Совпадений: " + results.Length,
                x + 13, 100, 11, CodeMuted, width - 26);
            int visible = Math.Max(0, (int)((h - 139) / 36)), first = Math.Max(0, selected - visible + 1);
            for (int i = first; i < Math.Min(results.Length, first + visible); i++)
            {
                double row = 119 + (i - first) * 36;
                if (i == selected) Rounded(x + 5, row, width - 10, 34, CodeSelection, 4);
                string[] parts = results[i].Split(new[] { " · " }, 2, StringSplitOptions.None);
                Text(parts[0], x + 13, row + 3, 12, CodeForeground, width - 26);
                if (parts.Length > 1) Text(parts[1], x + 13, row + 18, 11, CodeMuted, width - 26, 1, true);
                AddEditorSurfaceHit(window, new Rect(x + 5, row, width - 10, 34), "search-result", results[i], i);
            }
        }
    }
}
