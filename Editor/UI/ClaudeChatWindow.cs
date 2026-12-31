using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace DerAgent100.ClaudeChat
{
    sealed class ClaudeChatWindow : EditorWindow
    {
        // Serialized, so the open chat survives a script reload.
        [SerializeField] string sessionId, folder, transcript, chatTitle, draft;
        [SerializeField] bool foreignConfirmed;

        sealed class View
        {
            public VisualElement Element;
            public string Text;
            public bool? Allowed;
        }

        readonly List<Attachment> attachments = new List<Attachment>();
        readonly Dictionary<ChatMessage, View> views = new Dictionary<ChatMessage, View>();
        List<ChatMessage> history = new List<ChatMessage>();
        ChatSession session;
        string sessionOptions;
        bool reloadLocked, wasBusy;

        ScrollView messages;
        VisualElement chips, page;
        TextField input;
        Button titleButton, stop;
        Label status;

        static string ProjectFolder => Directory.GetParent(Application.dataPath).FullName;

        [MenuItem("Window/Claude Chat")]
        static void Open() => GetWindow<ClaudeChatWindow>("Claude Chat").minSize = new Vector2(280, 320);

        public static void RebuildAll()
        {
            foreach (var window in Resources.FindObjectsOfTypeAll<ClaudeChatWindow>()) window.CreateGUI();
        }

        void OnEnable()
        {
            // A new chat gets its transcript only after the first answer.
            if (string.IsNullOrEmpty(transcript)) transcript = ChatStore.FindTranscript(sessionId);
            if (!string.IsNullOrEmpty(transcript) && File.Exists(transcript)) history = ChatStore.Load(transcript);
            EditorApplication.update += Tick;
            AssemblyReloadEvents.beforeAssemblyReload += Detach;
            EditorApplication.quitting += Detach;
        }

        void OnDisable()
        {
            EditorApplication.update -= Tick;
            AssemblyReloadEvents.beforeAssemblyReload -= Detach;
            EditorApplication.quitting -= Detach;
            Detach();
        }

        /// <summary>Ends the process but keeps the messages; the next message resumes the chat.</summary>
        void Detach()
        {
            if (session != null)
            {
                history.AddRange(session.Messages);
                sessionId = session.SessionId ?? sessionId;
                foreach (var m in history)
                    if (m.Role == Role.Permission && m.Allowed == null) m.Allowed = false;
                session.Dispose();
                session = null;
            }
            LockReload(false);
        }

        // A script reload in the middle of an answer would cut the connection, so it waits for the turn to end.
        void LockReload(bool locked)
        {
            if (locked == reloadLocked) return;
            reloadLocked = locked;
            if (locked) EditorApplication.LockReloadAssemblies();
            else EditorApplication.UnlockReloadAssemblies();
        }

        void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();
            views.Clear();
            root.style.backgroundColor = Ui.Background;
            root.style.color = Ui.Foreground;
            root.style.fontSize = Settings.FontSize;

            titleButton = Ui.Button("", ShowPicker);
            titleButton.style.flexShrink = 1;
            titleButton.style.overflow = Overflow.Hidden;
            var header = Ui.Row(titleButton, Ui.Spacer(), Ui.Button(L.T("+ Neu", "+ New"), NewChat),
                SettingsButton());
            header.style.flexWrap = Wrap.NoWrap;
            header.style.backgroundColor = Ui.Header;
            root.Add(header);

            page = new VisualElement();
            page.style.flexGrow = 1;
            page.style.paddingLeft = page.style.paddingRight = page.style.paddingBottom = 8;
            root.Add(page);

            messages = new ScrollView(ScrollViewMode.Vertical);
            messages.style.flexGrow = 1;
            status = Ui.Text("", Ui.Muted);
            chips = Ui.Row();

            input = new TextField { multiline = true, value = draft ?? "" };
            input.style.minHeight = 48;
            input.style.maxHeight = 160;
            input.style.whiteSpace = WhiteSpace.Normal;
            input.RegisterValueChangedCallback(e => draft = e.newValue);
            input.RegisterCallback<KeyDownEvent>(OnKey, TrickleDown.TrickleDown);

            stop = Ui.Button(L.T("Stopp", "Stop"), () => session?.Interrupt());
            var buttons = Ui.Row(Ui.Button(L.T("+ Anhängen", "+ Attach"), AttachMenu), Ui.Spacer(), stop,
                Ui.Button(L.T("Senden", "Send"), Send, Ui.Accent));

            bottom = new VisualElement[] { status, chips, input, buttons };
            foreach (var element in bottom) element.style.flexShrink = 0;
            ShowChat();
            Refresh();
        }

        VisualElement[] bottom;

        static Button SettingsButton()
        {
            // An icon from the editor: the default font has no gear character.
            var button = Ui.Button("", () => SettingsService.OpenUserPreferences("Preferences/Claude Chat"));
            var icon = new Image { image = EditorGUIUtility.IconContent("SettingsIcon").image };
            icon.style.width = icon.style.height = 14;
            button.Add(icon);
            button.tooltip = L.T("Einstellungen", "Settings");
            return button;
        }

        void ShowChat()
        {
            page.Clear();
            page.Add(messages);
            foreach (var element in bottom) page.Add(element);
            UpdateChrome();
        }

        void ShowPicker()
        {
            page.Clear();
            page.Add(new ChatPicker(ProjectFolder, OpenChat, ShowChat, () => { NewChat(); ShowChat(); }));
        }

        void OnKey(KeyDownEvent e)
        {
            var enter = e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter;
            if (e.shiftKey || !(enter || e.character == '\n')) return;
            e.StopImmediatePropagation();
#if UNITY_2023_2_OR_NEWER
            input.focusController.IgnoreEvent(e);
#else
            e.PreventDefault();
#endif
            // Unity sends Enter twice, as key and as character; only the key sends.
            if (enter) Send();
        }

        void NewChat()
        {
            Detach();
            history = new List<ChatMessage>();
            sessionId = folder = transcript = chatTitle = null;
            foreignConfirmed = false;
            Rebuild();
        }

        void OpenChat(ChatInfo chat)
        {
            Detach();
            sessionId = chat.Id;
            folder = chat.Folder;
            transcript = chat.Path;
            chatTitle = chat.Title;
            foreignConfirmed = false;
            history = ChatStore.Load(chat.Path);
            Rebuild();
            ShowChat();
        }

        void Rebuild()
        {
            views.Clear();
            messages?.Clear();
            Refresh();
        }

        void AttachMenu()
        {
            var menu = new GenericMenu();
            void Item(string label, Func<Attachment> create) => menu.AddItem(new GUIContent(label), false, () =>
            {
                var attachment = create();
                if (attachment == null) ShowNotification(new GUIContent(L.T("Nichts zum Anhängen gefunden", "Nothing to attach")));
                else { attachments.Add(attachment); UpdateChrome(); }
            });
            Item(L.T("Ausgewähltes Objekt oder Skript", "Selected object or script"), Attachments.Selection);
            Item(L.T("Konsolenfehler", "Console errors"), Attachments.Console);
            Item(L.T("Bild wählen …", "Choose image …"), Attachments.ImageFile);
            Item(L.T("Screenshot der Szene", "Scene view screenshot"), () => Attachments.Screenshot(true));
            Item(L.T("Screenshot der Spielkamera", "Game camera screenshot"), () => Attachments.Screenshot(false));
            menu.ShowAsContext();
        }

        void Send()
        {
            var text = (input.value ?? "").Trim();
            if ((text.Length == 0 && attachments.Count == 0) || (session != null && session.Busy)) return;

            var workingFolder = string.IsNullOrEmpty(folder) ? ProjectFolder : folder;
            if (!Directory.Exists(workingFolder))
            {
                Fail(L.T("Der Ordner dieses Chats existiert nicht mehr: ", "The folder of this chat no longer exists: ") + workingFolder);
                return;
            }
            if (!foreignConfirmed && !ChatStore.SameFolder(workingFolder, ProjectFolder))
            {
                foreignConfirmed = EditorUtility.DisplayDialog(L.T("Anderer Ordner", "Different folder"),
                    L.T($"Dieser Chat gehört zu:\n{workingFolder}\n\nClaude arbeitet dann dort, nicht im geöffneten Projekt. Weiterschreiben?",
                        $"This chat belongs to:\n{workingFolder}\n\nClaude will work there, not in the open project. Continue?"),
                    L.T("Weiterschreiben", "Continue"), L.T("Abbrechen", "Cancel"));
                if (!foreignConfirmed) return;
            }

            if (session == null && Protocol.BringsOwnSettings(workingFolder) && !Settings.IsTrusted(workingFolder))
            {
                if (!EditorUtility.DisplayDialog(L.T("Ordner vertrauen?", "Trust this folder?"),
                    L.T($"{workingFolder}\n\nDieser Ordner bringt eigene Claude-Einstellungen mit (.claude oder .mcp.json). Sie können Befehle auf deinem Computer ausführen. Vertraue nur Projekten, deren Herkunft du kennst.",
                        $"{workingFolder}\n\nThis folder has its own Claude settings (.claude or .mcp.json). They can run commands on your computer. Only trust projects whose origin you know."),
                    L.T("Vertrauen", "Trust"), L.T("Abbrechen", "Cancel"))) return;
                Settings.Trust(workingFolder);
            }

            var options = new LaunchOptions { ResumeId = sessionId, Model = Settings.Model, UseAccountLogin = Settings.UseAccountLogin };
            var signature = Settings.Path + "|" + options.Model + "|" + options.UseAccountLogin;
            if (session != null && (!session.Alive || signature != sessionOptions))
            {
                Detach();
                options.ResumeId = sessionId;
            }
            if (session == null)
            {
                var executable = ClaudeLocator.Find(Settings.Path);
                if (executable == null)
                {
                    Fail(L.T("Claude Code wurde nicht gefunden. Installiere es oder trage den Pfad in den Einstellungen ein.",
                        "Claude Code was not found. Install it or set the path in the settings."));
                    return;
                }
                try
                {
                    session = new ChatSession(ClaudeProcess.Start(executable, workingFolder, options), new McpServer(Protocol.McpName, SceneTools.All()))
                    {
                        SessionId = sessionId
                    };
                    sessionOptions = signature;
                }
                catch (Exception e) { Fail(e.Message); return; }
            }

            folder = workingFolder;
            if (string.IsNullOrEmpty(chatTitle)) chatTitle = ToolText.Shorten(text.Replace('\n', ' '), 60);
            var full = string.Join("\n\n", new[] { text }.Concat(attachments.Where(a => a.Text != null).Select(a => a.Text)).Where(t => t.Length > 0));
            session.Send(full.Length > 0 ? full : "See the attached image.", attachments.Where(a => a.Image != null).Select(a => a.Image.Value).ToList());
            // Show what was typed, not the whole attached text.
            var shown = session.Messages[session.Messages.Count - 1];
            shown.Text = string.Join("\n", new[] { text }.Concat(attachments.Select(a => "[" + a.Label + "]")).Where(t => t.Length > 0));
            attachments.Clear();
            input.value = "";
            LockReload(true);
            Refresh();
        }

        void Fail(string message)
        {
            history.Add(new ChatMessage { Role = Role.Error, Text = message });
            Refresh();
        }

        void Tick()
        {
            if (session == null) return;
            var changed = session.Poll();
            sessionId = session.SessionId ?? sessionId;
            var busy = session.Busy;
            LockReload(busy);
            if (wasBusy && !busy) AssetDatabase.Refresh();
            if (changed || busy != wasBusy) Refresh();
            wasBusy = busy;
        }

        IEnumerable<ChatMessage> AllMessages => session == null ? history : history.Concat(session.Messages);

        void Refresh()
        {
            if (messages == null) return;
            var atEnd = messages.verticalScroller.value >= messages.verticalScroller.highValue - 40;
            var added = false;
            // Very long chats would make the window slow; older messages stay in the transcript.
            var all = AllMessages.ToList();
            foreach (var message in all.Skip(Math.Max(0, all.Count - 200)))
            {
                if (views.TryGetValue(message, out var view) && view.Text == message.Text && view.Allowed == message.Allowed) continue;
                var element = Element(message);
                if (view == null)
                {
                    messages.Add(element);
                    added = true;
                    views[message] = view = new View();
                }
                else
                {
                    var index = messages.IndexOf(view.Element);
                    view.Element.RemoveFromHierarchy();
                    messages.Insert(index, element);
                }
                view.Element = element;
                view.Text = message.Text;
                view.Allowed = message.Allowed;
            }
            if (atEnd || added)
                messages.schedule.Execute(() => messages.verticalScroller.value = messages.verticalScroller.highValue).ExecuteLater(30);
            UpdateChrome();
        }

        VisualElement Element(ChatMessage message)
        {
            var box = new VisualElement();
            box.style.marginTop = 8;
            box.style.flexShrink = 0;
            switch (message.Role)
            {
                case Role.User:
                    box.Box(Ui.Own, 12);
                    box.style.alignSelf = Align.FlexEnd;
                    box.style.maxWidth = Length.Percent(90);
                    break;
                case Role.Assistant: box.Box(Ui.Card, 12); break;
                case Role.Error: box.Box(Ui.Error, 12); break;
                case Role.Permission: box.Box(Ui.Ask, 12); break;
                case Role.Tool:
                    box.style.marginTop = 4;
                    box.Add(Ui.Text("• " + message.Text, Ui.Muted));
                    return box;
            }
            if (message.Role != Role.Permission)
            {
                // One label can only hold a limited amount of text.
                for (var at = 0; at == 0 || at < message.Text.Length; at += 8000)
                    box.Add(Ui.Text(message.Text.Substring(at, Math.Min(8000, message.Text.Length - at))));
                return box;
            }

            box.Add(Ui.Text(L.T("Claude möchte: ", "Claude wants to: ") + message.Text));
            var details = new Foldout { text = L.T("Details ansehen", "Show details"), value = false };
            details.Add(Ui.Text(ToolText.Details(message.Input), Ui.Muted));
            box.Add(details);
            if (message.Allowed == null)
                box.Add(Ui.Row(Ui.Button(L.T("Erlauben", "Allow"), () => Answer(message, true), Ui.Warn),
                    Ui.Button(L.T("Ablehnen", "Deny"), () => Answer(message, false))));
            else
                box.Add(Ui.Text(message.Allowed.Value ? L.T("Erlaubt", "Allowed") : L.T("Abgelehnt", "Denied"), Ui.Muted));
            return box;
        }

        void Answer(ChatMessage message, bool allow)
        {
            session?.Answer(message, allow);
            Refresh();
        }

        void UpdateChrome()
        {
            if (titleButton == null) return;
            titleButton.text = (string.IsNullOrEmpty(chatTitle) ? L.T("Neuer Chat", "New chat") : ToolText.Shorten(chatTitle, 32)) + " ▾";
            var busy = session != null && session.Busy;
            stop.SetEnabled(busy);
            var foreign = !string.IsNullOrEmpty(folder) && !ChatStore.SameFolder(folder, ProjectFolder);
            status.text = busy ? L.T("Claude arbeitet …", "Claude is working …")
                : foreign ? L.T("Ordner: ", "Folder: ") + folder : "";
            chips.Clear();
            foreach (var attachment in attachments)
            {
                var current = attachment;
                chips.Add(Ui.Button(current.Label + "  ×", () => { attachments.Remove(current); UpdateChrome(); }));
            }
        }
    }
}
