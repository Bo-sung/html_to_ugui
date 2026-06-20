using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace HtmlToUgui.Editor
{
    /// <summary>
    /// Entry point (spec section 18): reads a generated page folder
    /// (Metadata/{Page}.ir.json + .assetManifest.json), imports assets, builds the
    /// StyleMap and the UGUI prefab.
    ///
    /// Use via menu: Tools ▸ HtmlToUgui ▸ Import Page From Folder…, or select the
    /// page folder in the Project window and use the context menu item.
    /// </summary>
    public class HtmlToUguiImporter : EditorWindow
    {
        private DefaultAsset pageFolder;
        private TMP_FontAsset fallbackFont;
        private bool backupExisting = true;

        [MenuItem("Tools/HtmlToUgui/Import Page…")]
        public static void ShowWindow()
        {
            var w = GetWindow<HtmlToUguiImporter>("HtmlToUgui Importer");
            w.minSize = new Vector2(420, 180);
        }

        /// <summary>
        /// Batchmode entry point: Unity.exe -batchmode -quit -executeMethod
        /// HtmlToUgui.Editor.HtmlToUguiImporter.ImportFromCommandLine
        /// -importPage Assets/Generated/&lt;Page&gt;
        /// </summary>
        public static void ImportFromCommandLine()
        {
            string page = "Assets/Generated/FrontierBastion";
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-importPage") page = args[i + 1];
            }
            Debug.Log($"[HtmlToUgui] Batch import: {page}");
            var prefab = Import(page, null, false);
            Debug.Log(prefab != null
                ? $"[HtmlToUgui] Batch import OK: {AssetDatabase.GetAssetPath(prefab)}"
                : "[HtmlToUgui] Batch import FAILED (null prefab)");
        }

        /// <summary>
        /// Batch helper: import TMP Essential Resources (shaders + TMP_Settings)
        /// into a fresh project so TMP_FontAsset creation works. Run once before
        /// importing pages. (Interactive users use Window ▸ TextMeshPro instead.)
        /// </summary>
        public static void ImportTmpEssentials()
        {
            string proj = Directory.GetParent(Application.dataPath).FullName;
            string cache = Path.Combine(proj, "Library", "PackageCache");
            if (!Directory.Exists(cache)) { Debug.LogError("[HtmlToUgui] No PackageCache"); return; }
            var pkgs = Directory.GetFiles(cache, "TMP Essential Resources.unitypackage", SearchOption.AllDirectories);
            if (pkgs.Length == 0) { Debug.LogError("[HtmlToUgui] TMP essentials package not found"); return; }
            Debug.Log($"[HtmlToUgui] Importing TMP essentials: {pkgs[0]}");
            // ImportPackage is async; exit only once it completes (run WITHOUT -quit).
            AssetDatabase.importPackageCompleted += name =>
            {
                Debug.Log($"[HtmlToUgui] TMP essentials imported: {name}");
                EditorApplication.Exit(0);
            };
            AssetDatabase.importPackageFailed += (name, error) =>
            {
                Debug.LogError($"[HtmlToUgui] TMP essentials import failed: {error}");
                EditorApplication.Exit(1);
            };
            AssetDatabase.ImportPackage(pkgs[0], false);
        }

        [MenuItem("Assets/HtmlToUgui/Import This Page Folder", false, 30)]
        public static void ImportSelected()
        {
            string path = AssetDatabase.GetAssetPath(Selection.activeObject);
            if (string.IsNullOrEmpty(path) || !AssetDatabase.IsValidFolder(path))
            {
                EditorUtility.DisplayDialog("HtmlToUgui", "Select a generated page folder in the Project window.", "OK");
                return;
            }
            Import(path, null, true);
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Import a generated page folder into a UGUI prefab.", EditorStyles.wordWrappedLabel);
            EditorGUILayout.Space();
            pageFolder = (DefaultAsset)EditorGUILayout.ObjectField("Page Folder", pageFolder, typeof(DefaultAsset), false);
            fallbackFont = (TMP_FontAsset)EditorGUILayout.ObjectField("Fallback Font (optional)", fallbackFont, typeof(TMP_FontAsset), false);
            backupExisting = EditorGUILayout.Toggle("Backup existing prefab", backupExisting);
            EditorGUILayout.Space();

            using (new EditorGUI.DisabledScope(pageFolder == null))
            {
                if (GUILayout.Button("Import", GUILayout.Height(32)))
                {
                    string path = AssetDatabase.GetAssetPath(pageFolder);
                    Import(path, fallbackFont, backupExisting);
                }
            }
        }

        /// <summary>Run the full import for a page folder asset path (under Assets/).</summary>
        public static GameObject Import(string pageFolderAssetPath, TMP_FontAsset fallbackFont, bool backupExisting)
        {
            pageFolderAssetPath = pageFolderAssetPath.TrimEnd('/');
            string metaDir = $"{pageFolderAssetPath}/Metadata";
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;

            string irPath = FindFile(Path.Combine(projectRoot, metaDir), ".ir.json");
            string manifestPath = FindFile(Path.Combine(projectRoot, metaDir), ".assetManifest.json");
            if (irPath == null || manifestPath == null)
            {
                EditorUtility.DisplayDialog("HtmlToUgui",
                    $"Could not find IR / manifest under:\n{metaDir}\n\nExpected {{Page}}.ir.json and {{Page}}.assetManifest.json.", "OK");
                return null;
            }

            AssetDatabase.Refresh();

            try
            {
                EditorUtility.DisplayProgressBar("HtmlToUgui", "Loading IR + manifest…", 0.1f);
                var doc = AssetManifestLoader.LoadIr(irPath);
                var manifest = AssetManifestLoader.LoadManifest(manifestPath);
                if (doc?.root == null)
                {
                    EditorUtility.DisplayDialog("HtmlToUgui", "IR document is empty or invalid.", "OK");
                    return null;
                }

                EditorUtility.DisplayProgressBar("HtmlToUgui", "Resolving assets…", 0.35f);
                var resolver = new AssetResolver(pageFolderAssetPath, manifest, fallbackFont);

                EditorUtility.DisplayProgressBar("HtmlToUgui", "Generating StyleMap…", 0.5f);
                StyleMapper.Generate(pageFolderAssetPath, doc.pageName, manifest, resolver);

                EditorUtility.DisplayProgressBar("HtmlToUgui", "Building UGUI hierarchy…", 0.7f);
                var builder = new UguiPrefabBuilder(resolver, doc.pageName);
                var root = builder.Build(doc);

                EditorUtility.DisplayProgressBar("HtmlToUgui", "Saving prefab…", 0.9f);
                string prefabDir = $"{pageFolderAssetPath}/Prefabs";
                Directory.CreateDirectory(Path.Combine(projectRoot, prefabDir));
                string prefabPath = $"{prefabDir}/{doc.pageName}.prefab";

                if (backupExisting && File.Exists(Path.Combine(projectRoot, prefabPath)))
                {
                    string bak = prefabPath + ".bak";
                    AssetDatabase.CopyAsset(prefabPath, bak);
                }

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Object.DestroyImmediate(root);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                int missing = 0;
                if (manifest.assets != null)
                    foreach (var a in manifest.assets) if (a.missing) missing++;

                Debug.Log($"[HtmlToUgui] Imported '{doc.pageName}' -> {prefabPath}\n" +
                          $"  assets: {manifest.assets?.Count ?? 0} ({missing} missing/fallback), colors: {manifest.colors?.Count ?? 0}");
                EditorGUIUtility.PingObject(prefab);
                return prefab;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static string FindFile(string dir, string suffix)
        {
            if (!Directory.Exists(dir)) return null;
            foreach (var f in Directory.GetFiles(dir))
            {
                if (f.EndsWith(suffix, System.StringComparison.OrdinalIgnoreCase)) return f;
            }
            return null;
        }
    }
}
