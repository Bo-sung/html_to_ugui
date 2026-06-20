using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace HtmlToUgui.Editor
{
    /// <summary>
    /// Batch helper to render an imported UGUI prefab to a PNG for visual
    /// verification against the source web page. Not part of the importer flow.
    /// </summary>
    public static class PrefabPreviewRenderer
    {
        public static void Render()
        {
            string prefabPath = "Assets/Generated/FrontierBastion/Prefabs/FrontierBastion.prefab";
            string outPath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "render.png");
            int w = 1920, h = 1080;
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-prefab") prefabPath = args[i + 1];
                if (args[i] == "-out") outPath = args[i + 1];
                if (args[i] == "-w") int.TryParse(args[i + 1], out w);
                if (args[i] == "-h") int.TryParse(args[i + 1], out h);
            }

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("RenderCam");
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(5f / 255f, 8f / 255f, 14f / 255f, 1f);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 1000f;
            var rt = new RenderTexture(w, h, 24) { antiAliasing = 4 };
            cam.targetTexture = rt;

            var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 100f;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) { Debug.LogError($"[HtmlToUgui] Prefab not found: {prefabPath}"); EditorApplication.Exit(1); return; }
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, canvasGo.transform);
            var rtf = inst.GetComponent<RectTransform>();
            rtf.anchorMin = new Vector2(0, 1);
            rtf.anchorMax = new Vector2(0, 1);
            rtf.pivot = new Vector2(0, 1);
            rtf.anchoredPosition = Vector2.zero;

            // Populate TMP dynamic atlases and lay out the canvas before rendering.
            foreach (var t in inst.GetComponentsInChildren<TMP_Text>(true)) t.ForceMeshUpdate();
            Canvas.ForceUpdateCanvases();
            foreach (var t in inst.GetComponentsInChildren<TMP_Text>(true)) t.ForceMeshUpdate();
            Canvas.ForceUpdateCanvases();

            cam.Render();
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;

            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            Debug.Log($"[HtmlToUgui] Rendered prefab -> {outPath}");
            EditorApplication.Exit(0);
        }
    }
}
