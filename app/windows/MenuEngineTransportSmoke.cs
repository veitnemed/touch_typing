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
            CheckPhysicalTimeout(executable, Path.Combine(args[0], "physical-timeout-requests.txt"));
            Console.WriteLine("PASS .NET Framework client: ordered typing, stale replies, bounded native gate and no replay.");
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

            var consumed = session.Physical("E", new object[] { "key", "E", "pressed", true });
            Require(consumed, "the native filter sees the actual consume decision");
            Require(frames.Count == 2 && frames[0].PhysicalKey == "A" && frames[1].PhysicalKey == "E" &&
                frames.Select(frame => frame.Snapshot.I("progressDone")).SequenceEqual(new[] { 1, 2 }),
                "draining a native gate presents earlier textual input first");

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

    private static void CheckPhysicalTimeout(string executable, string audit)
    {
        var posted = new ConcurrentQueue<Action>();
        bool lost = false;
        using (var client = StartProbe(executable, audit))
        {
            var session = new TypingSessionController(posted.Enqueue, delegate { }, (notice, disconnected) => lost |= disconnected);
            session.Bind(client, Attempt("first"));
            session.Input("typing-key", "H", "hang", new object[] { "text", "hang" });
            Require(SpinWait.SpinUntil(() => File.Exists(audit) && File.ReadAllText(audit).Contains("typing-key"), 2500),
                "the owned peer has accepted its intentionally stalled text request");
            var elapsed = Stopwatch.StartNew();
            Require(session.Physical("E", new object[] { "key", "E", "pressed", true }) &&
                    elapsed.ElapsedMilliseconds < 1500 && lost && client.NeedsReconnect,
                "a stalled text request cannot freeze the native filter or be replayed");
        }
        Require(File.ReadAllLines(audit).SequenceEqual(new[] { "typing-key" }),
            "a physical gate queued behind an expired connection is not sent");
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
                File.AppendAllLines(audit, new[] { operation });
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
                if (operation == "typing-physical") position++;
                if (operation == "typing-start") { attempt = "second"; position = 0; }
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
