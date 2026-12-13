using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        private Rect fieldMailBounds = Rect.Empty;
        private double fieldMailOffset, fieldMailMaximum;
        private string fieldMailKey = "", fieldMailSignature = "";
        private bool ScrollFieldMail(Point point, int delta)
        {
            if (delta == 0 || fieldMailMaximum <= 0 || !fieldMailBounds.Contains(point) || !NotebookInteractionClear()) return false;
            fieldMailOffset = Math.Max(0, Math.Min(fieldMailMaximum, fieldMailOffset - Math.Sign(delta) * 55));
            InvalidateVisual(); return true;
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

        private void DrawFieldMail(Data window, Data page, double width, double top, double bottom)
        {
            var mail = page.D("mail");
            string recipient = mail.S("to"), address = mail.S("address"), subject = mail.S("subject");
            var lines = mail.Items("lines").Select(item => item.Value()).ToArray();
            var attachments = mail.Items("attachments").Select(item => item.Value()).ToArray();
            int editLine = mail.I("editLine", -1);
            double height = Math.Max(0, bottom - top), sidebar = editLine >= 0 ? 0 : width >= 760 ? 182 : width >= 560 ? 56 : 0;
            Rectangle(0, top, width, height, "#F6F8FC");
            Rectangle(0, top, width, 48, "#FFFFFF");
            Text("✉", 20, top + 10, 21, "#C45148", 27);
            Text("Почта", 53, top + 13, 16, "#374755", 90);
            Rectangle(0, top + 47, width, 1, "#E6EAF0");
            if (sidebar > 0)
            {
                string[] folders = { "Входящие", "Помеченные", "Отправленные", "Черновики" };
                string[] icons = { "▣", "☆", "➤", "▤" };
                for (int i = 0; i < folders.Length; i++)
                {
                    double y = top + 65 + i * 36;
                    if (i == 3) Rounded(8, y - 3, sidebar - 16, 31, "#E4EAF4", 15);
                    Text(icons[i], 20, y + 1, 15, "#52677B", 24);
                    if (sidebar > 80) Text(folders[i], 51, y + 2, 13, "#465A70", sidebar - 60);
                }
            }
            double x = sidebar + Math.Max(14, (width - sidebar - 900) / 2);
            double w = Math.Max(1, Math.Min(900, width - x - 18));
            double y0 = top + 60, h = Math.Max(1, bottom - y0 - 12);
            Rounded(x, y0, w, h, "#FFFFFF", 8);
            context.PushClip(new RectangleGeometry(new Rect(x, y0, w, h)));
            Rectangle(x, y0, w, 42, "#EAF1FA");
            Text(mail.B("sent") ? "Отправлено" : "Новое сообщение", x + 18, y0 + 12, 14, "#273E58", Math.Max(1, w - 36));
            double inset = 20, left = x + inset, inner = Math.Max(1, w - inset * 2);
            double row = y0 + 48;
            Text("Кому", left, row + 7, 13, "#748395", 56);
            string to = recipient; if (address.Length > 0 && !String.Equals(address, recipient, StringComparison.OrdinalIgnoreCase)) to += (to.Length > 0 ? "  " : "") + "<" + address + ">";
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
            var heights = lines.Select(line => { var measured = SceneText(line, 14, "#33475B", false); measured.MaxTextWidth = Math.Max(1, inner); return Math.Max(22, measured.Height + 5); }).ToArray();
            double contentHeight = heights.Sum() + (attachmentRows > 0 ? 7 + attachmentRows * 31 : 0);
            string key = window.S("id") + ":" + window.S("url");
            string signature = String.Join("\n", lines) + "\n--\n" + String.Join("\n", attachments);
            if (fieldMailKey != key) { fieldMailKey = key; fieldMailOffset = 0; fieldMailSignature = ""; }
            fieldMailMaximum = Math.Max(0, contentHeight - Math.Max(0, bodyBottom - bodyTop));
            if (fieldMailSignature != signature) { fieldMailSignature = signature; fieldMailOffset = fieldMailMaximum; }
            if (window.B("active") && editLine >= 0 && editLine < lines.Length)
            {
                double editTop = heights.Take(editLine).Sum(), editBottom = editTop + heights[editLine];
                double viewport = Math.Max(0, bodyBottom - bodyTop);
                if (editTop < fieldMailOffset) fieldMailOffset = editTop;
                else if (editBottom > fieldMailOffset + viewport) fieldMailOffset = editBottom - viewport;
            }
            fieldMailOffset = Math.Max(0, Math.Min(fieldMailMaximum, fieldMailOffset));
            fieldMailBounds = window.B("active") ? NotebookToSurface(new Rect(left, bodyTop, inner, Math.Max(0, bodyBottom - bodyTop))) : Rect.Empty;
            double textY = bodyTop - fieldMailOffset;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                string color = line.IndexOf("https://", StringComparison.OrdinalIgnoreCase) >= 0 || line.IndexOf("http://", StringComparison.OrdinalIgnoreCase) >= 0 ? "#1768C5" : "#33475B";
                if (textY + heights[i] > bodyTop && textY < bodyBottom)
                {
                    if (window.B("active") && i == editLine)
                    {
                        int start = Math.Max(0, Math.Min(line.Length, mail.I("start")));
                        int end = Math.Max(0, Math.Min(line.Length, mail.I("end")));
                        int low = Math.Min(start, end), high = Math.Max(start, end);
                        double before = MeasureSceneText(line.Substring(0, low), 14);
                        double selected = MeasureSceneText(line.Substring(low, high - low), 14);
                        Rectangle(left + before, textY, high == low ? 1.5 : Math.Max(1, selected), 20,
                            high == low ? "#24577A" : "#B9D9F8");
                    }
                    Text(line, left, textY, 14, color, inner, 20);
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
                    Rounded(pillX, pillY, pill, 26, "#EEF3F8", 6); FilesGlyph(FieldFilesGlyph(attachments[i]), pillX + 9, pillY + 6, true);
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
