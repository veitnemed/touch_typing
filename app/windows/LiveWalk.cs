// UI Automation observer, restricted to the hosted disposable desktop and its own foreground window.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows.Automation;

internal static partial class LiveUiSmoke
{
    private static void WriteSearch(string text)
    {
        if (text.Length>160 || text.Contains("\n")) throw new Exception("Unexpected text input");
        uint pid;
        uint thread=GetWindowThreadProcessId(trainer,out pid);
        if(pid!=app.Id || GetForegroundWindow()!=trainer) throw new Exception("No focused trainer");
        bool russian=false;
        try
        {
            const string letters="ёйцукенгшщзхъфывапролджэячсмитьбю";
            const string keys="§QWERTYUIOP[]ASDFGHJKL;'ZXCVBNM,.";
            foreach(char c in text)
            {
                int index=letters.IndexOf(char.ToLowerInvariant(c));
                if(russian!=(index>=0 || c=='№'))
                {
                    russian=!russian;
                    SetNativeLessonLayout(thread,russian?"00000419":"00000409",russian?0x0419:0x0409);
                }
                if(c=='№') Chord("RShift+3");
                else if(index>=0) Chord((char.IsUpper(c)?"LShift+":"")+(index==0?"`":keys[index].ToString()));
                else Send(Character(c));
            }
        }
        finally {if(russian) SetNativeLessonLayout(thread,"00000409",0x0409);}
    }

    private static void BasicLine(string progress)
    {
        string line="";
        if(SelectionVisible("SelectionEntryCue"))
        {
            var cue=Name("SelectionEntryCue").Split('·');
            line=cue[0].Contains("клавишей Tab")?cue[1].Trim():cue[0].Trim();
            line=line.Replace("Наберите ","").Replace(" и нажмите Enter","");
        }
        else
        {
            // Observe the example without credit. Exit demo and enter it ourselves.
            Key("F7");
            Until(delegate{return SelectionVisible("SelectionDemoSkip");},"demonstration");
            var watch=Stopwatch.StartNew();
            while(watch.Elapsed.TotalSeconds<32 && !ExampleFinished())
            {
                if(SelectionMatches("SelectionDemoKeys",node=>node.Current.Name.Trim()=="Enter"))
                {
                    string summary=Find("FieldScene").Current.HelpText;
                    int end=summary.LastIndexOf(". ",StringComparison.Ordinal);
                    if(end>=0 && end+2<summary.Length)line=summary.Substring(end+2);
                }
                Wait(100);
            }
            if(SelectionVisible("SelectionDemoSkip"))Key("F7");
            Key("LShift");
            Until(delegate{return SelectionMatches("SelectionProgress",n=>n.Current.Name==progress);},"demo did not credit task");
        }
        if(line.Length==0 || line.Length>180 || line.Contains("\n"))throw new Exception("No complete example");
        Console.WriteLine("BASIC "+progress+" "+line);
        EnterCharacters(line);ExpectTerminalLine(line);Key("Enter");
    }

    private static void GuidedAction(string lesson, string hint, string task)
    {
        if (lesson == "selection-tabs")
        {
            SelectSourceFragment(); Chord("RCtrl+C"); Chord("RCtrl+Tab"); Chord("RCtrl+V");
            return;
        }
        if (hint.Contains("↵"))
        {
            string command = hint.Split('↵')[0].Trim();
            if (command.Length > 300 || command.Contains("\n")) throw new Exception("Unclear command");
            for (int i=0;i<command.Length;i+=6) Send(command.Skip(i).Take(6).SelectMany(c=>Character(c)).ToArray());
            Key("Enter"); return;
        }
        if (hint.StartsWith("Дождитесь новой строки")) {Wait(4400);Chord("LCtrl+C");return;}
        if (hint.StartsWith("Введите имя файла ")) {Chord("LCtrl+A");EnterCharacters(hint.Substring("Введите имя файла ".Length));Key("Enter");return;}
        if (hint.StartsWith("Введите «") || hint.StartsWith("Ctrl+A — выделите запрос"))
        {
            Chord("LCtrl+A"); WriteSearch(hint.Split('«')[1].Split('»')[0]);return;
        }
        if (hint.StartsWith("Ctrl+L — выделить адрес") || hint.StartsWith("Ctrl+L — выделить строку"))
        {
            Chord("LCtrl+L"); Chord("LCtrl+C");return;
        }
        if (hint.StartsWith("Ctrl+F — поиск") || hint.StartsWith("Ctrl+F — найти фрагмент")) {Key("F1");return;}
        if (hint.StartsWith("Введите "))
        {
            string term = hint.Substring(8).Split(' ')[0].Trim('«','»');
            Chord("LCtrl+A"); WriteSearch(term);
            if (!hint.Contains("«")) Key(hint.Contains("перейдите к ссылке") ? "Tab" : "Enter");
            return;
        }
        var line = Regex.Match(hint, @"строк[еу] (\d+)|Выберите файл (\d+)");
        if (line.Success)
        {
            string number = line.Groups[1].Value + line.Groups[2].Value;
            if (hint.Contains("Ctrl+G")) { Chord("LCtrl+G"); EnterCharacters(number); Key("Enter"); }
            else
            {
                Key("Home");
                for (int n=1; n<Math.Min(100,int.Parse(number)); ++n)
                    Key(hint.Contains("файл") ? "Right" : "Down");
            }
            return;
        }
        if (hint.StartsWith("Ctrl+F — найти «"))
        {
            Chord("LCtrl+F"); Chord("LCtrl+A"); WriteSearch(hint.Split('«')[1].Split('»')[0]); return;
        }
        if (hint.StartsWith("Ctrl+L — введите путь"))
        {
            Chord("LCtrl+L"); Chord("LCtrl+A"); EnterCharacters(task.TrimEnd('.').Split(' ').Last()); Key("Enter"); return;
        }
        if (hint.StartsWith("End · Ctrl+←"))
        {
            Key("End"); Chord("LCtrl+Left"); Chord("LCtrl+Left"); return;
        }
        string key = hint.Split(' ')[0].Replace("↑","Up").Replace("↓","Down").Replace("←","Left")
            .Replace("→","Right").Replace("−","-").Replace("Пробел","Space");
        if (key=="Alt+Tab" || key=="Alt+Shift+Tab")
        {
            // Use the training workspace's own next-page shortcut. Never switch out of the VM application.
            Chord("LCtrl+LAlt+PageDown"); return;
        }
        if (!Regex.IsMatch(key,@"^(?:(?:Ctrl|Alt|Shift)\+)*(?:[A-Z0-9]|F[1-9]|F12|Tab|Enter|Esc|Up|Left|Right|Down|Home|End|Delete|Backspace|Space|PageDown|PageUp|/|-)$"))
            throw new Exception("Unrecognized next action: "+hint);
        if (key=="Alt+F4" || key=="Ctrl+Esc") throw new Exception("Out of scope");
        Chord(key.Replace("Ctrl+","LCtrl+").Replace("Shift+","LShift+").Replace("Alt+","LAlt+"));
    }

    // Follow the on-screen F7 explanation, then enter each gesture through
    // the foreground trainer. The example itself never increments progress.
    private static bool ExampleFinished()
    {
        if(!SelectionVisible("SelectionTask"))return false;
        Wait(180);return SelectionVisible("SelectionTask") && !SelectionVisible("SelectionDemoSkip");
    }

    private static void FollowExample(string progress)
    {
        Key("F7");
        Until(delegate{return SelectionVisible("SelectionDemoSkip");},"F7 guidance");
        var moves=new List<string>();
        var titles=new Queue<string>();
        string prior="";
        var watch=Stopwatch.StartNew();
        while (watch.Elapsed.TotalSeconds<100 && !ExampleFinished())
        {
            try
            {
                // WPF rebuilds the band between frames. Read both labels in
                // one UIA cache request to avoid mixing adjacent key hints.
                var cache=new CacheRequest();
                cache.Add(AutomationElement.NameProperty);
                cache.Add(AutomationElement.AutomationIdProperty);
                using(cache.Activate())
                {
                    var nodes=window.FindAll(TreeScope.Descendants,new OrCondition(
                        new PropertyCondition(AutomationElement.AutomationIdProperty,"SelectionDemoAction"),
                        new PropertyCondition(AutomationElement.AutomationIdProperty,"SelectionDemoKeys")));
                    if(nodes.Count==2)
                    {
                        string action=nodes.Cast<AutomationElement>().First(n=>n.Cached.AutomationId=="SelectionDemoAction").Cached.Name;
                        string keys=nodes.Cast<AutomationElement>().First(n=>n.Cached.AutomationId=="SelectionDemoKeys").Cached.Name;
                        if(keys.Length>0 && prior!=action+"|"+keys)
                        {
                            moves.Add(keys);
                            if(keys.StartsWith("Alt + Tab") || keys.StartsWith("Alt + Shift + Tab"))
                                titles.Enqueue(Regex.Match(action,"«([^»]+)»").Groups[1].Value);
                            prior=action+"|"+keys;
                        }
                    }
                }
            }
            catch(ElementNotAvailableException) {}
            Wait(120);
        }
        if(SelectionVisible("SelectionDemoSkip"))throw new Exception("F7 still running");
        Key("LShift");
        Until(delegate{return SelectionMatches("SelectionProgress",n=>n.Current.Name==progress);},"same score before own actions");
        Console.WriteLine("GUIDE "+progress+" "+string.Join(" -> ",moves));
        foreach(string move in moves)
        {
            var split=move.Split('×');
            int count=split.Length>1?int.Parse(split[1].Trim()):1;
            if(count<1 || count>80)throw new Exception("Unexpected repeat");
            string key=split[0].Trim().Replace(" + ","+").Replace("↑","Up").Replace("↓","Down").Replace("←","Left").Replace("→","Right");
            if (key=="Alt+Tab" || key=="Alt+Shift+Tab")
            {
                string title=titles.Dequeue();
                if(title=="")throw new Exception("Cannot identify internal window");
                int step=0;
                while(!Find("FieldScene").Current.HelpText.StartsWith(title) && !Name("FieldScene").Contains(". "+title+"."))
                {
                    if(++step>12)throw new Exception("Internal window not reached: "+title);
                    Chord("LCtrl+LAlt+PageDown");
                }
                continue;
            }
            if (key=="Alt+F4" || key=="Ctrl+Esc" || key.Contains("Super") || key=="Ctrl+Alt+Delete")
                throw new Exception("External switch not sent: "+key);
            if(Regex.IsMatch(key,@"^(?:(?:Ctrl|Shift|Alt)\+)+(?:F8|F9|[A-Z0-9]|Tab|Space|Enter|Backspace|Up|Down|Left|Right|Home|End|PageDown|PageUp|/|-)$|^(?:F[1-9]|F10|F12|Enter|Esc|Space|Tab|Up|Down|Left|Right|Home|End|Delete|Backspace|PageDown|PageUp)$"))
            {
                for(int i=0;i<count;i++) Chord(key.Replace("Ctrl+","LCtrl+").Replace("Shift+","LShift+").Replace("Alt+","LAlt+"));
            }
            else if(!key.Contains("+")) WriteSearch(move);
            else throw new Exception("No safe mapping for "+move);
        }
        Wait(350);
        if(SelectionMatches("SelectionProgress",n=>n.Current.Name.Split('·')[0]==progress.Split('·')[0]) &&
           !SelectionVisible("FieldResult") && !SelectionVisible("LivePracticeOutcomeStatus") && !SelectionExists("SelectionResult") && !SelectionVisible("SelectionEditor"))
            throw new Exception("No change in score after input: "+Name("SelectionTask")+" "+Find("FieldScene").Current.HelpText);
    }


    private static void VisitMission(string profile, string group, string lesson)
    {
        string card = lesson=="selection-tabs" ? "SelectionStart" : "SelectionStart-"+lesson;
        if (SelectionVisible("Dashboard-live")) Invoke("Dashboard-live");
        Until(delegate {return SelectionVisible("HomeClass-code");},"Live dashboard");
        Invoke("LabDesktopProfile-"+profile);
        Until(delegate {return Name("LabDesktopProfile-"+profile).Contains("выбрано");},"selected desktop");
        if(group=="story")
        {
            if (lesson=="archive")
            {
                Invoke("LiveAircheck");
                var dialog=WaitAircheck();
                InvokeDialog(dialog,"AircheckRecordTab");
                Until(delegate{return AircheckMatches(dialog,"AircheckExercise",node=>node.Current.IsEnabled);},"exercise");
                ((ExpandCollapsePattern)AircheckElement(dialog,"AircheckExercise").GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();
                Until(delegate{return AircheckMatches(dialog,"AircheckMark",n=>!n.Current.IsOffscreen);},"mark");
                AircheckElement(dialog,"AircheckMark").SetFocus();
                foreach (int frame in new[]{149,287,783}) {AircheckSeek(dialog,frame); AircheckChord(dialog,"Enter");}
                Until(delegate{return AircheckMatches(dialog,"AircheckTask",n=>n.Current.Name.Contains("найдены"));},"three archive frames");
                Console.WriteLine("COMPLETE "+profile+" "+lesson+" 3/3");
                InvokeDialog(dialog,"AircheckRestart");AircheckChord(dialog,"Esc");
                if (GetForegroundWindow()!=trainer) AircheckChord(dialog,"Esc");
                return;
            }
            Invoke("LiveSerial");
            StartSerialFixtureChapter(int.Parse(lesson.Split('-')[1]));
        }
        else
        {
        string category = group=="basics" ? "terminal" : group;
        Invoke("HomeClass-"+category);
        Until(delegate {return SelectionExists("LiveSingle");},"lesson list");
        if (category=="terminal") Invoke(group=="basics" ? "TerminalCourseBasics" : "TerminalCoursePractice");
        Invoke("LiveSingle");
        Until(delegate {return SelectionExists(card);},card);
        RevealSelectionLesson(card);
        Invoke(card);
        Until(delegate {return SelectionVisible("SelectionProgress") && SelectionVisible("SelectionTask");},"task visible");
        }
        Console.WriteLine("OPEN "+profile+" "+lesson+" "+Name("SelectionTask"));
        string previous="";
        int repeated=0;
        var timer=Stopwatch.StartNew();
        for (int step=0; step<600 && timer.Elapsed.TotalSeconds < (group=="story"?760:420); step++)
        {
            if(lesson=="night-express" && SelectionMatches("SelectionEditor",node=>node.Current.HelpText.Contains(";invoice=")))
            {
                Console.WriteLine("COMPLETE "+profile+" night-express invoice");
                CaptureReferenceFrame("invoice");Key("Esc");return;
            }
            if(group=="story" && SelectionMatches("LivePracticeStatus",node=>node.Current.Name.Contains("Глава пройдена") && node.Current.Name.Contains("6/6")))
            {
                CaptureReferenceFrame("earned-"+lesson);
                FinishSerialFixtureAndReturn();
            }
            if(group=="story" && SelectionVisible("LivePracticeOutcomeStatus"))
            {
                string result=Name("LivePracticeOutcomeStatus");
                Check(result.Contains("Глава пройдена") && result.Contains("6/6"),result);
                Console.WriteLine("COMPLETE "+profile+" "+lesson+" "+result);
                CaptureReferenceFrame("chapter-"+lesson);
                Invoke("LivePracticeBack");
                Until(delegate{return SelectionVisible("SerialChapter-"+lesson.Split('-')[1]);},"return to serial map");
                return;
            }
            bool field = SelectionVisible("FieldResult") && SelectionVisible("SelectionSinglePrimary");
            if (field || (SelectionExists("SelectionResultHeadline") && SelectionMatches("SelectionRepeat", n=>n.Current.IsEnabled)))
            {
                Console.WriteLine("COMPLETE "+profile+" "+lesson+" "+Name(field?"FieldResult":"SelectionResultHeadline"));
                CaptureReferenceFrame("done-"+profile+"-"+lesson);
                if (SelectionVisible("SelectionSingleBack")) Invoke("SelectionSingleBack");
                else Key("Esc");
                return;
            }
            if(group=="story" && SelectionVisible("LivePracticeStatus")) Console.WriteLine("MATERIAL "+lesson+" "+Name("LivePracticeStatus"));
            if (!SelectionVisible("SelectionProgress")) { Wait(150); continue; }
            string progress=Name("SelectionProgress");
            if(group=="basics")
            {
                if(previous==progress.Split('·')[0])throw new Exception("Basic task did not advance: "+Name("SelectionTask"));
                previous=progress.Split('·')[0];
                BasicLine(progress); Wait(240);continue;
            }
            if (lesson=="night-express")
            {
                int solved=int.Parse(progress.Split('/')[0]);
                if(solved>=7)
                {
                    Check(Find("SelectionEditor").Current.HelpText.Contains(";invoice="),"invoice");
                    Console.WriteLine("COMPLETE "+profile+" "+lesson+" invoice");
                    CaptureReferenceFrame("invoice");Key("Esc");return;
                }
                if(solved>0) FollowExample(progress);
                else Chord("LCtrl+Enter");
                Until(delegate{return SelectionMatches("SelectionProgress",n=>!n.Current.Name.StartsWith(solved+" /")) ||
                    SelectionMatches("SelectionEditor",n=>n.Current.HelpText.Contains(";invoice="));},"Next shipment");
                continue;
            }
            if (lesson=="field-code-07" && !SelectionVisible("SelectionHint")) Key("F1");
            if (lesson=="field-code-07" && SelectionMatches("SelectionHint",node=>node.Current.Name.StartsWith("Shift+;")))
            {
                Chord("LShift+;");continue;
            }
            if (lesson=="run-cells")
            {
                string task=Name("SelectionTask");
                var tabs=window.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text))
                    .Cast<AutomationElement>().Where(x=>x.Current.AutomationId.StartsWith("SelectionTab-"))
                    .OrderBy(x=>x.Current.Name,StringComparer.Ordinal).ToArray();
                int tab=Array.FindIndex(tabs,x=>task.Contains(x.Current.AutomationId.Substring("SelectionTab-".Length)));
                Check(tabs.Length==4 && tab>=0,"notebook tab in task");
                Chord("LAlt+"+(tab+1));Chord("LCtrl+Enter");Wait(480);continue;
            }
            if (group==profile || group=="workday" || group=="circle" || group=="chrome" ||
                (group=="code" && lesson!="selection-tabs") || (group=="story" && !Find("FieldScene").Current.ItemStatus.StartsWith("cursor:")))
            {
                FollowExample(progress);continue;
            }
            if (!SelectionVisible("SelectionHint") && lesson!="selection-tabs") Key("F1");
            string hint = SelectionVisible("SelectionHint") ? Name("SelectionHint") : "";
            if (lesson!="selection-tabs" && hint.Length==0)
            {
                Wait(180); if (SelectionVisible("SelectionHint")) hint=Name("SelectionHint");
                else if (SelectionExists("SelectionResultHeadline") || SelectionExists("FieldResult")) continue;
            }
            if (hint.StartsWith("Enter — подтвердить") && (previous.Contains("F2 — изменить имя") || previous.Contains("Ctrl+Shift+N")))
            {
                Chord("LCtrl+A"); EnterCharacters(Name("SelectionTask").TrimEnd('.').Split(' ').Last());Key("Enter");continue;
            }
            string current=progress.Split('·')[0]+hint;
            if (current==previous) repeated++; else repeated=0;
            if (repeated>3 && lesson!="selection-tabs") throw new Exception("No observed progress: "+current);
            previous=current;
            Console.WriteLine("ACTION "+lesson+" "+progress+" "+hint+" | "+Name("SelectionTask"));
            GuidedAction(lesson,hint,Name("SelectionTask"));
        }
        throw new Exception("No confirmed result screen");
    }

    private static int WalkLive(string executable,string output,string profile)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted" ||
            String.IsNullOrEmpty(Environment.GetEnvironmentVariable("NABIRASHKA_DEV_PROFILE")) ||
            (profile!="windows" && profile!="ubuntu")) throw new Exception("Disposable desktop required");
        evidenceDirectory=Directory.CreateDirectory(output).FullName;
        SetThreadDpiAwarenessContext(new IntPtr(-4));
        foreach(string group in new[]{"story","basics","terminal",profile,"chrome","workday","circle","code"})
        {
            string part=Environment.GetEnvironmentVariable("WALK_PART");
            if((part=="files"?profile:part=="edit"?"code":part)!=group)continue;
            var lessons = Enumerable.Range(1,10).Select(n=>"field-"+group+"-"+n.ToString("00")).ToList();
            if(group=="story")lessons=new List<string>{"archive","chapter-1","chapter-2","chapter-3","chapter-4","chapter-5"};
            if(group=="code")
            {
                lessons[0]="night-express";
                lessons.AddRange(new[]{"field-code-11","selection-tabs","run-cells","definitions","comments","diagnostics","quick-open"});
            }
            if (group=="code") lessons=lessons.Where(x=>(part=="edit")!=x.StartsWith("field-")).ToList();
            string only=Environment.GetEnvironmentVariable("LIVE_ONLY");
            if (!string.IsNullOrEmpty(only)) lessons=lessons.Where(x=>only.Split(',').Contains(x)).ToList();
            foreach(string lesson in lessons)
            {
                try
                {
                    if (app==null || app.HasExited)
                    {
                        app=Process.Start(new ProcessStartInfo(executable) {WorkingDirectory=Path.GetDirectoryName(executable),UseShellExecute=false});
                        Until(delegate {app.Refresh();trainer=app.MainWindowHandle;return trainer!=IntPtr.Zero;},"ordinary EXE",45000);
                        window=AutomationElement.FromHandle(trainer);
                        Focus(); TypingProofClient.Fit(app,trainer);
                        uint pid; uint thread=GetWindowThreadProcessId(trainer,out pid);
                        Check(pid==app.Id,"owned Live window");
                        SetNativeLessonLayout(thread,"00000409",0x0409);
                        Until(delegate {return SelectionVisible("Dashboard-live") || SelectionVisible("HomeClass-code");},"startup");
                    }
                    VisitMission(profile,group,lesson);
                    if(group=="story")
                    {
                        if(lesson!="archive") Key("Esc");
                        if(app!=null && !app.HasExited) {app.CloseMainWindow();app.WaitForExit(5000);}
                        continue;
                    }
                    Until(delegate {return SelectionExists("LiveSingle") || SelectionVisible("HomeClass-code");},"return");
                    if(!SelectionVisible("HomeClass-code")) Key("Esc");
                }
                catch(Exception e)
                {
                    Console.WriteLine("UNVERIFIED "+profile+" "+lesson+" "+e.Message);
                    if (app!=null && !app.HasExited)
                    {
                        try {CaptureReferenceFrame("stop-"+profile+"-"+lesson);} catch(Exception error) {Console.WriteLine(error.Message);}
                        app.CloseMainWindow();
                        if(!app.WaitForExit(1500)) {app.Kill();app.WaitForExit(3000);}
                    }
                }
            }
        }
        if(app!=null && !app.HasExited) app.CloseMainWindow();
        return 0;
    }
}
