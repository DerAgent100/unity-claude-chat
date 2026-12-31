using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace DerAgent100.ClaudeChat
{
    /// <summary>Remembers recent errors so they can be attached to a message.</summary>
    [InitializeOnLoad]
    static class ConsoleLog
    {
        const string Key = "DerAgent100.ClaudeChat.errors";
        const int Max = 20;
        static readonly List<string> Errors = new List<string>();

        static ConsoleLog()
        {
            var saved = SessionState.GetString(Key, "");
            if (saved != "") Errors.AddRange(saved.Split('\u0001'));
            Application.logMessageReceivedThreaded += OnLog;
            CompilationPipeline.assemblyCompilationFinished += (_, messages) =>
            {
                foreach (var m in messages)
                    if (m.type == CompilerMessageType.Error) Add(m.message);
            };
            AssemblyReloadEvents.beforeAssemblyReload += () => SessionState.SetString(Key, Text("\u0001"));
        }

        static void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            Add(message + "\n" + ToolText.Shorten(stack ?? "", 600));
        }

        static void Add(string entry)
        {
            lock (Errors)
            {
                if (Errors.Count > 0 && Errors[Errors.Count - 1] == entry) return;
                Errors.Add(entry);
                if (Errors.Count > Max) Errors.RemoveAt(0);
            }
        }

        public static string Text(string separator = "\n")
        {
            lock (Errors) return string.Join(separator, Errors);
        }
    }
}
