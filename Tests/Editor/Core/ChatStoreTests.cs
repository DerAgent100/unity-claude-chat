using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NUnit.Framework;

namespace DerAgent100.ClaudeChat.Tests
{
    public class ChatStoreTests
    {
        string root;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "ccstore" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "C--proj"));
        }

        [TearDown]
        public void TearDown() => Directory.Delete(root, true);

        string Write(string id, params string[] lines)
        {
            var path = Path.Combine(root, "C--proj", id + ".jsonl");
            File.WriteAllText(path, string.Join("\n", lines) + "\n", new UTF8Encoding(false));
            return path;
        }

        static string User(string text) => "{\"type\":\"user\",\"cwd\":\"C:\\\\proj\",\"message\":{\"role\":\"user\",\"content\":\"" + text + "\"}}";
        static string Assistant(string text) => "{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"text\",\"text\":\"" + text + "\"}]}}";

        [Test]
        public void Lists_title_folder_and_first_prompt()
        {
            Write("a", User("Make the player jump"), Assistant("ok"), "{\"type\":\"custom-title\",\"customTitle\":\"Jumping\"}");
            var chat = new ChatStore(root).List().Single();
            Assert.AreEqual("a", chat.Id);
            Assert.AreEqual("Jumping", chat.Title);
            Assert.AreEqual("C:\\proj", chat.Folder);
            Assert.AreEqual("Make the player jump", chat.Preview);
        }

        [Test]
        public void Title_falls_back_to_first_prompt_and_empty_files_are_skipped()
        {
            Write("a", User("Hello there"));
            Write("b", "{\"type\":\"mode\"}");
            Assert.AreEqual("Hello there", new ChatStore(root).List().Single().Title);
        }

        [Test]
        public void Finds_title_at_the_end_of_a_large_file()
        {
            var filler = Enumerable.Repeat(Assistant(new string('x', 1000)), 500);
            Write("a", new[] { User("start") }.Concat(filler).Concat(new[] { "{\"type\":\"custom-title\",\"customTitle\":\"Late\"}" }).ToArray());
            Assert.AreEqual("Late", new ChatStore(root).List().Single().Title);
        }

        [Test]
        public void Loads_messages_and_skips_meta_sidechain_and_tool_results()
        {
            var path = Write("a", User("q"), Assistant("a1"),
                "{\"type\":\"user\",\"isMeta\":true,\"message\":{\"content\":\"meta\"}}",
                "{\"type\":\"assistant\",\"isSidechain\":true,\"message\":{\"content\":[{\"type\":\"text\",\"text\":\"side\"}]}}",
                "{\"type\":\"user\",\"message\":{\"content\":[{\"type\":\"tool_result\",\"content\":\"r\"}]}}",
                "{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"tool_use\",\"name\":\"Edit\",\"input\":{\"file_path\":\"x.cs\"}}]}}");
            var messages = ChatStore.Load(path);
            CollectionAssert.AreEqual(new[] { Role.User, Role.Assistant, Role.Tool }, messages.Select(m => m.Role).ToArray());
            StringAssert.Contains("x.cs", messages[2].Text);
        }

        [Test]
        public void Load_reads_only_the_tail_of_huge_files()
        {
            var path = Write("a", Enumerable.Range(0, 100).Select(i => Assistant("m" + i)).ToArray());
            var messages = ChatStore.Load(path, maxBytes: 500);
            Assert.AreEqual("m99", messages.Last().Text);
            Assert.Less(messages.Count, 20);
        }

        [Test]
        public void Search_matches_message_text_and_returns_snippet()
        {
            Write("a", User("about shaders"), Assistant("the Fresnel effect works"));
            Write("b", User("other"));
            var hit = new ChatStore(root).Search("fresnel", CancellationToken.None).Single();
            Assert.AreEqual("a", hit.Chat.Id);
            StringAssert.Contains("Fresnel", hit.Snippet);
        }

        [Test]
        public void Finds_the_transcript_of_a_session()
        {
            var path = Write("abc", User("x"));
            Assert.AreEqual(path, ChatStore.FindTranscript("abc", root));
            Assert.IsNull(ChatStore.FindTranscript("zzz", root));
            Assert.IsNull(ChatStore.FindTranscript(null, root));
        }

        [Test]
        public void Missing_root_gives_empty_list()
            => Assert.IsEmpty(new ChatStore(Path.Combine(root, "none")).List());

        [TestCase("C:\\a\\Proj", "c:/a/proj/", true)]
        [TestCase("C:\\a\\Proj2", "C:\\a\\Proj", false)]
        [TestCase(null, "C:\\a", false)]
        public void Same_folder_ignores_case_and_separators(string a, string b, bool same)
            => Assert.AreEqual(same, ChatStore.SameFolder(a, b));
    }
}
