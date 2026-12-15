using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace TouchTypingStudio
{
    // The transport performs requests in order. Apply its completed replies in
    // the same order, even if worker continuations reach the dispatcher out of order.
    internal sealed class PracticeInputPresentation
    {
        private readonly Queue<PendingReply> pending = new Queue<PendingReply>();
        private readonly Action<Action> dispatch;
        private readonly Action<string, bool> failure;
        private readonly Action<string> warning;
        private int generation;
        private bool draining;

        private sealed class PendingReply
        {
            public Task<PracticeEngineReply> Result;
            public Action<Data> Receive;
        }

        internal PracticeInputPresentation(Action<Action> dispatch, Action<string, bool> failure, Action<string> warning)
        {
            this.dispatch = dispatch;
            this.failure = failure;
            this.warning = warning;
        }

        internal void Reset()
        {
            generation++;
            pending.Clear();
        }

        internal void Send(PracticeEngineClient engine, string command, object[] fields, Action<Data> receive, bool poll = false)
        {
            if (poll && pending.Count != 0) return;
            int epoch = generation;
            var task = engine.CallAsync(command, fields);
            pending.Enqueue(new PendingReply { Result = task, Receive = receive });
            task.ContinueWith(completed =>
            {
                if (completed.IsFaulted) { var observed = completed.Exception; }
                dispatch(delegate { if (epoch == generation) Drain(engine, epoch); });
            }, TaskScheduler.Default);
        }

        private void Drain(PracticeEngineClient engine, int epoch)
        {
            if (draining) return;
            draining = true;
            try
            {
                while (epoch == generation && pending.Count != 0 && pending.Peek().Result.IsCompleted)
                {
                    var message = pending.Dequeue();
                    PracticeEngineReply reply;
                    try { reply = message.Result.GetAwaiter().GetResult(); }
                    catch (Exception error)
                    {
                        if (!(error is IOException || error is InvalidOperationException || error is ArgumentException)) throw;
                        failure(error.Message, engine.NeedsReconnect);
                        continue;
                    }
                    message.Receive(reply.Value);
                    if (!string.IsNullOrEmpty(reply.Notice)) warning(reply.Notice);
                }
            }
            finally { draining = false; }
        }
    }
}
