using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private NavigationFlowView navigationView;
        private LabKeyboardCapture navigationLayer;

        private void StartNavigationLayer()
        {
            if (nativeWindow == null || nativeWindow.IsDisposed) return;
            try
            {
                navigationLayer = new LabKeyboardCapture(nativeWindow.Handle, Dispatcher, null,
                    navigationTap: (key, shift) =>
                    {
                        if (navigationView == null || !active || paused || InTypingRecovery || typingSession.Ending) return;
                        bool restoreShift = shift != null &&
                            !pressed.Contains("LShift") && !pressed.Contains("RShift");
                        if (restoreShift) SendTypingPhysical(shift, true);
                        SendTypingPhysical(key, true);
                        SendTypingPhysical(key, false);
                        if (restoreShift) SendTypingPhysical(shift, false);
                    });
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // A mapped keyboard and regular navigation keys still work.
                SetNotice("Windows не разрешила локальный режим Caps Lock. Доступны стрелки, Home и End.");
            }
        }

        private static string TransitionTime(Data stats, string key)
        {
            return stats.N(key) > 0 ? Math.Round(stats.N(key)) + " мс" : "—";
        }

        private static FrameworkElement NavigationReport(Data stats, bool selection)
        {
            var report = Stack();
            AutomationProperties.SetAutomationId(report, "NavigationFlowReport");
            string accuracy = stats.D("accuracy").Exists ? stats.N("accuracy").ToString("0.#") + "%" : "—";
            string change = stats.D("accuracy").Exists && stats.D("previousAccuracy").Exists ?
                "   " + (stats.N("accuracy") - stats.N("previousAccuracy")).ToString("+0.#;-0.#;0") + " п. п." : "";
            var caption = ReferenceLabel(selection ? "По направлениям" + (change.Length > 0 ? "   ·   Точность" + change : "") :
                "Навигация   " + accuracy + change, 17, Ink, true);
            if (selection) AutomationProperties.SetName(caption, "Выделение с Shift   " + accuracy + change);
            AutomationProperties.SetAutomationId(caption, "NavigationFlowAccuracy");
            report.Children.Add(caption);
            var keys = new UniformGrid { Columns = 6, Margin = new Thickness(0, 9, -5, 8) };
            foreach (var direction in stats.Items("directions"))
            {
                int correct = direction.I("correct"), total = correct + direction.I("errors");
                string key = direction.S("key");
                bool weak = key == stats.S("weakest") && direction.I("errors") > 0;
                var cell = Stack();
                var label = ReferenceLabel(selection ? NavigationFlowView.KeyLabel(key) : NavigationFlowView.Letter(key) + " " + NavigationFlowView.Symbol(key),
                    15, weak ? LiveArcadeStyle.ErrorRed : LiveArcadeStyle.Violet, true);
                label.HorizontalAlignment = HorizontalAlignment.Center;
                cell.Children.Add(label);
                var value = ReferenceLabel(total == 0 ? "—" : (100d * correct / total).ToString("0.#") + "%", 14, Ink, false);
                value.HorizontalAlignment = HorizontalAlignment.Center;
                cell.Children.Add(value);
                var tile = new Border { Child = cell, Background = LiveArcadeStyle.Field, CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(2, 5, 2, 5), Margin = new Thickness(0, 0, 5, 0) };
                tile.ToolTip = "Верно " + correct + " из " + total;
                keys.Children.Add(tile);
            }
            report.Children.Add(keys);
            var summary = ReferenceLabel(selection ? "Пропуски Shift   " + stats.I("mixups") : "Текст → курсор   " + TransitionTime(stats, "toMotionMs") +
                "      Курсор → текст   " + TransitionTime(stats, "toTextMs") + "      Shift ↔ Ctrl   " + stats.I("mixups"),
                14, Dim, false);
            summary.TextWrapping = TextWrapping.Wrap;
            if (!selection || stats.I("mixups") > 0) report.Children.Add(summary);
            string weakest = NavigationFlowView.Letter(stats.S("weakest"));
            if (selection && weakest.Length > 0)
                report.Children.Add(ReferenceLabel("Сложнее всего   Shift + " + NavigationFlowView.KeyLabel(stats.S("weakest")),
                    13, LiveArcadeStyle.Amber, false));
            else if (!selection && (weakest.Length > 0 || stats.B("adaptive")))
                report.Children.Add(ReferenceLabel((weakest.Length == 0 ? "" : "Сложнее всего   Ctrl + " + weakest + "     ") +
                    (stats.B("adaptive") ? "Усилена тренировка Shift ↔ Ctrl" : ""), 13, LiveArcadeStyle.Amber, false));
            var trend = stats.Items("trend").Select(x => x.Number().ToString("0") + "%").ToArray();
            if (trend.Length > 0)
            {
                var history = ReferenceLabel("Прошлые занятия   " + string.Join("  ·  ", trend), 13, Dim, false);
                history.TextWrapping = TextWrapping.Wrap;
                history.Margin = new Thickness(0, 5, 0, 0);
                report.Children.Add(history);
            }
            var panel = ArcadeCardPanel(report, new Thickness(13, 10, 13, 10), 10, LiveArcadeStyle.Surface, LiveArcadeStyle.Outline);
            panel.Margin = new Thickness(0, 0, 0, 12);
            return panel;
        }
    }

    // One document, one caret and one destination. The untyped fragment occupies
    // its eventual width so that characters after the gap never jump on input.
    internal sealed class NavigationFlowView : Border
    {
        private static readonly string[] Stages = { "Ориентация", "Границы строк", "Выделение и замена",
            "Имена и регистр", "Связный текст", "Экзамен" };
        private static readonly string[] SelectionStages = { "Вправо", "Влево", "Границы строки",
            "По строкам", "Уточнение", "Без подсказок" };
        private static readonly Brush Violet = LiveArcadeStyle.Violet, Ink = LiveArcadeStyle.Ink,
            Muted = LiveArcadeStyle.Muted, Shift = SystemParameters.HighContrast ? Ink : LivePalette.Paint("#FFB462", "#A44C00"),
            Error = SystemParameters.HighContrast ? Ink : LiveArcadeStyle.ErrorRed,
            Success = SystemParameters.HighContrast ? Ink : LivePalette.Paint("#6CF4C0", "#007354");
        private readonly TextBlock stageText, keys;
        private readonly Border[] steps = new Border[6];
        private readonly FlowDocumentSurface document = new FlowDocumentSurface();
        private int lastPosition = -1, lastErrors = -1;
        private bool moving, hintsVisible;

        internal static string Direction(string key)
        {
            return key.StartsWith("Shift+", StringComparison.Ordinal) ? key.Substring(6) : key;
        }

        internal static string KeyLabel(string key)
        {
            return key == "Home" || key == "End" ? key : Symbol(key);
        }

        internal static string Letter(string key)
        {
            switch (key)
            {
                case "Left": return "J";
                case "Down": return "K";
                case "Right": return "L";
                case "Up": return "I";
                case "Home": return "U";
                case "End": return "O";
                default: return "";
            }
        }

        internal static string Symbol(string key)
        {
            switch (key)
            {
                case "Left": return "←";
                case "Down": return "↓";
                case "Right": return "→";
                case "Up": return "↑";
                case "Home": return "⇤";
                case "End": return "⇥";
                default: return "";
            }
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return new FrameworkElementAutomationPeer(this);
        }

        internal NavigationFlowView()
        {
            AutomationProperties.SetAutomationId(this, "NavigationFlowEditor");
            Background = LiveArcadeStyle.Surface;
            BorderThickness = new Thickness(1);
            BorderBrush = LiveArcadeStyle.Outline;
            CornerRadius = new CornerRadius(13);
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });
            grid.RowDefinitions.Add(new RowDefinition());
            Child = grid;
            var header = new DockPanel { Margin = new Thickness(19, 0, 19, 0) };
            var bars = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            for (int i = 0; i < steps.Length; i++)
            {
                steps[i] = new Border { Width = 13, Height = 5, CornerRadius = new CornerRadius(2.5), Margin = new Thickness(0, 0, 4, 0) };
                bars.Children.Add(steps[i]);
            }
            header.Children.Add(bars);
            keys = new TextBlock { FontSize = 17, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetAutomationId(keys, "NavigationFlowHint");
            DockPanel.SetDock(keys, Dock.Right);
            header.Children.Add(keys);
            stageText = new TextBlock { Foreground = Muted, FontSize = 15, FontWeight = FontWeights.Medium,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 8, 0) };
            AutomationProperties.SetAutomationId(stageText, "NavigationFlowStage");
            header.Children.Add(stageText);
            grid.Children.Add(header);
            Grid.SetRow(document, 1);
            grid.Children.Add(document);
        }

        internal void Update(Data state, bool showKeys, bool animate)
        {
            var cue = state.D("navigation");
            if (!cue.Exists) return;
            int stage = Math.Max(1, Math.Min(6, cue.I("stage")));
            int position = state.I("progressDone"), errors = state.I("errors");
            animate = animate && LiveArcadeStyle.AnimationEnabled;
            bool retry = state.D("errorPause").B("awaitingCorrect");
            bool wrong = !retry && !state.B("correct", true);
            bool mixup = !retry && state.D("navigationStats").B("lastMixup");
            if (position == lastPosition && errors == lastErrors && animate == moving && showKeys == hintsVisible &&
                document.Wrong == wrong && document.Mixup == mixup) return;
            bool accepted = lastPosition >= 0 && position > lastPosition;
            lastPosition = position;
            lastErrors = errors;
            moving = animate;
            hintsVisible = showKeys;
            string fragment = cue.S("fragment"), action = state.S("expected");
            bool legacySelection = state.S("mode") == "NavigationSelection";
            bool selection = action.StartsWith("Shift+", StringComparison.Ordinal);
            bool motion = state.S("expectedKind") == "command";
            bool shift = !motion && fragment.Length > 0 && char.IsUpper(fragment[0]);
            Brush accent = wrong || mixup ? Error : motion ? Violet : shift ? Shift : Ink;
            stageText.Text = stage + " / 6    " + (legacySelection ? SelectionStages : Stages)[stage - 1];
            for (int i = 0; i < steps.Length; i++)
                steps[i].Background = i < stage - 1 ? Success : i == stage - 1 ? Violet : LiveArcadeStyle.Outline;
            keys.Foreground = accent;
            string direction = Direction(action);
            if (selection)
                keys.Text = stage >= 5 || !showKeys ? "" :
                    legacySelection ? "Shift + " + KeyLabel(direction) :
                    "Ctrl + Shift + " + Letter(direction) + "    " + Symbol(direction);
            else
                keys.Text = (mixup ? "Shift  ↔  Ctrl       " : "") + (stage >= 5 || !showKeys ? "" :
                    motion ? "Ctrl   +   " + Letter(action) + "      " + Symbol(action) : shift ? "Shift   +   " + fragment[0] :
                    fragment.StartsWith(" ", StringComparison.Ordinal) ? "␣" : "");
            AutomationProperties.SetName(this, stageText.Text + "  " + keys.Text);
            AutomationProperties.SetAcceleratorKey(this, selection && stage < 5 && showKeys ? action : "");
            AutomationProperties.SetItemStatus(this,
                (selection ? (cue.I("anchorRow") + 1) + "," + (cue.I("anchorColumn") + 1) + " – " : "") + (cue.I("row") + 1) + "," + (cue.I("column") + 1) +
                (motion ? " → " + (cue.I("targetRow") + 1) + "," + (cue.I("targetColumn") + 1) : " " + fragment));
            document.Show(cue, accent, motion, selection, wrong, mixup, accepted, animate);
        }
        // The caret is the only moving bar. Selection feedback belongs to the text range.
        private sealed class FlowDocumentSurface : Canvas
        {
            private static readonly Typeface Face = new Typeface(LiveArcadeStyle.Mono, FontStyles.Normal,
                FontWeights.Normal, FontStretches.Normal);
            private static readonly Brush Ghost = SystemParameters.HighContrast ? Muted : LivePalette.Paint("#A39CAF", "#667189");
            private static readonly Brush SelectionFill = SystemParameters.HighContrast ? SystemColors.HighlightBrush :
                LivePalette.Paint("#9294FF", "#737AEB");
            private readonly Border caret = Bar(), goal = Bar();
            private AnimationClock highlight, mistake;
            private readonly TranslateTransform offset = new TranslateTransform();
            private string[] lines = new string[0];
            private readonly FormattedText[] inactiveLines = new FormattedText[4];
            private readonly FormattedText[] lineNumbers = new FormattedText[4];
            private double pixelsPerDip, unit;
            private string fragment = "";
            private int row, col, toRow, toCol, anchorRow, anchorCol;
            private bool motion, animated, selecting, replacing;
            private double em, cell, pitch, x, y;
            private Brush accent;
            internal bool Wrong { get; private set; }
            internal bool Mixup { get; private set; }

            internal FlowDocumentSurface()
            {
                ClipToBounds = true;
                caret.RenderTransform = offset;
                Children.Add(goal);
                Children.Add(caret);
                SizeChanged += delegate { Layout(false, false); };
                Unloaded += delegate { StopMotion(); };
            }
            private static Border Bar()
            {
                return new Border { CornerRadius = new CornerRadius(3), IsHitTestVisible = false };
            }

            internal void Show(Data cue, Brush tone, bool command, bool selection, bool wrong, bool mixup, bool accepted, bool animate)
            {
                bool replace = cue.B("replacing");
                var next = cue.Items(replace ? "previewLines" : "lines").Select(l => l.Value()).Take(4).ToArray();
                if (next.Length == 0) return;
                int nextRow = Math.Max(0, Math.Min(next.Length - 1, cue.I(replace ? "insertRow" : "row")));
                int nextCol = Math.Max(0, Math.Min(next[nextRow].Length, cue.I(replace ? "insertColumn" : "column")));
                // Typing must place the caret on the next glyph immediately.
                // Reserve travel for a completed navigation command.
                bool follows = !selection && accepted && motion && toRow == nextRow && toCol == nextCol;
                lines = next;
                row = nextRow; col = nextCol;
                toRow = Math.Max(0, Math.Min(lines.Length - 1, cue.I("targetRow")));
                toCol = Math.Max(0, Math.Min(lines[toRow].Length, cue.I("targetColumn")));
                selecting = selection;
                replacing = replace;
                anchorRow = Math.Max(0, Math.Min(lines.Length - 1, cue.I("anchorRow")));
                anchorCol = Math.Max(0, Math.Min(lines[anchorRow].Length, cue.I("anchorColumn")));
                motion = command;
                accent = tone;
                fragment = command ? "" : cue.S("fragment");
                animated = animate;
                Wrong = wrong;
                Mixup = mixup;
                Layout(follows, accepted && !cue.B("sceneStart"));
            }

            private FormattedText Text(string text, double size, Brush color)
            {
                return new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    Face, size, color, pixelsPerDip);
            }

            protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
            {
                base.OnDpiChanged(oldDpi, newDpi);
                Layout(false, false);
            }

            private static void Place(Border bar, double cx, double cy, double width, double height)
            {
                bar.Width = width;
                bar.Height = height;
                SetLeft(bar, cx - width / 2);
                SetTop(bar, cy - height / 2);
            }

            private void StopMotion()
            {
                goal.BeginAnimation(OpacityProperty, null);
                highlight = mistake = null;
                offset.BeginAnimation(TranslateTransform.XProperty, null);
                offset.BeginAnimation(TranslateTransform.YProperty, null);
            }

            private void Layout(bool follows, bool accepted)
            {
                if (lines.Length == 0 || ActualWidth < 100 || ActualHeight < 60) return;
                double fromX = GetLeft(caret) + caret.Width / 2, fromY = GetTop(caret) + caret.Height / 2;
                StopMotion();
                int width = Math.Max(32, lines.Select((line, i) => line.Length + (i == row ? fragment.Length : 0)).Max());
                pitch = Math.Min(54, (ActualHeight - 14) / lines.Length);
                double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                bool newDpi = pixelsPerDip != dpi;
                if (newDpi)
                {
                    pixelsPerDip = dpi;
                    unit = Text("0", 24, Ink).WidthIncludingTrailingWhitespace / 24;
                }
                double size = Math.Max(1, Math.Min(Math.Min(31, pitch * .69), (ActualWidth - 105) / ((width + 1) * unit)));
                if (newDpi || size != em)
                {
                    em = size;
                    cell = Text("0", em, Ink).WidthIncludingTrailingWhitespace;
                    Array.Clear(inactiveLines, 0, inactiveLines.Length);
                    Array.Clear(lineNumbers, 0, lineNumbers.Length);
                }
                x = Math.Max(68, (ActualWidth - Math.Max(42, width) * cell) * .5);
                y = (ActualHeight - (lines.Length - 1) * pitch) * .5;
                double cx = x + col * cell, cy = y + row * pitch;
                Place(caret, cx, cy, 2.5, em * 1.17);
                caret.Background = motion && !Wrong && !Mixup ? Ink : accent;
                goal.Visibility = motion && !selecting ? Visibility.Visible : Visibility.Collapsed;
                goal.Background = accent;
                Place(goal, x + toCol * cell, y + toRow * pitch, 4, em * 1.2);
                if (motion && !selecting && animated)
                {
                    var pulse = new DoubleAnimation(1, .48, TimeSpan.FromMilliseconds(650))
                        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
                    goal.BeginAnimation(OpacityProperty, pulse);
                }
                if (animated && follows && !double.IsNaN(fromX) && !double.IsNaN(fromY))
                {
                    var slide = new DoubleAnimation(fromX - cx, 0, TimeSpan.FromMilliseconds(75))
                        { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop };
                    offset.BeginAnimation(TranslateTransform.XProperty, slide);
                    slide = slide.Clone();
                    slide.From = fromY - cy;
                    offset.BeginAnimation(TranslateTransform.YProperty, slide);
                }
                if (animated && selecting)
                {
                    if (Wrong || Mixup)
                        mistake = new DoubleAnimation(.21, 0, TimeSpan.FromMilliseconds(230)).CreateClock();
                    else if (accepted)
                        highlight = new DoubleAnimation(.51, .32, TimeSpan.FromMilliseconds(180)).CreateClock();
                }
                InvalidateVisual();
            }

            // Include a half-cell for each selected line break, even on empty lines.
            private void DrawRange(DrawingContext dc, int line, double cy, int endRow, int endCol, bool target)
            {
                if (line < Math.Min(anchorRow, endRow) || line > Math.Max(anchorRow, endRow)) return;
                bool forward = endRow > anchorRow || endRow == anchorRow && endCol >= anchorCol;
                double start = line == Math.Min(anchorRow, endRow) ? (forward ? anchorCol : endCol) : 0;
                double end = line == Math.Max(anchorRow, endRow) ? (forward ? endCol : anchorCol) : lines[line].Length + .5;
                if (end <= start) return;
                double left = x + start * cell, width = (end - start) * cell;
                if (target)
                    dc.DrawRoundedRectangle(Violet, null, new Rect(left, cy + em * .59, width, 2), 1, 1);
                else
                {
                    dc.PushOpacity(.32, highlight);
                    dc.DrawRoundedRectangle(SelectionFill, null, new Rect(left, cy - em * .56, width, em * 1.12), 3, 3);
                    dc.Pop();
                }
            }

            protected override void OnRender(DrawingContext dc)
            {
                base.OnRender(dc);
                if (lines.Length == 0 || em <= 0) return;
                dc.DrawLine(new Pen(LiveArcadeStyle.Field, 1), new Point(0, .5), new Point(ActualWidth, .5));
                for (int i = 0; i < lines.Length; i++)
                {
                    double cy = y + pitch * i;
                    bool here = i == row;
                    if (here)
                    {
                        dc.PushOpacity(.08, mistake);
                        dc.DrawRoundedRectangle(accent, null, new Rect(8, cy - pitch * .46, ActualWidth - 16, pitch * .92), 6, 6);
                        dc.Pop();
                    }
                    if (selecting)
                    {
                        DrawRange(dc, i, cy, row, col, false);
                        DrawRange(dc, i, cy, toRow, toCol, true);
                    }
                    var number = here ? null : lineNumbers[i];
                    if (number == null)
                    {
                        number = Text((i + 1).ToString("00"), Math.Min(15, em * .77), here ? accent : Ghost);
                        if (!here) lineNumbers[i] = number;
                    }
                    dc.DrawText(number, new Point(x - number.Width - 23, cy - number.Height / 2));
                    string text = lines[i];
                    if (here && fragment.Length > 0)
                    {
                        text = text.Insert(col, fragment.Replace(' ', '·'));
                        if (replacing)
                        {
                            dc.PushOpacity(.32);
                            dc.DrawRoundedRectangle(SelectionFill, null, new Rect(x + col * cell, cy - em * .61,
                                cell * fragment.Length, em * 1.22), 3, 3);
                            dc.Pop();
                        }
                        dc.PushOpacity(.18);
                        dc.DrawRoundedRectangle(accent, null, new Rect(x + col * cell, cy - em * .61,
                            cell, em * 1.22), 2, 2);
                        dc.Pop();
                    }
                    var formatted = here ? null : inactiveLines[i];
                    if (formatted == null || formatted.Text != text)
                    {
                        formatted = Text(text, em, here ? Ink : Muted);
                        if (!here) inactiveLines[i] = formatted;
                    }
                    if (here && fragment.Length > 0)
                    {
                        formatted.SetForegroundBrush(Ghost, col, fragment.Length);
                        formatted.SetForegroundBrush(accent, col, 1);
                    }
                    dc.DrawText(formatted, new Point(x, cy - formatted.Height / 2));
                }
                if (!motion) return;
                double tx = x + toCol * cell, ty = y + toRow * pitch;
                if (selecting)
                {
                    dc.DrawEllipse(Violet, null, new Point(tx, ty + em * .59 + 1), 4, 4);
                    return;
                }
                dc.PushOpacity(.20);
                dc.DrawRoundedRectangle(accent, null, new Rect(tx - 5, ty - em * .65, 10, em * 1.3), 5, 5);
                dc.Pop();
                dc.DrawEllipse(accent, null, new Point(tx, ty - em * .58), 4, 4);
            }
        }
    }
}
