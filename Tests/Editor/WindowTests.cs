using NUnit.Framework;
using UnityEditor;
using UnityEngine.UIElements;

namespace DerAgent100.ClaudeChat.Tests
{
    public class WindowTests
    {
        [Test]
        public void Window_builds_in_both_languages()
        {
            var german = Settings.German;
            var window = EditorWindow.GetWindow<ClaudeChatWindow>();
            try
            {
                foreach (var language in new[] { true, false })
                {
                    Settings.German = language;
                    ClaudeChatWindow.RebuildAll();
                    Assert.IsNotNull(window.rootVisualElement.Q<TextField>());
                    Assert.IsNotNull(window.rootVisualElement.Q<ScrollView>());
                }
            }
            finally
            {
                Settings.German = german;
                window.Close();
            }
        }

        [Test]
        public void Console_errors_can_be_attached()
        {
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Error, "claude-chat-test-error");
            UnityEngine.Debug.LogError("claude-chat-test-error");
            StringAssert.Contains("claude-chat-test-error", Attachments.Console().Text);
        }
    }
}
