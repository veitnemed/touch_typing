using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LabSceneView
    {
        private const string ChromeHistoryPrefix = "browser-history:";
        private const string ChromeStrap = "#3D3D3D", ChromeTray = "#272727", ChromePill = "#32332F";
        private const string ChromeText = "#E2E2E2", ChromeIcon = "#C4C7C5", ChromeFocus = "#A7C6FA";
        private const string ChromeHistoryBg = "#252629", ChromeHistoryCard = "#2D2E31", ChromeHistoryMuted = "#BDC1C6";
        private const string ChromeSelection = "#415C84";

        private const string ChromeSurfacePrefix = "browser-surface:";
        internal event Action<string,string,int> ChromeSurfaceCommand;
        internal event Action<string, string> BrowserHistoryCommand;

        private bool OnChromeSurfaceHotspot(NotebookHit hit)
        {
            if (ChromeSurfaceCommand == null || !hit.Action.StartsWith(ChromeSurfacePrefix,StringComparison.Ordinal)) return false;
            ChromeSurfaceCommand(hit.Action.Substring(ChromeSurfacePrefix.Length),hit.Path,hit.Cell);
            return true;
        }

        private void AddChromeSurfaceHit(Data window, Rect target, string action, string label, int slot = -1)
        {
            if (ChromeSurfaceCommand != null && window.B("active") && window.S("id").Length != 0 && window.S("focus") != "tab-search")
                AddNotebookHit(target,ChromeSurfacePrefix+action,label,slot,path:window.S("id"));
        }

        private bool OnBrowserHistoryHotspot(NotebookHit hit)
        {
            if (BrowserHistoryCommand == null || !hit.Action.StartsWith(ChromeHistoryPrefix, StringComparison.Ordinal))
                return false;
            BrowserHistoryCommand(hit.Action.Substring(ChromeHistoryPrefix.Length), hit.Path);
            return true;
        }

        private void DrawChromeMark(string kind, double x, double y, double size, string tint, string background = ChromeStrap)
        {
            double scale = size/16;
            var fill = SceneInk(tint);
            var pen = new Pen(fill, 1.5*scale) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            Func<double,double,Point> position = (px, py) => new Point(x+px*scale, y+py*scale);
            Action<double,double,double,Brush> disk = (px,py,r,brush) => context.DrawEllipse(brush,null,position(px,py),r*scale,r*scale);
            Action<double,double,double> ring = (px,py,r) => {
                disk(px,py,r,fill); disk(px,py,r-1.5,SceneFill(background));
            };
            double[][] contours = new double[0][];
            switch (kind)
            {
                case "back": contours = new[] { new double[] {8,3,3,8,8,13}, new double[] {3,8,13,8} }; break;
                case "forward": contours = new[] { new double[] {8,3,13,8,8,13}, new double[] {13,8,3,8} }; break;
                case "down": contours = new[] { new double[] {4,6,8,10,12,6} }; break;
                case "home": contours = new[] { new double[] {2,8,8,3,14,8}, new double[] {4,7,4,14,12,14,12,7},
                    new double[] {7,14,7,10,9,10,9,14} }; break;
                case "min": contours = new[] { new double[] {3,12,13,12} }; break;
                case "max": contours = new[] { new double[] {3,3,13,3,13,13,3,13,3,3} }; break;
                case "restore": contours = new[] { new double[] {7,2,14,2,14,9,11,9}, new double[] {3,6,11,6,11,14,3,14,3,6} }; break;
                case "close": contours = new[] { new double[] {4,4,12,12}, new double[] {12,4,4,12} }; break;
                case "plus": contours = new[] { new double[] {3,8,13,8}, new double[] {8,3,8,13} }; break;
                case "download": contours = new[] { new double[] {8,2,8,10}, new double[] {4,7,8,11,12,7}, new double[] {3,13,13,13} }; break;
                case "search": ring(6.5,6.5,5); contours = new[] { new double[] {10.5,10.5,14,14} }; break;
                case "refresh":
                    ring(8,8,6.3); Rectangle(x+10.6*scale,y+scale,5.4*scale,4.7*scale,background);
                    contours = new[] { new double[] {11,2,14,5,10,5} }; break;
                case "history":
                    ring(8,8,6.3); Rectangle(x,y+scale,5*scale,6*scale,background);
                    contours = new[] { new double[] {8,4.5,8,8,11,9.5}, new double[] {1,3,1,7,5,7} }; break;
                case "globe":
                    ring(8,8,6.3);
                    contours = new[] { new double[] {2.5,8,13.5,8}, new double[] {8,2,6,6,6,10,8,14}, new double[] {8,2,10,6,10,10,8,14} }; break;
                case "chrome":
                    ring(8,8,6.3); ring(8,8,3.7);
                    contours = new[] { new double[] {4.5,4.5,10,4.5}, new double[] {10.5,7.5,8.4,12}, new double[] {6.5,10.1,3.5,5.6} }; break;
                case "sliders":
                    contours = new[] { new double[] {2,5,14,5}, new double[] {2,11,14,11} }; break;
                case "folder": contours = new[] { new double[] {2,5,2,13,14,13,14,5,8,5,6,3,2,3,2,5} }; break;
                case "star": contours = new[] { new double[] {8,1.5,10,6,15,6,11,9,12.5,14,8,11.3,3.5,14,5,9,1,6,6,6,8,1.5} }; break;
                case "more":
                    foreach (double cy in new[] {3.8,8,12.2}) disk(8,cy,1.15,fill);
                    break;
                case "apps":
                    foreach (int ox in new[] {2,9})
                        foreach (int oy in new[] {2,9})
                        {
                            Rounded(x+ox*scale,y+oy*scale,5*scale,5*scale,tint,scale);
                            Rounded(x+(ox+1.3)*scale,y+(oy+1.3)*scale,2.4*scale,2.4*scale,background,.35*scale);
                        }
                    break;
            }
            foreach (var path in contours)
                for (int index = 2; index < path.Length; index += 2)
                    context.DrawLine(pen,position(path[index-2],path[index-1]),position(path[index],path[index+1]));
            if (kind == "sliders")
            {
                disk(6,5,2.3,fill); disk(6,5,1,SceneFill(background));
                disk(11,11,2.3,fill); disk(11,11,1,SceneFill(background));
            }
        }

        private void DrawChromeSiteMark(string url, double x, double y, double size, string tint, string background)
        {
            string kind = url == "chrome://history" ? "history" : url == "chrome://bookmarks" ? "star" :
                url == "chrome://downloads" ? "download" : "globe";
            DrawChromeMark(kind,x,y,size,tint,background);
        }

        private double ChromeDensity(double width)
        {
            double device = Math.Max(1,VisualTreeHelper.GetDpi(this).DpiScaleX);
            double reference = 1+.25*Math.Max(0,Math.Min(1,(width-1100)/740));
            return Math.Min(reference,Math.Max(1,1.25/device));
        }

        private double DrawChromeTop(Data window, double w, Data[] tabs)
        {
            double unit = w < 710 ? .81 : ChromeDensity(w), tabsHeight = 40*unit, navHeight = 42*unit, booksHeight = 38*unit;
            Rectangle(0,0,w,tabsHeight,ChromeTray);
            if (w >= 240)
            {
                Rounded(6*unit,7*unit,28*unit,28*unit,"#646464",10*unit);
                DrawChromeMark("down",12*unit,13*unit,16*unit,ChromeText,"#646464");
                if (window.B("active") && BrowserTabCommand != null)
                    AddNotebookHit(new Rect(6*unit,7*unit,28*unit,28*unit),
                        ChromeTabsPrefix+"open","Поиск открытых вкладок · Ctrl+Shift+A");
            }
            double left = w >= 240 ? 40*unit : 4, controls = 100*unit;
            double available = Math.Max(42,w-left-controls-25*unit);
            int count = Math.Min(tabs.Length,Math.Max(1,(int)(available/(52*unit))));
            int active = Math.Max(0,Math.Min(tabs.Length-1,window.I("activeTab")));
            int start = Math.Min(Math.Max(0,active-count+1),Math.Max(0,tabs.Length-count));
            double tabWidth = Math.Min(235*unit,available/Math.Max(1,count));
            for (int index = start; index < start+count; index++)
            {
                bool selected = index == active;
                double position = left+(index-start)*tabWidth;
                string tone = selected ? ChromeStrap : "#282828";
                AddChromeSurfaceHit(window,new Rect(position+2*unit,6*unit,Math.Max(1,tabWidth-27*unit),tabsHeight-6*unit),
                    "tab","Открыть вкладку: "+tabs[index].S("title","Новая вкладка"),index);
                if (selected)
                {
                    Rounded(position,6*unit,tabWidth,tabsHeight-6*unit,tone,11*unit);
                    Rectangle(position,tabsHeight-10*unit,tabWidth,10*unit,tone);
                }
                else
                {
                    Rounded(position,7*unit,tabWidth-1,tabsHeight-9*unit,tone,7*unit);
                    if (index+1 != active) Rectangle(position+tabWidth-2,12*unit,1,15*unit,"#202020");
                }
                if (tabWidth >= 68*unit)
                {
                    DrawChromeSiteMark(tabs[index].S("url"),position+9*unit,13*unit,16*unit,"#B7BABC",tone);
                    Text(tabs[index].S("title","Новая вкладка"),position+31*unit,12*unit,14*unit,
                        selected ? "#F2F2F2" : "#BCBCBC",tabWidth-55*unit);
                }
                else DrawChromeSiteMark(tabs[index].S("url"),position+6*unit,13*unit,15*unit,"#B7BABC",tone);
                if (tabs.Length > 1)
                {
                    AddChromeSurfaceHit(window,new Rect(position+tabWidth-24*unit,6*unit,23*unit,tabsHeight-7*unit),
                        "close-tab","Закрыть вкладку: "+tabs[index].S("title","Новая вкладка"),index);
                    DrawChromeMark("close",position+tabWidth-19*unit,14*unit,12*unit,selected ? "#E7E7E7" : "#BCBCBE",tone);
                }
            }
            double plus = left+tabWidth*count+4*unit;
            if (plus+28*unit <= w-controls+8*unit)
            {
                Rounded(plus,7*unit,28*unit,28*unit,"#646464",14*unit);
                AddChromeSurfaceHit(window,new Rect(plus,7*unit,28*unit,28*unit),"new-tab","Новая вкладка · Ctrl+T");
                DrawChromeMark("plus",plus+6*unit,13*unit,16*unit,ChromeText,"#646464");
            }
            bool win10 = scene.S("desktopStyle") == "win10";
            string[] controlsIcons = { "min",win10 && window.S("state") == "maximized" ? "restore" : "max","close" };
            for (int index = 0; index < controlsIcons.Length; index++)
            {
                double cx = w-(90-32*index)*unit;
                if (win10) WindowsCaptionMark(controlsIcons[index],cx,13*unit,16*unit,ChromeText);
                else DrawChromeMark(controlsIcons[index],cx,13*unit,16*unit,ChromeText,ChromeTray);
                if (win10) AddWindowsCaptionHit(window, index, new Rect(cx-8*unit, 0, 32*unit, tabsHeight));
            }

            double nav = tabsHeight;
            Rectangle(0,nav,w,navHeight,ChromeStrap);
            string[] navIcons = w >= 460 ? new[] {"back","forward","refresh","home"} : w >= 300 ? new[] {"back","forward","refresh"} : new[] {"back","refresh"};
            for (int index = 0; index < navIcons.Length; index++)
            {
                string action = navIcons[index];
                bool enabled = action == "back" ? window.B("canGoBack") : action != "forward" || window.B("canGoForward");
                DrawChromeMark(navIcons[index],(16+index*35)*unit,nav+13*unit,16*unit,enabled?ChromeIcon:"#757773");
                if (enabled)
                    AddChromeSurfaceHit(window,new Rect((7+index*35)*unit,nav+4*unit,33*unit,34*unit),action,
                        action == "back" ? "Назад · Alt+←" : action == "forward" ? "Вперёд · Alt+→" : action=="home" ? "Учебная начальная страница" : "Обновить · Ctrl+R");
            }
            bool roomy = w >= 840, editing = window.S("focus") == "url" && window.B("active",true);
            double x = (19+35*navIcons.Length)*unit, right = (roomy ? 145 : 52)*unit;
            double addressWidth = Math.Max(26,w-right-x);
            double marginL = (addressWidth>=90*unit?35:2)*unit, marginR = (addressWidth>=90*unit?32:2)*unit;
            AddChromeSurfaceHit(window,new Rect(x+marginL,nav+5*unit,Math.Max(0,addressWidth-marginL-marginR),35*unit),"address","Адрес страницы · Ctrl+L");
            string dark = editing ? "#292B28" : ChromePill, url = window.S("url");
            if (editing) Rounded(x,nav+5*unit,addressWidth,35*unit,ChromeFocus,18*unit);
            Rounded(x+(editing ? 1.5*unit : 0),nav+(editing ? 6.5 : 5)*unit,addressWidth-(editing ? 3*unit : 0),
                (editing ? 32 : 35)*unit,dark,17*unit);
            bool internalPage = !editing && url.StartsWith("chrome://",StringComparison.Ordinal) && addressWidth >= 230*unit;
            if (internalPage)
            {
                Rounded(x+4*unit,nav+10*unit,86*unit,25*unit,"#20211F",13*unit);
                DrawChromeMark("chrome",x+9*unit,nav+13*unit,18*unit,"#F5F5F5","#20211F");
                Text("Chrome",x+29*unit,nav+11*unit,14*unit,"#F5F5F5",58*unit);
            }
            else if (addressWidth >= 90*unit)
            {
                Rounded(x+5*unit,nav+10*unit,25*unit,25*unit,"#20211F",13*unit);
                DrawChromeMark("sliders",x+10*unit,nav+14*unit,15*unit,"#DEDEDC","#20211F");
            }
            double indent = (internalPage ? 99 : addressWidth>=90*unit ? 38 : 7)*unit;
            double inputWidth = Math.Max(1,addressWidth-indent-(addressWidth>=90*unit ? 32 : 6)*unit);
            if (editing)
                Field(window.S("input"),window,x+indent,nav+13*unit,inputWidth,14*unit,"#F3F3F3",0,true,
                    scrollKey: "address:"+window.S("id"),face: regular,selectionFill: ChromeSelection);
            else Text(url.StartsWith("https://",StringComparison.Ordinal) ? url.Substring(8) : url,
                x+indent,nav+12*unit,14*unit,"#F3F3F3",inputWidth);
            var saved = window.Items("savedBookmarks").Select(item => item.Value()).ToArray();
            if (addressWidth >= 90*unit)
            {
                AddChromeSurfaceHit(window,new Rect(x+addressWidth-31*unit,nav+5*unit,29*unit,34*unit),"bookmark","Сохранить в закладки · Ctrl+D");
                if (window.D("fieldPage").Exists ? window.D("fieldPage").B("bookmarked") : saved.Contains(url)) Text("★",x+addressWidth-24*unit,nav+9*unit,17*unit,ChromeFocus,19*unit);
                else DrawChromeMark("star",x+addressWidth-24*unit,nav+14*unit,16*unit,ChromeIcon,dark);
            }
            AddChromeSurfaceHit(window,new Rect(w-(roomy?136:47)*unit,nav+4*unit,26*unit,34*unit),"downloads","Загрузки · Ctrl+J");
            DrawChromeMark("download",w-(roomy?131:42)*unit,nav+12*unit,18*unit,ChromeIcon);
            if (roomy)
            {
                Rounded(w-104*unit,nav+5*unit,70*unit,34*unit,ChromePill,17*unit);
                Text("Учебный",w-96*unit,nav+13*unit,12*unit,ChromeText,58*unit);
            }
            AddChromeSurfaceHit(window,new Rect(w-30*unit,nav+4*unit,26*unit,34*unit),"menu","Меню браузера · Alt+F");
            DrawChromeMark("more",w-24*unit,nav+12*unit,16*unit,ChromeIcon);

            double top = nav+navHeight;
            if (window.B("bookmarks"))
            {
                Rectangle(0,top,w,booksHeight,ChromeStrap);
                double px = 12*unit;
                var entries = window.Items("entries").ToArray();
                for (int i = 0; i < saved.Length; i++)
                {
                    if (px >= w-152*unit) break;
                    string bookmark = saved[i];
                    string caption = BrowserBookmarkTitle(bookmark,tabs,entries);
                    double bw = Math.Min(212*unit,Math.Min(MeasureSceneText(caption,13*unit)+28*unit,w-148*unit-px));
                    DrawChromeSiteMark(bookmark,px,top+11*unit,15*unit,ChromeIcon,ChromeStrap);
                    Text(caption,px+21*unit,top+10*unit,13*unit,"#EEEEEE",Math.Max(1,bw-21*unit));
                    AddChromeSurfaceHit(window,new Rect(px-3*unit,top+3*unit,bw+6*unit,booksHeight-6*unit),
                        "saved-bookmark","Открыть закладку: " + caption,i);
                    px += bw+8*unit;
                }
                if (w>=345)
                {
                    Rectangle(w-151*unit,top+10*unit,1,16*unit,"#686868");
                    DrawChromeMark("folder",w-135*unit,top+10*unit,17*unit,ChromeIcon);
                    Text("Все закладки",w-112*unit,top+9*unit,13*unit,"#EEEEEE",108*unit);
                    AddChromeSurfaceHit(window,new Rect(w-146*unit,top+3*unit,143*unit,booksHeight-6*unit),
                        "bookmark-manager","Все закладки · Ctrl+Shift+O");
                }
                top += booksHeight;
            }
            Rectangle(0,top-1,w,1,"#222326");
            return top;
        }

        private void DrawChromeMenu(Data window, double width, double height, double top)
        {
            Data menu = window.D("chromeMenu");
            if (!menu.Exists || !window.B("active")) return;
            var rows = menu.Items("rows").ToArray();
            if (rows.Length == 0) return;
            AddChromeSurfaceHit(window,new Rect(0,0,width,height),"menu","Закрыть меню браузера");
            double panel = Math.Min(334,width-12), left = width-panel-6;
            top = Math.Max(5,Math.Min(top,height-170));
            const double header = 35, controls = 30;
            double span = height-top-6;
            double pitch = Math.Max(24,Math.Min(28,Math.Floor((span-header-10)/rows.Length)));
            bool paged = rows.Length*pitch+header+10 > span;
            int visible = Math.Min(rows.Length,Math.Max(1,(int)((span-header-10-(paged ? controls : 0))/pitch)));
            int selected = menu.I("selected"), start = Math.Min(Math.Max(0,selected-visible+1),rows.Length-visible);
            double paneHeight = header+visible*pitch+10+(paged ? controls : 0);
            Rounded(left,top,panel,paneHeight,"#515357",9);
            Rounded(left+1,top+1,panel-2,paneHeight-2,"#303134",8);
            Text("Команды браузера",left+13,top+9,14,"#F2F2F2",panel-105);
            Text(window.I("zoom",100).ToString()+"%",left+panel-64,top+10,12,ChromeIcon,55);
            Rectangle(left+9,top+header-3,panel-18,1,"#515357");
            for (int i = start; i < start+visible; i++)
            {
                bool showKeys = !scene.B("examMode");
                double rowY = top+header+(i-start)*pitch, keyWidth = showKeys ? Math.Min(109,panel*.39) : 0;
                bool enabled = rows[i].B("enabled");
                string color = enabled ? "#F2F2F2" : "#757773", title = rows[i].S("title");
                if (i == selected) Rounded(left+6,rowY,panel-12,pitch-2,"#384962",5);
                Text(title,left+14,rowY+5,13,color,panel-keyWidth-21);
                if (showKeys) Text(rows[i].S("keys"),left+panel-keyWidth,rowY+6,11,enabled ? ChromeIcon : color,keyWidth-7);
                AddChromeSurfaceHit(window,new Rect(left+5,rowY,panel-10,pitch-1),"menu-option",enabled ? title : null,i);
            }
            if (paged)
            {
                double rowY = top+header+visible*pitch;
                for (int i = 0; i < 2; i++)
                {
                    double x = left+panel/2+(i-1)*44;
                    Rounded(x+3,rowY+3,38,controls-7,"#384962",5);
                    Text(i == 0 ? "↑" : "↓",x+17,rowY+3,15,"#F2F2F2");
                    AddChromeSurfaceHit(window,new Rect(x+3,rowY+3,38,controls-7), i == 0 ? "menu-prev" : "menu-next",
                        i == 0 ? "Предыдущий пункт" : "Следующий пункт");
                }
            }
        }

        private void DrawChromeHistory(Data window,double width,double top,double bottom,Data[] entries)
        {
            double density = ChromeDensity(width);
            context.PushTransform(new TranslateTransform(0,top));
            context.PushTransform(new ScaleTransform(density,density));
            try
            {
                DrawChromeHistoryContent(window,width/density,0,(bottom-top)/density,entries,
                    (rect, action, title, path) => AddNotebookHit(new Rect(rect.X*density,top+rect.Y*density,
                        rect.Width*density,rect.Height*density),ChromeHistoryPrefix+action,title,path: path));
            }
            finally { context.Pop(); context.Pop(); }
        }

        private void DrawChromeHistoryContent(Data window,double width,double top,double bottom,Data[] entries,
            Action<Rect,string,string,string> hit)
        {
            if (window.D("historyFocus").Exists)
            {
                DrawChromeHistoryControls(window, width, top, bottom, entries, hit);
                return;
            }
            Rectangle(0,top,width,bottom-top,ChromeHistoryBg);
            bool roomy = width>=725 && bottom-top>=140;
            double rail = roomy ? Math.Min(254,width*.24) : 0;
            if (roomy)
            {
                DrawChromeMark("chrome",18,top+13,27,"#FFFFFF",ChromeHistoryBg);
                Text("История",65,top+12,22,ChromeText,rail-70);
                Rounded(0,top+64,rail,40,"#89B3F8",22);
                Rectangle(0,top+64,rail/2,40,"#89B3F8");
                DrawChromeMark("history",24,top+74,18,"#161C22","#89B3F8");
                Text("История Chrome",64,top+74,14,"#17212A",rail-72);
                Text("Посещения в тренажёре",64,top+118,12,ChromeHistoryMuted,rail-72);
            }
            else
            {
                DrawChromeMark("chrome",16,top+6,20,"#FFFFFF",ChromeHistoryBg);
                Text("История",43,top+6,16,ChromeText,width-60);
            }
            double left = rail+Math.Max(14,(width-rail-960)/2);
            double pane = Math.Min(960,width-left-14);
            if (pane <= 85) return;
            bool shallow = bottom-top<290;
            double sy = top+(roomy?8:31), sh=shallow?35:42, sw=Math.Min(698,pane-2);
            string query = window.S("historySearch");
            int selected = window.I("item",-1);
            bool focused = window.B("active",true) && window.S("focus") == "history" && selected<0;
            bool interactive = window.B("active",true) && BrowserHistoryCommand != null && window.D("historySearch").Exists;
            double stroke = focused?1.6:1;
            Rounded(left+3,sy,sw,sh,focused?ChromeFocus:"#515357",sh/2);
            Rounded(left+3+stroke,sy+stroke,sw-2*stroke,sh-2*stroke,"#292929",sh/2-stroke);
            DrawChromeMark("search",left+17,sy+(sh-16)/2,16,ChromeHistoryMuted,"#292929");
            double searchY = sy+(sh-17)/2;
            if (query.Length == 0) Text("Поиск в истории",left+40,searchY,13,ChromeHistoryMuted,sw-48);
            if (query.Length > 0 || focused)
                Field(query,window,left+40,searchY,sw-48,13,ChromeText,0,focused,scrollKey:"history-search:"+window.S("id"),
                    face:regular,selectionFill:ChromeSelection);
            if (interactive)
                hit(new Rect(left+3,sy,sw,sh),"search","Поиск в истории · Ctrl+F","");
            double sectionY = sy+sh+(shallow?4:10);
            Text("Недавние",left+19,sectionY+8,14,ChromeFocus,pane-36);
            double lineY = sectionY+(shallow?26:42);
            Rectangle(left+4,lineY,pane-4,1,"#3C3D41");
            Rounded(left+19,lineY-2,72,3,ChromeFocus,1.5);
            double panelY = lineY+(shallow?9:24);
            if (bottom-panelY < 28) return;
            int header = shallow?32:58, pitch = shallow?31:44;
            int visible = Math.Min(entries.Length,Math.Max(0,(int)Math.Floor((bottom-panelY-header-8)/pitch)));
            int first = visible>0 ? Math.Max(0,Math.Min(entries.Length-visible,selected-visible+1)) : 0;
            double panelHeight = Math.Min(bottom-panelY-3,header+visible*pitch+9);
            Rounded(left-1,panelY-1,pane+2,panelHeight+2,"#212225",10);
            Rounded(left,panelY,pane,panelHeight,ChromeHistoryCard,10);
            string heading = entries.Length == 0 ? (query.Length==0 ? "История пока пуста" : "Ничего не найдено") :
                query.Length == 0 ? "Посещения в этом занятии" : "Найдено: "+entries.Length;
            Text(heading,left+24,panelY+(shallow?8:25),16,ChromeText,pane-48);
            for (int index = first; index < first+visible; index++)
            {
                bool chosen = index == selected;
                double rowY = panelY+header+(index-first)*pitch;
                string path=entries[index].S("path"), title=entries[index].S("title");
                string rowBg = chosen?"#384962":ChromeHistoryCard;
                if (chosen)
                {
                    Rounded(left+8,rowY+2,pane-16,pitch-4,rowBg,6);
                    Rounded(left+8,rowY+6,2,pitch-12,ChromeFocus,1);
                }
                double ty = rowY+(pitch-16)/2;
                DrawChromeSiteMark(path,left+22,ty,16,chosen?ChromeFocus:ChromeHistoryMuted,rowBg);
                double titleWidth = Math.Min(MeasureSceneText(title,13)+6,Math.Min(pane*(pane>=330?.66:.74),pane-72));
                Text(title,left+48,ty,13,ChromeText,titleWidth);
                string host = BrowserHost(path);
                if (host.Length > 0 && pane-titleWidth>=168)
                    Text(host,left+58+titleWidth,ty+1,12,ChromeHistoryMuted,pane-84-titleWidth);
                if (chosen && pane>=260 && !scene.B("examMode")) Text("Enter",left+pane-57,ty+1,11,ChromeFocus,44);
                if (interactive && path.Length > 0)
                    hit(new Rect(left+8,rowY+2,pane-16,pitch-4),"entry","Выбрать: "+title+" · Enter — открыть",path);
            }
            if (visible>0 && entries.Length>visible)
            {
                double track = Math.Max(6,panelHeight-header-10);
                double thumb = Math.Max(19,track*visible/entries.Length);
                double read = (track-thumb)*first/(entries.Length-visible);
                Rounded(left+pane-5,panelY+header,3,track,"#3B3C40",1.5);
                Rounded(left+pane-5,panelY+header+read,3,thumb,"#9AA0A6",1.5);
            }
        }

        private static string ChromeHistoryCount(int count)
        {
            int lastTwo = count % 100, last = count % 10;
            string noun = lastTwo >= 11 && lastTwo <= 14 ? "записей" :
                last == 1 ? "запись" : last >= 2 && last <= 4 ? "записи" : "записей";
            return "Найдено: " + count + " " + noun;
        }

        private void ChromeHistoryFocus(Rect box, bool active, double radius)
        {
            if (!active || box.Width <= 2 || box.Height <= 2) return;
            context.DrawRoundedRectangle(null, new Pen(SceneInk(ChromeFocus), 2), box, radius, radius);
        }

        private void DrawChromeHistoryControls(Data window, double width, double top, double bottom, Data[] entries,
            Action<Rect,string,string,string> hit)
        {
            Rectangle(0, top, width, bottom-top, ChromeHistoryBg);
            bool active = window.B("active", true), interactive = active && BrowserHistoryCommand != null;
            string focus = active ? window.S("historyFocus") : "";
            string query = window.S("historySearch");
            int selected = window.I("item", -1);
            var checkedPaths = new HashSet<string>(window.Items("historyChecked").Select(item => item.Value()));
            bool roomy = width >= 600;
            double rail = roomy ? Math.Min(254, Math.Max(150, width * .23)) : 0;
            double left = rail + Math.Max(14, (width - rail - 960) / 2);
            double pane = Math.Min(960, width - left - 14);
            if (pane < 100 || bottom - top < 90) return;
            double searchY = top + (roomy ? 8 : 32), searchH = 38, searchW = Math.Min(698, pane - 2);
            if (roomy)
            {
                DrawChromeMark("chrome", 18, top+13, 25, "#FFFFFF", ChromeHistoryBg);
                Text("История", 58, top+12, 21, ChromeText, rail-63);
                Rounded(0, top+64, rail, 40, "#89B3F8", 22);
                Rectangle(0, top+64, rail/2, 40, "#89B3F8");
                DrawChromeMark("history", 22, top+75, 17, "#161C22", "#89B3F8");
                Text("История Chrome", 51, top+75, 13, "#17212A", rail-58);
                if (focus == "side")
                    context.DrawRoundedRectangle(null, new Pen(SceneInk("#17212A"), 2), new Rect(3, top+65, rail-7, 37), 18, 18);
                if (interactive) hit(new Rect(0, top+64, rail, 40), "side", "История Chrome", "");
            }
            else
            {
                Text("История Chrome", 16, top+6, 16, ChromeText, width-32);
                ChromeHistoryFocus(new Rect(8, top+2, Math.Min(170, width-16), 27), focus == "side", 5);
                if (interactive) hit(new Rect(8, top+2, Math.Min(170, width-16), 27), "side", "История Chrome", "");
            }
            Rounded(left+3, searchY, searchW, searchH, "#303134", searchH/2);
            ChromeHistoryFocus(new Rect(left+4, searchY+1, searchW-2, searchH-2), focus == "search", searchH/2);
            DrawChromeMark("search", left+17, searchY+11, 16, ChromeHistoryMuted, "#303134");
            double textY = searchY + 10, textWidth = Math.Max(10, searchW - (query.Length > 0 ? 80 : 48));
            if (query.Length == 0) Text("Поиск в истории", left+40, textY, 13, ChromeHistoryMuted, textWidth);
            if (query.Length > 0 || focus == "search")
                Field(query, window, left+40, textY, textWidth, 13, ChromeText, 0, focus == "search",
                    scrollKey:"history-search:"+window.S("id"), face:regular, selectionFill:ChromeSelection);
            if (interactive) hit(new Rect(left+3, searchY, searchW, searchH), "search", "Поиск в истории", "");
            if (query.Length > 0)
            {
                double cx = left+searchW-26;
                DrawChromeMark("close", cx+7, searchY+11, 16, ChromeHistoryMuted, "#303134");
                ChromeHistoryFocus(new Rect(cx+2, searchY+4, 30, 30), focus == "clear", 15);
                if (interactive) hit(new Rect(cx, searchY+3, 34, 32), "clear", "Очистить поиск", "");
            }
            double sectionY = searchY + searchH + 10;
            string dateLabel = "По дате";
            Text(dateLabel, left+18, sectionY+7, 14, ChromeFocus, 80);
            ChromeHistoryFocus(new Rect(left+9, sectionY+2, 91, 29), focus == "date", 4);
            if (interactive) hit(new Rect(left+9, sectionY+2, 91, 29), "date", dateLabel, "");
            double lineY = sectionY + 35;
            Rectangle(left+4, lineY, pane-4, 1, "#3C3D41");
            Rounded(left+9, lineY-2, 91, 3, ChromeFocus, 1.5);
            double panelY = lineY+16;
            if (bottom-panelY < 48) return;
            const int header = 52, pitch = 44;
            int visible = Math.Min(entries.Length, Math.Max(0, (int)Math.Floor((bottom-panelY-header-7)/pitch)));
            int first = visible > 0 && selected >= 0 ? Math.Max(0, Math.Min(entries.Length-visible, selected-visible+1)) : 0;
            double panelHeight = Math.Min(bottom-panelY-3, header+visible*pitch+8);
            Rounded(left-1, panelY-1, pane+2, panelHeight+2, "#212225", 10);
            Rounded(left, panelY, pane, panelHeight, ChromeHistoryCard, 10);
            string heading = entries.Length == 0 ? (query.Length == 0 ? "История пока пуста" : "Ничего не найдено") :
                query.Length == 0 ? "Посещения в этом занятии" : ChromeHistoryCount(entries.Length);
            Text(heading, left+24, panelY+19, 15, ChromeText, pane-48);
            for (int index = first; index < first+visible; index++)
            {
                double row = panelY+header+(index-first)*pitch;
                string path = entries[index].S("path"), title = entries[index].S("title");
                bool chosen = selected == index, marked = checkedPaths.Contains(path);
                double checkX = left+22, linkX = left+58, menuX = left+pane-39;
                Rounded(checkX, row+14, 16, 16, marked ? ChromeFocus : ChromeHistoryMuted, 2);
                if (!marked) Rounded(checkX+1.5, row+15.5, 13, 13, ChromeHistoryCard, 1);
                else Text("✓", checkX+2, row+12, 14, "#202124", 14);
                ChromeHistoryFocus(new Rect(checkX-4, row+10, 24, 24), chosen && focus == "check", 4);
                DrawChromeSiteMark(path, linkX, row+14, 16, ChromeHistoryMuted, ChromeHistoryCard);
                double textX = linkX+25, available = Math.Max(1, menuX-textX-8);
                double titleWidth = Math.Min(MeasureSceneText(title, 13)+8, available);
                Text(title, textX, row+13, 13, ChromeText, titleWidth);
                string host = BrowserHost(path);
                if (host.Length > 0 && available-titleWidth > 65)
                    Text(host, textX+titleWidth, row+14, 12, ChromeHistoryMuted, available-titleWidth);
                ChromeHistoryFocus(new Rect(linkX-3, row+7, Math.Max(10, menuX-linkX-5), 30), chosen && focus == "link", 4);
                DrawChromeMark("more", menuX+7, row+14, 16, ChromeHistoryMuted, ChromeHistoryCard);
                ChromeHistoryFocus(new Rect(menuX+1, row+7, 29, 30), chosen && focus == "menu", 15);
                if (interactive && path.Length > 0)
                {
                    hit(new Rect(checkX-5, row+7, 27, 30), "check", "Отметить: "+title, path);
                    hit(new Rect(linkX-3, row+5, Math.Max(10, menuX-linkX-5), 34), "entry", "Открыть: "+title, path);
                    hit(new Rect(menuX, row+5, 34, 34), "menu", "Другие действия: "+title, path);
                }
            }
            if (visible > 0 && entries.Length > visible)
            {
                double track = Math.Max(6, panelHeight-header-10);
                double thumb = Math.Max(19, track*visible/entries.Length);
                double offset = (track-thumb)*first/(entries.Length-visible);
                Rounded(left+pane-5, panelY+header, 3, track, "#3B3C40", 1.5);
                Rounded(left+pane-5, panelY+header+offset, 3, thumb, "#9AA0A6", 1.5);
            }
            if (window.B("historyOptions") && selected >= first && selected < first+visible)
            {
                double row = panelY+header+(selected-first)*pitch;
                string path = entries[selected].S("path");
                double menuW = Math.Min(255, pane-16), menuY = Math.Min(row+37, bottom-42);
                double menuLeft = Math.Max(left+8, left+pane-menuW-8);
                Rounded(menuLeft, menuY, menuW, 38, "#47484B", 5);
                Text("Другие записи с этого сайта", menuLeft+12, menuY+10, 13, ChromeText, menuW-24);
                ChromeHistoryFocus(new Rect(menuLeft+2, menuY+2, menuW-4, 34), true, 4);
                if (interactive) hit(new Rect(menuLeft, menuY, menuW, 38), "more", "Другие записи с этого сайта", path);
            }
        }

        private string ChromeHistoryAccessible(Data window)
        {
            var entries = window.Items("entries").ToArray();
            int selected = window.I("item",-1);
            if (window.D("historyFocus").Exists)
            {
                string focus = window.B("active", true) ? window.S("historyFocus") : "";
                string name = focus == "search" ? "поиск" : focus == "clear" ? "очистить поиск" :
                    focus == "side" ? "История Chrome" : focus == "date" ? "По дате" :
                    focus == "check" ? "флажок" : focus == "link" ? "ссылка" : focus == "menu" ? "меню записи" : "нет";
                string title = selected >= 0 && selected < entries.Length ? entries[selected].S("title") : "";
                string path = selected >= 0 && selected < entries.Length ? entries[selected].S("path") : "";
                bool marked = window.Items("historyChecked").Any(item => item.Value() == path);
                return "История Chrome. Поиск в истории: " + window.S("historySearch") + ". Записей: " + entries.Length +
                    (title.Length > 0 ? ". Выбрано: " + title : "") + ". Фокус: " + name +
                    (focus == "check" ? (marked ? ", отмечено" : ", не отмечено") : "") +
                    (window.B("historyOptions") ? ". Другие записи с этого сайта" : "") + ".";
            }
            return "История Chrome. Поиск в истории: " + window.S("historySearch","пусто") + ". Записей: " + entries.Length +
                (selected >= 0 && selected < entries.Length ? ". Выбрано: " + entries[selected].S("title") + ". Enter — открыть." :
                    ". Введите запрос или нажмите Tab, чтобы выбрать запись.");
        }

        private void DrawChrome(Data window, double w, double h)
        {
            var tabs = window.Items("tabs").ToArray();
            double pageTop = DrawChromeTop(window, w, tabs);
            Rectangle(0, pageTop, w, h - pageTop, "#F8F9FB");
            double pageScale = window.N("zoom", 100) / 100;
            var active = tabs.ElementAtOrDefault(window.I("activeTab"));
            string url = window.S("url");
            string body = window.S("body");
            if (body.Length == 0 && active != null) body = active.S("body");
            string title = active == null ? "Рабочие материалы" : active.S("title", "Рабочие материалы");
            var entries = window.Items("entries").ToArray();
            bool manager = url == "chrome://downloads" || url == "chrome://bookmarks";
            bool searchHome = url == "https://www.google.com/" || url == "about:blank";
            bool searchResults = url.StartsWith("https://www.google.com/search?q=", StringComparison.Ordinal);
            string status = window.S("status");
            bool showStatus = status.Length > 0 && status != "Готово";
            double bottom = h - (showStatus ? 24 : url == "chrome://history" ? 0 : 8);
            if (window.D("fieldPage").Exists)
                DrawFieldPage(window, w, pageTop, bottom);
            else if (window.D("sourceReview").Exists)
                DrawChromeSourceReview(window, w, pageTop, bottom);
            else if (url == "chrome://history")
                DrawChromeHistory(window, w, pageTop, bottom, entries);
            else if (searchHome || searchResults)
                DrawSearchPage(window, w, pageTop, bottom, searchHome, body, entries, pageScale);
            else if (manager)
                DrawBrowserManager(window, w, pageTop, bottom, url, entries, pageScale);
            else
                DrawBrowserDocument(window, w, pageTop, bottom, url, title, body, entries, pageScale);
            if (window.S("focus") == "find")
            {
                var web = window.D("fieldPage").D("web");
                double boxWidth = Math.Min(web.Exists ? 380 : 323, w - 24), left = w-boxWidth-12, findTop = pageTop+3;
                string findBg = web.Exists && LivePalette.IsLight ? "#EAF0F5" : "#303134";
                string findInk = web.Exists && LivePalette.IsLight ? "#23374C" : "#FFFFFF";
                string findIcon = web.Exists && LivePalette.IsLight ? "#40566D" : ChromeIcon;
                Rounded(left, findTop, boxWidth, 38, findBg, 6);
                bool editingFind = window.S("focus") == "find";
                DrawChromeMark("search",left+8,findTop+11,14,findIcon,findBg);
                double controls = web.Exists ? 155 : 86;
                Field(editingFind ? window.S("input") : window.S("find"), window, left+29, findTop+10, Math.Max(1, boxWidth-controls),
                    13, findInk, 0, editingFind && window.B("active"), scrollKey: "find:" + window.S("id"), face: regular);
                if (web.Exists)
                {
                    string count = web.I("current") + "/" + web.I("count");
                    Text(count, left+boxWidth-124, findTop+11, 12, findIcon, 45);
                    Text("↑", left+boxWidth-76, findTop+9, 15, findIcon, 20);
                    Text("↓", left+boxWidth-51, findTop+9, 15, findIcon, 20);
                    DrawChromeMark("close", left+boxWidth-25, findTop+11, 15, findIcon, findBg);
                    AddChromeSurfaceHit(window, new Rect(left+boxWidth-80, findTop+3, 25, 32), "find-prev", "Предыдущее совпадение");
                    AddChromeSurfaceHit(window, new Rect(left+boxWidth-55, findTop+3, 25, 32), "find-next", "Следующее совпадение");
                    AddChromeSurfaceHit(window, new Rect(left+boxWidth-30, findTop+3, 26, 32), "find-close", "Закрыть поиск");
                }
                else Text("↑  ↓  ×", left+boxWidth-57, findTop+9, 13, ChromeIcon);
            }
            if (showStatus)
            {
                Rectangle(0, h - 24, w, 24, ChromePill);
                Text(status, 10, h - 19, 11, ChromeText, w - 20);
            }
            DrawChromeTabSearch(window, w, Math.Min(pageTop,42), h);
            DrawChromeMenu(window, w, h, pageTop);
            DrawFieldConfirmation(window, w, h);
        }

        private void DrawSearchPage(Data window, double width, double top, double bottom, bool home,
            string query, Data[] entries, double scale)
        {
            const string ink = "#202124", muted = "#5F6368";
            Rectangle(0, top, width, bottom - top, "#FFFFFF");
            double pad = Math.Min(36, width * .075);
            if (home)
            {
                double logoSize = bottom - top < 300 ? 49 : 64;
                Text("Учебный поиск", width - 124, top + 12, 11, muted, 110);
                double logoY = top + Math.Max(22, Math.Min(74, (bottom - top - 133) * .35));
                DrawGoogleWordmark(width / 2, logoY, logoSize * Math.Min(1.18, scale), true);
                double barWidth = Math.Min(584, width - pad * 2);
                double barX = (width - barWidth) / 2;
                double barY = logoY + (logoSize + 20) * Math.Min(1.18, scale);
                AddChromeSurfaceHit(window,new Rect(barX,barY,barWidth,44),"page-search","Введите поисковый запрос");
                DrawSearchBar(barX, barY, barWidth, "Поиск в Google", false);
                DrawBrowserCentered(scene.B("examMode") ? "Поиск в адресной строке" : "Начните поиск в адресной строке: Ctrl+L",
                    width / 2, barY + 54, 12, muted, barWidth);
                if (bottom - barY > 106)
                {
                    Rectangle(0, bottom - 32, width, 32, "#F1F3F4");
                    Text("Учебная копия · Интернет не используется", pad, bottom - 24, 11, muted, width - pad * 2);
                }
                return;
            }

            double left = width >= 700 ? 133 : pad;
            double barWidthResults = Math.Min(612, width - left - pad);
            if (width >= 700) DrawGoogleWordmark(pad, top + 14, 22, false);
            AddChromeSurfaceHit(window,new Rect(left,top+9,barWidthResults,40),"page-search","Изменить поисковый запрос");
            DrawSearchBar(left, top + 9, barWidthResults, query, true);
            Text("Все", left + 4, top + 55, 12, ink, 66);
            Text("Учебный поиск", left + 45, top + 55, 11, muted, barWidthResults - 45);
            Rectangle(0, top + 76, width, 1, "#EBEDF0");
            Rectangle(left + 4, top + 74, 24, 2, ink);
            double firstY = top + 86;
            if (entries.Length == 0)
            {
                Text("По этому запросу ничего не найдено", left, firstY + 6, 16, ink, barWidthResults);
                Text("Проверьте слова в запросе или попробуйте другой.", left, firstY + 34, 13, muted, barWidthResults);
                return;
            }

            double pitch = Math.Min(84, Math.Max(46, (bottom - firstY) / Math.Min(3, entries.Length)));
            int visible = Math.Max(1, (int)Math.Floor((bottom - firstY + 3) / pitch));
            int selected = window.I("item", -1);
            int start = Math.Max(0, selected - visible + 1);
            for (int i = start; i < entries.Length && i < start + visible; i++)
            {
                Data entry = entries[i];
                double rowY = firstY + (i - start) * pitch;
                AddChromeSurfaceHit(window,new Rect(left,rowY,barWidthResults,Math.Max(1,Math.Min(pitch-2,bottom-rowY))),
                    "search-result","Открыть: "+entry.S("title"),i);
                bool hasFocus = selected == i && window.S("focus") == "body";
                if (hasFocus)
                {
                    Rounded(left - 8, rowY - 3, barWidthResults + 12, pitch - 2, "#E9F1FD", 8);
                    Rectangle(left - 8, rowY + 3, 2, pitch - 14, "#1A73E8");
                }
                string path = entry.S("path");
                string host = BrowserHost(path);
                Rounded(left + 1, rowY + 2, 22, 22, "#E9EEF6", 11);
                DrawBrowserCentered(host.Length > 0 ? host.Substring(0, 1).ToUpperInvariant() : "↗",
                    left + 12, rowY + 5, 11, "#36567D", 20);
                Text(BrowserShortAddress(path), left + 33, rowY + 3, 11, muted, barWidthResults - 33);
                Text(entry.S("title"), left, rowY + 23, Math.Min(22, 18 * scale),
                    "#1A0DAB", barWidthResults);
                string detail = entry.S("detail");
                if (detail.Length == 0)
                    detail = host == "github.com" ? "Исходный код, документация и выпуски проекта." :
                        host == "docs.python.org" ? "Руководство и справочные материалы по Python." :
                        path == "https://practice.local/tutorials/touch-typing" ? "Советы и упражнения для слепой печати." : "";
                if (pitch >= 64 && detail.Length > 0)
                    Text(detail, left, rowY + 49, 12, "#4D5156", barWidthResults);
            }
        }

        private void DrawSearchBar(double x, double y, double width, string value, bool active)
        {
            Rounded(x, y, width, 39, active ? "#DADCE0" : "#DFE1E5", 20);
            Rounded(x + 1, y + 1, width - 2, 37, "#FFFFFF", 19);
            Text("⌕", x + 14, y + 7, 18, "#70757A", 22);
            Text(value, x + 43, y + 10, 14, active ? "#202124" : "#5F6368", width - 60);
        }

        private void DrawGoogleWordmark(double x, double y, double size, bool centered)
        {
            const string word = "Google";
            string[] colors = { "#4285F4", "#EA4335", "#FBBC05", "#4285F4", "#34A853", "#EA4335" };
            var wordmark = new FormattedText(word, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Medium,
                    FontStretches.Normal), size, Ui.Brush(colors[0]), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            for (int i = 1; i < word.Length; i++)
                wordmark.SetForegroundBrush(Ui.Brush(colors[i]), i, 1);
            context.DrawText(wordmark, new Point(centered ? x - wordmark.Width / 2 : x, y));
        }

        private void DrawBrowserCentered(string value, double center, double y, double size, string color, double width)
        {
            if (width <= 0) return;
            var formatted = new FormattedText(value, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                regular, size, Ui.Brush(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            formatted.MaxTextWidth = width;
            formatted.MaxLineCount = 1;
            formatted.Trimming = TextTrimming.CharacterEllipsis;
            formatted.TextAlignment = TextAlignment.Center;
            context.DrawText(formatted, new Point(center - width / 2, y));
        }

        private static string BrowserHost(string value)
        {
            Uri uri;
            return Uri.TryCreate(value, UriKind.Absolute, out uri) ? uri.Host : "";
        }

        private static string BrowserShortAddress(string value)
        {
            Uri uri;
            if (!Uri.TryCreate(value, UriKind.Absolute, out uri) || uri.Host.Length == 0) return value;
            string path = uri.AbsolutePath.Trim('/');
            return path.Length == 0 ? uri.Host : uri.Host + "  ›  " + path.Replace("/", "  ›  ");
        }

        private void DrawBrowserManager(Data window, double width, double top, double bottom, string url,
            Data[] entries, double scale)
        {
            string heading = url == "chrome://bookmarks" ? "Закладки" : "Загрузки";
            Rectangle(0, top, width, bottom - top, "#F3F6FC");
            Rectangle(0, top, width, 46, "#DCE7FC");
            Text(url == "chrome://bookmarks" ? "☆" : "↓", 18, top + 12, 18, "#29466B", 23);
            Text(heading, 54, top + 12, 18, "#202124", 170);
            double panelWidth = Math.Min(650, width - 38), panelLeft = (width - panelWidth) / 2;
            double y = top + 58, pitch = Math.Min(55, Math.Max(38, 46 * scale));
            if (entries.Length == 0)
            {
                Text("Пока ничего нет", panelLeft + 16, y + 11, 14, "#5F6368", panelWidth - 32);
                return;
            }
            int visible = Math.Max(1, (int)((bottom - y) / pitch));
            int selected = window.I("item", -1);
            if (url == "chrome://downloads")
            {
                int[] files = Enumerable.Range(0, entries.Length).Where(i => entries[i].S("kind") == "file").ToArray();
                bool canReveal = selected >= 0 && selected < entries.Length && entries[selected].S("kind") == "reveal";
                int current = Array.FindIndex(files, i => selected == i || selected == i + 1 && canReveal);
                int first = Math.Max(0, current - visible + 1);
                foreach (int i in files.Skip(first).Take(visible))
                {
                    double bw = Math.Min(148, panelWidth * .43), bx = panelLeft + panelWidth - bw - 8;
                    Rounded(panelLeft, y, panelWidth, pitch-3, "#FFFFFF", 8);
                    if (selected == i) Rounded(panelLeft+5, y+3, bx-panelLeft-10, pitch-9, "#DBE9FC", 5);
                    Text("↓", panelLeft+12, y+10, 17, "#365E98");
                    Text(entries[i].S("title"), panelLeft+36, y+4, 14, "#1A427E", bx-panelLeft-45);
                    Text("Загрузки", panelLeft+36, y+22, 11, "#5F6368", bx-panelLeft-45);
                    AddChromeSurfaceHit(window,new Rect(panelLeft,y,bx-panelLeft-3,pitch-3),"page-entry","Открыть " + entries[i].S("title"),i);
                    bool focused = selected == i + 1 && canReveal;
                    Rounded(bx, y+6, bw, pitch-16, focused ? "#1A5EA9" : "#E6EDF8", 12);
                    if (focused) Rounded(bx+2, y+8, bw-4, pitch-20, "#DBE9FC", 10);
                    Text(bw>113 ? "Показать в папке" : "В папку", bx+12, y+11, 12, "#174682", bw-20);
                    AddChromeSurfaceHit(window,new Rect(bx,y+6,bw,pitch-16),"reveal-download","Показать в папке: " + entries[i].S("title"),i);
                    y += pitch;
                }
                return;
            }
            int start = Math.Max(0, selected - visible + 1);
            Rounded(panelLeft, y, panelWidth, Math.Min(entries.Length, visible) * pitch, "#FFFFFF", 9);
            for (int i = start; i < entries.Length && i < start + visible; i++)
            {
                Data entry = entries[i];
                double rowY = y + (i - start) * pitch;
                if (i == selected) Rounded(panelLeft + 4, rowY + 2, panelWidth - 8, pitch - 4, "#DEEAFD", 6);
                Text(url == "chrome://bookmarks" ? "☆" : "↓",
                    panelLeft + 13, rowY + 11, 16, "#4B6586");
                Text(entry.S("title"), panelLeft + 42, rowY + 5, 14, "#202124", panelWidth - 58);
                Text(BrowserShortAddress(entry.S("path")), panelLeft + 42, rowY + 23, 11, "#526274", panelWidth - 58);
                AddChromeSurfaceHit(window,new Rect(panelLeft,rowY,panelWidth,pitch-2),"page-entry","Открыть " + entry.S("title"),i);
            }
        }

        private void DrawBrowserDocument(Data window, double width, double top, double bottom, string url, string title,
            string body, Data[] entries, double scale)
        {
            string host = BrowserHost(url);
            bool repository = host == "github.com", python = host == "docs.python.org";
            Uri address;
            Uri.TryCreate(url, UriKind.Absolute, out address);
            bool release = repository && address != null && address.AbsolutePath.Contains("/releases");
            string siteName = repository ? "◉  GitHub" : python ? "Python" : (host.Length > 0 ? host : "Материалы");
            string pageBg = repository ? "#FFFFFF" : python ? "#F6F7F9" : "#FAFBFC";
            string headerBg = repository ? "#F6F8FA" : python ? "#285273" : "#173640";
            if (host == "practice.local" && address != null)
            {
                string path = address.AbsolutePath;
                if (path.StartsWith("/workshop/", StringComparison.Ordinal))
                { siteName = "Мастерская  /  Отчёты"; headerBg = "#25493D"; pageBg = "#FCFCF8"; }
                else if (path.StartsWith("/handbook/", StringComparison.Ordinal))
                { siteName = "Справочник  /  Рабочие инструкции"; headerBg = "#583F3B"; pageBg = "#FCF9F5"; }
                else if (path.StartsWith("/releases/", StringComparison.Ordinal))
                { siteName = "Версии  /  Журнал изменений"; headerBg = "#3F3B5C"; pageBg = "#FAF9FE"; }
            }
            string textInk = repository ? "#1F2328" : "#263342";
            double left = Math.Min(64, width * .07);
            Rectangle(0, top, width, bottom - top, pageBg);
            Rectangle(0, top, width, 32, headerBg);
            Text(siteName, left, top + 6, 15, repository ? "#1F2328" : "#FFFFFF", width - left * 2);
            double content = top + 43, pane = width - left * 2;
            if (python && width >= 680)
            {
                Rectangle(left, content, 145, Math.Max(0, bottom - content - 5), "#E8EEF3");
                Text("Содержание", left + 12, content + 10, 13, "#234968", 121);
                Text("Документация", left + 12, content + 39, 12, "#234968", 121);
                Text("Версия Python 3", left + 12, content + 61, 11, "#536C7F", 121);
                left += 166;
                pane -= 166;
            }
            Text(title, left, content, Math.Min(31, 24 * scale), textInk, pane);
            if (repository)
            {
                Text(release ? "Релизы" : "Код", left, content + 32, 12, "#1F2328", pane);
                Rectangle(left, content + 51, pane, 1, "#D0D7DE");
                Rectangle(left, content + 49, release ? 52 : 29, 2, "#FD8C73");
                content += 20;
            }
            double bodyY = content + 39;
            if (repository)
            {
                Rounded(left, bodyY, pane, Math.Max(0, bottom - bodyY - 7), "#D0D7DE", 6);
                Rounded(left + 1, bodyY + 1, pane - 2, Math.Max(0, bottom - bodyY - 9), "#FFFFFF", 5);
                Text(release ? "◇  Заметки к выпуску" : "▤  README", left + 12, bodyY + 7, 11, "#57606A", pane - 24);
                bodyY += 28;
                left += 12;
                pane -= 24;
            }
            double lineHeight = 22 * scale;
            var lines = body.Split('\n');
            int target = window.I("bodyCursor"), offset = 0, firstLine = 0;
            bool hasSelection = window.I("bodyAnchor") != target;
            int maxLines = Math.Max(1, (int)Math.Floor((bottom - bodyY - 3) / lineHeight));
            if (hasSelection)
            {
                int targetLine = body.Take(Math.Min(body.Length, Math.Max(0, target))).Count(c => c == '\n');
                firstLine = Math.Max(0, targetLine - maxLines + 1);
            }
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (i >= firstLine && bodyY + lineHeight <= bottom - 3)
                {
                    Field(line, window, left, bodyY, pane, 14 * scale, textInk, offset, hasSelection,
                        true, face: regular);
                    bodyY += lineHeight;
                }
                offset += line.Length + 1;
            }

            double rowHeight = Math.Min(34, 29 * scale);
            int selected = window.I("item", -1);
            if (entries.Length > 0)
            {
                // Keep the keyboard-selected link visible in shallow and
                // zoomed windows rather than clipping it below the fold.
                double startY = Math.Min(bodyY + 7, bottom - rowHeight);
                if (selected >= 0)
                    startY = Math.Min(startY, Math.Max(content + 24, bottom - Math.Min(entries.Length, selected + 1) * rowHeight));
                int visible = Math.Max(1, (int)((bottom - startY + 1) / rowHeight));
                int first = Math.Max(0, selected - visible + 1);
                if (startY < bodyY + 2) Rectangle(left - 3, startY, pane + 6, bottom - startY, pageBg);
                for (int i = first; i < entries.Length && i < first + visible; i++)
                {
                    double y = startY + (i - first) * rowHeight;
                    if (selected == i && window.S("focus") == "body")
                        Rounded(left - 4, y, pane + 5, rowHeight - 2, "#D8E8FF", 5);
                    Text(entries[i].S("kind") == "download" ? "↓" : "↗", left + 4, y + 2, 13, "#365D88");
                    Text(entries[i].S("title"), left + 23, y + 2, 13 * scale, "#205496", pane - 25);
                    AddChromeSurfaceHit(window,new Rect(left,y,pane,rowHeight-2),"page-entry",entries[i].S("title"),i);
                }
            }
        }

        private static string BrowserBookmarkTitle(string url, IEnumerable<Data> tabs, IEnumerable<Data> entries)
        {
            var page = tabs.FirstOrDefault(tab => tab.S("url") == url);
            if (page != null && page.S("title").Length > 0) return page.S("title");
            var entry = entries.FirstOrDefault(item => item.S("path") == url);
            if (entry != null && entry.S("title").Length > 0) return entry.S("title");
            Uri parsed;
            if (Uri.TryCreate(url, UriKind.Absolute, out parsed) && parsed.Host.Length > 0)
            {
                string path = parsed.AbsolutePath.Trim('/');
                return path.Length > 0 ? parsed.Host + "/" + path : parsed.Host;
            }
            return url;
        }
    }
}
