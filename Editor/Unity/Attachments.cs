using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DerAgent100.ClaudeChat
{
    sealed class Attachment
    {
        public string Label, Text;
        public ImageData? Image;
    }

    static class Attachments
    {
        const int MaxImageBytes = 5 * 1024 * 1024;

        public static Attachment Selection()
        {
            var selected = UnityEditor.Selection.objects;
            if (selected.Length == 0) return null;
            var lines = selected.Take(20).Select(o =>
            {
                var path = AssetDatabase.GetAssetPath(o);
                if (!string.IsNullOrEmpty(path)) return $"- {o.GetType().Name} asset: {path}";
                if (o is GameObject go)
                    return $"- GameObject in scene: {ScenePaths.Of(go)} (components: {string.Join(", ", go.GetComponents<Component>().Where(c => c != null).Select(c => c.GetType().Name))})";
                return $"- {o.GetType().Name}: {o.name}";
            });
            return new Attachment
            {
                Label = selected.Length == 1 ? selected[0].name : selected.Length + L.T(" Objekte", " objects"),
                Text = "Selected in Unity:\n" + string.Join("\n", lines)
            };
        }

        public static Attachment Console()
        {
            var text = ConsoleLog.Text();
            return text == "" ? null : new Attachment { Label = L.T("Konsolenfehler", "Console errors"), Text = "Recent Unity console errors:\n" + text };
        }

        public static Attachment ImageFile()
        {
            var path = EditorUtility.OpenFilePanelWithFilters(L.T("Bild wählen", "Choose image"), "", new[] { "PNG, JPG", "png,jpg,jpeg" });
            if (string.IsNullOrEmpty(path)) return null;
            if (new FileInfo(path).Length > MaxImageBytes)
            {
                EditorUtility.DisplayDialog("Claude Chat", L.T("Das Bild ist größer als 5 MB.", "The image is larger than 5 MB."), "OK");
                return null;
            }
            var type = path.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg";
            return new Attachment { Label = Path.GetFileName(path), Image = new ImageData(type, File.ReadAllBytes(path)) };
        }

        public static Attachment Screenshot(bool sceneView)
        {
            var png = Capture(sceneView);
            if (png == null) return null;
            return new Attachment { Label = sceneView ? L.T("Screenshot Szene", "Scene screenshot") : L.T("Screenshot Spiel", "Game screenshot"), Image = new ImageData("image/png", png) };
        }

        /// <summary>Renders the scene view camera or the main camera. Screen space overlay UI is not included.</summary>
        public static byte[] Capture(bool sceneView)
        {
            var camera = sceneView ? SceneView.lastActiveSceneView?.camera : Camera.main != null ? Camera.main : Camera.allCameras.FirstOrDefault();
            if (camera == null) return null;
            var aspect = camera.aspect > 0.1f ? camera.aspect : 16f / 9f;
            int width = 1280, height = Mathf.Clamp(Mathf.RoundToInt(width / aspect), 64, 1280);
            var target = RenderTexture.GetTemporary(width, height, 24);
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                return texture.EncodeToPNG();
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(texture);
            }
        }
    }
}
