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
            Chord("LCtrl+A"); EnterCharacters(hint.Split('«')[1].Split('»')[0]);return;
        }
        if (hint.StartsWith("Ctrl+L — выделить адрес") || hint.StartsWith("Ctrl+L — выделить строку"))
        {
            Chord("LCtrl+L"); Chord("LCtrl+C");return;
        }
        if (hint.StartsWith("Ctrl+F — поиск") || hint.StartsWith("Ctrl+F — найти фрагмент")) {Key("F1");return;}
        if (hint.StartsWith("Введите "))
        {
            string term = hint.Substring(8).Split(' ')[0].Trim('«','»');
            Chord("LCtrl+A"); EnterCharacters(term);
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
            Chord("LCtrl+F"); Chord("LCtrl+A"); EnterCharacters(hint.Split('«')[1].Split('»')[0]); return;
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
        for (int step=0; step<600 && timer.Elapsed.TotalSeconds < (group=="story"?620:150); step++)
        {
            if(group=="story" && SelectionVisible("LivePracticeOutcomeStatus"))
            {
                string result=Name("LivePracticeOutcomeStatus");
                Check(result.Contains("Глава пройдена") && result.Contains("6/6"),result);
                Console.WriteLine("COMPLETE "+profile+" "+lesson+" "+result);
                CaptureReferenceFrame("chapter-"+lesson);
                Invoke("LivePracticeBack");return;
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
            if (!SelectionVisible("SelectionProgress")) { Wait(150); continue; }
            string progress=Name("SelectionProgress");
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
            if((group=="story")!=(Environment.GetEnvironmentVariable("WALK_PART")=="story"))continue;
            if (Environment.GetEnvironmentVariable("WALK_PART")=="terminal" ? (group!="basics" && group!="terminal") : (group=="basics" || group=="terminal")) continue;
            var lessons = Enumerable.Range(1,10).Select(n=>"field-"+group+"-"+n.ToString("00")).ToList();
            if(group=="story")lessons=new List<string>{"archive","chapter-1","chapter-2","chapter-3","chapter-4","chapter-5"};
            if(group=="code")
            {
                lessons[0]="night-express";
                lessons.AddRange(new[]{"field-code-11","selection-tabs","run-cells","definitions","comments","diagnostics","quick-open"});
            }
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
                        if(lesson!="archive") {Until(delegate{return SelectionVisible("SerialPage");},"story page"); Key("Esc");}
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
