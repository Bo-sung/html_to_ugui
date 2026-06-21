using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace HtmlToUgui.Editor
{
    /// <summary>
    /// Entry point (spec section 18). Reads a converter "page folder"
    /// (Metadata/{Page}.ir.json + .assetManifest.json + Sprites/Fonts/…) that may
    /// live ANYWHERE on disk, and generates the Unity assets (sprites, TMP fonts,
    /// StyleMap, prefab) into <c>Assets/Generated/{Page}/</c>. The source folder's
    /// IR/Debug/metadata never enter the project — only the assets a prefab must
    /// reference are imported.
    ///
    /// Menu: Tools ▸ HtmlToUgui ▸ Import Page… (pick any folder), or right-click a
    /// page folder already under Assets ▸ HtmlToUgui ▸ Import This Page Folder.
    /// </summary>
    public class HtmlToUguiImporter : EditorWindow
    {
        private const string DefaultOutputBase = "Assets/Generated";

        private string sourceFolderPath = "";
        private string outputBase = DefaultOutputBase;
        private TMP_FontAsset fallbackFont;
        private bool backupExisting = true;

        [MenuItem("Tools/HtmlToUgui/Import Page…")]
        public static void ShowWindow()
        {
            var w = GetWindow<HtmlToUguiImporter>("HtmlToUgui Importer");
            w.minSize = new Vector2(460, 210);
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Import a converter page folder into a UGUI prefab.", EditorStyles.wordWrappedLabel);
            EditorGUILayout.LabelField("The folder may be anywhere on disk; only generated assets are written under Assets/.",
                EditorStyles.miniLabel);
            EditorGUILayout.Space();

            using (new EditorGUILayout.HorizontalScope())
            {
                sourceFolderPath = EditorGUILayout.TextField("Page Folder", sourceFolderPath);
                if (GUILayout.Button("Browse…", GUILayout.Width(72)))
                {
                    string start = Directory.Exists(sourceFolderPath) ? sourceFolderPath : "";
                    string picked = EditorUtility.OpenFolderPanel("Select converter page folder", start, "");
                    if (!string.IsNullOrEmpty(picked)) sourceFolderPath = picked;
                }
            }
            outputBase = EditorGUILayout.TextField("Output Base (under Assets)", outputBase);
            fallbackFont = (TMP_FontAsset)EditorGUILayout.ObjectField("Fallback Font (optional)", fallbackFont, typeof(TMP_FontAsset), false);
            backupExisting = EditorGUILayout.Toggle("Backup existing prefab", backupExisting);
            EditorGUILayout.Space();

            using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(sourceFolderPath)))
            {
                if (GUILayout.Button("Import", GUILayout.Height(32)))
                {
                    Import(sourceFolderPath, outputBase, fallbackFont, backupExisting);
                }
            }
        }

        [MenuItem("Assets/HtmlToUgui/Import This Page Folder", false, 30)]
        public static void ImportSelected()
        {
            string path = AssetDatabase.GetAssetPath(Selection.activeObject);
            if (string.IsNullOrEmpty(path) || !AssetDatabase.IsValidFolder(path))
            {
                EditorUtility.DisplayDialog("HtmlToUgui", "Select a converter page folder in the Project window.", "OK");
                return;
            }
            Import(path, DefaultOutputBase, null, true);
        }

        /// <summary>
        /// Batchmode entry point: Unity.exe -batchmode -quit -executeMethod
        /// HtmlToUgui.Editor.HtmlToUguiImporter.ImportFromCommandLine
        /// -sourceFolder &lt;path&gt; [-outputBase Assets/Generated]
        /// (-importPage is accepted as an alias for -sourceFolder.)
        /// </summary>
        public static void ImportFromCommandLine()
        {
            string source = "Assets/Generated/FrontierBastion";
            string outBase = DefaultOutputBase;
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-sourceFolder" || args[i] == "-importPage") source = args[i + 1];
                if (args[i] == "-outputBase") outBase = args[i + 1];
            }
            Debug.Log($"[HtmlToUgui] Batch import: source='{source}' outputBase='{outBase}'");
            var prefab = Import(source, outBase, null, false);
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

        /// <summary>
        /// Read a page folder (any path) and generate UGUI assets + prefab under
        /// <paramref name="outputBase"/>/{PageName} (must be under Assets/).
        /// </summary>
        public static GameObject Import(string sourceFolder, string outputBase, TMP_FontAsset fallbackFont, bool backupExisting)
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string sourceOs = ResolveDir(sourceFolder, projectRoot);
            outputBase = outputBase.Replace('\\', '/').TrimEnd('/');
            if (!outputBase.StartsWith("Assets"))
            {
                EditorUtility.DisplayDialog("HtmlToUgui", $"Output base must be under Assets/ (got '{outputBase}').", "OK");
                return null;
            }

            string metaDir = Path.Combine(sourceOs, "Metadata");
            string irPath = FindFile(metaDir, ".ir.json");
            string manifestPath = FindFile(metaDir, ".assetManifest.json");
            if (irPath == null || manifestPath == null)
            {
                EditorUtility.DisplayDialog("HtmlToUgui",
                    $"Could not find IR / manifest under:\n{metaDir}\n\nExpected {{Page}}.ir.json and {{Page}}.assetManifest.json.", "OK");
                return null;
            }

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

                string outputAssetDir = $"{outputBase}/{doc.pageName}";
                Directory.CreateDirectory(Path.Combine(projectRoot, outputAssetDir));

                // Copy generated event-handler scripts into the project so the type
                // exists (wiring happens on the next import, after they compile).
                CopyScripts(sourceOs, outputAssetDir, projectRoot);

                EditorUtility.DisplayProgressBar("HtmlToUgui", "Resolving assets…", 0.35f);
                var resolver = new AssetResolver(sourceOs, outputAssetDir, manifest, fallbackFont);

                EditorUtility.DisplayProgressBar("HtmlToUgui", "Generating StyleMap…", 0.5f);
                StyleMapper.Generate(outputAssetDir, doc.pageName, manifest, resolver);

                EditorUtility.DisplayProgressBar("HtmlToUgui", "Building UGUI hierarchy…", 0.7f);
                var builder = new UguiPrefabBuilder(resolver, doc.pageName, outputAssetDir);
                var root = builder.Build(doc);

                EditorUtility.DisplayProgressBar("HtmlToUgui", "Saving prefab…", 0.9f);
                string prefabDir = $"{outputAssetDir}/Prefabs";
                Directory.CreateDirectory(Path.Combine(projectRoot, prefabDir));
                string prefabPath = $"{prefabDir}/{doc.pageName}.prefab";

                if (backupExisting && File.Exists(Path.Combine(projectRoot, prefabPath)))
                {
                    AssetDatabase.CopyAsset(prefabPath, prefabPath + ".bak");
                }

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Object.DestroyImmediate(root);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                int missing = 0;
                if (manifest.assets != null)
                    foreach (var a in manifest.assets) if (a.missing) missing++;

                Debug.Log($"[HtmlToUgui] Imported '{doc.pageName}'\n" +
                          $"  source: {sourceOs}\n  output: {prefabPath}\n" +
                          $"  assets: {manifest.assets?.Count ?? 0} ({missing} missing/fallback), colors: {manifest.colors?.Count ?? 0}");
                EditorGUIUtility.PingObject(prefab);
                return prefab;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        /// <summary>Copy the converter's Scripts/*.cs (event stubs) into the project.</summary>
        private static void CopyScripts(string sourceOs, string outputAssetDir, string projectRoot)
        {
            string srcScripts = Path.Combine(sourceOs, "Scripts");
            if (!Directory.Exists(srcScripts)) return;
            string destDirOs = Path.Combine(projectRoot, outputAssetDir, "Scripts");
            bool copiedAny = false;
            foreach (var cs in Directory.GetFiles(srcScripts, "*.cs"))
            {
                string destOs = Path.Combine(destDirOs, Path.GetFileName(cs));
                if (Path.GetFullPath(cs) == Path.GetFullPath(destOs)) continue;
                Directory.CreateDirectory(destDirOs);
                if (!File.Exists(destOs)) // don't clobber edited handler bodies
                {
                    File.Copy(cs, destOs, false);
                    AssetDatabase.ImportAsset($"{outputAssetDir}/Scripts/{Path.GetFileName(cs)}");
                    copiedAny = true;
                }
            }
            if (copiedAny)
            {
                Debug.Log("[HtmlToUgui] Copied event-handler script(s). Re-run import after compile to wire Button.onClick.");
            }
        }

        /// <summary>Resolve a folder arg to an absolute OS path (project-relative if not rooted).</summary>
        private static string ResolveDir(string folder, string projectRoot)
        {
            folder = folder.Trim();
            return Path.IsPathRooted(folder) ? folder : Path.Combine(projectRoot, folder);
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
