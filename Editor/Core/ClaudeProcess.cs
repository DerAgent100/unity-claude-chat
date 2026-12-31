using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace DerAgent100.ClaudeChat
{
    public sealed class ClaudeProcess : ITransport
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        readonly Process process;
        readonly ConcurrentQueue<string> lines = new ConcurrentQueue<string>();
        readonly StringBuilder errors = new StringBuilder();
        readonly Thread reader;

        ClaudeProcess(Process process)
        {
            this.process = process;
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data == null) return;
                lock (errors) if (errors.Length < 4000) errors.AppendLine(e.Data);
            };
            process.BeginErrorReadLine();
            reader = new Thread(Read) { IsBackground = true };
            reader.Start();
        }

        public static ClaudeProcess Start(string executable, string folder, LaunchOptions options)
        {
            var info = new ProcessStartInfo(executable, string.Join(" ", Protocol.BuildArguments(options).Select(Protocol.Quote)))
            {
                WorkingDirectory = folder,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Utf8,
                StandardErrorEncoding = Utf8
            };
            foreach (var key in info.EnvironmentVariables.Keys.Cast<string>().ToList())
                if (Protocol.ShouldRemoveEnv(key, options.UseAccountLogin)) info.EnvironmentVariables.Remove(key);
            return new ClaudeProcess(Process.Start(info));
        }

        void Read()
        {
            try
            {
                // Own reader: the default stdin/stdout encodings depend on the console code page.
                var output = process.StandardOutput;
                string line;
                while ((line = output.ReadLine()) != null) lines.Enqueue(line);
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
        }

        public bool Running => reader.IsAlive;

        public string ErrorOutput
        {
            get { lock (errors) return errors.ToString().Trim(); }
        }

        public void Send(string line)
        {
            var bytes = Utf8.GetBytes(line + "\n");
            try
            {
                var stream = process.StandardInput.BaseStream;
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        public bool TryReceive(out string line) => lines.TryDequeue(out line);

        public void Dispose()
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            process.Dispose();
        }
    }
}
