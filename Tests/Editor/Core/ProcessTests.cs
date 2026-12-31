using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace DerAgent100.ClaudeChat.Tests
{
    public class ProcessTests
    {
        [Test]
        public void Locator_prefers_override_then_known_places()
        {
            var dir = Path.Combine(Path.GetTempPath(), "ccloc" + Guid.NewGuid().ToString("N"));
            var npm = Path.Combine(dir, "npm", "node_modules", "@anthropic-ai", "claude-code", "bin");
            Directory.CreateDirectory(npm);
            var exe = Path.Combine(npm, "claude.exe");
            File.WriteAllText(exe, "");
            try
            {
                Assert.AreEqual(exe, ClaudeLocator.Find(exe, "none", "none", "", true));
                Assert.AreEqual(exe, ClaudeLocator.Find("", dir, "none", "", true));
                Assert.IsNull(ClaudeLocator.Find("", "none", "none", "", true));
                Assert.AreEqual(exe, ClaudeLocator.Find("", "none", "none", npm, true));
                Assert.IsNull(ClaudeLocator.Find(Path.Combine(dir, "missing.exe"), dir, "none", "", true));
            }
            finally { Directory.Delete(dir, true); }
        }

        // Uses the installed CLI and the user's account; run on purpose only.
        [Test, Explicit]
        public void Real_cli_asks_for_permission_and_honours_deny()
        {
            var exe = ClaudeLocator.Find("");
            Assert.IsNotNull(exe, "claude not found");
            var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ccreal" + Guid.NewGuid().ToString("N"))).FullName;
            var options = new LaunchOptions { Model = "haiku", UseAccountLogin = true };
            var pinged = false;
            var ping = new McpTool("ping", "Returns pong", new JObject(), _ => { pinged = true; return ToolResult.FromText("pong"); }) { ReadOnly = true };
            using (var session = new ChatSession(ClaudeProcess.Start(exe, folder, options), new McpServer("unity", new[] { ping })))
            {
                session.Send("Call the unity ping tool. Then use the Write tool to create a.txt containing x. Then answer: fertig (with umlaut: äöü).", null);
                var clock = Stopwatch.StartNew();
                var asked = false;
                while (session.Busy && clock.Elapsed < TimeSpan.FromSeconds(120))
                {
                    session.Poll();
                    var open = session.Messages.FirstOrDefault(m => m.Role == Role.Permission && m.Allowed == null);
                    if (open != null) { asked = true; session.Answer(open, false); }
                    Thread.Sleep(50);
                }
                var log = string.Join("\n", session.Messages.Select(m => m.Role + ": " + m.Text));
                TestContext.Progress.WriteLine(log);
                Assert.IsFalse(session.Busy, log);
                Assert.IsTrue(asked, log);
                Assert.IsTrue(pinged, log);
                Assert.IsFalse(File.Exists(Path.Combine(folder, "a.txt")), log);
                Assert.IsNotNull(session.SessionId);
                StringAssert.Contains("äöü", log);
            }
        }
    }
}
namespace DerAgent100.ClaudeChat.Tests
{
    public class RealHistoryTests
    {
        // Reads the user's own transcripts and prints counts only.
        [Test, Explicit]
        public void Real_history_lists_quickly()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var chats = new ChatStore().List();
            TestContext.Progress.WriteLine($"{chats.Count} chats in {clock.ElapsedMilliseconds} ms, without folder: {chats.FindAll(c => c.Folder == null).Count}");
        }
    }
}
namespace DerAgent100.ClaudeChat.Tests
{
    public class TrustTests
    {
        [Test]
        public void Folder_with_own_claude_settings_is_detected()
        {
            var dir = System.IO.Directory.CreateDirectory(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cctrust" + System.Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                Assert.IsFalse(Protocol.BringsOwnSettings(dir));
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, ".mcp.json"), "{}");
                Assert.IsTrue(Protocol.BringsOwnSettings(dir));
            }
            finally { System.IO.Directory.Delete(dir, true); }
        }
    }
}
