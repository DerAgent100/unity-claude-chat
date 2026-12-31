using Newtonsoft.Json.Linq;

namespace DerAgent100.ClaudeChat
{
    public static class ToolText
    {
        public static string Describe(string tool, JObject input)
        {
            var target = (string)(input?["file_path"] ?? input?["command"] ?? input?["pattern"] ?? input?["path"] ?? input?["name"]);
            var name = (tool ?? "?").Replace("mcp__" + Protocol.McpName + "__", "Unity: ");
            return target == null ? name : name + "  " + Shorten(target, 120);
        }

        /// <summary>Everything the user needs to see before allowing an action.</summary>
        public static string Details(JObject input)
        {
            if (input == null) return "";
            var parts = new System.Text.StringBuilder();
            foreach (var property in input.Properties())
                parts.Append(property.Name).Append(": ").Append(Shorten(property.Value.ToString(), 2000)).Append('\n');
            return parts.ToString().TrimEnd();
        }

        public static string Shorten(string text, int max) =>
            text.Length <= max ? text : text.Substring(0, max) + " …";
    }
}
