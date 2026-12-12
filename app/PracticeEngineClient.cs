using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace TouchTypingStudio
{
    internal sealed class Data
    {
        private readonly object value;
        public static readonly Data Empty = new Data(null);
        public Data(object value) { this.value = value; }
        public bool Exists { get { return value != null; } }

        public Data D(string key)
        {
            var fields = value as Dictionary<string, object>;
            object item;
            return fields != null && fields.TryGetValue(key, out item) ? new Data(item) : Empty;
        }

        public string S(string key, string fallback = "") { return D(key).Value(fallback); }
        public string Value(string fallback = "")
        { return value == null ? fallback : Convert.ToString(value, CultureInfo.InvariantCulture); }

        public int I(string key, int fallback = 0) { return D(key).Integer(fallback); }
        public int Integer(int fallback = 0)
        {
            int number;
            return int.TryParse(Value(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number) ? number : fallback;
        }

        public double N(string key, double fallback = 0) { return D(key).Number(fallback); }
        public double Number(double fallback = 0)
        {
            double number;
            return double.TryParse(Value(), NumberStyles.Float, CultureInfo.InvariantCulture, out number) ? number : fallback;
        }

        public bool B(string key, bool fallback = false)
        {
            bool result;
            return bool.TryParse(S(key), out result) ? result : fallback;
        }

        internal bool Same(Data other) { return SameValue(value, other == null ? null : other.value); }
        private static bool SameValue(object a, object b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null) return false;
            var da = a as Dictionary<string, object>; var db = b as Dictionary<string, object>;
            if (da != null || db != null)
            {
                if (da == null || db == null || da.Count != db.Count) return false;
                foreach (var item in da) { object other; if (!db.TryGetValue(item.Key, out other) || !SameValue(item.Value, other)) return false; }
                return true;
            }
            var aa = a as object[]; var ab = b as object[];
            if (aa != null || ab != null)
            {
                if (aa == null || ab == null || aa.Length != ab.Length) return false;
                for (int i = 0; i < aa.Length; i++) if (!SameValue(aa[i], ab[i])) return false;
                return true;
            }
            return a.Equals(b);
        }

        public IEnumerable<Data> Items(string key) { return D(key).Items(); }
        public IEnumerable<Data> Items()
        {
            var items = value as object[];
            return items == null ? Enumerable.Empty<Data>() : items.Select(item => new Data(item));
        }
    }

    internal sealed class PracticeEngineReply
    {
        internal readonly Data Value;
        internal readonly string Notice;

        internal PracticeEngineReply(Data value, string notice)
        {
            Value = value;
            Notice = notice;
        }
    }

    internal sealed class PracticeEngineClient : IDisposable
    {
        private const int RequestTimeoutMs = 4000;
        private const string DisconnectedMessage = "Связь с учебным движком потеряна. Повторите запуск из меню.";
        private const string TimeoutMessage = "Учебный движок не ответил. Повторите запуск из меню.";
        private readonly Process process;
        private readonly StreamWriter input;
        private readonly Thread worker;
        private readonly object gate = new object();
        private readonly Queue<PendingRequest> queue = new Queue<PendingRequest>();
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 12 * 1024 * 1024 };
        private PendingRequest current;
        private volatile bool disconnected, closing;
        public string Notice { get; private set; }
        public bool NeedsReconnect { get { return disconnected || closing || process.HasExited; } }

        private sealed class PendingRequest
        {
            internal readonly string Command;
            internal readonly object[] Fields;
            internal readonly int Timeout;
            internal readonly TaskCompletionSource<PracticeEngineReply> Result =
                new TaskCompletionSource<PracticeEngineReply>(TaskCreationOptions.RunContinuationsAsynchronously);
            internal Timer Deadline;

            internal PendingRequest(string command, int timeout, object[] fields)
            {
                Command = command;
                Fields = fields;
                Timeout = timeout;
            }

            internal void Finish(PracticeEngineReply value, Exception error)
            {
                if (Deadline != null) Deadline.Dispose();
                if (error == null) Result.TrySetResult(value);
                else Result.TrySetException(error);
            }
        }

        public PracticeEngineClient(string executable, bool verify)
        {
            if (!File.Exists(executable)) throw new FileNotFoundException("Распакуйте архив целиком. Рядом с приложением нужна папка engine.");
            process = Process.Start(new ProcessStartInfo
            {
                FileName = executable, Arguments = verify ? "--verify" : "", CreateNoWindow = true,
                UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8, WorkingDirectory = Path.GetDirectoryName(executable)
            });
            input = new StreamWriter(process.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true };
            Notice = "";
            worker = new Thread(Run) { IsBackground = true, Name = "Nabirashka engine transport" };
            worker.Start();
        }

        internal void CheckProtocol()
        {
            Data response;
            try { response = Call("hello"); }
            catch (InvalidOperationException error)
            {
                throw new IOException("Версии интерфейса и учебного движка несовместимы. Распакуйте приложение целиком.", error);
            }
            if (response.I("protocolVersion") != 1 || !response.Items("capabilities").Any(item => item.Value() == "typing-input-outcome"))
                throw new IOException("Версии интерфейса и учебного движка несовместимы. Распакуйте приложение целиком.");
        }

        public Data Call(string command, params object[] fields)
        {
            var reply = Wait(CallAsync(command, fields), RequestTimeoutMs);
            Notice = reply.Notice;
            return reply.Value;
        }

        internal Task<PracticeEngineReply> CallAsync(string command, params object[] fields)
        {
            return CallAsync(command, RequestTimeoutMs, fields);
        }

        internal Task<PracticeEngineReply> CallAsync(string command, int timeout, params object[] fields)
        {
            return Enqueue(command, timeout, fields).Result.Task;
        }

        internal PracticeEngineReply Wait(Task<PracticeEngineReply> pending, int timeout)
        {
            try
            {
                if (!pending.Wait(timeout)) Disconnect(new IOException(TimeoutMessage), pending);
            }
            catch (AggregateException) { } // GetResult below preserves the original error.
            return pending.GetAwaiter().GetResult();
        }

        private PendingRequest Enqueue(string command, int timeout, object[] fields)
        {
            var request = new PendingRequest(command, timeout, fields);
            lock (gate)
            {
                if (disconnected || closing)
                {
                    request.Finish(null, new IOException(DisconnectedMessage));
                    return request;
                }
                queue.Enqueue(request);
                Monitor.Pulse(gate);
            }
            return request;
        }

        private void Run()
        {
            try
            {
                while (true)
                {
                    PendingRequest request;
                    lock (gate)
                    {
                        while (queue.Count == 0 && !disconnected && !closing) Monitor.Wait(gate);
                        if (disconnected || queue.Count == 0) return;
                        current = request = queue.Dequeue();
                        request.Deadline = new Timer(delegate { Disconnect(new IOException(TimeoutMessage), request.Result.Task); },
                            null, request.Timeout, Timeout.Infinite);
                    }
                    var message = new Dictionary<string, object> { { "command", request.Command } };
                    for (int i = 0; i < request.Fields.Length; i += 2)
                        message.Add((string)request.Fields[i], request.Fields[i + 1]);
                    input.WriteLine(json.Serialize(message));
                    var response = process.StandardOutput.ReadLine();
                    if (response == null) throw new IOException("Учебный движок завершился. Повторите запуск из меню.");
                    Data reply;
                    try { reply = new Data(json.DeserializeObject(response)); }
                    catch (Exception error)
                    {
                        if (!(error is ArgumentException || error is InvalidOperationException)) throw;
                        throw new IOException("Ответ учебного движка повреждён. Повторите запуск из меню.", error);
                    }
                    if (!reply.D("ok").Exists) throw new IOException("Учебный движок вернул неполный ответ.");
                    lock (gate)
                    {
                        current = null;
                        request.Finish(new PracticeEngineReply(reply.D("value"), reply.S("storageError")),
                            reply.B("ok") ? null : new InvalidOperationException(reply.S("error", "Не удалось выполнить действие.")));
                    }
                }
            }
            catch (Exception error)
            {
                Disconnect(error as IOException ?? new IOException(DisconnectedMessage, error));
            }
            finally
            {
                try { input.Dispose(); }
                catch (IOException) { }
            }
        }

        private void Disconnect(IOException error, Task timedOut = null)
        {
            lock (gate)
            {
                if (disconnected || timedOut != null && timedOut.IsCompleted) return;
                disconnected = true;
                if (current != null) current.Finish(null, error);
                foreach (var request in queue) request.Finish(null, error);
                queue.Clear();
                Monitor.PulseAll(gate);
            }
            // Stopping the owned child unblocks the pipe without holding up an input event.
            Task.Run((Action)KillChild);
        }

        private void KillChild()
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (closing) return;
                closing = true;
                Monitor.PulseAll(gate);
            }
            try
            {
                if (!worker.Join(400))
                {
                    Disconnect(new IOException(DisconnectedMessage));
                    KillChild();
                    worker.Join(400);
                }
                if (!process.WaitForExit(800)) KillChild();
            }
            catch (InvalidOperationException) { }
            finally
            {
                process.Dispose();
            }
        }
    }
}
