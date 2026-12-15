using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        private sealed class DossierPosition { internal double Offset, Maximum, Width, Height; internal string Stamp = "", Identity = ""; }
        private readonly Dictionary<string, DossierPosition> dossierPositions = new Dictionary<string, DossierPosition>();
        private string activeDossierKey = "";
        private Rect dossierBounds = Rect.Empty;
        private double dossierPage;
        private bool? dossierHeaderVisible;
        internal event Action DossierViewportChanged;

        private bool ScrollFieldDossier(Point point, int delta)
        {
            DossierPosition position;
            var active = scene.Items("windows").FirstOrDefault(w => w.B("active") && w.S("app") == "chrome");
            if (delta == 0 || active == null || active.D("chromeMenu").Exists || active.D("fieldPage").D("confirmation").Exists ||
                !active.D("fieldPage").D("dossier").Exists || FieldWebKey(active) != activeDossierKey ||
                !NotebookInteractionClear() || !dossierBounds.Contains(point) ||
                !dossierPositions.TryGetValue(activeDossierKey, out position) || position.Maximum <= 0) return false;
            position.Offset = Math.Max(0, Math.Min(position.Maximum, position.Offset - Math.Sign(delta) * Math.Max(55, dossierPage * .25)));
            InvalidateVisual(); return true;
        }

        internal bool FieldDossierViewportKey(string key)
        {
            if ((key != "PageUp" && key != "PageDown") || !NotebookInteractionClear()) return false;
            var active = scene.Items("windows").FirstOrDefault(w => w.B("active") && w.S("app") == "chrome");
            DossierPosition position;
            if (active == null || active.S("focus") != "body" || active.D("chromeMenu").Exists || active.D("fieldPage").D("confirmation").Exists ||
                !active.D("fieldPage").D("dossier").Exists ||
                FieldWebKey(active) != activeDossierKey || !dossierPositions.TryGetValue(activeDossierKey, out position) || position.Maximum <= 0) return false;
            position.Offset = Math.Max(0, Math.Min(position.Maximum, position.Offset + (key == "PageDown" ? 1 : -1) * Math.Max(55, dossierPage * .8)));
            InvalidateVisual(); return true;
        }

        private void DrawDossierText(string value, double x, double y, double width, double size, string ink, bool bold = false, bool serif = false)
        {
            if (String.IsNullOrEmpty(value) || width <= 0) return;
            context.DrawText(FieldWebFormatted(value, size, ink, width, bold, serif), new Point(x, y));
        }

        private void DrawFieldDossier(Data window, Data page, Data dossier, double width, double top, double bottom)
        {
            string kind = dossier.S("kind"), brand = dossier.S("brand"), issue = dossier.S("issue");
            string title = dossier.S("title"), note = dossier.S("note"), action = dossier.S("action");
            var items = dossier.Items("items").ToArray();
            bool night = kind == "night", literary = kind == "cinema" || kind == "guide" || kind == "offers" || night;
            bool travel = kind == "trip", ledger = kind == "purchase" || kind == "expenses";
            string ink = night ? "#253347" : "#223342", muted = night ? "#596A77" : "#5A6D79";
            string accent = night ? "#A34F3F" : travel ? "#216B78" : kind == "expenses" ? "#477861" : ledger ? "#315F92" : literary ? "#8B503E" : "#4E617C";
            string background = night ? "#F4F1EA" : literary ? "#F8F5F0" : travel ? "#F1F6F5" : kind == "expenses" ? "#F2F6F0" : "#F5F7F9";
            double height = Math.Max(1, bottom - top), pad = Math.Max(18, Math.Min(44, width * .045));
            double documentWidth = Math.Min(ledger ? 850 : 1040, Math.Max(1, width - 2 * pad));
            double left = Math.Max(pad, (width - documentWidth) / 2), right = left + documentWidth;
            double column = Math.Max(100, Math.Min(165, documentWidth * .22));
            double valueWidth = Math.Max(1, documentWidth - column - 18);
            BitmapSource photo = FieldWebPhoto(dossier.S("image"));
            bool compact = height < 390;
            bool hasPhoto = photo != null && documentWidth >= 710 && !compact;
            double photoWidth = hasPhoto ? Math.Min(230, documentWidth * .27) : 0;
            double heroWidth = Math.Max(1, documentWidth - (hasPhoto ? photoWidth + 26 : 0));
            Rectangle(0, top, width, height, background);
            context.PushClip(new RectangleGeometry(new Rect(0, top, Math.Max(0, width), height)));
            double y = compact ? 10 : 16;
            double headerHeight = Math.Max(25, FieldWebFormatted(brand, 14, ink, Math.Max(1, documentWidth * .68), true).Height + 5);
            double titleY = y + headerHeight + (night ? (compact ? 17 : 22) : (compact ? 8 : 14));
            double titleHeight = FieldWebFormatted(title, 24, ink, heroWidth, true, literary).Height;
            double noteY = titleY + titleHeight + 8;
            double noteHeight = String.IsNullOrWhiteSpace(note) ? 0 : FieldWebFormatted(note, 14, muted, heroWidth, false, literary).Height;
            double heroBottom = Math.Max(noteY + noteHeight, hasPhoto ? titleY + 105 : noteY + noteHeight);
            double rowsTop = heroBottom + (compact ? 10 : 18);
            var itemHeights = items.Select(item => {
                string state = item.S("state"), main = item.S("primary"), detail = item.S("detail");
                double labelHeight = FieldWebFormatted(item.S("label"), 13, muted, Math.Max(1, column - 12), true).Height;
                double primaryHeight = String.IsNullOrEmpty(main) ? 20 : FieldWebFormatted(main, 15, ink, valueWidth - 14, state == "pending").Height;
                double detailHeight = String.IsNullOrEmpty(detail) ? 0 : FieldWebFormatted(detail, 13, muted, valueWidth - 14, false).Height + 3;
                return Math.Max(compact ? 36 : 42, Math.Max(labelHeight + (compact ? 12 : 16), primaryHeight + detailHeight + (state == "pending" ? 16 : (compact ? 8 : 12))));
            }).ToArray();
            var starts = new double[items.Length]; double contentEnd = rowsTop;
            for (int i = 0; i < items.Length; i++) { starts[i] = contentEnd; contentEnd += itemHeights[i]; }
            double actionY = contentEnd + 14;
            if (!String.IsNullOrWhiteSpace(action)) contentEnd = actionY + 39;
            contentEnd += 20;
            int focus = Array.FindIndex(items, item => item.B("focused") && item.S("state") != "empty");
            string key = FieldWebKey(window);
            DossierPosition position;
            if (!dossierPositions.TryGetValue(key, out position))
            {
                if (dossierPositions.Count >= 32) dossierPositions.Remove(dossierPositions.Keys.First());
                position = new DossierPosition(); dossierPositions[key] = position;
            }
            position.Maximum = Math.Max(0, contentEnd - height);
            string identity = brand + "|" + issue + "|" + title;
            if (position.Identity != identity) { position.Identity = identity; position.Offset = 0; }
            string stamp = brand + "|" + issue + "|" + title + "|" + note + "|" + focus + "|" + action + "|" +
                String.Join("|", items.Select(item => item.S("label") + ":" + item.S("state") + ":" + item.S("primary") + ":" + item.S("detail")).ToArray());
            if (position.Stamp != stamp || Math.Abs(position.Width - width) > .5 || Math.Abs(position.Height - height) > .5)
            {
                position.Stamp = stamp; position.Width = width; position.Height = height;
                if (focus >= 0)
                {
                    double targetTop = starts[focus], targetBottom = starts[focus] + itemHeights[focus];
                    if (targetTop < position.Offset) position.Offset = targetTop;
                    else if (targetBottom > position.Offset + height - 12) position.Offset = targetBottom - height + 12;
                    if (focus == items.Length - 1 && !String.IsNullOrWhiteSpace(action)) position.Offset = Math.Max(position.Offset, contentEnd - height);
                }
            }
            position.Offset = Math.Max(0, Math.Min(position.Maximum, position.Offset));
            bool headerVisible = position.Offset <= y;
            if (dossierHeaderVisible != headerVisible)
            {
                dossierHeaderVisible = headerVisible;
                if (DossierViewportChanged != null) DossierViewportChanged();
            }
            activeDossierKey = key; dossierBounds = window.B("active") ? NotebookToSurface(new Rect(0, top, width, height)) : Rect.Empty; dossierPage = height;
            double origin = top - position.Offset;
            if (night) Rectangle(0, origin, width, headerHeight + (compact ? 18 : 26), "#253347");
            DrawDossierText(brand, left, origin + y, documentWidth * .68, 14, night ? "#FFFEFF" : accent, true);
            DrawDossierText(issue, right - Math.Min(210, documentWidth * .28), origin + y, Math.Min(210, documentWidth * .28), 13, night ? "#DADDE0" : muted, true);
            if (!night) Rectangle(left, origin + y + headerHeight, documentWidth, 1, "#D6DEE1");
            DrawDossierText(title, left, origin + titleY, heroWidth, 24, ink, true, literary);
            DrawDossierText(note, left, origin + noteY, heroWidth, 14, muted, false, literary);
            if (hasPhoto)
            {
                var brush = new ImageBrush(photo) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
                context.DrawRectangle(brush, null, new Rect(right - photoWidth, origin + titleY, photoWidth, 105));
            }
            bool focusVisible = focus < 0; int visibleRows = 0;
            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i]; string state = item.S("state"), primary = item.S("primary"), detail = item.S("detail");
                double row = origin + starts[i], rowHeight = itemHeights[i];
                if (row + rowHeight <= top || row >= bottom) continue;
                if (row >= top && row + rowHeight <= bottom) visibleRows++;
                if (i == focus) focusVisible = row >= top && row + rowHeight <= bottom;
                Rectangle(left, row + rowHeight - 1, documentWidth, 1, night ? "#D9D0C6" : "#DFE5E8");
                DrawDossierText(item.S("label"), left, row + 9, column - 12, 13, muted, true);
                double vx = left + column, textX = vx + 8;
                if (state == "pending") Rounded(vx, row + 3, valueWidth, rowHeight - 7, night || kind == "cinema" ? "#F7E5D9" : kind == "expenses" ? "#E5F0E7" : travel ? "#E3F0EE" : "#E7EFF7", 3);
                if (i == focus)
                {
                    var outline = new Pen(SceneInk(accent), 1.4);
                    context.DrawRoundedRectangle(null, outline, new Rect(vx, row + 3, valueWidth, Math.Max(1, rowHeight - 7)), 3, 3);
                }
                if (state == "empty" || state == "ready")
                    Rectangle(vx + 8, row + Math.Min(rowHeight - 9, 29), Math.Min(valueWidth - 16, 170), 1, state == "ready" && i == focus ? accent : "#C9D0D2");
                else
                {
                    string textInk = ink; bool emphasised = state == "pending";
                    DrawDossierText(primary, textX, row + 7, valueWidth - 14, 15, textInk, emphasised);
                    double primaryHeight = FieldWebFormatted(primary, 15, textInk, valueWidth - 14, emphasised).Height;
                    if (!String.IsNullOrEmpty(detail)) DrawDossierText(detail, textX, row + 9 + primaryHeight, valueWidth - 14, 13, muted);
                }
            }
            if (!String.IsNullOrWhiteSpace(action))
            {
                double buttonWidth = Math.Min(documentWidth, Math.Max(140, Math.Ceiling(MeasureSceneText(action, 13)) + 30));
                double buttonY = origin + actionY;
                Rounded(left, buttonY, buttonWidth, 34, accent, 4);
                DrawDossierText(action, left + 14, buttonY + 8, buttonWidth - 28, 13, "#FFFEFF", true);
                if (window.B("active") && FieldPageCommand != null)
                {
                    string command = items.Any(item => item.S("state") == "pending") ? "accept" : "submit";
                    Rect hit = Rect.Intersect(new Rect(left, buttonY, buttonWidth, 34), new Rect(0, top, width, height));
                    if (!hit.IsEmpty) AddNotebookHit(hit, FieldPagePrefix + command, action, 0);
                }
            }
            if (position.Maximum > 0)
            {
                double thumb = Math.Max(20, height * height / (height + position.Maximum));
                Rounded(width - 6, top + (height - thumb) * position.Offset / position.Maximum, 3, thumb, "#AAB8C1", 1.5);
            }
            context.Pop();
            if (window.B("active")) AutomationProperties.SetItemStatus(this, "dossier=" + kind + ";dossier-focus-visible=" + focusVisible +
                ";dossier-visible=" + visibleRows + ";dossier-offset=" + Math.Round(position.Offset) + ";dossier-max=" + Math.Round(position.Maximum));
        }
    }
}
