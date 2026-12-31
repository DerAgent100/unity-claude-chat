using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace DerAgent100.ClaudeChat.Tests
{
    public class SessionTests
    {
        class FakeTransport : ITransport
        {
            public readonly List<string> Sent = new List<string>();
            public readonly Queue<string> Incoming = new Queue<string>();
            public bool Running { get; set; } = true;
            public string ErrorOutput => "boom";
            public void Send(string line) => Sent.Add(line);
            public bool TryReceive(out string line)
            {
                line = Incoming.Count > 0 ? Incoming.Dequeue() : null;
                return line != null;
            }
            public void Dispose() => Running = false;
        }

        FakeTransport t;
        ChatSession s;

        [SetUp]
        public void SetUp()
        {
            t = new FakeTransport();
            var mcp = new McpServer("unity", new[] { new McpTool("ping", "p", new JObject(), _ => ToolResult.FromText("pong")) });
            s = new ChatSession(t, mcp);
        }

        void Feed(string line) { t.Incoming.Enqueue(line); s.Poll(); }

        [Test]
        public void Send_initializes_once_and_marks_busy()
        {
            s.Send("hi", null);
            s.Send("again", null);
            Assert.AreEqual(3, t.Sent.Count);
            StringAssert.Contains("\"initialize\"", t.Sent[0]);
            StringAssert.Contains("unity", t.Sent[0]);
            Assert.IsTrue(s.Busy);
            Assert.AreEqual(Role.User, s.Messages[0].Role);
        }

        [Test]
        public void Deltas_build_one_message_that_final_text_replaces()
        {
            s.Send("hi", null);
            Feed("{\"type\":\"stream_event\",\"event\":{\"type\":\"content_block_delta\",\"delta\":{\"type\":\"text_delta\",\"text\":\"He\"}}}");
            Feed("{\"type\":\"stream_event\",\"event\":{\"type\":\"content_block_delta\",\"delta\":{\"type\":\"text_delta\",\"text\":\"l\"}}}");
            Assert.AreEqual("Hel", s.Messages[1].Text);
            Feed("{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"text\",\"text\":\"Hello\"}]}}");
            Assert.AreEqual(2, s.Messages.Count);
            Assert.AreEqual("Hello", s.Messages[1].Text);
        }

        [Test]
        public void Result_ends_turn_and_stores_session_id()
        {
            s.Send("hi", null);
            Feed("{\"type\":\"result\",\"is_error\":false,\"result\":\"x\",\"session_id\":\"s9\"}");
            Assert.IsFalse(s.Busy);
            Assert.AreEqual("s9", s.SessionId);
        }

        [Test]
        public void Error_result_is_shown()
        {
            s.Send("hi", null);
            Feed("{\"type\":\"result\",\"is_error\":true,\"result\":\"401 Invalid\",\"session_id\":\"s\"}");
            Assert.AreEqual(Role.Error, s.Messages[s.Messages.Count - 1].Role);
        }

        [Test]
        public void Stopping_does_not_show_an_error()
        {
            s.Send("hi", null);
            s.Interrupt();
            StringAssert.Contains("interrupt", t.Sent[t.Sent.Count - 1]);
            Feed("{\"type\":\"result\",\"is_error\":true,\"result\":\"aborted\"}");
            Assert.IsFalse(s.Busy);
            Assert.AreEqual(1, s.Messages.Count);
        }

        [Test]
        public void Permission_waits_for_answer_and_answers_only_once()
        {
            s.Send("hi", null);
            Feed("{\"type\":\"control_request\",\"request_id\":\"r1\",\"request\":{\"subtype\":\"can_use_tool\",\"tool_name\":\"Write\",\"input\":{}}}");
            var request = s.Messages[s.Messages.Count - 1];
            Assert.AreEqual(Role.Permission, request.Role);
            var before = t.Sent.Count;
            s.Answer(request, false);
            s.Answer(request, true);
            Assert.AreEqual(before + 1, t.Sent.Count);
            StringAssert.Contains("deny", t.Sent[before]);
            Assert.AreEqual(false, request.Allowed);
        }

        [Test]
        public void Read_only_unity_tool_is_allowed_automatically()
        {
            var mcp = new McpServer("unity", new[] { new McpTool("look", "l", new JObject(), _ => ToolResult.FromText("x")) { ReadOnly = true } });
            s = new ChatSession(t, mcp);
            s.Send("hi", null);
            var before = t.Sent.Count;
            Feed("{\"type\":\"control_request\",\"request_id\":\"r\",\"request\":{\"subtype\":\"can_use_tool\",\"tool_name\":\"mcp__unity__look\",\"input\":{}}}");
            Assert.AreEqual(before + 1, t.Sent.Count);
            StringAssert.Contains("allow", t.Sent[before]);
            Assert.AreEqual(1, s.Messages.Count);
        }

        [Test]
        public void Mcp_call_is_answered()
        {
            s.Send("hi", null);
            Feed("{\"type\":\"control_request\",\"request_id\":\"m\",\"request\":{\"subtype\":\"mcp_message\",\"server_name\":\"unity\",\"message\":{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/call\",\"params\":{\"name\":\"ping\",\"arguments\":{}}}}}");
            StringAssert.Contains("pong", t.Sent[t.Sent.Count - 1]);
        }

        [Test]
        public void Process_exit_ends_turn_with_error_and_cancels_permissions()
        {
            s.Send("hi", null);
            Feed("{\"type\":\"control_request\",\"request_id\":\"r1\",\"request\":{\"subtype\":\"can_use_tool\",\"tool_name\":\"Write\",\"input\":{}}}");
            var request = s.Messages[1];
            t.Running = false;
            s.Poll();
            Assert.IsFalse(s.Busy);
            Assert.AreEqual(false, request.Allowed);
            StringAssert.Contains("boom", s.Messages[s.Messages.Count - 1].Text);
        }

        [Test]
        public void Mcp_lists_tools_and_reports_failures()
        {
            var mcp = new McpServer("unity", new[] { new McpTool("bad", "b", new JObject(), _ => throw new System.Exception("nope")) });
            var list = mcp.Handle(JObject.Parse("{\"id\":1,\"method\":\"tools/list\"}"));
            Assert.AreEqual("bad", (string)list["result"]["tools"][0]["name"]);
            var call = mcp.Handle(JObject.Parse("{\"id\":2,\"method\":\"tools/call\",\"params\":{\"name\":\"bad\"}}"));
            Assert.IsTrue((bool)call["result"]["isError"]);
            StringAssert.Contains("nope", (string)call["result"]["content"][0]["text"]);
        }
    }
}
