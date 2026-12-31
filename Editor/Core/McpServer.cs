using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DerAgent100.ClaudeChat
{
    public sealed class ToolResult
    {
        public JArray Content = new JArray();
        public bool IsError;

        public static ToolResult FromText(string text, bool isError = false) =>
            new ToolResult { IsError = isError, Content = new JArray(new JObject { ["type"] = "text", ["text"] = text }) };

        public static ToolResult FromPng(byte[] png) =>
            new ToolResult { Content = new JArray(new JObject { ["type"] = "image", ["data"] = Convert.ToBase64String(png), ["mimeType"] = "image/png" }) };
    }

    public sealed class McpTool
    {
        public readonly string Name, Description;
        public readonly JObject Properties;
        public readonly Func<JObject, ToolResult> Run;
        /// <summary>Read-only tools run without asking the user.</summary>
        public bool ReadOnly;

        public McpTool(string name, string description, JObject properties, Func<JObject, ToolResult> run)
        {
            Name = name; Description = description; Properties = properties; Run = run;
        }
    }

    /// <summary>A minimal MCP server that is tunnelled through the CLI's control protocol.</summary>
    public sealed class McpServer
    {
        readonly string name;
        readonly Dictionary<string, McpTool> tools;

        public McpServer(string name, IEnumerable<McpTool> tools)
        {
            this.name = name;
            this.tools = tools.ToDictionary(t => t.Name);
        }

        public bool IsReadOnly(string fullToolName)
        {
            var prefix = "mcp__" + name + "__";
            return fullToolName != null && fullToolName.StartsWith(prefix, StringComparison.Ordinal)
                && tools.TryGetValue(fullToolName.Substring(prefix.Length), out var tool) && tool.ReadOnly;
        }

        public JObject Handle(JObject message)
        {
            var parameters = message["params"] as JObject;
            JObject result;
            switch ((string)message["method"])
            {
                case "initialize":
                    result = new JObject
                    {
                        ["protocolVersion"] = parameters?["protocolVersion"] ?? "2025-06-18",
                        ["capabilities"] = new JObject { ["tools"] = new JObject() },
                        ["serverInfo"] = new JObject { ["name"] = name, ["version"] = "0.1.0" }
                    };
                    break;
                case "tools/list":
                    result = new JObject
                    {
                        ["tools"] = new JArray(tools.Values.Select(t => new JObject
                        {
                            ["name"] = t.Name,
                            ["description"] = t.Description,
                            ["inputSchema"] = new JObject { ["type"] = "object", ["properties"] = t.Properties.DeepClone() }
                        }))
                    };
                    break;
                case "tools/call":
                    var outcome = Call((string)parameters?["name"], parameters?["arguments"] as JObject ?? new JObject());
                    result = new JObject { ["content"] = outcome.Content, ["isError"] = outcome.IsError };
                    break;
                default:
                    result = new JObject();
                    break;
            }
            return new JObject { ["jsonrpc"] = "2.0", ["id"] = message["id"] ?? 0, ["result"] = result };
        }

        ToolResult Call(string tool, JObject arguments)
        {
            if (tool == null || !tools.TryGetValue(tool, out var found)) return ToolResult.FromText("Unknown tool: " + tool, true);
            try { return found.Run(arguments); }
            catch (Exception e) { return ToolResult.FromText(e.Message, true); }
        }
    }
}
