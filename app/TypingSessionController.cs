using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace TouchTypingStudio
{
    internal sealed class TypingPresentation
    {
        internal readonly Data Snapshot;
        internal readonly string PhysicalKey;
        internal readonly bool IsInput, BareSpace, SubmittedLine;

        internal TypingPresentation(Data snapshot, string physicalKey = "", bool isInput = false,
            bool bareSpace = false, bool submittedLine = false)
        {
            Snapshot = snapshot;
            var outcome = snapshot.D("inputOutcome");
            PhysicalKey = outcome.S("physicalKey", physicalKey);
            IsInput = isInput;
            BareSpace = bareSpace;
            SubmittedLine = submittedLine;
        }
    }

    // Called on the presentation thread. The engine serializes actual requests;
    // this queue also applies the replies in order if native input needs one now.
    internal sealed class TypingSessionController
    {
        private const int NativeGateTimeoutMs = 180;
        private readonly Queue<PresentationRequest> pending = new Queue<PresentationRequest>();
        private readonly Action<Action> dispatch;
        private readonly Action<TypingPresentation> display;
        private readonly Action<string, bool> notice;
        private PracticeEngineClient engine;
        private string attempt;
        private int generation;
        private bool draining;
        internal bool Starting { get; private set; }
        internal bool Ending { get; private set; }

        private sealed class PresentationRequest
        {
            internal readonly string Command;
            internal readonly Task<PracticeEngineReply> Reply;
            internal readonly Action<PracticeEngineReply> Apply;

            internal PresentationRequest(string command, Task<PracticeEngineReply> reply, Action<PracticeEngineReply> apply)
            {
                Command = command;
                Reply = reply;
                Apply = apply;
            }
        }

        internal TypingSessionController(Action<Action> dispatch, Action<TypingPresentation> display, Action<string, bool> notice)
        {
            this.dispatch = dispatch;
            this.display = display;
            this.notice = notice;
        }

        internal void Bind(PracticeEngineClient client, Data snapshot)
        {
            Reset();
            engine = client;
            attempt = snapshot.S("id");
        }

        internal void Reset()
        {
            generation++;
            pending.Clear();
            engine = null;
            attempt = null;
            Starting = false;
            Ending = false;
        }

        internal void Start(PracticeEngineClient client, string command, object[] fields,
            Action<Data> accepted, Action failed)
        {
            if (Starting || Ending) return;
            engine = client;
            Starting = true;
            Send(command, fields, reply =>
            {
                Starting = false;
                if (reply != null && reply.Value.S("id").Length != 0) accepted(reply.Value);
                else failed();
            });
        }

        internal void AbandonStart(string layout)
        {
            if (!Starting) return;
            Send("typing-suspend", new object[] { "layout", layout }, delegate { });
            Reset();
        }

        internal bool HasPending(string command)
        {
            return pending.Any(request => request.Command == command);
        }

        private bool OwnsSnapshot(Data snapshot)
        {
            return snapshot.Exists && !string.IsNullOrEmpty(attempt) && snapshot.S("id") == attempt;
        }

        private void Track(string command, Task<PracticeEngineReply> reply, Action<PracticeEngineReply> apply)
        {
            var epoch = generation;
            pending.Enqueue(new PresentationRequest(command, reply, apply));
            reply.ContinueWith(task =>
            {
                // Observe a failed task even if its session has since been replaced.
                if (task.IsFaulted) { var ignored = task.Exception; }
                dispatch(delegate { if (epoch == generation) Drain(); });
            }, TaskScheduler.Default);
        }

        internal void Drain()
        {
            if (draining || engine == null) return;
            draining = true;
            var epoch = generation;
            try
            {
                while (epoch == generation && pending.Count != 0 && pending.Peek().Reply.IsCompleted)
                {
                    var message = pending.Dequeue();
                    PracticeEngineReply reply = null;
                    try { reply = message.Reply.GetAwaiter().GetResult(); }
                    catch (Exception error)
                    {
                        if (!(error is IOException || error is InvalidOperationException || error is ArgumentException)) throw;
                        notice(error.Message, engine.NeedsReconnect);
                    }
                    if (epoch != generation) return;
                    if (reply != null) notice(reply.Notice, false);
                    message.Apply(reply);
                }
            }
            finally { draining = false; }
        }

        internal void Poll(string layout)
        {
            if (engine == null || Starting || Ending || pending.Count != 0) return;
            Snapshot("typing-state", new object[] { "layout", layout },
                snapshot => display(new TypingPresentation(snapshot)));
        }

        internal void Input(string command, string physicalKey, string text, object[] fields)
        {
            if (engine == null || Ending) return;
            Snapshot(command, fields, snapshot =>
                display(new TypingPresentation(snapshot, physicalKey, true, text == " ", text == "\n")));
        }

        internal bool Physical(string physicalKey, object[] fields)
        {
            if (engine == null || Ending) return true;
            int epoch = generation;
            var client = engine;
            var reply = client.CallAsync("typing-physical", NativeGateTimeoutMs, fields);
            Track("typing-physical", reply, response =>
            {
                if (response != null && OwnsSnapshot(response.Value))
                    display(new TypingPresentation(response.Value, physicalKey, true));
            });
            PracticeEngineReply responseNow = null;
            try { responseNow = client.Wait(reply, NativeGateTimeoutMs); }
            catch (Exception error)
            {
                if (!(error is IOException || error is InvalidOperationException || error is ArgumentException)) throw;
            }
            Drain();
            return responseNow == null || epoch != generation || Ending || !OwnsSnapshot(responseNow.Value) ||
                responseNow.Value.B("consumePhysical");
        }

        internal void Snapshot(string command, object[] fields, Action<Data> accepted, Action failed = null)
        {
            Send(command, fields, response =>
            {
                if (response != null && OwnsSnapshot(response.Value)) accepted(response.Value);
                else if (failed != null) failed();
            });
        }

        internal void Send(string command, object[] fields, Action<PracticeEngineReply> applied)
        {
            if (engine == null) { applied(null); return; }
            Track(command, engine.CallAsync(command, fields), applied);
        }

        internal void Finish(string layout, bool showResult, Action<PracticeEngineReply> complete)
        {
            if (Ending) return;
            Ending = true;
            var fields = new object[] { "layout", layout };
            Action<PracticeEngineReply> ended = response =>
            {
                Ending = false;
                complete(response);
            };
            if (showResult)
                Send("typing-stop", fields, response =>
                {
                    if (response == null || response.Notice.Length != 0 || !OwnsSnapshot(response.Value))
                    { ended(null); return; }
                    Send("typing-result", fields, result =>
                        ended(result != null && OwnsSnapshot(result.Value.D("state")) ? result : null));
                });
            else Send("typing-suspend", fields, response =>
                ended(response != null && OwnsSnapshot(response.Value) ? response : null));
        }
    }
}
