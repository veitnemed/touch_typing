using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        private sealed class TerminalScroll
        {
            internal string Command, Location, Input;
            internal int Offset;
        }

        private readonly Dictionary<string, TerminalScroll> terminalScroll = new Dictionary<string, TerminalScroll>();
        private TerminalScroll terminalView;
        private Rect terminalOutputBounds = Rect.Empty;
        private int terminalOutputLimit, terminalOutputPage;
        private bool terminalOutputFocused;
        private string[] terminalWrapSource = new string[0];
        private List<string> terminalWrapRows = new List<string>();
        private int terminalWrapColumns;
        private bool fieldTerminalWheelOverride;
        private int fieldTerminalWheelOffset, fieldTerminalHistory = -1, fieldTerminalZoom = int.MinValue;
        private string fieldTerminalOutputStamp = "";

        private void ScrollTerminalOutput(int delta)
        {
            terminalView.Offset = Math.Min(terminalOutputLimit, Math.Max(0, terminalView.Offset + delta));
            if (scene.D("terminalWindow").Exists) { fieldTerminalWheelOverride = true; fieldTerminalWheelOffset = terminalView.Offset; }
            InvalidateVisual();
        }

        private bool TerminalOutputWheel(Point position, int delta)
        {
            if (terminalView == null || terminalOutputLimit == 0 || delta == 0 || scene.D("terminalWindow").B("menu") ||
                !NotebookInteractionClear() || !terminalOutputBounds.Contains(position)) return false;
            ScrollTerminalOutput(Math.Sign(delta) * Math.Max(1, Math.Abs(delta) / 40));
            return true;
        }

        private bool TerminalOutputKey(string key, bool shift)
        {
            if (!shift || key != "PageUp" && key != "PageDown" || terminalView == null ||
                !terminalOutputFocused || !NotebookInteractionClear()) return false;
            ScrollTerminalOutput(key == "PageUp" ? terminalOutputPage : -terminalOutputPage);
            return true;
        }

        private List<string> TerminalRows(string[] output, double width, double size = 13)
        {
            int columns = Math.Max(1, (int)(width / Math.Max(1, SceneText("0", size, "#FFFFFF", true).WidthIncludingTrailingWhitespace)));
            if (columns == terminalWrapColumns && output.SequenceEqual(terminalWrapSource)) return terminalWrapRows;
            var result = new List<string>();
            foreach (string group in output)
            {
                foreach (string source in group.Replace("\r\n", "\n").Split('\n'))
                {
                    string line = source.Replace("\t", "    ");
                    var starts = StringInfo.ParseCombiningCharacters(line);
                    if (starts.Length == 0) result.Add("");
                    for (int i = 0; i < starts.Length; i += columns)
                    {
                        int end = i + columns < starts.Length ? starts[i + columns] : line.Length;
                        result.Add(line.Substring(starts[i], end - starts[i]));
                    }
                }
            }
            terminalWrapSource = output;
            terminalWrapColumns = columns;
            terminalWrapRows = result;
            return result;
        }

        private void DrawTerminalBody(Data window, double x, double y, double width, double height, bool embedded, double hitOffset = 0)
        {
            if (width < 60 || height < 28) return;
            var terminal = scene.D("terminal");
            bool active = window.B("active") && NotebookInteractionClear();
            bool focused = active && (!embedded || window.S("focus") == "terminal" || window.S("focus") == "reverse-search");
            string command = terminal.S("lastCommand"), location = terminal.S("cwd"), input = scene.S("terminalInput");
            string scrollKey = window.S("id") + ":" + window.S("activeTerminalId");
            TerminalScroll view;
            if (!active || !terminalScroll.TryGetValue(scrollKey, out view))
                view = new TerminalScroll();
            if (view.Command != command || view.Input != input || view.Location != location)
            {
                view.Offset = 0;
                if (scene.D("terminalWindow").Exists) fieldTerminalWheelOverride = false;
                view.Command = command;
                view.Input = input;
                view.Location = location;
            }

            var completion = focused && view.Offset == 0 ? window.D("terminalCompletion") : Data.Empty;
            var options = completion.Items("options").Select(item => item.Value()).ToArray();
            int selected = completion.I("index", -1);
            bool fieldTerminal = scene.D("terminalWindow").Exists && !embedded;
            int zoom = fieldTerminal ? Math.Max(-1, Math.Min(1, scene.D("terminalWindow").I("zoom"))) : 0;
            double fontSize = fieldTerminal ? 13 + zoom * 2 : 13, rowHeight = fieldTerminal ? fontSize * 1.55 : 20;
            double left = x + 16, contentWidth = width - 36;
            int capacity = Math.Max(0, (int)((height - 30) / rowHeight));
            int shelf = completion.Exists ? Math.Min(3, Math.Min(Math.Max(1, options.Length), Math.Max(0, capacity - 1))) : 0;
            int visible = capacity - shelf;
            var rawOutput = terminal.Items("output").Select(item => item.Value()).ToArray();
            if (fieldTerminal) { string stamp = rawOutput.Length + ":" + (rawOutput.Length == 0 ? "" : rawOutput[rawOutput.Length - 1]); if (stamp != fieldTerminalOutputStamp) { fieldTerminalOutputStamp = stamp; fieldTerminalWheelOverride = false; } }
            var output = TerminalRows(rawOutput, contentWidth, fontSize);
            if (scene.D("historyOffset").Exists)
            {
                int count = Math.Min(rawOutput.Length, Math.Max(0, scene.I("historyOffset")));
                int offset = count == 0 ? 0 : TerminalRows(rawOutput.Skip(rawOutput.Length - count).ToArray(), contentWidth, fontSize).Count;
                output = TerminalRows(rawOutput, contentWidth, fontSize);
                int history = scene.I("historyOffset");
                if (fieldTerminal && (history != fieldTerminalHistory || zoom != fieldTerminalZoom)) { fieldTerminalWheelOverride = false; fieldTerminalHistory = history; fieldTerminalZoom = zoom; }
                view.Offset = Math.Min(fieldTerminal && fieldTerminalWheelOverride ? fieldTerminalWheelOffset : offset, Math.Max(0, output.Count - visible));
            }
            int limit = Math.Max(0, output.Count - visible);
            view.Offset = Math.Min(view.Offset, limit);
            if (active)
            {
                if (!terminalScroll.ContainsKey(scrollKey) && terminalScroll.Count >= 32)
                    terminalScroll.Remove(terminalScroll.Keys.First());
                terminalScroll[scrollKey] = view;
                terminalView = view;
                terminalOutputLimit = limit;
                terminalOutputPage = Math.Max(1, visible);
                terminalOutputFocused = focused;
                terminalOutputBounds = NotebookToSurface(new Rect(x, y + hitOffset, width, height));
            }

            int end = output.Count - view.Offset, first = Math.Max(0, end - visible);
            bool powershell = terminal.S("shell") == "powershell";
            for (int index = first; index < end; index++)
            {
                double lineY = y + 8 + (index - first) * rowHeight;
                if (fieldTerminal) DrawFieldTerminalLine(output[index], left, lineY, contentWidth, fontSize, powershell);
                else Text(output[index], left, lineY, 13, powershell ? "#E7EFFB" : "#E4DCE6", contentWidth, 1, true);
            }
            if (limit != 0)
            {
                double track = Math.Max(1, height - 18);
                double thumb = Math.Min(track, Math.Max(14, track * visible / output.Count));
                double thumbY = y + 9 + (track - thumb) * (1 - (double)view.Offset / limit);
                Rounded(x + width - 8, y + 9, 3, track, "#566272", 1);
                Rounded(x + width - 8, thumbY, 3, thumb, "#A9BACB", 1);
            }

            double baseline = y + 8 + (end - first) * rowHeight;
            if (view.Offset != 0)
            {
                if (!fieldTerminal) Text("История вывода · До конца: " + view.Offset, left, baseline, 11, "#A9BACB", contentWidth);
                return;
            }
            if (terminal.B("followingLog"))
            {
                Text(terminal.B("logIncidentArrived") ? "Новая ошибка получена · просмотр продолжается" :
                    "Просмотр открыт · ожидаются новые записи", left, baseline, 12, "#F1C77C", contentWidth);
                return;
            }
            if (FieldFinished) return;
            if (fieldTerminal) DrawFieldTerminalInput(window, left, baseline, contentWidth, fontSize, powershell);
            else TerminalField(window, left, baseline, contentWidth);
            if (shelf == 0) return;
            first = Math.Max(0, selected - shelf + 1);
            if (options.Length == 0) options = new[] { "Нет вариантов дополнения" };
            double panelWidth = Math.Min(contentWidth, 380);
            for (int index = first; index < Math.Min(options.Length, first + shelf); index++)
            {
                int row = index - first;
                double top = baseline + (row + 1) * rowHeight;
                if (index == selected) Rounded(left - 4, top, panelWidth + 4, rowHeight, "#303C47", 3);
                string suffix = row == shelf - 1 && options.Length > shelf ? "  ·  " + options.Length + " вариантов" : "";
                Text(options[index] + suffix, left + 1, top + 1, 12, "#C8D3DE", panelWidth - 3, 1, true);
            }
        }

        private void DrawTerminal(Data window, double w, double h, double hitOffset = 0)
        {
            var terminal = scene.D("terminal");
            bool powershell = terminal.S("shell") == "powershell";
            Rectangle(0, 29, w, h - 29, powershell ? "#012456" : "#2B1028");
            string status = window.S("status");
            double used = status.Length == 0 ? h - 29 : h - 48;
            DrawTerminalBody(window, 0, 29, w, used, false, hitOffset);
            if (status.Length != 0)
            {
                Text(status, 16, h - 20, 11, powershell ? "#BCD0EE" : "#C9B3C5", w - 35);
            }
        }
    }
}
