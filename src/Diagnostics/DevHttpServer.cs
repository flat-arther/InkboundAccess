using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace InkboundAccess.Diagnostics
{
    // No Unity calls here. The socket thread only parses HTTP and waits for Tick to dispatch work.
    internal sealed class DevHttpServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly string _token;
        private readonly Func<string, string, string, Func<string>> _handle;
        private readonly Action<Exception> _log;
        private readonly ConcurrentQueue<Job> _jobs = new ConcurrentQueue<Job>();
        private readonly object _gate = new object();
        private bool _stopped;
        private Job _running;
        private TcpClient _active;
        private readonly int _timeout;
        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        private sealed class Job
        {
            public string Method, Target, Body;
            public int State; // 0 queued, 1 executing, 2 cancelled
            public DateTime Deadline;
            public Func<string> Poll;
            public readonly TaskCompletionSource<string> Reply = new TaskCompletionSource<string>();
        }

        public DevHttpServer(int port, string token, Func<string, string, string, string> handle,
            Action<Exception> log, int timeoutMilliseconds = 15000)
            : this(port, token, (method, target, body) => () => handle(method, target, body), log, timeoutMilliseconds) { }

        public DevHttpServer(int port, string token, Func<string, string, string, Func<string>> handle,
            Action<Exception> log, int timeoutMilliseconds = 15000)
        {
            _token = token;
            _handle = handle;
            _log = log;
            _timeout = timeoutMilliseconds;
            _listener = new TcpListener(IPAddress.Loopback, port);
            _listener.Start(8);
            new Thread(Loop) { IsBackground = true, Name = "InkboundAccess.DevServer" }.Start();
        }

        // Called only by the game-thread ticker, one request per frame.
        public void Tick()
        {
            var job = _running;
            if (job == null)
            {
                if (!_jobs.TryDequeue(out job)) return;
                if (DateTime.UtcNow >= job.Deadline || Interlocked.CompareExchange(ref job.State, 1, 0) != 0)
                {
                    job.Reply.TrySetResult(null);
                    return;
                }
                _running = job;
            }
            try
            {
                if (DateTime.UtcNow >= job.Deadline)
                {
                    job.Reply.TrySetResult(null);
                    _running = null;
                    return;
                }
                if (job.Poll == null) job.Poll = _handle(job.Method, job.Target, job.Body);
                string result = job.Poll();
                if (result == null) return;
                job.Reply.TrySetResult(result);
                _running = null;
            }
            catch (Exception e)
            {
                job.Reply.TrySetException(e);
                _running = null;
            }
        }

        private void Loop()
        {
            while (true)
            {
                TcpClient client = null;
                try
                {
                    client = _listener.AcceptTcpClient();
                    lock (_gate)
                    {
                        if (_stopped) { client.Close(); return; }
                        _active = client;
                    }
                    client.ReceiveTimeout = 5000;
                    client.SendTimeout = 5000;
                    Serve(client.GetStream());
                }
                catch (Exception e)
                {
                    lock (_gate) { if (_stopped) return; }
                    // Malformed requests and disconnected clients must not end the listener.
                    if (!(e is IOException) && !(e is SocketException)) _log(e);
                }
                finally
                {
                    lock (_gate) _active = null;
                    client?.Close();
                }
            }
        }

        private void Serve(NetworkStream stream)
        {
            var header = new StringBuilder();
            while (!header.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
            {
                int value = stream.ReadByte();
                if (value < 0) return;
                header.Append((char)value);
                if (header.Length > 8192) { Send(stream, 431, "Headers exceed 8 KiB."); return; }
            }
            var lines = header.ToString().Split(new[] { "\r\n" }, StringSplitOptions.None);
            var first = lines[0].Split(' ');
            if (first.Length != 3 || !first[1].StartsWith("/", StringComparison.Ordinal))
            { Send(stream, 400, "Expected an HTTP request target."); return; }
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < lines.Length && lines[i].Length != 0; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon <= 0 || headers.ContainsKey(lines[i].Substring(0, colon)))
                { Send(stream, 400, "Invalid or duplicate header."); return; }
                headers.Add(lines[i].Substring(0, colon), lines[i].Substring(colon + 1).Trim());
            }
            if (headers.ContainsKey("Origin") || (_token != null &&
                (!headers.TryGetValue("Authorization", out var auth) || auth != "Bearer " + _token)))
            { Send(stream, 403, "A local session bearer token is required; browser origins are refused."); return; }
            if (first[0] != "GET" && first[0] != "POST")
            { Send(stream, 405, "Use GET or POST."); return; }
            int length = 0;
            if (headers.ContainsKey("Transfer-Encoding") ||
                (headers.TryGetValue("Content-Length", out var size) &&
                    (!int.TryParse(size, NumberStyles.None, CultureInfo.InvariantCulture, out length) || length > 2097152)))
            { Send(stream, 413, "Use Content-Length with a body of at most 2 MiB."); return; }
            if (headers.TryGetValue("Expect", out var expect) && expect == "100-continue")
            {
                var interim = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                stream.Write(interim, 0, interim.Length);
            }
            var bytes = new byte[length];
            int offset = 0;
            while (offset < length)
            {
                int count = stream.Read(bytes, offset, length - offset);
                if (count == 0) return;
                offset += count;
            }
            var job = new Job { Method = first[0], Target = first[1], Body = Encoding.UTF8.GetString(bytes),
                Deadline = DateTime.UtcNow.AddMilliseconds(_timeout) };
            lock (_gate)
            {
                if (_stopped) return;
                _jobs.Enqueue(job);
            }
            try
            {
                if (!job.Reply.Task.Wait(_timeout) || job.Reply.Task.Result == null)
                {
                    Interlocked.CompareExchange(ref job.State, 2, 0);
                    Send(stream, 504, "Game thread timed out. Queued work was cancelled; executing code cannot be interrupted. Inspect before retrying.");
                }
                else Send(stream, 200, job.Reply.Task.Result, true);
            }
            catch (AggregateException) { Send(stream, 500, "Request failed; inspect the game log."); }
        }

        private static void Send(Stream stream, int status, string body, bool json = false)
        {
            byte[] content = Encoding.UTF8.GetBytes(body);
            byte[] headers = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + (status == 200 ? " OK" : " Error") +
                "\r\nContent-Type: " + (json ? "application/json" : "text/plain") +
                "; charset=utf-8\r\nCache-Control: no-store\r\nConnection: close\r\nContent-Length: " + content.Length + "\r\n\r\n");
            stream.Write(headers, 0, headers.Length);
            stream.Write(content, 0, content.Length);
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _stopped = true;
                _listener.Stop();
                _active?.Close();
                _running?.Reply.TrySetResult(null);
                _running = null;
                while (_jobs.TryDequeue(out var job))
                {
                    Interlocked.CompareExchange(ref job.State, 2, 0);
                    job.Reply.TrySetResult(null);
                }
            }
            // Never join here: the socket thread may be waiting for Unity's thread.
        }
    }
}
