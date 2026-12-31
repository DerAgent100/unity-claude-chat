using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DerAgent100.ClaudeChat.Tests
{
    public class SceneToolsTests
    {
        McpServer server;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            server = new McpServer("unity", SceneTools.All());
        }

        string Call(string tool, string arguments, bool expectError = false)
        {
            var response = server.Handle(new JObject
            {
                ["id"] = 1, ["method"] = "tools/call",
                ["params"] = new JObject { ["name"] = tool, ["arguments"] = JObject.Parse(arguments) }
            });
            var text = (string)response["result"]["content"][0]["text"];
            Assert.AreEqual(expectError, (bool)response["result"]["isError"], text);
            return text;
        }

        [Test]
        public void Creates_modifies_and_lists_objects()
        {
            Call("create_object", "{\"name\":\"World\"}");
            Call("create_object", "{\"name\":\"Tree\",\"primitive\":\"Cube\",\"parent\":\"World\",\"position\":[1,2,3]}");
            Call("create_object", "{\"name\":\"Tree\",\"parent\":\"World\"}");
            StringAssert.Contains("World/Tree[1]", Call("get_hierarchy", "{}"));
            Call("modify_object", "{\"path\":\"World/Tree\",\"scale\":[2,2,2]}");
            var tree = GameObject.Find("World").transform.GetChild(0);
            Assert.AreEqual(new Vector3(1, 2, 3), tree.localPosition);
            Assert.AreEqual(new Vector3(2, 2, 2), tree.localScale);
        }

        [Test]
        public void Adds_component_and_sets_properties()
        {
            Call("create_object", "{\"name\":\"Ball\"}");
            Call("add_component", "{\"path\":\"Ball\",\"type\":\"Rigidbody\"}");
            Call("set_property", "{\"path\":\"Ball\",\"component\":\"Rigidbody\",\"property\":\"m_Mass\",\"value\":5}");
            Assert.AreEqual(5f, GameObject.Find("Ball").GetComponent<Rigidbody>().mass);
            StringAssert.Contains("m_Mass = 5", Call("get_object", "{\"path\":\"Ball\"}"));
        }

        [Test]
        public void Errors_leave_the_scene_unchanged()
        {
            Call("create_object", "{\"name\":\"A\",\"position\":[1]}", true);
            Call("create_object", "{\"name\":\"A\",\"parent\":\"Nope\"}", true);
            Call("delete_object", "{\"path\":\"Nope\"}", true);
            Assert.IsFalse(ScenePaths.Roots().Any());
        }

        [Test]
        public void Only_reading_tools_run_without_asking()
        {
            var readOnly = SceneTools.All().Where(t => t.ReadOnly).Select(t => t.Name).ToArray();
            CollectionAssert.AreEquivalent(new[] { "get_hierarchy", "get_object", "capture_view" }, readOnly);
        }
    }
}
