using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        private Rect fieldMailBounds = Rect.Empty;
        private double fieldMailOffset, fieldMailMaximum, fieldMailPage;
        private bool fieldMailManual;
        private int fieldMailEdit = -1, fieldMailAnchor = -1, fieldMailCaret = -1;
        private string fieldMailKey = "", fieldMailSignature = "";
        private bool ScrollFieldMail(Point point, int delta)
        {
            if (delta == 0 || fieldMailMaximum <= 0 || !fieldMailBounds.Contains(point) || !NotebookInteractionClear()) return false;
            fieldMailOffset = Math.Max(0, Math.Min(fieldMailMaximum, fieldMailOffset - Math.Sign(delta) * 55));
            fieldMailManual = true; InvalidateVisual(); return true;
        }
        internal bool FieldMailViewportKey(string key)
        {
            if ((key != "PageUp" && key != "PageDown") || fieldMailMaximum <= 0 || !NotebookInteractionClear()) return false;
            var active = scene.Items("windows").FirstOrDefault(w => w.B("active"));
            var mail = active == null ? Data.Empty : active.D("fieldPage").D("mail");
            if (!mail.Exists || mail.I("editLine", -1) >= 0 || active.S("focus") != "body") return false;
            double delta = Math.Max(55, fieldMailPage * .8) * (key == "PageDown" ? 1 : -1);
            fieldMailOffset = Math.Max(0, Math.Min(fieldMailMaximum, fieldMailOffset + delta));
            fieldMailManual = true; InvalidateVisual(); return true;
        }

        private void DrawFieldPageAction(Data window, string action, string label, double x, double y,
            double width, double height, bool primary)
        {
            if (width <= 0 || height <= 0) return;
            Rounded(x, y, width, height, primary ? "#1768C5" : "#E8EEF6", height / 2);
            Text(label, x + 14, y + (height - 16) / 2, 13, primary ? "#FFFFFF" : "#315478", Math.Max(1, width - 25));
            if (window.B("active") && FieldPageCommand != null)
                AddNotebookHit(new Rect(x, y, width, height), FieldPagePrefix + action, label, 0);
        }

        private static Rect FieldMailCaret(FormattedText text, string value, int position)
        {
            int caret = Math.Max(0, Math.Min(value.Length, position));
            if (value.Length == 0) return new Rect(0, 0, 1.5, 20);
            int character = caret == value.Length ? caret - 1 : caret;
            var shape = text.BuildHighlightGeometry(new Point(0, 0), character, 1);
            Rect bounds = shape == null ? Rect.Empty : shape.Bounds;
            if (bounds.IsEmpty) return new Rect(0, 0, 1.5, 20);
            double x = caret == value.Length ? bounds.Right : bounds.Left;
            return new Rect(Math.Max(0, Math.Min(x, text.MaxTextWidth - 1.5)), bounds.Top, 1.5, Math.Max(16, bounds.Height));
        }

        private void DrawFieldMail(Data window, Data page, double width, double top, double bottom)
        {
            var mail = page.D("mail");
            string recipient = mail.S("to"), role = mail.S("role"), address = mail.S("address"), subject = mail.S("subject"), intro = mail.S("context");
            var lines = mail.Items("lines").Select(item => item.Value()).ToArray();
            var attachments = mail.Items("attachments").Select(item => item.Value()).ToArray();
            int editLine = mail.I("editLine", -1), pendingLine = mail.I("pendingLine", -1), pendingFile = mail.I("pendingFile", -1);
            double height = Math.Max(0, bottom - top);
            Rectangle(0, top, width, height, "#F6F8FC");
            double x = Math.Max(14, (width - 900) / 2);
            double w = Math.Max(1, Math.Min(900, width - x - 14));
            double y0 = top + 12, h = Math.Max(1, bottom - y0 - 12);
            Rounded(x, y0, w, h, "#FFFFFF", 8);
            context.PushClip(new RectangleGeometry(new Rect(x, y0, w, h)));
            Rectangle(x, y0, w, 42, "#EAF1FA");
            Text(mail.B("sent") ? "Отправлено" : "Новое сообщение", x + 18, y0 + 12, 14, "#273E58", Math.Max(1, w - 36));
            double inset = 20, left = x + inset, inner = Math.Max(1, w - inset * 2);
            double row = y0 + 48;
            Text("Кому", left, row + 7, 13, "#748395", 56);
            string to = recipient; if (role.Length > 0) to += (to.Length > 0 ? "  ·  " : "") + role;
            if (address.Length > 0 && !String.Equals(address, recipient, StringComparison.OrdinalIgnoreCase)) to += (to.Length > 0 ? "  " : "") + "<" + address + ">";
            Text(to, left + 62, row + 7, 14, "#26394E", Math.Max(1, inner - 62), 2);
            Rectangle(left, row + 34, inner, 1, "#E9EDF2"); row += 40;
            Text("Тема", left, row + 7, 13, "#748395", 56);
            Text(subject, left + 62, row + 7, 15, "#26394E", Math.Max(1, inner - 62), 2);
            Rectangle(left, row + 34, inner, 1, "#E9EDF2");
            double bodyTop = row + 46, footer = y0 + h - 48, bodyBottom = Math.Max(bodyTop, footer - 6);
            context.PushClip(new RectangleGeometry(new Rect(left, bodyTop, inner, Math.Max(0, bodyBottom - bodyTop))));
            var pillWidths = attachments.Select(name => Math.Min(inner, Math.Max(110, MeasureSceneText(name, 12) + 40))).ToArray();
            int attachmentRows = attachments.Length == 0 ? 0 : 1; double usedWidth = 0;
            foreach (double pill in pillWidths) { if (usedWidth > 0 && usedWidth + pill > inner) { attachmentRows++; usedWidth = 0; } usedWidth += pill + 6; }
            FormattedText introduction = null; double introHeight = 0;
            if (!String.IsNullOrWhiteSpace(intro))
            {
                introduction = SceneText(intro, 14, "#33475B", false); introduction.MaxTextWidth = Math.Max(1, inner);
                introHeight = Math.Max(22, introduction.Height) + 14;
            }
            var formatted = lines.Select(line => { var text = SceneText(line, 14, "#33475B", false); text.MaxTextWidth = Math.Max(1, inner); return text; }).ToArray();
            var heights = formatted.Select(text => Math.Max(22, text.Height + 5)).ToArray();
            double contentHeight = introHeight + heights.Sum() + (attachmentRows > 0 ? 7 + attachmentRows * 31 : 0);
            string key = window.S("id") + ":" + window.S("url");
            string signature = intro + "\n" + String.Join("\n", lines) + "\n--\n" + String.Join("\n", attachments);
            bool newMail = fieldMailKey != key;
            if (newMail) { fieldMailKey = key; fieldMailOffset = 0; fieldMailSignature = ""; fieldMailManual = false; fieldMailEdit = -1; }
            fieldMailPage = Math.Max(0, bodyBottom - bodyTop);
            fieldMailMaximum = Math.Max(0, contentHeight - fieldMailPage);
            if (fieldMailSignature != signature) { fieldMailSignature = signature; fieldMailOffset = newMail ? 0 : fieldMailMaximum; fieldMailManual = false; }
            int anchor = mail.I("start"), caretIndex = mail.I("end");
            if (fieldMailEdit != editLine || fieldMailAnchor != anchor || fieldMailCaret != caretIndex)
            { fieldMailEdit = editLine; fieldMailAnchor = anchor; fieldMailCaret = caretIndex; fieldMailManual = false; }
            if (!fieldMailManual && window.B("active") && editLine >= 0 && editLine < lines.Length)
            {
                Rect caret = FieldMailCaret(formatted[editLine], lines[editLine], mail.I("end"));
                double editTop = introHeight + heights.Take(editLine).Sum() + caret.Top, editBottom = editTop + caret.Height;
                double viewport = Math.Max(0, bodyBottom - bodyTop);
                if (editTop < fieldMailOffset) fieldMailOffset = editTop;
                else if (editBottom > fieldMailOffset + viewport) fieldMailOffset = editBottom - viewport;
            }
            fieldMailOffset = Math.Max(0, Math.Min(fieldMailMaximum, fieldMailOffset));
            fieldMailBounds = window.B("active") ? NotebookToSurface(new Rect(left, bodyTop, inner, Math.Max(0, bodyBottom - bodyTop))) : Rect.Empty;
            double textY = bodyTop - fieldMailOffset;
            bool caretVisible = false, selectionVisible = false;
            Rect bodyViewport = new Rect(left, bodyTop, inner, Math.Max(0, bodyBottom - bodyTop));
            if (introduction != null) { context.DrawText(introduction, new Point(left, textY)); textY += introHeight; }
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                bool link = line.IndexOf("https://", StringComparison.OrdinalIgnoreCase) >= 0 || line.IndexOf("http://", StringComparison.OrdinalIgnoreCase) >= 0;
                if (textY + heights[i] > bodyTop && textY < bodyBottom)
                {
                    var text = formatted[i]; text.SetForegroundBrush(SceneInk(link ? "#1768C5" : "#33475B"));
                    if (pendingLine >= 0 && i >= pendingLine) Rectangle(left - 7, textY + 2, 2, Math.Max(14, heights[i] - 7), "#C38B50");
                    int start = Math.Max(0, Math.Min(line.Length, mail.I("start"))), end = Math.Max(0, Math.Min(line.Length, mail.I("end")));
                    if (window.B("active") && i == editLine && start != end)
                    {
                        var selection = text.BuildHighlightGeometry(new Point(left, textY), Math.Min(start, end), Math.Abs(start - end));
                        if (selection != null)
                        {
                            context.DrawGeometry(SceneFill("#B9D9F8"), null, selection);
                            selectionVisible = selection.Bounds.IntersectsWith(bodyViewport);
                        }
                    }
                    context.DrawText(text, new Point(left, textY));
                    if (window.B("active") && i == editLine)
                    {
                        Rect caret = FieldMailCaret(text, line, end); caret.Offset(left, textY);
                        caretVisible = bodyViewport.Contains(caret);
                        context.DrawRectangle(SceneInk("#24577A"), null, caret);
                    }
                }
                textY += heights[i];
            }
            double pillX = left, pillY = textY + (attachments.Length > 0 ? 7 : 0);
            for (int i = 0; i < attachments.Length; i++)
            {
                double pill = pillWidths[i];
                if (pillX > left && pillX + pill > left + inner) { pillX = left; pillY += 31; }
                if (pillY + 26 > bodyTop && pillY < bodyBottom)
                {
                    Rounded(pillX, pillY, pill, 26, pendingFile >= 0 && i >= pendingFile ? "#FFF1DE" : "#EEF3F8", 6); FilesGlyph(FieldFilesGlyph(attachments[i]), pillX + 9, pillY + 6, true);
                    Text(attachments[i], pillX + 30, pillY + 6, 12, "#40566D", Math.Max(1, pill - 37));
                }
                pillX += pill + 6;
            }
            if (fieldMailMaximum > 0)
            {
                double track = Math.Max(1, bodyBottom - bodyTop), thumb = Math.Max(16, track * track / (track + fieldMailMaximum));
                Rounded(left + inner - 4, bodyTop + (track - thumb) * fieldMailOffset / fieldMailMaximum, 3, thumb, "#BCC9D8", 1.5);
            }
            context.Pop();
            if (window.B("active") && editLine >= 0 && editLine < lines.Length)
                System.Windows.Automation.AutomationProperties.SetItemStatus(this, "mail-caret-visible=" + caretVisible + ";mail-selection-visible=" + selectionVisible + ";mail-offset=" + Math.Round(fieldMailOffset));
            if (!mail.B("sent") && footer >= y0 + 42 && footer + 34 <= bottom)
            {
                if (mail.B("ready")) DrawFieldPageAction(window, "send", "Отправить", left, footer, 116, 34, true);
                else { Rounded(left, footer, 116, 34, "#DFE6EF", 17); Text("Отправить", left + 14, footer + 9, 13, "#8493A2", 100); }
                if (mail.B("pending")) DrawFieldPageAction(window, "accept", "Добавить", left + 128, footer, 104, 34, false);
            }
            context.Pop();
        }

        private void DrawFieldReview(Data window, Data page, string[][] rows, double left, double top, double right, double bottom)
        {
            double width = right - left, y = top + 18;
            string title = page.S("title"), heading = page.S("heading");
            if (title.Length > 0 && title != heading) { Text(title, left, y, 13, "#718296", width); y += 24; }
            Text(heading, left, y, 22, "#24364A", width, 2); y += 42;
            Rectangle(left, y - 5, width, 1, "#E6EAF0");
            double actionsY = bottom - 44, pitch = 58, available = Math.Max(0, actionsY - y - 8);
            int visible = Math.Max(1, (int)(available / pitch)), cursor = page.I("cursor", -1);
            int first = cursor < 0 ? 0 : Math.Max(0, Math.Min(Math.Max(0, rows.Length - visible), cursor - visible + 1));
            context.PushClip(new RectangleGeometry(new Rect(left, y, width, Math.Max(0, actionsY - y - 5))));
            for (int i = first; i < Math.Min(rows.Length, first + visible); i++)
            {
                var row = rows[i]; double rowY = y + (i - first) * pitch;
                string label = row.Length > 0 ? row[0] : "", value = row.Length > 1 ? row[1] : "", status = row.Length > 2 ? row[2] : "";
                Text(label, left + 2, rowY + 3, 12, "#718296", width);
                Rounded(left, rowY + 21, width, 31, i == cursor ? "#EAF3FF" : "#F6F8FA", 5);
                if (value != "—") Text(value, left + 12, rowY + 28, 14, "#26394E", Math.Max(1, width - 150));
                if (status.Length > 0) Text(status, right - Math.Min(132, width * .3), rowY + 29, 11, "#718296", Math.Min(122, width * .28));
            }
            context.Pop();
            if (actionsY < top || actionsY + 34 > bottom) return;
            double buttonX = left;
            if (page.B("canAccept")) { DrawFieldPageAction(window, "accept", "Добавить", buttonX, actionsY, 108, 34, true); buttonX += 120; }
            if (page.B("canSubmit")) DrawFieldPageAction(window, "submit", "Подтвердить", buttonX, actionsY, 136, 34, true);
        }
    }
}
