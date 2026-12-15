using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private const string SerialFolderPage = "Папка смены";

        private void BackFromSerialFolder()
        {
            serialFolderReturnFocus = true;
            OpenSerial();
        }

        private static TextBlock FolderText(string text, double size, Brush ink, bool bold)
        {
            var result = ReferenceLabel(text ?? "", size, ink, bold);
            result.TextWrapping = TextWrapping.Wrap;
            return result;
        }

        private static Style FolderItemStyle()
        {
            var style = new Style(typeof(ListBoxItem));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12, 9, 10, 9)));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(3, 0, 1, 0)));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            border.AppendChild(content);
            var template = new ControlTemplate(typeof(ListBoxItem)) { VisualTree = border };
            var selected = new Trigger { Property = Selector.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Control.BackgroundProperty, SystemParameters.HighContrast ? SystemColors.WindowBrush : Ui.Brush("#282333")));
            selected.Setters.Add(new Setter(Control.BorderBrushProperty, SystemParameters.HighContrast ? SystemColors.HighlightBrush : Ui.Brush("#BDA8E7")));
            template.Triggers.Add(selected);
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Control.BorderBrushProperty, SystemParameters.HighContrast ? SystemColors.HighlightBrush : Ui.Brush("#D8C6FF")));
            focus.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(3, 1, 1, 1)));
            template.Triggers.Add(focus);
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private void OpenSerialFolder(Data folder)
        {
            var items = folder.Items("items").Where(item => !String.IsNullOrWhiteSpace(item.S("title")) || !String.IsNullOrWhiteSpace(item.S("tag"))).ToArray();
            if (items.Length == 0) return;
            string correction = folder.S("correction");
            bool hasCorrection = !String.IsNullOrWhiteSpace(correction);
            page = SerialFolderPage; beginControl = null;
            Brush ink = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : Ui.Brush("#F3EFF7");
            Brush muted = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : Ui.Brush("#B8A7C9");
            Brush voiceInk = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : Ui.Brush("#E8DFD2");
            var root = new Grid { MaxWidth = 900, Margin = new Thickness(24, 16, 24, 22) };
            AutomationProperties.SetAutomationId(root, "SerialFolderPage");
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());
            var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 15), LastChildFill = true };
            var back = ActionButton("‹  К истории", BackFromSerialFolder);
            back.Margin = new Thickness(0, 0, 14, 0); DockPanel.SetDock(back, Dock.Left); heading.Children.Add(back);
            AutomationProperties.SetAutomationId(back, "SerialFolderBack");
            var headingText = FolderText("Папка смены  ·  Вымышленная история", 20, ink, true); headingText.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetAutomationId(headingText, "SerialFolderTitle"); heading.Children.Add(headingText);
            root.Children.Add(heading);
            var workspace = new Grid();
            workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            workspace.ColumnDefinitions.Add(new ColumnDefinition());
            workspace.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            workspace.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0) });
            Grid.SetRow(workspace, 1); root.Children.Add(workspace);
            var list = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                ItemContainerStyle = FolderItemStyle(), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            KeyboardNavigation.SetTabNavigation(list, KeyboardNavigationMode.Once);
            AutomationProperties.SetAutomationId(list, "SerialFolderList");
            AutomationProperties.SetName(list, "Собранные материалы");
            var listItems = new List<ListBoxItem>();
            if (hasCorrection)
            {
                var item = new ListBoxItem { Content = FolderText("Утреннее опровержение", 14, ink, true), Tag = null };
                AutomationProperties.SetAutomationId(item, "SerialFolderCorrection");
                AutomationProperties.SetName(item, "Утреннее опровержение"); list.Items.Add(item); listItems.Add(item);
            }
            for (int i = 0; i < items.Length; i++)
            {
                var data = items[i]; string title = data.S("title");
                if (String.IsNullOrWhiteSpace(title)) title = data.S("tag");
                var item = new ListBoxItem { Content = FolderText(title, 14, ink, true), Tag = data };
                AutomationProperties.SetAutomationId(item, "SerialFolderItem-" + i);
                AutomationProperties.SetName(item, title + (String.IsNullOrWhiteSpace(data.S("tag")) ? "" : " · " + data.S("tag")));
                list.Items.Add(item); listItems.Add(item);
            }
            workspace.Children.Add(list);
            var article = new StackPanel { MaxWidth = 610, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(28, 4, 20, 32) };
            var reader = new ScrollViewer { Content = article, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = true, IsTabStop = true };
            AutomationProperties.SetAutomationId(reader, "SerialFolderReader");
            AutomationProperties.SetName(reader, "Текст выбранного материала");
            Action updateScale = delegate { AutomationProperties.SetHelpText(reader, "Масштаб: " + uiScale.Factor.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)); };
            reader.SizeChanged += delegate { updateScale(); }; updateScale();
            ApplyLiveScrollStyle(reader);
            var readingPane = new Border { Child = reader, BorderThickness = new Thickness(1, 0, 0, 0),
                BorderBrush = SystemParameters.HighContrast ? SystemColors.ControlDarkBrush : Ui.Brush("#332B3D") };
            Grid.SetColumn(readingPane, 1); workspace.Children.Add(readingPane);
            list.SelectionChanged += delegate {
                var selected = list.SelectedItem as ListBoxItem; if (selected == null) return;
                article.Children.Clear(); reader.ScrollToTop();
                var data = selected.Tag as Data;
                if (data == null)
                {
                    var title = FolderText("Утреннее опровержение", 26, ink, true);
                    AutomationProperties.SetAutomationId(title, "SerialFolderArticleTitle"); article.Children.Add(title);
                    var text = FolderText(correction.Replace("\r\n", "\n").Trim(), 16, voiceInk, false);
                    text.LineHeight = 25; text.Margin = new Thickness(0, 18, 0, 0);
                    AutomationProperties.SetAutomationId(text, "SerialFolderCorrectionText"); AutomationProperties.SetName(text, text.Text); article.Children.Add(text);
                }
                else
                {
                    string tag = data.S("tag");
                    if (!String.IsNullOrWhiteSpace(tag)) { var eyebrow = FolderText(tag, 12, muted, true); eyebrow.Margin = new Thickness(0, 0, 0, 6); article.Children.Add(eyebrow); }
                    string name = String.IsNullOrWhiteSpace(data.S("title")) ? tag : data.S("title");
                    var title = FolderText(name, 26, ink, true); AutomationProperties.SetAutomationId(title, "SerialFolderArticleTitle"); article.Children.Add(title);
                    AddFolderSection(article, "В эфире · 21:00", data.S("report"), "SerialFolderReport", ink, muted);
                    string call = data.S("call");
                    AddFolderSection(article, "Звонок" + (String.IsNullOrWhiteSpace(call) ? "" : " · " + call), data.S("voice"), "SerialFolderVoice", voiceInk, muted);
                    string document = data.S("document"), proof = data.S("proof");
                    if (!String.IsNullOrWhiteSpace(document) || !String.IsNullOrWhiteSpace(proof))
                    {
                        var label = FolderText("Документ", 12, muted, true); label.Margin = new Thickness(0, 22, 0, 6); article.Children.Add(label);
                        if (!String.IsNullOrWhiteSpace(document)) { var doc = FolderText(document, 15, ink, true); AutomationProperties.SetAutomationId(doc, "SerialFolderDocument"); article.Children.Add(doc); }
                        if (!String.IsNullOrWhiteSpace(proof)) { var body = FolderText(proof, 15, ink, false); body.LineHeight = 23; body.Margin = new Thickness(0, 6, 0, 0); AutomationProperties.SetAutomationId(body, "SerialFolderProof"); article.Children.Add(body); }
                    }
                    var notes = new List<string>();
                    if (!String.IsNullOrWhiteSpace(data.S("held"))) notes.Add("Убрали из выпуска · " + data.S("held"));
                    if (!String.IsNullOrWhiteSpace(data.S("caption"))) notes.Add("Файл · " + data.S("caption"));
                    if (data.B("sent")) notes.Add("Передано");
                    if (notes.Count > 0) { var note = FolderText(String.Join("   ·   ", notes), 12, muted, false); note.Margin = new Thickness(0, 24, 0, 0); AutomationProperties.SetAutomationId(note, "SerialFolderNotes"); article.Children.Add(note); }
                }
            };
            workspace.SizeChanged += delegate {
                bool stacked = workspace.ActualWidth < 610;
                workspace.ColumnDefinitions[0].Width = stacked ? new GridLength(1, GridUnitType.Star) : new GridLength(190);
                workspace.ColumnDefinitions[1].Width = stacked ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
                workspace.RowDefinitions[0].Height = stacked ? new GridLength(Math.Min(130, Math.Max(72, workspace.ActualHeight * .3))) : new GridLength(1, GridUnitType.Star);
                workspace.RowDefinitions[1].Height = stacked ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
                Grid.SetColumn(readingPane, stacked ? 0 : 1); Grid.SetRow(readingPane, stacked ? 1 : 0);
                readingPane.BorderThickness = stacked ? new Thickness(0, 1, 0, 0) : new Thickness(1, 0, 0, 0);
                article.Margin = stacked ? new Thickness(4, 18, 10, 24) : new Thickness(28, 4, 20, 32);
            };
            list.SelectedIndex = 0;
            center.Content = root; UpdateHeader();
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate {
                if (page == SerialFolderPage && ReferenceEquals(center.Content, root) && listItems.Count > 0) listItems[0].Focus();
            }));
        }

        private static void AddFolderSection(StackPanel article, string caption, string value, string id, Brush ink, Brush muted)
        {
            if (String.IsNullOrWhiteSpace(value)) return;
            var label = FolderText(caption, 12, muted, true); label.Margin = new Thickness(0, 22, 0, 6); article.Children.Add(label);
            var body = FolderText(value, 16, ink, false); body.LineHeight = 24; AutomationProperties.SetAutomationId(body, id); article.Children.Add(body);
        }
    }
}
