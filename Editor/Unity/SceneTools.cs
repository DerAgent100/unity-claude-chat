using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DerAgent100.ClaudeChat
{
    /// <summary>The tools Claude gets to work with the open scene. Every change can be undone.</summary>
    static class SceneTools
    {
        static JObject Schema(params string[] fields)
        {
            var properties = new JObject();
            foreach (var field in fields)
            {
                var parts = field.Split(new[] { ':' }, 3);
                var schema = new JObject { ["description"] = parts[2] };
                if (parts[1] == "vector") { schema["type"] = "array"; schema["items"] = new JObject { ["type"] = "number" }; }
                else if (parts[1] != "any") schema["type"] = parts[1];
                properties[parts[0]] = schema;
            }
            return properties;
        }

        const string PathHelp = "path:string:Object path like Root/Child, as returned by get_hierarchy";

        public static List<McpTool> All() => new List<McpTool>
        {
            new McpTool("get_hierarchy", "Lists the objects of the open Unity scene with their components.", Schema(), _ => Hierarchy()) { ReadOnly = true },
            new McpTool("get_object", "Shows one object's transform, components and serialized properties.", Schema(PathHelp), a => Describe(ScenePaths.Find((string)a["path"]))) { ReadOnly = true },
            new McpTool("capture_view", "Returns a picture of the scene view or the main game camera.", Schema("view:string:scene or game"), a =>
            {
                var png = Attachments.Capture((string)a["view"] != "game");
                return png == null ? ToolResult.FromText("No camera available.", true) : ToolResult.FromPng(png);
            }) { ReadOnly = true },
            new McpTool("create_object", "Creates a GameObject in the open scene.",
                Schema("name:string:Name", "primitive:string:Optional: Cube, Sphere, Capsule, Cylinder, Plane or Quad", "parent:string:Optional parent path", "position:vector:Local [x,y,z]", "rotation:vector:Local euler [x,y,z]", "scale:vector:Local [x,y,z]"), Create),
            new McpTool("modify_object", "Changes name, parent, active state or transform of an object.",
                Schema(PathHelp, "name:string:New name", "parent:string:New parent path, empty string for none", "active:boolean:Active state", "position:vector:Local [x,y,z]", "rotation:vector:Local euler [x,y,z]", "scale:vector:Local [x,y,z]"), Modify),
            new McpTool("add_component", "Adds a component to an object.", Schema(PathHelp, "type:string:Component type name, e.g. Rigidbody or a script class"), AddComponent),
            new McpTool("set_property", "Sets a serialized property of a component. Use get_object to see property names.",
                Schema(PathHelp, "component:string:Component type name", "property:string:Serialized property path, e.g. m_Mass", "value:any:Number, boolean, string, array for vectors and colors, or an asset or object path for references"), SetProperty),
            new McpTool("instantiate_prefab", "Places a prefab asset into the scene.", Schema("asset:string:Asset path like Assets/X.prefab", "parent:string:Optional parent path", "position:vector:Local [x,y,z]"), Instantiate),
            new McpTool("delete_object", "Deletes an object and its children.", Schema(PathHelp), a =>
            {
                var go = ScenePaths.Find((string)a["path"]);
                Undo.DestroyObjectImmediate(go);
                return ToolResult.FromText("Deleted.");
            }),
            new McpTool("save_scene", "Saves all open scenes.", Schema(), _ =>
                EditorSceneManager.SaveOpenScenes() ? ToolResult.FromText("Saved.") : ToolResult.FromText("Saving failed.", true))
        };

        static ToolResult Hierarchy()
        {
            var text = new StringBuilder();
            var count = 0;
            void Walk(GameObject go, int depth)
            {
                if (++count > 500) return;
                var components = go.GetComponents<Component>().Where(c => c != null && !(c is Transform)).Select(c => c.GetType().Name);
                text.Append(' ', depth * 2).Append(ScenePaths.Of(go));
                if (!go.activeSelf) text.Append(" (inactive)");
                text.Append("  [").Append(string.Join(", ", components)).Append("]\n");
                foreach (var child in ScenePaths.Children(go)) Walk(child, depth + 1);
            }
            foreach (var root in ScenePaths.Roots()) Walk(root, 0);
            if (count > 500) text.Append("… list cut off after 500 objects\n");
            return ToolResult.FromText(text.Length == 0 ? "The scene is empty." : text.ToString());
        }

        static ToolResult Describe(GameObject go)
        {
            var t = go.transform;
            var text = new StringBuilder($"{ScenePaths.Of(go)}\nactive: {go.activeSelf}, tag: {go.tag}, layer: {LayerMask.LayerToName(go.layer)}\n")
                .Append($"localPosition: {t.localPosition}, localEulerAngles: {t.localEulerAngles}, localScale: {t.localScale}\n");
            foreach (var component in go.GetComponents<Component>())
            {
                if (component == null) { text.Append("(missing script)\n"); continue; }
                text.Append("## ").Append(component.GetType().Name).Append('\n');
                if (component is Transform) continue;
                var property = new SerializedObject(component).GetIterator();
                var shown = 0;
                for (var enter = true; property.NextVisible(enter) && shown < 40; enter = false, shown++)
                    text.Append("  ").Append(property.propertyPath).Append(" = ").Append(Value(property)).Append('\n');
            }
            return ToolResult.FromText(ToolText.Shorten(text.ToString(), 12000));
        }

        static string Value(SerializedProperty p)
        {
            switch (p.propertyType)
            {
                case SerializedPropertyType.Integer: return p.longValue.ToString();
                case SerializedPropertyType.Float: return p.doubleValue.ToString(CultureInfo.InvariantCulture);
                case SerializedPropertyType.Boolean: return p.boolValue.ToString();
                case SerializedPropertyType.String: return p.stringValue;
                case SerializedPropertyType.Enum: return p.enumValueIndex >= 0 ? p.enumNames[p.enumValueIndex] : "?";
                case SerializedPropertyType.Vector2: return p.vector2Value.ToString();
                case SerializedPropertyType.Vector3: return p.vector3Value.ToString();
                case SerializedPropertyType.Vector4: return p.vector4Value.ToString();
                case SerializedPropertyType.Color: return p.colorValue.ToString();
                case SerializedPropertyType.ObjectReference: return p.objectReferenceValue == null ? "none" : p.objectReferenceValue.name;
                default: return "(" + p.propertyType + ")";
            }
        }

        static Vector3 Vector(JToken token)
        {
            if (!(token is JArray a) || a.Count != 3) throw new ArgumentException("Vectors need three numbers: [x,y,z].");
            return new Vector3((float)a[0], (float)a[1], (float)a[2]);
        }

        static void ApplyTransform(Transform t, JObject a)
        {
            if (a["position"] != null) t.localPosition = Vector(a["position"]);
            if (a["rotation"] != null) t.localEulerAngles = Vector(a["rotation"]);
            if (a["scale"] != null) t.localScale = Vector(a["scale"]);
        }

        static void Place(GameObject go, string parent)
        {
            if (!string.IsNullOrEmpty(parent)) go.transform.SetParent(ScenePaths.Find(parent).transform, false);
            else
            {
                var prefab = PrefabStageUtility.GetCurrentPrefabStage();
                if (prefab != null) go.transform.SetParent(prefab.prefabContentsRoot.transform, false);
            }
        }

        static ToolResult Create(JObject a)
        {
            var primitive = (string)a["primitive"];
            // Validate everything before creating, so a failure leaves nothing behind.
            var type = default(PrimitiveType);
            if (!string.IsNullOrEmpty(primitive) && !Enum.TryParse(primitive, true, out type))
                throw new ArgumentException("Unknown primitive: " + primitive);
            foreach (var key in new[] { "position", "rotation", "scale" })
                if (a[key] != null) Vector(a[key]);
            var parent = (string)a["parent"];
            if (!string.IsNullOrEmpty(parent)) ScenePaths.Find(parent);

            var go = string.IsNullOrEmpty(primitive) ? new GameObject() : GameObject.CreatePrimitive(type);
            go.name = (string)a["name"] ?? (primitive ?? "GameObject");
            Place(go, parent);
            ApplyTransform(go.transform, a);
            Undo.RegisterCreatedObjectUndo(go, "Claude: create " + go.name);
            return ToolResult.FromText("Created " + ScenePaths.Of(go));
        }

        static ToolResult Modify(JObject a)
        {
            var go = ScenePaths.Find((string)a["path"]);
            foreach (var key in new[] { "position", "rotation", "scale" })
                if (a[key] != null) Vector(a[key]);
            var parent = (string)a["parent"];
            var newParent = string.IsNullOrEmpty(parent) ? null : ScenePaths.Find(parent).transform;
            if (newParent != null && newParent.IsChildOf(go.transform))
                throw new ArgumentException("An object cannot become its own child.");

            Undo.RecordObject(go, "Claude: modify");
            Undo.RecordObject(go.transform, "Claude: modify");
            if (a["parent"] != null) Undo.SetTransformParent(go.transform, newParent, "Claude: move");
            if (a["name"] != null) go.name = (string)a["name"];
            if (a["active"] != null) go.SetActive((bool)a["active"]);
            ApplyTransform(go.transform, a);
            if (!Application.isPlaying) EditorSceneManager.MarkSceneDirty(go.scene);
            return ToolResult.FromText("Changed " + ScenePaths.Of(go));
        }

        static Type ComponentType(string name)
        {
            var matches = TypeCache.GetTypesDerivedFrom<Component>()
                .Where(t => !t.IsAbstract && (t.FullName == name || t.Name == name)).ToList();
            if (matches.Count == 0) throw new ArgumentException("Unknown component type: " + name);
            var exact = matches.FirstOrDefault(t => t.FullName == name)
                ?? matches.FirstOrDefault(t => t.Namespace == "UnityEngine");
            if (exact != null) return exact;
            if (matches.Count > 1) throw new ArgumentException("Ambiguous, use the full name: " + string.Join(", ", matches.Select(t => t.FullName)));
            return matches[0];
        }

        static ToolResult AddComponent(JObject a)
        {
            var go = ScenePaths.Find((string)a["path"]);
            var type = ComponentType((string)a["type"]);
            return Undo.AddComponent(go, type) != null
                ? ToolResult.FromText("Added " + type.Name)
                : ToolResult.FromText("Unity refused to add " + type.Name, true);
        }

        static ToolResult SetProperty(JObject a)
        {
            var go = ScenePaths.Find((string)a["path"]);
            var component = go.GetComponent(ComponentType((string)a["component"]));
            if (component == null) throw new ArgumentException("The object has no such component.");
            var serialized = new SerializedObject(component);
            var property = serialized.FindProperty((string)a["property"]);
            if (property == null) throw new ArgumentException("No serialized property with that name.");
            Assign(property, a["value"]);
            serialized.ApplyModifiedProperties();
            return ToolResult.FromText($"{property.propertyPath} = {Value(property)}");
        }

        static void Assign(SerializedProperty p, JToken value)
        {
            if (value == null) throw new ArgumentException("Value is missing.");
            float[] Numbers(int count) => value is JArray array && array.Count == count
                ? array.Select(v => (float)v).ToArray() : throw new ArgumentException($"Expected {count} numbers.");
            switch (p.propertyType)
            {
                case SerializedPropertyType.Integer: p.longValue = (long)value; break;
                case SerializedPropertyType.Float: p.doubleValue = (double)value; break;
                case SerializedPropertyType.Boolean: p.boolValue = (bool)value; break;
                case SerializedPropertyType.String: p.stringValue = (string)value; break;
                case SerializedPropertyType.Enum:
                    var index = value.Type == JTokenType.Integer ? (int)value
                        : Array.FindIndex(p.enumNames, n => n.Equals((string)value, StringComparison.OrdinalIgnoreCase));
                    if (index < 0 || index >= p.enumNames.Length) throw new ArgumentException("Allowed values: " + string.Join(", ", p.enumNames));
                    p.enumValueIndex = index;
                    break;
                case SerializedPropertyType.Vector2: var v2 = Numbers(2); p.vector2Value = new Vector2(v2[0], v2[1]); break;
                case SerializedPropertyType.Vector3: var v3 = Numbers(3); p.vector3Value = new Vector3(v3[0], v3[1], v3[2]); break;
                case SerializedPropertyType.Vector4: var v4 = Numbers(4); p.vector4Value = new Vector4(v4[0], v4[1], v4[2], v4[3]); break;
                case SerializedPropertyType.Color: var c = Numbers(4); p.colorValue = new Color(c[0], c[1], c[2], c[3]); break;
                case SerializedPropertyType.ObjectReference: p.objectReferenceValue = Reference(p, (string)value); break;
                default: throw new ArgumentException("This property type cannot be set: " + p.propertyType);
            }
        }

        static Object Reference(SerializedProperty p, string path)
        {
            if (string.IsNullOrEmpty(path) || path == "none") return null;
            // Unity names the field type "PPtr<$Name>".
            var wanted = p.type.Replace("PPtr<", "").Replace("$", "").TrimEnd('>');
            bool Fits(Object o) => o != null && Is(o.GetType(), wanted);
            if (path.StartsWith("Assets/") || path.StartsWith("Packages/"))
                return AssetDatabase.LoadAllAssetsAtPath(path).FirstOrDefault(Fits)
                    ?? throw new ArgumentException($"No {wanted} asset at {path}.");
            var go = ScenePaths.Find(path);
            if (Fits(go)) return go;
            return go.GetComponents<Component>().FirstOrDefault(Fits)
                ?? throw new ArgumentException($"{path} has no {wanted}.");
        }

        static bool Is(Type type, string name)
        {
            for (; type != null; type = type.BaseType)
                if (type.Name == name) return true;
            return false;
        }

        static ToolResult Instantiate(JObject a)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>((string)a["asset"]);
            if (asset == null) throw new ArgumentException("No prefab at that asset path.");
            var parent = (string)a["parent"];
            if (!string.IsNullOrEmpty(parent)) ScenePaths.Find(parent);
            if (a["position"] != null) Vector(a["position"]);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            Place(go, parent);
            ApplyTransform(go.transform, a);
            Undo.RegisterCreatedObjectUndo(go, "Claude: instantiate");
            return ToolResult.FromText("Created " + ScenePaths.Of(go));
        }
    }
}
