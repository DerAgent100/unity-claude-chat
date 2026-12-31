using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DerAgent100.ClaudeChat
{
    /// <summary>Addresses objects as "Root/Child"; equal names among siblings get an index: "Tree[1]".</summary>
    static class ScenePaths
    {
        public static IEnumerable<GameObject> Roots()
        {
            var prefab = PrefabStageUtility.GetCurrentPrefabStage();
            if (prefab != null) return new[] { prefab.prefabContentsRoot };
            return Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt)
                .Where(s => s.isLoaded).SelectMany(s => s.GetRootGameObjects());
        }

        public static IEnumerable<GameObject> Children(GameObject parent) =>
            parent == null ? Roots() : Enumerable.Range(0, parent.transform.childCount).Select(i => parent.transform.GetChild(i).gameObject);

        public static string Of(GameObject go)
        {
            var parent = go.transform.parent == null ? null : go.transform.parent.gameObject;
            var twins = Children(parent).Where(c => c.name == go.name).ToList();
            var index = twins.IndexOf(go);
            var name = index > 0 ? $"{go.name}[{index}]" : go.name;
            return parent == null ? name : Of(parent) + "/" + name;
        }

        public static GameObject Find(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("Object path is missing.");
            GameObject current = null;
            foreach (var part in path.Trim('/').Split('/'))
            {
                var children = Children(current).ToList();
                // The literal name wins, so that names containing brackets still work.
                var found = children.FirstOrDefault(c => c.name == part);
                var open = part.LastIndexOf('[');
                if (found == null && open > 0 && part.EndsWith("]") && int.TryParse(part.Substring(open + 1, part.Length - open - 2), out var index))
                    found = children.Where(c => c.name == part.Substring(0, open)).Skip(index).FirstOrDefault();
                current = found != null ? found : throw new ArgumentException($"No object at '{path}'.");
            }
            return current;
        }
    }
}
