// Test the actual .NET Framework client against an owned hung session.
// Never starts, suspends, or modifies an installed app or a real profile.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;
using System.Web.Script.Serialization;
using TouchTypingStudio;

internal static class MenuEngineTransportSmoke
{
    private const string ChildLog = "TOUCH_TYPING_MENU_TRANSPORT_TEST_LOG";

    private static int Main(string[] args)
    {
        string childLog = Environment.GetEnvironmentVariable(ChildLog);
        if (!string.IsNullOrEmpty(childLog)) return RunChild(childLog);
        if (args.Length != 1) return 2;
        string audit = Path.Combine(args[0], "custom-engine-requests.txt");
        var executable = Process.GetCurrentProcess().MainModule.FileName;
        try
        {
            using (var client = StartProbe(executable, audit))
            {
                Require(client.Call("configure").S("operation") == "configure", "first transport responds");
                var clock = Stopwatch.StartNew();
                ExpectFailure(client, "не ответил");
                Require(clock.Elapsed < TimeSpan.FromSeconds(9), "a live child cannot freeze menu indefinitely");
                Require(client.NeedsReconnect, "a timed-out connection cannot be reused");
                ExpectFailure(client, "Связь");
            }
            using (var replacement = StartProbe(executable, audit))
                Require(replacement.Call("configure").S("operation") == "configure", "fresh connection responds");
            Require(File.ReadAllLines(audit).SequenceEqual(new[] { "configure", "lab-start", "configure" }),
                "lab-start was never resent");
            CheckTypingSession(executable, Path.Combine(args[0], "typing-engine-requests.txt"));
            CheckPhysicalBehindPoll(executable, Path.Combine(args[0], "physical-queue-requests.txt"));
            CheckPracticeInput(executable, Path.Combine(args[0], "live-engine-requests.txt"), "lab");
            CheckPracticeInput(executable, Path.Combine(args[0], "hotkey-engine-requests.txt"), "shortcut");
            Console.WriteLine("PASS .NET Framework client: ordered physical and text input, stale replies and no replay.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    private static PracticeEngineClient StartProbe(string executable, string audit)
    {
        Environment.SetEnvironmentVariable(ChildLog, audit);
        try { return new PracticeEngineClient(executable, false); }
        finally { Environment.SetEnvironmentVariable(ChildLog, null); }
    }

    private static void ExpectFailure(PracticeEngineClient client, string reason)
    {
        try { client.Call("lab-start"); }
        catch (IOException error)
        {
            Require(error.Message.Contains(reason), error.Message);
            return;
        }
        throw new InvalidOperationException("A stalled start did not fail.");
    }

    private static void Require(bool state, string message)
    {
        if (!state) throw new InvalidOperationException(message);
    }

    private static bool SawRequest(string journal, string command)
    {
        try
        {
            using (var stream = new FileStream(journal, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                    if (line == command) return true;
                return false;
            }
        }
        catch (FileNotFoundException)
        {
            return false;
        }
    }

    private static void CheckTypingSession(string executable, string audit)
    {
        var posted = new ConcurrentQueue<Action>();
        var frames = new List<TypingPresentation>();
        var errors = new List<string>();
        using (var client = StartProbe(executable, audit))
        {
            client.CheckProtocol();
            var session = new TypingSessionController(posted.Enqueue, frames.Add, (notice, lost) =>
            { if (notice.Length != 0) errors.Add(notice); });
            session.Bind(client, Attempt("first"));
            session.Input("typing-key", "A", "a", new object[] { "text", "a" });
            session.Poll("EN");
            Require(frames.Count == 0, "a waiting engine does not block or present typing prematurely");
            File.WriteAllText(audit + ".allow-a", "");
            client.Call("configure");

            session.Physical("E", new object[] { "key", "E", "pressed", true });
            Require(SpinWait.SpinUntil(() =>
            {
                Action apply;
                while (posted.TryDequeue(out apply)) apply();
                return frames.Count == 2;
            }, 2500), "the queued frames reach the presentation thread");
            Require(frames.Count == 2 && frames[0].PhysicalKey == "A" && frames[1].PhysicalKey == "E" &&
                frames.Select(frame => frame.Snapshot.I("progressDone")).SequenceEqual(new[] { 1, 2 }),
                "physical input follows the previous textual input");

            session.Input("typing-key", "B", "b", new object[] { "text", "b" });
            session.Bind(client, Attempt("second"));
            File.WriteAllText(audit + ".allow-b", "");
            bool started = false, finished = false;
            session.Start(client, "typing-start", new object[0], initial =>
            {
                session.Bind(client, initial);
                started = initial.S("id") == "second";
                session.Finish("EN", true, response => finished = response != null &&
                    response.Value.D("state").S("id") == "second");
            }, delegate { throw new InvalidOperationException("The new session failed."); });
            var deadline = Stopwatch.StartNew();
            while (!finished && deadline.ElapsedMilliseconds < 3000)
            {
                Action apply;
                while (posted.TryDequeue(out apply)) apply();
                Thread.Sleep(10);
            }
            Require(started && finished && frames.Count == 2 && errors.SequenceEqual(new[] { "accuracy storage" }),
                "a retired attempt does not repaint the new one; an accuracy warning still delivers the result once");
        }
        Require(File.ReadAllLines(audit).SequenceEqual(new[] { "hello", "typing-key", "configure", "typing-physical",
            "typing-key", "typing-start", "typing-stop", "typing-result" }), "FIFO engine requests without redundant polls");
    }

    private static void CheckPhysicalBehindPoll(string executable, string audit)
    {
        var posted = new ConcurrentQueue<Action>();
        var frames = new List<TypingPresentation>();
        bool lost = false;
        using (var client = StartProbe(executable, audit))
        {
            var session = new TypingSessionController(posted.Enqueue, frames.Add, (notice, disconnected) => lost |= disconnected);
            session.Bind(client, Attempt("first"));
            session.Poll("EN");
            Require(SpinWait.SpinUntil(() => SawRequest(audit, "typing-state"), 2500),
                "the owned peer is holding an ordinary poll");
            var elapsed = Stopwatch.StartNew();
            session.Physical("E", new object[] { "key", "E", "pressed", true });
            session.Input("typing-key", "E", "e", new object[] { "text", "e" });
            Require(elapsed.ElapsedMilliseconds < 150, "the native entry point does not wait");
            Thread.Sleep(350);
            Require(!lost && !client.NeedsReconnect, "a queued key cannot disconnect an otherwise healthy engine");
            File.WriteAllText(audit + ".allow-e", "");
            File.WriteAllText(audit + ".allow-poll", "");
            Require(SpinWait.SpinUntil(() =>
            {
                Action apply;
                while (posted.TryDequeue(out apply)) apply();
                return frames.Count == 3;
            }, 2500), "the queued poll, physical event and composition reach the presentation thread");
            Require(frames.Select(frame => frame.Snapshot.I("progressDone")).SequenceEqual(new[] { 0, 1, 2 }),
                "text follows its physical event even when the previous poll was delayed");
        }
        Require(File.ReadAllLines(audit).SequenceEqual(new[] { "typing-state", "typing-physical", "typing-key" }),
            "each queued event reaches the engine once");
    }

    private static void CheckPracticeInput(string executable, string audit, string prefix)
    {
        var posted = new ConcurrentQueue<Action>();
        var frames = new List<string>();
        Action<Data> present = snapshot => frames.Add(snapshot.S("marker"));
        Action pump = delegate
        {
            Action apply;
            while (posted.TryDequeue(out apply)) apply();
        };
        using (var client = StartProbe(executable, audit))
        {
            var input = new PracticeInputPresentation(posted.Enqueue,
                (problem, disconnected) => { throw new InvalidOperationException(problem); }, delegate { });
            string key = prefix + "-key";
            string poll = prefix + "-state";
            input.Send(client, key, new object[] { "marker", "first", "delay", true }, present);
            Require(SpinWait.SpinUntil(() => SawRequest(audit, key), 2500),
                "the owned peer is holding a live or shortcut input reply");
            var elapsed = Stopwatch.StartNew();
            input.Send(client, poll, new object[] { "marker", "redundant" }, present, true);
            input.Send(client, key, new object[] { "marker", "second" }, present);
            pump();
            Require(elapsed.ElapsedMilliseconds < 500 && frames.Count == 0,
                "the calling thread stays responsive without presenting an incomplete request");
            File.WriteAllText(audit + ".allow-first", "");
            Require(SpinWait.SpinUntil(() => { pump(); return frames.Count == 2; }, 2500) &&
                frames.SequenceEqual(new[] { "first", "second" }), "input is presented in wire order");

            input.Send(client, poll, new object[] { "marker", "old-poll", "delay", true }, present, true);
            Require(SpinWait.SpinUntil(() => SawRequest(audit, poll), 2500),
                "the owned peer is holding an ordinary live or shortcut poll");
            input.Send(client, key, new object[] { "marker", "old-input" }, present);
            input.Reset();
            input.Send(client, key, new object[] { "marker", "current" }, present);
            File.WriteAllText(audit + ".allow-old-poll", "");
            Require(SpinWait.SpinUntil(() => { pump(); return frames.Count >= 3; }, 2500) &&
                frames.SequenceEqual(new[] { "first", "second", "current" }),
                "a retired view cannot display its delayed poll or key");
            Require(File.ReadAllLines(audit).SequenceEqual(new[] { key, key, poll, key, key }),
                "the wire preserves accepted inputs and only sends one poll");
        }
    }

    private static Data Attempt(string id)
    {
        return new Data(new Dictionary<string, object> { { "id", id } });
    }

    private static int RunChild(string audit)
    {
        // The shipped engine speaks UTF-8 bytes over the pipes irrespective
        // of the inherited Windows console code page. Do the same here.
        var utf8 = new UTF8Encoding(false, true);
        using (var input = new StreamReader(Console.OpenStandardInput(), utf8, true))
        using (var output = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true })
        {
            const string ok = "{\"ok\":true,\"value\":";
            var serializer = new JavaScriptSerializer();
            string attempt = "first";
            int position = 0;
            string line;
            while ((line = input.ReadLine()) != null)
            {
                if (String.IsNullOrWhiteSpace(line)) continue;
                var request = new Data(serializer.DeserializeObject(line));
                string operation = request.S("command");
                Require(operation.Length != 0, "Expected the actual request bytes; received " +
                    BitConverter.ToString(utf8.GetBytes(line)));
                using (var journal = new FileStream(audit, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                using (var writer = new StreamWriter(journal, utf8))
                    writer.WriteLine(operation);
                if (operation == "lab-start") Thread.Sleep(15000);
                if (operation == "hello")
                {
                    output.WriteLine(ok + "{\"protocolVersion\":1,\"capabilities\":[\"typing-input-outcome\"]}}");
                    continue;
                }
                if (operation == "typing-key")
                {
                    string text = request.S("text");
                    if (text == "hang") Thread.Sleep(15000);
                    else
                        while (!File.Exists(audit + ".allow-" + text)) Thread.Sleep(10);
                    position++;
                }
                if (operation == "typing-state")
                    while (!File.Exists(audit + ".allow-poll")) Thread.Sleep(10);
                if (operation == "typing-physical") position++;
                if (operation == "typing-start") { attempt = "second"; position = 0; }
                if (operation == "lab-key" || operation == "lab-state" ||
                    operation == "shortcut-key" || operation == "shortcut-state")
                {
                    string marker = request.S("marker");
                    if (request.B("delay"))
                        while (!File.Exists(audit + ".allow-" + marker)) Thread.Sleep(10);
                    output.WriteLine(ok + serializer.Serialize(new { marker }) + "}");
                    continue;
                }
                if (operation.StartsWith("typing-", StringComparison.Ordinal))
                {
                    string snapshot = "{\"id\":\"" + attempt + "\",\"progressDone\":" + position +
                        ",\"consumePhysical\":true}";
                    string notice = operation == "typing-stop" ? ",\"storageError\":\"accuracy storage\"" : "";
                    output.WriteLine(ok + (operation == "typing-result" ? "{\"state\":" + snapshot + "}" : snapshot) +
                        notice + "}");
                }
                else output.WriteLine(ok + "{\"operation\":\"" + operation + "\"}}");
            }
        }
        return 0;
    }
}
