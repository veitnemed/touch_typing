using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private const string ComponentsPage = "Компоненты";
        private string componentsReturn = LivePage;

        private void OpenComponents()
        {
            if (active || !EnsureMenuEngine()) return;
            if (page != ComponentsPage) componentsReturn = page;
            ShowPage(ComponentsPage);
        }

        private FrameworkElement BuildComponentsPage()
        {
            var panel = PagePanel(ComponentsPage);
            panel.MaxWidth = 850;
            panel.Children.Add(ActionButton("‹ Назад", delegate { NavigateReference(componentsReturn); }));
            panel.Children.Add(ComponentText("Встроенные словари RU и EN готовы к работе. Добавьте свои слова для разбора ошибок."));
            var status = Request("typing-dictionaries");
            if (!status.Exists || !string.IsNullOrEmpty(engine.Notice))
            {
                panel.Children.Add(ActionButton("Повторить загрузку", OpenComponents));
                return Scroll(panel);
            }
            var maxBytes = status.I("maxBytes");
            panel.Children.Add(ComponentText("Файл .txt в UTF-8, до " + (maxBytes / 1024) + " КБ. От " +
                status.I("minWords") + " до " + status.I("maxWords") + " разных слов по " +
                status.I("minWordLength", 2) + "–" + status.I("maxWordLength", 24) + " буквы. " +
                "Разделяйте слова пробелами или переносами строк."));
            var cards = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            cards.ColumnDefinitions.Add(new ColumnDefinition());
            cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            cards.ColumnDefinitions.Add(new ColumnDefinition());
            foreach (var dictionary in status.Items("dictionaries"))
            {
                var layout = dictionary.S("layout");
                var count = dictionary.I("customWords");
                string title = layout == "RU" ? "Русский словарь" : "Английский словарь";
                var card = Stack();
                card.Children.Add(ReferenceLabel(title, 18, ReferenceText, true));
                var description = ComponentText(count == 0 ? "Встроенный словарь" : "Добавлено слов: " + count);
                AutomationProperties.SetAutomationId(description, "ReviewDictionaryStatus-" + layout);
                card.Children.Add(description);
                var controls = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
                var install = ActionButton(count == 0 ? "Установить из файла" : "Заменить файл",
                    delegate { ChooseDictionaryFile(layout, maxBytes); });
                AutomationProperties.SetAutomationId(install, "ReviewDictionaryInstall-" + layout);
                AutomationProperties.SetName(install, title + " · " + install.Content);
                controls.Children.Add(install);
                if (count > 0)
                {
                    var remove = ActionButton("Удалить дополнение", delegate { ChangeDictionary(layout, null); });
                    AutomationProperties.SetAutomationId(remove, "ReviewDictionaryRemove-" + layout);
                    AutomationProperties.SetName(remove, title + " · Удалить дополнение");
                    controls.Children.Add(remove);
                }
                card.Children.Add(controls);
                var border = new Border {
                    Background = ReferencePanel, BorderBrush = ReferenceEdge, BorderThickness = new Thickness(1),
                    Padding = new Thickness(14, 10, 14, 10),
                    CornerRadius = new CornerRadius(8), Child = card
                };
                Grid.SetColumn(border, layout == "RU" ? 0 : 2);
                cards.Children.Add(border);
            }
            panel.Children.Add(cards);
            return Scroll(panel);
        }

        private static TextBlock ComponentText(string value)
        {
            var label = ReferenceLabel(value, 14, ReferenceMuted, false);
            label.TextWrapping = TextWrapping.Wrap;
            label.Margin = new Thickness(0, 3, 0, 4);
            return label;
        }

        private void ChooseDictionaryFile(string layout, int maxBytes)
        {
            if (active || page != ComponentsPage || maxBytes < 1) return;
            var chooser = new OpenFileDialog {
                Title = "Выберите словарь " + layout, Filter = "Текстовые файлы (*.txt)|*.txt",
                CheckFileExists = true, Multiselect = false
            };
            if (chooser.ShowDialog(this) != true) return;
            string content;
            try
            {
                var path = chooser.FileName;
                if (path.StartsWith(@"\\", StringComparison.Ordinal) ||
                    !string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase))
                {
                    SetNotice("Выберите текстовый файл .txt на компьютере.");
                    return;
                }
                content = ReadDictionaryFile(path, maxBytes);
            }
            catch (DecoderFallbackException) { SetNotice("Сохраните словарь как текст UTF-8 и попробуйте снова."); return; }
            catch (InvalidDataException error) { SetNotice(error.Message); return; }
            catch (IOException) { SetNotice("Не удалось прочитать файл словаря."); return; }
            catch (UnauthorizedAccessException) { SetNotice("Нет доступа к файлу словаря."); return; }
            ChangeDictionary(layout, content);
        }

        private static string ReadDictionaryFile(string path, int maxBytes)
        {
            using (var stream = File.OpenRead(path))
            {
                var buffer = new byte[maxBytes + 1];
                int used = 0;
                while (used < buffer.Length)
                {
                    int count = stream.Read(buffer, used, buffer.Length - used);
                    if (count == 0) break;
                    used += count;
                }
                if (used > maxBytes)
                    throw new InvalidDataException("Словарь должен быть не больше " + (maxBytes / 1024) + " КБ.");
                int offset = used >= 3 && buffer[0] == 0xef && buffer[1] == 0xbb && buffer[2] == 0xbf ? 3 : 0;
                return new UTF8Encoding(false, true).GetString(buffer, offset, used - offset);
            }
        }

        private void ChangeDictionary(string layout, string content)
        {
            if (active || page != ComponentsPage || !EnsureMenuEngine()) return;
            var status = content == null ? Request("typing-dictionary-remove", "layout", layout) :
                Request("typing-dictionary-install", "layout", layout, "content", content);
            if (!status.Exists || !string.IsNullOrEmpty(engine.Notice)) return;
            ShowPage(ComponentsPage);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                var view = center.Content as FrameworkElement;
                if (page != ComponentsPage || view == null) return;
                var target = FindPracticeButton(view, "ReviewDictionaryInstall-" + layout);
                if (target != null) target.Focus();
            }));
        }
    }
}
