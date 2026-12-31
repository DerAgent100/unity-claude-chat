using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DerAgent100.ClaudeChat
{
    public sealed class ChatInfo
    {
        public string Id, Path, Folder, Title, Preview;
        public DateTime Modified;
    }

    public sealed class SearchHit
    {
        public ChatInfo Chat;
        public string Snippet;
    }

    /// <summary>Reads the transcripts Claude Code keeps under ~/.claude/projects. Never writes.</summary>
    public sealed class ChatStore
    {
        const int HeadBytes = 128 * 1024, TailBytes = 64 * 1024;
        readonly string root;

        public ChatStore(string root = null) => this.root = root ?? DefaultRoot();

        public static string DefaultRoot()
        {
            var config = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            if (string.IsNullOrEmpty(config))
                config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
            return Path.Combine(config, "projects");
        }

        public static string FindTranscript(string sessionId, string root = null)
        {
            root = root ?? DefaultRoot();
            if (string.IsNullOrEmpty(sessionId) || !Directory.Exists(root)) return null;
            return Directory.GetDirectories(root).Select(folder => Path.Combine(folder, sessionId + ".jsonl")).FirstOrDefault(File.Exists);
        }

        public List<ChatInfo> List()
        {
            var chats = new List<ChatInfo>();
            if (!Directory.Exists(root)) return chats;
            foreach (var folder in Directory.GetDirectories(root))
                foreach (var file in Directory.GetFiles(folder, "*.jsonl"))
                {
                    try
                    {
                        var info = Read(file);
                        if (info != null) chats.Add(info);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            return chats.OrderByDescending(c => c.Modified).ToList();
        }

        static ChatInfo Read(string file)
        {
            var info = new ChatInfo { Path = file, Id = System.IO.Path.GetFileNameWithoutExtension(file), Modified = File.GetLastWriteTime(file) };
            string custom = null, generated = null;
            void Scan(IEnumerable<JObject> records)
            {
                foreach (var r in records)
                {
                    info.Folder = info.Folder ?? r.Value<string>("cwd");
                    var type = r.Value<string>("type");
                    if (type == "custom-title") custom = r.Value<string>("customTitle") ?? custom;
                    else if (type == "ai-title") generated = r.Value<string>("aiTitle") ?? generated;
                    else if (info.Preview == null && type == "user")
                    {
                        var text = Messages(r).FirstOrDefault(m => m.Role == Role.User)?.Text;
                        if (text != null) info.Preview = ToolText.Shorten(text.Replace('\n', ' '), 100);
                    }
                }
            }

            // Parsing every line would make the list slow, so only lines that can contribute are parsed.
            bool Useful(string line) =>
                line.Contains("-title\"") || (info.Folder == null && line.Contains("\"cwd\"")) || (info.Preview == null && line.Contains("\"user\""));
            var length = new FileInfo(file).Length;
            Scan(Records(file, 0, HeadBytes, Useful));
            if (length > HeadBytes) Scan(Records(file, Math.Max(HeadBytes, length - TailBytes), TailBytes, Useful));
            info.Title = custom ?? generated ?? info.Preview;
            return info.Title == null ? null : info;
        }

        public static List<ChatMessage> Load(string file, int maxBytes = 2 * 1024 * 1024)
        {
            var start = Math.Max(0, new FileInfo(file).Length - maxBytes);
            return Records(file, start, long.MaxValue).SelectMany(Messages).ToList();
        }

        public IEnumerable<SearchHit> Search(string query, CancellationToken cancel)
        {
            foreach (var chat in List())
            {
                if (cancel.IsCancellationRequested) yield break;
                var snippet = Find(chat, query, cancel);
                if (snippet != null) yield return new SearchHit { Chat = chat, Snippet = snippet };
            }
        }

        static string Find(ChatInfo chat, string query, CancellationToken cancel)
        {
            if (chat.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return chat.Preview ?? chat.Title;
            try
            {
                using (var reader = new StreamReader(Open(chat.Path), Encoding.UTF8))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null && !cancel.IsCancellationRequested)
                    {
                        // Cheap pre-filter; JSON parsing only for candidate lines.
                        if (line.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        var record = TryParse(line);
                        if (record == null) continue;
                        foreach (var m in Messages(record))
                        {
                            var at = m.Text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
                            if (at < 0) continue;
                            var from = Math.Max(0, at - 30);
                            return m.Text.Substring(from, Math.Min(90, m.Text.Length - from)).Replace('\n', ' ');
                        }
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }

        static IEnumerable<ChatMessage> Messages(JObject r)
        {
            var type = r.Value<string>("type");
            if (type != "user" && type != "assistant") yield break;
            if (r.Value<bool?>("isMeta") == true || r.Value<bool?>("isSidechain") == true || r.Value<bool?>("isCompactSummary") == true) yield break;
            var role = type == "user" ? Role.User : Role.Assistant;
            var content = r.SelectToken("message.content");
            if (content == null) yield break;
            if (content.Type == JTokenType.String)
            {
                var text = (string)content;
                // Slash commands and hook output are stored as tagged user text.
                if (!(role == Role.User && text.StartsWith("<", StringComparison.Ordinal)))
                    yield return new ChatMessage { Role = role, Text = text };
                yield break;
            }
            if (!(content is JArray blocks)) yield break;
            foreach (var block in blocks)
            {
                var kind = (string)block["type"];
                if (kind == "text")
                {
                    var text = (string)block["text"] ?? "";
                    if (!(role == Role.User && text.StartsWith("<", StringComparison.Ordinal)))
                        yield return new ChatMessage { Role = role, Text = text };
                }
                else if (kind == "tool_use")
                    yield return new ChatMessage { Role = Role.Tool, Text = ToolText.Describe((string)block["name"], block["input"] as JObject) };
            }
        }

        static FileStream Open(string file) => new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        /// <summary>Complete JSON lines starting at or after <paramref name="start"/>, reading about <paramref name="count"/> bytes.</summary>
        static IEnumerable<JObject> Records(string file, long start, long count, Func<string, bool> wanted = null)
        {
            string[] lines;
            using (var stream = Open(file))
            {
                stream.Position = start;
                var buffer = new byte[(int)Math.Min(count, Math.Max(0, stream.Length - start))];
                var read = 0;
                int n;
                while (read < buffer.Length && (n = stream.Read(buffer, read, buffer.Length - read)) > 0) read += n;
                lines = Encoding.UTF8.GetString(buffer, 0, read).Split('\n');
            }
            // Lazy, so that the filter sees what earlier records already provided.
            // A cut-off first or last line simply fails to parse and is dropped.
            foreach (var line in lines)
            {
                if (wanted != null && !wanted(line)) continue;
                var record = TryParse(line);
                if (record != null) yield return record;
            }
        }

        static JObject TryParse(string line)
        {
            if (line.Length == 0 || line[0] != '{') return null;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(line)) { DateParseHandling = DateParseHandling.None })
                    return JObject.Load(reader);
            }
            catch (JsonException) { return null; }
        }

        public static bool SameFolder(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            string Normal(string p) => p.Replace('\\', '/').TrimEnd('/');
            return string.Equals(Normal(a), Normal(b), StringComparison.OrdinalIgnoreCase);
        }
    }
}
