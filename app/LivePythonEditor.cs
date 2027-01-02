using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        // The draft and the exact text used for retries live only in this window.
        private const string PythonStartId = "PythonStart";
        private PythonEditor pythonEditor;
        private string pythonAttempt;

        private Button PythonEditorCard()
        {
            var card = ArcadeCard(delegate
            {
                var catalog = center.Content as ScrollViewer;
                practiceOriginScroll = catalog == null ? 0 : catalog.VerticalOffset;
                OpenPythonEditor();
            });
            ModeCard(card, WarmPanel, WarmEdge);
            card.MinHeight = 131;
            card.Padding = new Thickness(15, 14, 15, 13);
            card.GotKeyboardFocus += delegate { beginControl = card; };
            AutomationProperties.SetAutomationId(card, "TypingRow-CodeCustom");
            AutomationProperties.SetName(card, "Свой код");
            var body = new DockPanel();
            var hint = Label("Вставьте свой код Python", 13, ReferenceMuted);
            hint.VerticalAlignment = VerticalAlignment.Center;
            hint.MinHeight = 25;
            DockPanel.SetDock(hint, Dock.Bottom);
            body.Children.Add(hint);
            body.Children.Add(ArcadeCardHeader("Свой код", "edit", WarmAccent, titleColor: MenuCaption));
            card.Content = body;
            return card;
        }

        private void OpenPythonEditor()
        {
            typingRows.Clear();
            pythonAttempt = null;
            if (pythonEditor == null) pythonEditor = new PythonEditor(this);
            pythonEditor.Show();
        }

        private void StartCustomPython()
        {
            if (typingSession.Starting || typingSession.Ending || !EnsureMenuEngine()) return;
            const string command = "typing-start";
            var fields = EngineFields(command, "mode", "CodeCustom", "codeText", pythonAttempt, "layout", "EN",
                "cycles", 1, "level", 0, "seconds", 0, "codeLibrary", "python");
            typingSession.Start(engine, command, fields, answer =>
            {
                practiceOriginButton = PythonStartId;
                typingAttemptLanguage = "EN";
                StartSession(answer);
            }, StopSystemTypingCapture);
        }

        private sealed class PythonEditor
        {
            private const int MaxCodeLength = 16000;
            private readonly LiveStudio studio;
            private readonly DockPanel view = new DockPanel { MaxWidth = 1150, Margin = new Thickness(24, 14, 24, 16) };
            private readonly DispatcherTimer delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            private readonly TextBox title, code;
            private readonly ComboBox snippets;
            private readonly Button start, delete, locate, nextIssue, revert;
            private Data[] issues = new Data[0];
            private int current;
            private string original;
            private readonly TextBlock status = Label("", 14);
            private readonly TextBlock saved = Label("", 13, ReferenceMuted);
            private readonly PythonIssueMark mark;
            private string selected = "";
            private bool refreshing;

            internal PythonEditor(LiveStudio owner)
            {
                studio = owner;
                AutomationProperties.SetAutomationId(view, "PythonEditor");
                var top = Stack();
                DockPanel.SetDock(top, Dock.Top);
                view.Children.Add(top);
                var heading = new DockPanel();
                var back = ActionButton("Назад", Back);
                AutomationProperties.SetAutomationId(back, "PythonBack");
                back.Margin = new Thickness(0, 0, 14, 0);
                heading.Children.Add(back);
                heading.Children.Add(ArcadeCardHeader("Python · Свой код", "edit", WarmAccent, true));
                top.Children.Add(heading);
                var hint = Label("Вставьте код (Ctrl+V) и печатайте сверху вниз с автодополнением. Код не выполняется.", 14, ReferenceMuted);
                hint.Margin = new Thickness(0, 9, 0, 12);
                top.Children.Add(hint);

                var files = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                snippets = owner.LibraryCombo("Сохранённый код", new string[0]);
                AutomationProperties.SetAutomationId(snippets, "PythonSnippets");
                snippets.SelectionChanged += delegate { Choose(); };
                delete = ActionButton("Удалить", Delete);
                AutomationProperties.SetAutomationId(delete, "PythonDelete");
                delete.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(delete, Dock.Right);
                files.Children.Add(delete);
                revert = ActionButton("Вернуть оригинал", delegate
                {
                    code.Text = original;
                    code.Focus();
                    Check();
                });
                revert.Visibility = Visibility.Collapsed;
                AutomationProperties.SetAutomationId(revert, "PythonRestore");
                DockPanel.SetDock(revert, Dock.Right);
                files.Children.Add(revert);
                files.Children.Add(snippets);
                top.Children.Add(files);

                var bottom = Stack();
                DockPanel.SetDock(bottom, Dock.Bottom);
                view.Children.Add(bottom);
                var diagnosis = new DockPanel { Margin = new Thickness(0, 6, 0, 6), MinHeight = 32 };
                nextIssue = ActionButton("Следующая", delegate
                {
                    if (issues.Length == 0) return;
                    current = (current + 1) % issues.Length;
                    DescribeIssue();
                    LocateIssue();
                });
                AutomationProperties.SetAutomationId(nextIssue, "PythonNextIssue");
                DockPanel.SetDock(nextIssue, Dock.Right);
                diagnosis.Children.Add(nextIssue);
                locate = ActionButton("К ошибке", LocateIssue);
                AutomationProperties.SetAutomationId(locate, "PythonLocate");
                DockPanel.SetDock(locate, Dock.Right);
                diagnosis.Children.Add(locate);
                status.VerticalAlignment = VerticalAlignment.Center;
                AutomationProperties.SetAutomationId(status, "PythonIssues");
                AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
                diagnosis.Children.Add(status);
                bottom.Children.Add(diagnosis);

                var actions = new DockPanel();
                var name = Label("Название", 14, ReferenceMuted);
                name.VerticalAlignment = VerticalAlignment.Center;
                actions.Children.Add(name);
                start = ActionButton("Начать", Start, true);
                start.Margin = new Thickness(10, 0, 0, 0);
                start.MinWidth = 105;
                AutomationProperties.SetAutomationId(start, PythonStartId);
                DockPanel.SetDock(start, Dock.Right);
                actions.Children.Add(start);
                var save = ActionButton("Сохранить", Save);
                AutomationProperties.SetAutomationId(save, "PythonSave");
                DockPanel.SetDock(save, Dock.Right);
                actions.Children.Add(save);
                title = owner.LibraryInput("Название", 60);
                title.Margin = new Thickness(8, 0, 8, 0);
                AutomationProperties.SetAutomationId(title, "PythonTitle");
                title.TextChanged += delegate { SaveHint(); };
                actions.Children.Add(title);
                bottom.Children.Add(actions);
                saved.Margin = new Thickness(0, 6, 0, 0);
                AutomationProperties.SetLiveSetting(saved, AutomationLiveSetting.Polite);
                bottom.Children.Add(saved);

                var surface = new Grid();
                code = owner.LibraryInput("Код Python", 0);
                code.FontFamily = LiveArcadeStyle.Mono;
                code.FontSize = 16;
                code.VerticalContentAlignment = VerticalAlignment.Top;
                code.AcceptsReturn = code.AcceptsTab = true;
                code.HorizontalScrollBarVisibility = code.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                AutomationProperties.SetAutomationId(code, "PythonCode");
                surface.Children.Add(code);
                mark = new PythonIssueMark(code);
                surface.Children.Add(mark);
                view.Children.Add(surface);
                DataObject.AddPastingHandler(code, delegate
                {
                    // Let the native TextBox finish its paste/undo transaction before
                    // formatting the complete document, including any surrounding text.
                    string before = code.Text;
                    code.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(delegate
                    {
                        if (code.IsLoaded && code.Text != before) Check(true);
                    }));
                });
                code.TextChanged += delegate
                {
                    SaveHint();
                    original = null;
                    revert.Visibility = Visibility.Collapsed;
                    SetStatus("Проверка…");
                    delay.Stop();
                    delay.Start();
                };
                delay.Tick += delegate { Check(); };
                view.Loaded += delegate { code.Focus(); Check(); };
                view.Unloaded += delegate { delay.Stop(); };
                view.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
                {
                    if (snippets.IsDropDownOpen) return;
                    if (Keyboard.Modifiers == ModifierKeys.Control && (e.Key == Key.S || e.Key == Key.Enter))
                    {
                        e.Handled = true;
                        if (!e.IsRepeat) { if (e.Key == Key.S) Save(); else Start(); }
                        return;
                    }
                    if (e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None) return;
                    e.Handled = true;
                    if (!e.IsRepeat) Back();
                };
            }

            internal void Show()
            {
                RefreshChoices();
                SaveHint();
                studio.beginControl = start;
                studio.center.Content = view;
            }

            private void Back()
            {
                studio.practiceOriginButton = "TypingRow-CodeCustom";
                studio.ReturnToPracticeCatalog();
            }

            private Data[] Snippets { get { return studio.library.D("typing").Items("pythonSnippets").ToArray(); } }
            private string Source { get { return code.Text.Replace("\r\n", "\n").Replace('\r', '\n'); } }

            private void RefreshChoices()
            {
                refreshing = true;
                var files = Snippets;
                snippets.ItemsSource = new[] { "Новый фрагмент" }.Concat(files.Select(item => item.S("title"))).ToArray();
                snippets.SelectedIndex = 1 + Array.FindIndex(files, item => item.S("title") == selected);
                delete.IsEnabled = snippets.SelectedIndex > 0;
                refreshing = false;
            }

            private void Choose()
            {
                if (refreshing || snippets.SelectedIndex < 0) return;
                var files = Snippets;
                var old = files.FirstOrDefault(item => item.S("title") == selected);
                if ((Source != (old == null ? "" : old.S("codeText")) || title.Text != selected) &&
                    !studio.ShowStudioDialog("Заменить черновик?", "Несохранённые изменения будут потеряны.",
                        "Заменить", true, "PythonDiscard"))
                {
                    RefreshChoices();
                    return;
                }
                var next = snippets.SelectedIndex == 0 ? Data.Empty : files[snippets.SelectedIndex - 1];
                selected = title.Text = next.S("title");
                code.Text = next.S("codeText");
                delete.IsEnabled = next.Exists;
                code.Focus();
            }

            private void SaveHint()
            {
                saved.Foreground = ReferenceMuted;
                saved.Text = "Название нужно только для сохранения на этом компьютере. Новое имя создаст копию.";
            }

            private void Save()
            {
                string name = title.Text.Trim();
                if (name.Length == 0)
                {
                    saved.Foreground = Error;
                    saved.Text = "Введите название для сохранения.";
                    title.Focus();
                    return;
                }
                string text = Source;
                if (delay.IsEnabled) Check();
                if (text.Length > MaxCodeLength) { code.Focus(); return; }
                if (!studio.EnsureMenuEngine()) return;
                bool overwrite = Snippets.Any(item => string.Equals(item.S("title"), name, StringComparison.OrdinalIgnoreCase));
                if (overwrite && !studio.ShowStudioDialog("Заменить «" + name + "»?", "Предыдущий код будет заменён.",
                    "Заменить", true, "PythonOverwrite")) return;
                var result = studio.Request("typing-save-python", "title", name, "codeText", text, "overwrite", overwrite);
                if (!result.D("typing").Exists || !string.IsNullOrWhiteSpace(studio.engine.Notice)) return;
                studio.library = result;
                selected = title.Text = name;
                RefreshChoices();
                saved.Foreground = WarmGoodInk;
                saved.Text = "Сохранено на этом компьютере.";
            }

            private void Delete()
            {
                if (selected.Length == 0 || !studio.ShowStudioDialog("Удалить «" + selected + "»?",
                    "Код останется в редакторе до закрытия окна или смены фрагмента.", "Удалить", true, "PythonRemove")) return;
                if (!studio.EnsureMenuEngine()) return;
                var result = studio.Request("typing-delete-python", "title", selected);
                if (!result.D("typing").Exists || !string.IsNullOrWhiteSpace(studio.engine.Notice)) return;
                studio.library = result;
                selected = "";
                RefreshChoices();
                SaveHint();
            }

            private void SetStatus(string text, bool ready = false)
            {
                start.IsEnabled = ready;
                status.Text = text;
                status.Foreground = ReferenceMuted;
                locate.Visibility = nextIssue.Visibility = Visibility.Collapsed;
                issues = new Data[0];
                mark.SetIssues(issues, 0);
            }

            private void DescribeIssue()
            {
                var issue = issues[current];
                status.Text = (issues.Length > 1 ? (current + 1) + "/" + issues.Length + " · " : "") +
                    "Строка " + issue.I("line") + ", позиция " + issue.I("column") + " · " + issue.S("message");
                status.Foreground = Error;
                start.IsEnabled = false;
                locate.Visibility = Visibility.Visible;
                nextIssue.Visibility = issues.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
                mark.SetIssues(issues, current);
            }

            private bool Check(bool formatPaste = false)
            {
                delay.Stop();
                if (code.Text.Length == 0)
                {
                    SetStatus("До 16 000 символов  ·  Tab при запуске заменяется четырьмя пробелами.");
                    return false;
                }
                string text = Source;
                if (text.Length > MaxCodeLength)
                {
                    SetStatus("Сократите фрагмент до 16 000 символов.");
                    return false;
                }
                var result = studio.EnsureMenuEngine() ? studio.Request("typing-check-python", "codeText", text) : Data.Empty;
                if (!result.D("issues").Exists)
                {
                    SetStatus("Не удалось проверить код. Повторите попытку.");
                    return false;
                }
                bool format = formatPaste && result.B("changed") && result.D("formattedText").Exists;
                if (format)
                {
                    string before = code.Text;
                    code.Text = result.S("formattedText");
                    delay.Stop();
                    original = before;
                    revert.Visibility = Visibility.Visible;
                }
                issues = result.Items(format ? "formattedIssues" : "issues").ToArray();
                current = 0;
                if (issues.Length == 0)
                {
                    SetStatus(original != null ? "Проверьте отступы перед стартом." : "Можно начинать.", true);
                    return true;
                }
                DescribeIssue();
                return false;
            }

            private void LocateIssue()
            {
                code.Focus();
                if (issues.Length == 0) return;
                code.Select(mark.Start, mark.Length);
                int row = code.GetLineIndexFromCharacterIndex(mark.Start);
                if (row >= 0) code.ScrollToLine(row);
                Rect caret = code.GetRectFromCharacterIndex(mark.Start);
                if (!caret.IsEmpty && (caret.X < 0 || caret.X >= code.ViewportWidth))
                    code.ScrollToHorizontalOffset(Math.Max(0, code.HorizontalOffset + caret.X - code.ViewportWidth / 2));
            }

            private void Start()
            {
                if (studio.typingSession.Starting) return;
                if (!Check()) { LocateIssue(); return; }
                studio.pythonAttempt = Source;
                studio.StartCustomPython();
            }
        }

        // Drawing over the TextBox leaves the caret, selection and undo history alone.
        internal sealed class PythonIssueMark : FrameworkElement
        {
            private readonly TextBox code;
            private Data[] issues = new Data[0];
            private readonly Pen line = new Pen(Error, 2);
            internal int Start, Length;

            internal PythonIssueMark(TextBox source)
            {
                code = source;
                IsHitTestVisible = false;
                ClipToBounds = true;
                code.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(delegate { InvalidateVisual(); }));
            }

            internal void SetIssues(Data[] errors, int current)
            {
                issues = errors;
                Start = Length = 0;
                if (issues.Length > 0) Range(code.Text, issues[current], out Start, out Length);
                InvalidateVisual();
            }

            // Engine coordinates count Unicode scalars. TextBox positions count UTF-16 units including CRLF.
            private static int Advance(string text, int offset, int count)
            {
                while (count-- > 0 && offset < text.Length && text[offset] != '\r' && text[offset] != '\n')
                    offset += char.IsSurrogatePair(text, offset) ? 2 : 1;
                return offset;
            }

            private static void Range(string text, Data issue, out int start, out int length)
            {
                int offset = 0;
                int target = issue.I("line");
                for (int row = 1; row < target && offset < text.Length; row++)
                {
                    while (offset < text.Length && text[offset] != '\r' && text[offset] != '\n') offset++;
                    if (offset < text.Length && text[offset] == '\r') offset++;
                    if (offset < text.Length && text[offset] == '\n') offset++;
                }
                start = Advance(text, offset, issue.I("column") - 1);
                length = Advance(text, start, issue.I("length", 1)) - start;
            }

            protected override void OnRender(DrawingContext dc)
            {
                if (issues.Length == 0 || !code.IsLoaded || !code.IsArrangeValid) return;
                var text = code.Text;
                dc.PushClip(new RectangleGeometry(new Rect(5, 2, code.ViewportWidth, code.ViewportHeight)));
                foreach (var issue in issues)
                {
                    int start, length;
                    Range(text, issue, out start, out length);
                    Rect left = code.GetRectFromCharacterIndex(start);
                    if (left.IsEmpty) continue;
                    Rect right = code.GetRectFromCharacterIndex(start + length);
                    double width = right.IsEmpty ? 8 : Math.Max(8, right.Left - left.Left);
                    dc.PushOpacity(.22);
                    dc.DrawRectangle(Error, null, new Rect(left.Left, left.Top, width, left.Height));
                    dc.Pop();
                    dc.DrawLine(line, new Point(left.Left, left.Bottom - 1), new Point(left.Left + width, left.Bottom - 1));
                }
                dc.Pop();
            }
        }
    }
}
