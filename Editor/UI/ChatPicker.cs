using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.UIElements;

namespace DerAgent100.ClaudeChat
{
    /// <summary>All chats on this computer, grouped by folder, with full text search.</summary>
    sealed class ChatPicker : VisualElement
    {
        const int PerFolder = 100, MaxHits = 100;
        readonly ChatStore store = new ChatStore();
        readonly string projectFolder;
        readonly Action<ChatInfo> open;
        readonly ScrollView results = new ScrollView();
        readonly ConcurrentQueue<SearchHit> hits = new ConcurrentQueue<SearchHit>();
        Task<List<ChatInfo>> loading;
        CancellationTokenSource search;
        List<ChatInfo> chats;
        IVisualElementScheduledItem debounce;
        int shown;

        public ChatPicker(string projectFolder, Action<ChatInfo> open, Action close, Action newChat)
        {
            this.projectFolder = projectFolder;
            this.open = open;
            style.flexGrow = 1;
            Add(Ui.Row(Ui.Button(L.T("‹ Zurück", "‹ Back"), close), Ui.Button(L.T("+ Neu", "+ New"), newChat)));
            var field = new TextField { tooltip = L.T("In allen Chats suchen", "Search all chats") };
            field.RegisterValueChangedCallback(e =>
            {
                debounce?.Pause();
                debounce = schedule.Execute(() => Search(e.newValue.Trim()));
                debounce.ExecuteLater(300);
            });
            Add(Ui.Text(L.T("Suchen", "Search"), Ui.Muted));
            Add(field);
            results.style.flexGrow = 1;
            Add(results);

            results.Add(Ui.Text(L.T("Lade Chats …", "Loading chats …"), Ui.Muted));
            loading = Task.Run(() => store.List());
            schedule.Execute(Tick).Every(100);
            RegisterCallback<DetachFromPanelEvent>(_ => search?.Cancel());
        }

        void Tick()
        {
            if (loading != null && loading.IsCompleted)
            {
                chats = loading.IsFaulted ? new List<ChatInfo>() : loading.Result;
                loading = null;
                if (search == null) ShowFolders();
            }
            while (hits.TryDequeue(out var hit))
                if (shown++ < MaxHits) results.Add(Entry(hit.Chat, hit.Snippet, true));
        }

        void ShowFolders()
        {
            results.Clear();
            var groups = chats.GroupBy(c => c.Folder ?? "?", StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => ChatStore.SameFolder(g.Key, projectFolder))
                .ThenByDescending(g => g.Max(c => c.Modified)).ToList();
            if (groups.Count == 0) results.Add(Ui.Text(L.T("Noch keine Chats.", "No chats yet."), Ui.Muted));
            foreach (var group in groups)
            {
                var inFolder = group.ToList();
                var current = ChatStore.SameFolder(group.Key, projectFolder);
                var name = group.Key.TrimEnd('/', '\\').Split('/', '\\').Last();
                var folder = new Foldout { text = $"{name}  · {inFolder.Count}", value = current, tooltip = group.Key };
                // Entries are only built when a folder is opened; there can be thousands of chats.
                void Fill()
                {
                    if (folder.contentContainer.childCount > 0) return;
                    foreach (var chat in inFolder.Take(PerFolder)) folder.Add(Entry(chat, null, false));
                    if (inFolder.Count > PerFolder) folder.Add(Ui.Text(L.T("Ältere über die Suche finden.", "Use search for older ones."), Ui.Muted));
                }
                folder.RegisterValueChangedCallback(e => { if (e.newValue) Fill(); });
                if (current) Fill();
                results.Add(folder);
            }
        }

        VisualElement Entry(ChatInfo chat, string snippet, bool withFolder)
        {
            var entry = new VisualElement().Box(Ui.Card, 8);
            entry.style.marginTop = 4;
            entry.Add(Ui.Text(ToolText.Shorten(chat.Title, 80)));
            var detail = chat.Modified.ToString(Settings.German ? "dd.MM.yyyy HH:mm" : "yyyy-MM-dd HH:mm");
            if (withFolder) detail = (chat.Folder ?? "?") + "  ·  " + detail;
            entry.Add(Ui.Text(detail, Ui.Muted));
            if (snippet != null) entry.Add(Ui.Text("„" + snippet + "“", Ui.Muted));
            foreach (var label in entry.Query<Label>().ToList()) label.selection.isSelectable = false;
            entry.RegisterCallback<ClickEvent>(_ => open(chat));
            return entry;
        }

        void Search(string query)
        {
            search?.Cancel();
            search = null;
            while (hits.TryDequeue(out _)) { }
            shown = 0;
            if (query.Length < 2)
            {
                if (chats != null) ShowFolders();
                return;
            }
            results.Clear();
            results.Add(Ui.Text(L.T("Treffer:", "Results:"), Ui.Muted));
            search = new CancellationTokenSource();
            var cancel = search.Token;
            Task.Run(() =>
            {
                foreach (var hit in store.Search(query, cancel))
                    if (!cancel.IsCancellationRequested) hits.Enqueue(hit);
            });
        }
    }
}
