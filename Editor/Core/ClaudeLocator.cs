using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DerAgent100.ClaudeChat
{
    public static class ClaudeLocator
    {
        public static string Find(string overridePath) => Find(
            overridePath,
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetEnvironmentVariable("PATH"),
            Path.DirectorySeparatorChar == '\\');

        /// <summary>Only real executables: npm's .cmd and .ps1 shims cannot be started reliably with arguments.</summary>
        public static string Find(string overridePath, string appData, string home, string pathVariable, bool windows)
        {
            if (!string.IsNullOrEmpty(overridePath)) return File.Exists(overridePath) ? overridePath : null;
            var name = windows ? "claude.exe" : "claude";
            var candidates = new List<string>
            {
                Path.Combine(home, ".local", "bin", name),
                Path.Combine(home, ".claude", "local", name),
                Path.Combine(appData, "npm", "node_modules", "@anthropic-ai", "claude-code", "bin", name)
            };
            candidates.AddRange((pathVariable ?? "").Split(new[] { Path.PathSeparator }, StringSplitOptions.RemoveEmptyEntries)
                .Select(folder => Path.Combine(folder.Trim('"'), name)));
            if (!windows) candidates.AddRange(new[] { "/usr/local/bin/claude", "/opt/homebrew/bin/claude" });
            return candidates.FirstOrDefault(File.Exists);
        }
    }
}
