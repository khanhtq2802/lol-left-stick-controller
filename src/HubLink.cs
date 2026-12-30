using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace LeftStick
{
    /// <summary>
    /// The connection to LOL Hub, which shows the status and the settings of this app. The C# version
    /// of hubLink.cjs in the other apps. The messages are JSON, one per line.
    /// </summary>
    public sealed class HubLink
    {
        private const int RetryInterval = 1000;
        // long enough for the hub to update itself, which ends the connection for a moment
        private const int LostAfter = 30000;

        private readonly string pipeName = Environment.GetEnvironmentVariable("LOL_HUB_PIPE");
        private readonly string app = Environment.GetEnvironmentVariable("LOL_HUB_APP");
        private readonly Action<string, object> onSet;
        private readonly Action<bool> onChange;
        private readonly object sync = new object();
        private Stream stream;
        private string panel;

        /// <param name="onChange">false: there is no hub (any more), the app needs its own tray icon</param>
        public HubLink(Action<string, object> onSet, Action<bool> onChange)
        {
            this.onSet = onSet;
            this.onChange = onChange;
        }

        public void Start()
        {
            if (string.IsNullOrEmpty(pipeName) || string.IsNullOrEmpty(app)) onChange(false);
            else new Thread(Run) { IsBackground = true }.Start();
        }

        public void Show(object next)
        {
            string json = new JavaScriptSerializer().Serialize(next);
            lock (sync)
            {
                if (json == panel) return;
                panel = json;
                SendPanel();
            }
        }

        private void SendPanel()
        {
            if (panel != null) Send("{\"type\":\"panel\",\"panel\":" + panel + "}");
        }

        private void Send(string line)
        {
            if (stream == null) return;
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
            }
            catch (Exception)
            {
                // closed, the reading side connects again
                stream = null;
            }
        }

        private void Run()
        {
            var json = new JavaScriptSerializer();
            string name = pipeName.Substring(pipeName.LastIndexOf('\\') + 1);
            DateTime lastSeen = DateTime.UtcNow;
            bool lost = false;
            for (;;)
            {
                try
                {
                    using (var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous))
                    {
                        pipe.Connect(RetryInterval);
                        lock (sync)
                        {
                            stream = pipe;
                            Send(json.Serialize(new { type = "hello", app = app }));
                            SendPanel();
                        }
                        lost = false;
                        onChange(true);
                        var reader = new StreamReader(pipe, new UTF8Encoding(false));
                        string line;
                        while ((line = reader.ReadLine()) != null) Receive(json, line);
                    }
                }
                catch (Exception error)
                {
                    if (!(error is IOException || error is TimeoutException || error is UnauthorizedAccessException
                        || error is ObjectDisposedException || error is InvalidOperationException)) throw;
                }
                lock (sync)
                {
                    if (stream != null) lastSeen = DateTime.UtcNow;
                    stream = null;
                }
                if (!lost && (DateTime.UtcNow - lastSeen).TotalMilliseconds > LostAfter)
                {
                    lost = true;
                    onChange(false);
                }
                Thread.Sleep(RetryInterval);
            }
        }

        private void Receive(JavaScriptSerializer json, string line)
        {
            Dictionary<string, object> message;
            try
            {
                message = json.DeserializeObject(line) as Dictionary<string, object>;
            }
            catch (ArgumentException)
            {
                return;
            }
            object type, id, value;
            if (message == null || !message.TryGetValue("type", out type) || !"set".Equals(type)) return;
            message.TryGetValue("id", out id);
            message.TryGetValue("value", out value);
            onSet(id as string, value);
        }
    }
}
