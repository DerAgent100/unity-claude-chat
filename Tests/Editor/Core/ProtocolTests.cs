using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace DerAgent100.ClaudeChat.Tests
{
    public class ProtocolTests
    {
        [Test]
        public void Arguments_resume_model_and_account_login()
        {
            var args = Protocol.BuildArguments(new LaunchOptions { ResumeId = "abc", Model = "haiku", UseAccountLogin = true });
            var line = string.Join(" ", args);
            StringAssert.Contains("--permission-prompt-tool stdio", line);
            StringAssert.Contains("--permission-mode manual", line);
            StringAssert.Contains("--resume abc", line);
            StringAssert.Contains("--model haiku", line);
            StringAssert.Contains("--setting-sources project,local", line);
        }

        [Test]
        public void Arguments_default_keeps_user_settings()
        {
            var line = string.Join(" ", Protocol.BuildArguments(new LaunchOptions()));
            StringAssert.DoesNotContain("--setting-sources", line);
            StringAssert.DoesNotContain("--resume", line);
            StringAssert.DoesNotContain("--model", line);
        }

        [TestCase("plain", "plain")]
        [TestCase("a b", "\"a b\"")]
        [TestCase("{\"x\":1}", "\"{\\\"x\\\":1}\"")]
        [TestCase("c:\\dir x\\", "\"c:\\dir x\\\\\"")]
        public void Quote_follows_windows_rules(string input, string expected)
            => Assert.AreEqual(expected, Protocol.Quote(input));

        [Test]
        public void Environment_strips_parent_session_and_optionally_api_variables()
        {
            Assert.IsTrue(Protocol.ShouldRemoveEnv("CLAUDECODE", false));
            Assert.IsTrue(Protocol.ShouldRemoveEnv("CLAUDE_CODE_SESSION_ID", false));
            Assert.IsFalse(Protocol.ShouldRemoveEnv("CLAUDE_CONFIG_DIR", false));
            Assert.IsFalse(Protocol.ShouldRemoveEnv("ANTHROPIC_API_KEY", false));
            Assert.IsTrue(Protocol.ShouldRemoveEnv("ANTHROPIC_API_KEY", true));
            Assert.IsFalse(Protocol.ShouldRemoveEnv("PATH", true));
        }

        [Test]
        public void Parses_text_delta()
        {
            var e = Protocol.Parse("{\"type\":\"stream_event\",\"event\":{\"type\":\"content_block_delta\",\"delta\":{\"type\":\"text_delta\",\"text\":\"Hi\"}}}");
            Assert.AreEqual(EventKind.TextDelta, e[0].Kind);
            Assert.AreEqual("Hi", e[0].Text);
        }

        [Test]
        public void Parses_assistant_text_and_tool_use()
        {
            var e = Protocol.Parse("{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"thinking\",\"thinking\":\"x\"},{\"type\":\"text\",\"text\":\"ok\"},{\"type\":\"tool_use\",\"id\":\"t1\",\"name\":\"Write\",\"input\":{\"file_path\":\"a\"}}]}}");
            Assert.AreEqual(2, e.Count);
            Assert.AreEqual(EventKind.AssistantText, e[0].Kind);
            Assert.AreEqual("Write", e[1].ToolName);
        }

        [Test]
        public void Ignores_subagent_messages_and_garbage()
        {
            Assert.IsEmpty(Protocol.Parse("{\"type\":\"assistant\",\"parent_tool_use_id\":\"t\",\"message\":{\"content\":[{\"type\":\"text\",\"text\":\"sub\"}]}}"));
            Assert.IsEmpty(Protocol.Parse("not json"));
            Assert.IsEmpty(Protocol.Parse(""));
        }

        [Test]
        public void Parses_permission_request()
        {
            var e = Protocol.Parse("{\"type\":\"control_request\",\"request_id\":\"r1\",\"request\":{\"subtype\":\"can_use_tool\",\"tool_name\":\"Write\",\"input\":{\"file_path\":\"a.txt\"},\"tool_use_id\":\"t1\"}}")[0];
            Assert.AreEqual(EventKind.Permission, e.Kind);
            Assert.AreEqual("r1", e.RequestId);
            Assert.AreEqual("a.txt", (string)e.Input["file_path"]);
        }

        [Test]
        public void Parses_init_and_error_result()
        {
            var init = Protocol.Parse("{\"type\":\"system\",\"subtype\":\"init\",\"session_id\":\"s1\"}")[0];
            Assert.AreEqual("s1", init.SessionId);
            var result = Protocol.Parse("{\"type\":\"result\",\"is_error\":true,\"result\":\"401\",\"session_id\":\"s1\"}")[0];
            Assert.AreEqual(EventKind.Result, result.Kind);
            Assert.IsTrue(result.IsError);
            Assert.AreEqual("401", result.Text);
        }

        [Test]
        public void Allow_returns_original_input_and_deny_returns_message()
        {
            var allow = JObject.Parse(Protocol.PermissionResponse("r1", true, new JObject { ["a"] = 1 }));
            Assert.AreEqual("allow", (string)allow["response"]["response"]["behavior"]);
            Assert.AreEqual(1, (int)allow["response"]["response"]["updatedInput"]["a"]);
            var deny = JObject.Parse(Protocol.PermissionResponse("r1", false, null));
            Assert.AreEqual("deny", (string)deny["response"]["response"]["behavior"]);
            Assert.IsNotNull(deny["response"]["response"]["message"]);
        }

        [Test]
        public void User_message_carries_text_and_images_on_one_line()
        {
            var line = Protocol.UserMessage("a\nb", new[] { new ImageData("image/png", new byte[] { 1, 2 }) });
            StringAssert.DoesNotContain("\n", line);
            var content = (JArray)JObject.Parse(line)["message"]["content"];
            Assert.AreEqual("image", (string)content[0]["type"]);
            Assert.AreEqual("AQI=", (string)content[0]["source"]["data"]);
            Assert.AreEqual("a\nb", (string)content[1]["text"]);
        }
    }
}
