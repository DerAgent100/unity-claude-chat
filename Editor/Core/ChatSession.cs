using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace DerAgent100.ClaudeChat
{
    public enum Role { User, Assistant, Tool, Permission, Error }

    public sealed class ChatMessage
    {
        public Role Role;
        public string Text = "";
        public string RequestId, ToolName;
        public JObject Input;
        /// <summary>null while a permission request waits for the user.</summary>
        public bool? Allowed;
        internal bool Streaming;
    }

    public interface ITransport : IDisposable
    {
        bool Running { get; }
        string ErrorOutput { get; }
        void Send(string line);
        bool TryReceive(out string line);
    }

    /// <summary>One conversation with one CLI process. Poll() must be called on the main thread.</summary>
    public sealed class ChatSession : IDisposable
    {
        readonly ITransport transport;
        readonly McpServer mcp;
        bool initialized, interrupted;

        public readonly List<ChatMessage> Messages = new List<ChatMessage>();
        public string SessionId;
        public bool Busy { get; private set; }

        public ChatSession(ITransport transport, McpServer mcp)
        {
            this.transport = transport;
            this.mcp = mcp;
        }

        public bool Alive => transport.Running;

        public void Send(string text, IList<ImageData> images)
        {
            if (!initialized) { transport.Send(Protocol.Initialize()); initialized = true; }
            transport.Send(Protocol.UserMessage(text, images));
            Messages.Add(new ChatMessage { Role = Role.User, Text = text });
            Busy = true;
            interrupted = false;
        }

        public void Interrupt()
        {
            if (!Busy) return;
            CancelPending();
            interrupted = true;
            transport.Send(Protocol.Interrupt());
        }

        public void Answer(ChatMessage request, bool allow)
        {
            if (request.Role != Role.Permission || request.Allowed != null) return;
            request.Allowed = allow;
            transport.Send(Protocol.PermissionResponse(request.RequestId, allow, request.Input));
        }

        /// <returns>true when something visible changed.</returns>
        public bool Poll()
        {
            var changed = false;
            // Checked before draining so that the last lines of an exited process are not lost.
            var running = transport.Running;
            while (transport.TryReceive(out var line))
                foreach (var e in Protocol.Parse(line))
                {
                    Apply(e);
                    changed = true;
                }
            if (!running && Busy)
            {
                Busy = false;
                foreach (var m in Messages)
                    if (m.Role == Role.Permission && m.Allowed == null) m.Allowed = false;
                Messages.Add(new ChatMessage { Role = Role.Error, Text = "Claude Code exited. " + transport.ErrorOutput });
                changed = true;
            }
            return changed;
        }

        void Apply(ClaudeEvent e)
        {
            var last = Messages.Count > 0 ? Messages[Messages.Count - 1] : null;
            switch (e.Kind)
            {
                case EventKind.Init:
                    SessionId = e.SessionId;
                    break;
                case EventKind.TextDelta:
                    if (last == null || !last.Streaming) Messages.Add(last = new ChatMessage { Role = Role.Assistant, Streaming = true });
                    last.Text += e.Text;
                    break;
                case EventKind.AssistantText:
                    if (last != null && last.Streaming) { last.Text = e.Text; last.Streaming = false; }
                    else Messages.Add(new ChatMessage { Role = Role.Assistant, Text = e.Text });
                    break;
                case EventKind.ToolUse:
                    Messages.Add(new ChatMessage { Role = Role.Tool, ToolName = e.ToolName, Input = e.Input, Text = ToolText.Describe(e.ToolName, e.Input) });
                    break;
                case EventKind.Permission:
                    if (mcp.IsReadOnly(e.ToolName))
                        transport.Send(Protocol.PermissionResponse(e.RequestId, true, e.Input));
                    else
                        Messages.Add(new ChatMessage { Role = Role.Permission, RequestId = e.RequestId, ToolName = e.ToolName, Input = e.Input, Text = ToolText.Describe(e.ToolName, e.Input) });
                    break;
                case EventKind.Mcp:
                    transport.Send(Protocol.ControlResponse(e.RequestId, new JObject { ["mcp_response"] = mcp.Handle(e.Input) }));
                    break;
                case EventKind.Result:
                    Busy = false;
                    if (e.SessionId != null) SessionId = e.SessionId;
                    if (last != null) last.Streaming = false;
                    // Stopping on purpose ends with an error result that the user does not need to see.
                    if (e.IsError && !interrupted) Messages.Add(new ChatMessage { Role = Role.Error, Text = e.Text });
                    break;
            }
        }

        void CancelPending()
        {
            foreach (var m in Messages)
                if (m.Role == Role.Permission) Answer(m, false);
        }

        public void Dispose() => transport.Dispose();
    }
}
