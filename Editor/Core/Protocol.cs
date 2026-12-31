using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DerAgent100.ClaudeChat
{
    public enum EventKind { Init, TextDelta, AssistantText, ToolUse, Permission, Mcp, Result }

    public sealed class ClaudeEvent
    {
        public EventKind Kind;
        public string Text, ToolName, SessionId, RequestId;
        public JObject Input;
        public bool IsError;
    }

    public sealed class LaunchOptions
    {
        public string ResumeId, Model;
        public bool UseAccountLogin;
    }

    public readonly struct ImageData
    {
        public readonly string MediaType;
        public readonly byte[] Bytes;
        public ImageData(string mediaType, byte[] bytes) { MediaType = mediaType; Bytes = bytes; }
    }

    /// <summary>The stream-json protocol of the claude CLI.</summary>
    public static class Protocol
    {
        public const string McpName = "unity";

        public static List<string> BuildArguments(LaunchOptions o)
        {
            var args = new List<string>
            {
                "-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose",
                "--include-partial-messages", "--permission-prompt-tool", "stdio", "--permission-mode", "manual",
                // Questions with choices cannot be answered through allow/deny, so Claude asks in text instead.
                "--disallowedTools", "AskUserQuestion",
                "--mcp-config", "{\"mcpServers\":{\"" + McpName + "\":{\"type\":\"sdk\",\"name\":\"" + McpName + "\"}}}"
            };
            if (o.UseAccountLogin) args.AddRange(new[] { "--setting-sources", "project,local" });
            if (!string.IsNullOrEmpty(o.ResumeId)) args.AddRange(new[] { "--resume", o.ResumeId });
            if (!string.IsNullOrEmpty(o.Model)) args.AddRange(new[] { "--model", o.Model });
            return args;
        }

        /// <summary>Project files that can run commands; the CLI does not ask for trust without a terminal.</summary>
        public static bool BringsOwnSettings(string folder) =>
            new[] { ".claude/settings.json", ".claude/settings.local.json", ".mcp.json" }
                .Any(file => System.IO.File.Exists(System.IO.Path.Combine(folder, file)));

        public static string Quote(string arg)
        {
            if (arg.Length > 0 && arg.IndexOfAny(new[] { ' ', '\t', '"', '\n' }) < 0) return arg;
            var result = new StringBuilder("\"");
            var backslashes = 0;
            foreach (var c in arg)
            {
                if (c == '\\') { backslashes++; continue; }
                result.Append('\\', c == '"' ? backslashes * 2 + 1 : backslashes).Append(c);
                backslashes = 0;
            }
            return result.Append('\\', backslashes * 2).Append('"').ToString();
        }

        public static bool ShouldRemoveEnv(string name, bool useAccountLogin)
        {
            if (name == "CLAUDE_CONFIG_DIR") return false;
            if (name.StartsWith("CLAUDE", StringComparison.OrdinalIgnoreCase)) return true;
            return useAccountLogin && name.StartsWith("ANTHROPIC_", StringComparison.OrdinalIgnoreCase);
        }

        public static List<ClaudeEvent> Parse(string line)
        {
            var events = new List<ClaudeEvent>();
            if (string.IsNullOrWhiteSpace(line) || line[0] != '{') return events;
            JObject m;
            try { m = JObject.Parse(line); }
            catch (JsonException) { return events; }
            // Sub-agent traffic is not part of the visible chat.
            if (m.Value<string>("parent_tool_use_id") != null) return events;

            switch (m.Value<string>("type"))
            {
                case "system" when m.Value<string>("subtype") == "init":
                    events.Add(new ClaudeEvent { Kind = EventKind.Init, SessionId = m.Value<string>("session_id") });
                    break;
                case "stream_event":
                    if (m.SelectToken("event.delta.type")?.Value<string>() == "text_delta")
                        events.Add(new ClaudeEvent { Kind = EventKind.TextDelta, Text = (string)m.SelectToken("event.delta.text") });
                    break;
                case "assistant":
                    if (!(m.SelectToken("message.content") is JArray content)) break;
                    foreach (var block in content)
                    {
                        if ((string)block["type"] == "text")
                            events.Add(new ClaudeEvent { Kind = EventKind.AssistantText, Text = (string)block["text"] });
                        else if ((string)block["type"] == "tool_use")
                            events.Add(new ClaudeEvent { Kind = EventKind.ToolUse, ToolName = (string)block["name"], Input = block["input"] as JObject });
                    }
                    break;
                case "control_request":
                    var request = m["request"] as JObject;
                    var subtype = request?.Value<string>("subtype");
                    if (subtype == "can_use_tool")
                        events.Add(new ClaudeEvent { Kind = EventKind.Permission, RequestId = m.Value<string>("request_id"), ToolName = request.Value<string>("tool_name"), Input = request["input"] as JObject ?? new JObject() });
                    else if (subtype == "mcp_message")
                        events.Add(new ClaudeEvent { Kind = EventKind.Mcp, RequestId = m.Value<string>("request_id"), Input = request["message"] as JObject });
                    break;
                case "result":
                    var isError = m.Value<bool?>("is_error") ?? false;
                    var errors = m["errors"] as JArray;
                    events.Add(new ClaudeEvent
                    {
                        Kind = EventKind.Result,
                        IsError = isError,
                        Text = m.Value<string>("result") ?? (errors != null ? string.Join("\n", errors.Values<string>()) : m.Value<string>("subtype")),
                        SessionId = m.Value<string>("session_id")
                    });
                    break;
            }
            return events;
        }

        static string Line(JObject o) => o.ToString(Formatting.None);

        static string ControlRequest(JObject request) => Line(new JObject
        {
            ["type"] = "control_request",
            ["request_id"] = Guid.NewGuid().ToString("N"),
            ["request"] = request
        });

        public static string Initialize() => ControlRequest(new JObject { ["subtype"] = "initialize", ["sdkMcpServers"] = new JArray(McpName) });

        public static string Interrupt() => ControlRequest(new JObject { ["subtype"] = "interrupt" });

        public static string UserMessage(string text, IEnumerable<ImageData> images)
        {
            var content = new JArray();
            if (images != null)
                foreach (var image in images)
                    content.Add(new JObject
                    {
                        ["type"] = "image",
                        ["source"] = new JObject { ["type"] = "base64", ["media_type"] = image.MediaType, ["data"] = Convert.ToBase64String(image.Bytes) }
                    });
            content.Add(new JObject { ["type"] = "text", ["text"] = text });
            return Line(new JObject
            {
                ["type"] = "user",
                ["session_id"] = "",
                ["parent_tool_use_id"] = null,
                ["message"] = new JObject { ["role"] = "user", ["content"] = content }
            });
        }

        public static string ControlResponse(string requestId, JObject response) => Line(new JObject
        {
            ["type"] = "control_response",
            ["response"] = new JObject { ["subtype"] = "success", ["request_id"] = requestId, ["response"] = response }
        });

        public static string PermissionResponse(string requestId, bool allow, JObject input) => ControlResponse(requestId, allow
            ? new JObject { ["behavior"] = "allow", ["updatedInput"] = input ?? new JObject() }
            : new JObject { ["behavior"] = "deny", ["message"] = "The user denied this action in Unity." });
    }
}
