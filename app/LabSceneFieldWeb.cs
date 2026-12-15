using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        // Web pages have their own reading position, independent of the editor and mail.
        private sealed class WebViewport
        {
            internal double Offset, Maximum;
            internal string RevealStamp = "";
        }
        private sealed class WebPaint
        {
            internal string Kind, Text, Node, Ink, Fill, Action, Photo;
            internal double X, Y, Width, Height, Size, Radius;
            internal int Index = -1;
            internal bool Bold, Focus, Serif;
        }
        private readonly Dictionary<string, WebViewport> webViewports = new Dictionary<string, WebViewport>();
        private readonly Dictionary<string, int> webScrollIds = new Dictionary<string, int>();
        private static readonly Dictionary<string, BitmapSource> webPhotos = new Dictionary<string, BitmapSource>();
        private bool webWheelAttached;
        private Rect webBounds = Rect.Empty;
        private string webActiveKey = "";
        private double webWheelPage;

        private static BitmapSource FieldWebPhoto(string name)
        {
            if (name != "cinema" && name != "lake" && name != "night") return null;
            BitmapSource cached;
            if (webPhotos.TryGetValue(name, out cached)) return cached;
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "web", name + ".jpg");
                if (!File.Exists(path)) path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "web", name + ".jpg");
                using (var stream = File.OpenRead(path))
                {
                    var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    frame.Freeze();
                    cached = frame;
                }
            }
            catch (Exception ex)
            {
                if (!(ex is IOException) && !(ex is UnauthorizedAccessException) && !(ex is NotSupportedException) &&
                    !(ex is FormatException) && !(ex is ArgumentException)) throw;
                cached = null;
            }
            webPhotos[name] = cached;
            return cached;
        }

        private void FieldWebWheel(object sender, MouseWheelEventArgs e)
        {
            var active = scene.Items("windows").FirstOrDefault(w => w.B("active") && w.S("app") == "chrome");
            if (active == null || !active.D("fieldPage").D("web").Exists || !NotebookInteractionClear() ||
                !webBounds.Contains(e.GetPosition(this)) || webActiveKey != FieldWebKey(active)) return;
            WebViewport view;
            if (!webViewports.TryGetValue(webActiveKey, out view) || view.Maximum <= 0) return;
            double previous = view.Offset;
            view.Offset = Clamp(view.Offset - Math.Sign(e.Delta) * Math.Max(55, webWheelPage * .23), 0, view.Maximum);
            if (Math.Abs(view.Offset - previous) > .01) InvalidateVisual();
            e.Handled = true;
        }

        private static string FieldWebTabKey(Data window)
        {
            int index = window.I("activeTab", -1);
            var tab = window.Items("tabs").Skip(Math.Max(0, index)).FirstOrDefault();
            string identity = tab == null ? "" : tab.S("id");
            if (identity.Length == 0) identity = "index:" + index;
            return window.S("id") + "\n" + identity;
        }

        private static string FieldWebKey(Data window)
        { return FieldWebTabKey(window) + "\n" + window.S("url"); }

        private FormattedText FieldWebFormatted(string value, double size, string ink, double width, bool bold, bool serif = false)
        {
            Typeface face = serif ? new Typeface(new FontFamily("Georgia"), FontStyles.Normal,
                bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal) :
                bold ? LiveUiFont.Typeface(FontWeights.SemiBold) : regular;
            var text = new FormattedText(value ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                face, size, SceneInk(ink), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            text.MaxTextWidth = Math.Max(1, width);
            return text;
        }

        private double FieldWebText(List<WebPaint> blocks, string node, string value, double x, double y,
            double width, double size, string ink, bool bold = false, string action = "", int index = -1, bool focus = false, bool serif = false)
        {
            if (String.IsNullOrEmpty(value) || width <= 0) return 0;
            var formatted = FieldWebFormatted(value, size, ink, width, bold, serif);
            double height = Math.Ceiling(formatted.Height);
            blocks.Add(new WebPaint { Kind = "text", Node = node, Text = value, X = x, Y = y, Width = width,
                Height = height, Size = size, Ink = ink, Bold = bold, Serif = serif, Action = action, Index = index, Focus = focus });
            return height;
        }

        private static void FieldWebShape(List<WebPaint> blocks, double x, double y, double width, double height,
            string fill, double radius = 0, string action = "", int index = -1, bool focus = false)
        {
            if (width <= 0 || height <= 0) return;
            blocks.Add(new WebPaint { Kind = "shape", X = x, Y = y, Width = width, Height = height,
                Fill = fill, Radius = radius, Action = action, Index = index, Focus = focus });
        }

        private double FieldWebEntryHeight(Data item, string family, double width)
        {
            bool ledger = family == "ledger" && width >= 500;
            double valueWidth = item.S("value").Length == 0 ? 0 : Math.Min(family == "cinema" ? 102 : 150, width*.27);
            double codeWidth = ledger ? Math.Min(90, width*.18) : 0;
            double nameWidth = Math.Max(40, width-valueWidth-codeWidth-48);
            double name = FieldWebFormatted(item.S("name"), 16, "#1F303F", nameWidth, true).Height;
            double note = item.S("note").Length == 0 ? 0 : FieldWebFormatted(item.S("note"), 13, "#4F6070", nameWidth, false).Height+2;
            double code = item.S("code").Length == 0 ? 0 : FieldWebFormatted(item.S("code"), 12, "#4F6070", ledger ? codeWidth-8 : nameWidth, false).Height+1;
            double value = valueWidth == 0 ? 0 : FieldWebFormatted(item.S("value"), 16, "#285989", valueWidth-12, true).Height;
            double content = name+note+(ledger ? 0 : code)+22;
            return Math.Max(64, Math.Ceiling(Math.Max(content, Math.Max(value+24, ledger ? code+22 : 0))));
        }

        private void FieldWebEntry(List<WebPaint> blocks, Data window, Data page, Data item, string family,
            double left, double y, double width, double rowHeight, string bg, string ink, string muted, string accent)
        {
            int index = item.I("index", -1), cursor = page.I("cursor", -1), anchor = page.I("anchor", -1);
            string prefix = "i" + index + ".", name = item.S("name"), code = item.S("code"),
                value = item.S("value"), note = item.S("note");
            bool textSelection = page.D("web").B("selection");
            bool selected = !textSelection && cursor >= 0 && index >= Math.Min(cursor, anchor < 0 ? cursor : anchor) &&
                index <= Math.Max(cursor, anchor < 0 ? cursor : anchor);
            bool focused = !textSelection && window.B("active") && window.S("focus") == "body" && cursor == index;
            bool travel = family == "travel" && width >= 340, ledger = family == "ledger" && width >= 500;
            double valueWidth = value.Length == 0 ? 0 : Math.Min(family == "cinema" ? 102 : 150, width*.27);
            double codeWidth = ledger ? Math.Min(90, width*.18) : 0;
            double nameWidth = Math.Max(40, width-valueWidth-codeWidth-48);
            double tx = left+16+(travel ? valueWidth : 0), ty = y+10;
            string rowFill = selected ? "#E2EDF9" : family == "cinema" || family == "ledger" || family == "journal" ? "#FFFFFF" : bg;
            FieldWebShape(blocks, left, y, width, rowHeight-3, rowFill,
                family == "cinema" || family == "journal" ? 6 : 0, "select", index, focused);
            if (family == "travel" || family == "journal")
                FieldWebShape(blocks, left+3, y+10, 3, rowHeight-24, accent, 1);
            if (ledger && code.Length > 0) FieldWebText(blocks, prefix+"code", code, left+width-codeWidth, ty+2, codeWidth-8, 12, muted);
            double h = FieldWebText(blocks, prefix+"name", name, tx, ty, nameWidth, 16, accent, true, "open", index);
            ty += h+2;
            if (note.Length > 0) { h = FieldWebText(blocks, prefix+"note", note, tx, ty, nameWidth, 13, muted); ty += h+1; }
            if (!ledger && code.Length > 0) FieldWebText(blocks, prefix+"code", code, tx, ty, nameWidth, 12, muted);
            if (valueWidth > 0)
                FieldWebText(blocks, prefix+"value", value, travel ? left+14 : left+width-codeWidth-valueWidth, y+12, valueWidth-12, 16, accent, true);
            if (family != "cinema" && family != "journal") FieldWebShape(blocks, left, y+rowHeight-2, width, 1, "#DCE3E5");
        }

        private void DrawFieldWeb(Data window, Data page, double width, double top, double bottom)
        {
            var web = page.D("web");
            if (!webWheelAttached)
            {
                AddHandler(Mouse.PreviewMouseWheelEvent, new MouseWheelEventHandler(FieldWebWheel), true);
                webWheelAttached = true;
            }
            double height = Math.Max(0, bottom - top);
            if (width < 120 || height < 30) return;
            bool active = window.B("active"), finding = active && window.S("focus") == "find";
            bool textSelection = active && !finding && web.B("selection");
            var match = finding || textSelection ? web.D("match") : Data.Empty;
            string family = web.S("family"), node = match.S("node");
            string bg = family == "cinema" ? "#F8F4ED" : family == "travel" ? "#F3F7F9" :
                family == "ledger" ? "#F6F8FB" : family == "guide" ? "#FAF8F2" : "#F7F8F6";
            string ink = "#1F303F", muted = "#4F6070";
            string accent = family == "cinema" ? "#8C4637" : family == "travel" ? "#1D6777" :
                family == "ledger" ? "#285989" : family == "guide" ? "#465E50" : "#5A5D72";
            Rectangle(0, top, width, height, bg);
            // Reserve room for the browser's floating find bar so a revealed match is never covered.
            double viewTop = top + (finding ? Math.Min(44, height * .2) : 0), viewHeight = Math.Max(1, bottom-viewTop);
            double pad = Math.Max(20, Math.Min(44, width*.045));
            double contentWidth = Math.Min(960, Math.Max(1, width-pad*2));
            double left = Math.Max(pad, (width-contentWidth)/2), right = left+contentWidth;
            var blocks = new List<WebPaint>();
            double y = 0;
            double brandHeight = FieldWebFormatted(web.S("brand"), 17, ink, Math.Max(1, contentWidth-26), true).Height;
            double headerHeight = Math.Max(54, Math.Ceiling(brandHeight)+28);
            FieldWebShape(blocks, 0, y, width, headerHeight, family == "ledger" ? "#E4ECF6" : "#FFFFFF");
            FieldWebShape(blocks, left, y+20, 10, 10, accent, 1);
            FieldWebText(blocks, "brand", web.S("brand"), left+26, y+14, Math.Max(1, contentWidth-26), 17, ink, true);
            y += headerHeight;
            FieldWebShape(blocks, 0, y, width, 1, "#DCE2E4");
            y += 24;
            bool detail = page.B("detail");
            var items = web.Items("items").ToArray();
            var links = web.Items("links").ToArray();
            int cursor = page.I("cursor", -1), linkFocus = web.I("link", -1);
            string cover = web.S("cover");
            BitmapSource photo = FieldWebPhoto(cover);
            bool photoVisible = photo != null && width >= 820 && viewHeight >= 420;
            double photoWidth = photoVisible ? Math.Min(270, contentWidth*.30) : 0;
            double heroWidth = photoVisible ? contentWidth-photoWidth-32 : contentWidth;
            double heroY = y;
            bool literary = family == "cinema" || family == "guide";
            double h = FieldWebText(blocks, "title", web.S("title"), left, y, heroWidth,
                detail ? 13 : 25, detail ? muted : ink, !detail, serif:literary && !detail);
            if (h > 0) y += h + (detail ? 9 : 10);
            h = FieldWebText(blocks, "intro", web.S("intro"), left, y, Math.Min(heroWidth, 690), 14, muted);
            if (h > 0) y += h + 8;
            if (detail && items.Length > 0)
            {
                var item = items[0]; string prefix = "i" + item.I("index", -1) + ".";
                h = FieldWebText(blocks, prefix+"name", item.S("name"), left, y, heroWidth, 25, ink, true, serif:literary);
                if (h > 0) y += h + 14;
                string[] fields = { "value", "note", "code" };
                var present = fields.Where(field => item.S(field).Length > 0).ToArray();
                if (present.Length > 0 && heroWidth >= 500)
                {
                    const double gap = 18;
                    double col = Math.Max(1, (heroWidth-gap*(present.Length-1))/present.Length), metadataHeight = 0;
                    for (int i = 0; i < present.Length; i++)
                    {
                        string field = present[i];
                        metadataHeight = Math.Max(metadataHeight, FieldWebText(blocks, prefix+field, item.S(field),
                            left+i*(col+gap), y, col, field == "value" ? 16 : 14, field == "value" ? accent : muted, field == "value"));
                    }
                    y += metadataHeight+10;
                }
                else foreach (string field in present)
                {
                    h = FieldWebText(blocks, prefix+field, item.S(field), left, y, heroWidth,
                        field == "value" ? 16 : 14, field == "value" ? accent : muted, field == "value");
                    y += h+6;
                }
            }
            if (photoVisible)
            {
                double ph = Math.Min(150, photoWidth*9/16);
                blocks.Add(new WebPaint { Kind = "photo", Photo = cover, X = right-photoWidth, Y = heroY, Width = photoWidth, Height = ph });
                y = Math.Max(y, heroY + ph);
            }
            y += 16;
            if (!detail)
            {
                FieldWebShape(blocks, left, y, contentWidth, 1, "#CCD6DA"); y += 12;
                string[] columns = page.Items("columns").Select(c => c.Value()).ToArray();
                bool showColumns = family == "ledger" && columns.Length > 0 &&
                    (contentWidth >= 500 || node == "c0" || node == "c1" || node == "c2");
                if (showColumns)
                {
                    double codeWidth = Math.Min(90, contentWidth*.18), valueWidth = Math.Min(150, contentWidth*.27);
                    double nameWidth = Math.Max(40, contentWidth-codeWidth-valueWidth-48);
                    double headerH = 0;
                    if (columns.Length > 1) headerH = Math.Max(headerH, FieldWebText(blocks, "c1", columns[1], left+16, y, nameWidth, 12, muted, true));
                    if (columns.Length > 2) headerH = Math.Max(headerH, FieldWebText(blocks, "c2", columns[2], right-codeWidth-valueWidth, y, Math.Max(1, valueWidth-12), 12, muted, true));
                    headerH = Math.Max(headerH, FieldWebText(blocks, "c0", columns[0], right-codeWidth, y, Math.Max(1, codeWidth-8), 12, muted, true));
                    y += Math.Max(24, headerH+8);
                }
                bool grid = family == "cinema" && contentWidth >= 700 && viewHeight >= 340;
                double gap = grid ? 14 : 0, cellWidth = grid ? (contentWidth-gap)/2 : contentWidth;
                for (int i = 0; i < items.Length; i += grid ? 2 : 1)
                {
                    double rowHeight = FieldWebEntryHeight(items[i], family, cellWidth);
                    if (grid && i+1 < items.Length) rowHeight = Math.Max(rowHeight, FieldWebEntryHeight(items[i+1], family, cellWidth));
                    FieldWebEntry(blocks, window, page, items[i], family, left, y, cellWidth, rowHeight, bg, ink, muted, accent);
                    if (grid && i+1 < items.Length)
                        FieldWebEntry(blocks, window, page, items[i+1], family, left+cellWidth+gap, y, cellWidth, rowHeight, bg, ink, muted, accent);
                    y += rowHeight + (family == "cinema" || family == "journal" ? 8 : 0);
                }
            }
            else if (items.Length > 0)
            {
                var item = items[0]; string prefix = "i" + item.I("index", -1) + ".";
                FieldWebShape(blocks, left, y, contentWidth, 1, "#CCD6DA"); y += 18;
                h = FieldWebText(blocks, prefix+"text", item.S("text"), left, y, Math.Min(contentWidth, 720), 15, ink);
                if (h > 0) y += h+18;
            }
            if (detail && links.Length > 0)
            {
                FieldWebShape(blocks, left, y, contentWidth, 1, "#CCD6DA"); y += 14;
                for (int linkNumber = 0; linkNumber < links.Length; linkNumber++)
                {
                    var link = links[linkNumber];
                    int index = link.I("index", -1); string label = link.S("label");
                    bool copy = link.B("copy");
                    double linkSize = copy ? 14 : 15;
                    double maxWidth = Math.Min(contentWidth, 700);
                    double linkWidth = copy ? Math.Min(maxWidth, Math.Max(100, MeasureSceneText(label, linkSize)+20)) : maxWidth;
                    double textWidth = Math.Max(1, linkWidth-20);
                    double linkHeight = Math.Max(copy ? 32 : 36,
                        Math.Ceiling(FieldWebFormatted(label, linkSize, accent, textWidth, !copy).Height)+16);
                    bool focused = active && window.S("focus") == "body" && linkFocus == index;
                    FieldWebShape(blocks, left, y, linkWidth, linkHeight, bg, 4, "link", index, focused);
                    FieldWebText(blocks, "l"+index, label, left+10, y+8, textWidth, linkSize, accent, !copy);
                    y += linkHeight+4;
                    if ((linkNumber == 0 || copy) && linkNumber+1 < links.Length)
                    {
                        y += 6;
                        FieldWebShape(blocks, left, y, Math.Min(contentWidth, 700), 1, "#DCE3E5");
                        y += 10;
                    }
                }
            }
            y += 20;
            string key = FieldWebKey(window);
            WebViewport viewport;
            if (!webViewports.TryGetValue(key, out viewport))
            {
                if (webViewports.Count >= 30) webViewports.Remove(webViewports.Keys.First());
                webViewports[key] = viewport = new WebViewport();
            }
            viewport.Maximum = Math.Max(0, y-viewHeight);
            bool revealText = match.Exists && (finding || textSelection && (!detail || linkFocus < 0));
            string stamp = revealText ? (finding ? "match/" : "selection/")+node+"/"+match.I("start")+"/"+match.I("length") :
                active && window.S("focus") == "body" ? "body/"+cursor+"/"+linkFocus : "";
            var scroll = web.D("scroll");
            string tabKey = FieldWebTabKey(window);
            int lastScrollId;
            bool scrolled = active && scroll.Exists &&
                (!webScrollIds.TryGetValue(tabKey, out lastScrollId) || scroll.I("id", -1) != lastScrollId);
            if (scrolled)
            {
                webScrollIds[tabKey] = scroll.I("id", -1);
                switch (scroll.S("action"))
                {
                    case "page-up": viewport.Offset -= viewHeight*.8; break;
                    case "page-down": viewport.Offset += viewHeight*.8; break;
                    case "up": viewport.Offset -= 48; break;
                    case "down": viewport.Offset += 48; break;
                    case "top": viewport.Offset = 0; break;
                    case "bottom": viewport.Offset = viewport.Maximum; break;
                }
            }
            if (active && !scrolled && stamp.Length > 0 && stamp != viewport.RevealStamp)
            {
                WebPaint target = revealText ? blocks.FirstOrDefault(b => b.Kind == "text" && b.Node == node) :
                    detail ? blocks.FirstOrDefault(b => b.Action == "link" && b.Index == linkFocus) :
                    blocks.FirstOrDefault(b => b.Action == "select" && b.Index == cursor);
                if (target != null)
                {
                    double revealTop = target.Y, revealBottom = target.Y+target.Height;
                    if (revealText)
                    {
                        int start = Math.Max(0, Math.Min(target.Text.Length, match.I("start")));
                        int length = Math.Max(0, Math.Min(target.Text.Length-start, match.I("length")));
                        if (length > 0)
                        {
                            var geometry = FieldWebFormatted(target.Text, target.Size, target.Ink, target.Width, target.Bold, target.Serif)
                                .BuildHighlightGeometry(new Point(target.X, target.Y), start, length);
                            if (geometry != null && !geometry.Bounds.IsEmpty) { revealTop = geometry.Bounds.Top; revealBottom = geometry.Bounds.Bottom; }
                        }
                    }
                    if (revealTop < viewport.Offset+8) viewport.Offset = Math.Max(0, revealTop-8);
                    else if (revealBottom > viewport.Offset+viewHeight-8) viewport.Offset = revealBottom-viewHeight+8;
                }
            }
            if (active) viewport.RevealStamp = stamp;
            viewport.Offset = Clamp(viewport.Offset, 0, viewport.Maximum);
            if (active)
            {
                webBounds = NotebookToSurface(new Rect(0, viewTop, width, viewHeight));
                webActiveKey = key; webWheelPage = viewHeight;
            }
            var clip = new Rect(0, viewTop, width, viewHeight);
            bool matchVisible = false, selectionVisible = false, focusVisible = false;
            context.PushClip(new RectangleGeometry(clip));
            try
            {
                foreach (var block in blocks)
                {
                    double by = viewTop+block.Y-viewport.Offset;
                    if (by+block.Height < viewTop || by > bottom) continue;
                    var bounds = new Rect(block.X, by, block.Width, block.Height);
                    if (block.Focus && clip.Contains(bounds)) focusVisible = true;
                    if (block.Kind == "shape")
                    {
                        if (!String.IsNullOrEmpty(block.Fill)) Rounded(bounds.X, bounds.Y, bounds.Width, bounds.Height, block.Fill, block.Radius);
                        if (block.Focus) context.DrawRoundedRectangle(null, new Pen(SceneInk("#175DB0"), 2),
                            new Rect(bounds.X+1, bounds.Y+1, Math.Max(1, bounds.Width-2), Math.Max(1, bounds.Height-2)), block.Radius, block.Radius);
                    }
                    else if (block.Kind == "photo")
                    {
                        var bitmap = FieldWebPhoto(block.Photo);
                        if (bitmap != null)
                        {
                            var brush = new ImageBrush(bitmap) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
                            context.DrawRectangle(brush, null, bounds);
                        }
                    }
                    else
                    {
                        var text = FieldWebFormatted(block.Text, block.Size, block.Ink, block.Width, block.Bold, block.Serif);
                        if (block.Action == "open" || (block.Node != null && block.Node.StartsWith("l", StringComparison.Ordinal)))
                            text.SetTextDecorations(TextDecorations.Underline);
                        if (match.Exists && block.Node == node)
                        {
                            int start = Math.Max(0, Math.Min(block.Text.Length, match.I("start")));
                            int length = Math.Max(0, Math.Min(block.Text.Length-start, match.I("length")));
                            if (length > 0)
                            {
                                var selection = text.BuildHighlightGeometry(new Point(bounds.X, bounds.Y), start, length);
                                if (selection != null)
                                {
                                    context.DrawGeometry(SceneInk(finding ? "#FFD66B" : "#BBD7EF"), null, selection);
                                    bool visible = !selection.Bounds.IsEmpty && clip.Contains(selection.Bounds);
                                    if (finding) matchVisible = visible; else selectionVisible = visible;
                                }
                            }
                        }
                        context.DrawText(text, new Point(bounds.X, bounds.Y));
                    }
                    if (active && FieldPageCommand != null && !String.IsNullOrEmpty(block.Action))
                    {
                        Rect interactiveBounds = bounds;
                        if (block.Kind == "text" && block.Action == "open")
                        {
                            var label = FieldWebFormatted(block.Text, block.Size, block.Ink, block.Width, block.Bold, block.Serif);
                            interactiveBounds.Width = Math.Min(block.Width, Math.Max(1, label.WidthIncludingTrailingWhitespace+2));
                        }
                        Rect hit = Rect.Intersect(interactiveBounds, clip);
                        if (!hit.IsEmpty) AddNotebookHit(hit, FieldPagePrefix+block.Action,
                            block.Text ?? (block.Action == "select" ? "Выбрать запись" : "Открыть ссылку"), block.Index);
                    }
                }
                if (viewport.Maximum > .01)
                {
                    double track = Math.Max(1, viewHeight-12), thumb = Math.Max(20, track*viewHeight/(viewHeight+viewport.Maximum));
                    Rounded(width-6, viewTop+6+(track-thumb)*viewport.Offset/viewport.Maximum, 3, thumb, "#9AAEB8", 1.5);
                }
            }
            finally { context.Pop(); }
            if (active)
                System.Windows.Automation.AutomationProperties.SetItemStatus(this,
                    "web-match-visible=" + matchVisible + ";web-selection-visible=" + selectionVisible +
                    ";web-focus-visible=" + focusVisible +
                    ";web-family=" + family + ";web-detail=" + detail +
                    ";web-scroll=" + ((int)Math.Round(viewport.Offset)).ToString(CultureInfo.InvariantCulture) +
                    ";web-scroll-max=" + ((int)Math.Round(viewport.Maximum)).ToString(CultureInfo.InvariantCulture));
        }
    }
}
