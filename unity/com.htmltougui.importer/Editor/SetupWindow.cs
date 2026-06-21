using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace HtmlToUgui.Editor
{
    /// <summary>
    /// One-stop dependency check + setup. Verifies the packages/resources HtmlToUgui
    /// needs and offers a fix button for each missing item (install package, import
    /// TMP Essentials, publish the .NET CLI).
    /// </summary>
    public class SetupWindow : EditorWindow
    {
        private bool _ugui, _newtonsoft, _tmp, _dotnet, _cli;
        private string _dotnetVer = "", _cliPath = "";
        private AddRequest _addRequest;
        private GUIStyle _ok, _bad;

        [MenuItem("Tools/HtmlToUgui/Setup && Dependency Check")]
        public static void ShowWindow()
        {
            var w = GetWindow<SetupWindow>("HtmlToUgui Setup");
            w.minSize = new Vector2(520, 320);
            w.Recheck();
        }

        private void OnEnable() => Recheck();

        private void Recheck()
        {
            var pkgs = SafeRegisteredPackages();
            _ugui = pkgs.Contains("com.unity.ugui");
            _newtonsoft = pkgs.Contains("com.unity.nuget.newtonsoft-json");
            _tmp = AssetDatabase.FindAssets("t:TMP_Settings").Length > 0;
            _dotnet = TryRun("dotnet", "--version", out _dotnetVer, 8000) == 0;
            _dotnetVer = _dotnetVer.Trim();
            _cliPath = ConvertFromWeb.ResolveCli("") ?? "";
            _cli = !string.IsNullOrEmpty(_cliPath);
            Repaint();
        }

        private void OnGUI()
        {
            _ok ??= new GUIStyle(EditorStyles.boldLabel) { normal = { textColor = new Color(0.3f, 0.8f, 0.4f) } };
            _bad ??= new GUIStyle(EditorStyles.boldLabel) { normal = { textColor = new Color(0.9f, 0.45f, 0.3f) } };

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("HtmlToUgui — Dependency Check", EditorStyles.largeLabel);
            EditorGUILayout.LabelField("Required to convert designs into UGUI prefabs.", EditorStyles.miniLabel);
            EditorGUILayout.Space();

            Row("UGUI (com.unity.ugui)", _ugui, "UnityEngine.UI + TextMeshPro",
                _ugui ? null : () => InstallPackage("com.unity.ugui"), "Install");
            Row("Newtonsoft Json", _newtonsoft, "com.unity.nuget.newtonsoft-json (IR parsing)",
                _newtonsoft ? null : () => InstallPackage("com.unity.nuget.newtonsoft-json"), "Install");
            Row("TMP Essential Resources", _tmp, "TMP shaders + settings (needed for fonts)",
                _tmp ? null : ImportTmpEssentials, "Import");
            Row(".NET runtime", _dotnet, _dotnet ? $"dotnet {_dotnetVer}" : "install .NET 8 SDK/runtime (dotnet.microsoft.com)",
                null, null);
            Row("CLI converter", _cli, _cli ? _cliPath : "publish from cli/ into the package's Tools~/cli",
                _cli ? null : BuildCli, "Build");

            EditorGUILayout.Space();
            bool allReady = _ugui && _newtonsoft && _tmp && _dotnet && _cli;
            EditorGUILayout.LabelField(allReady ? "✓ All set — ready to convert." : "Some items need setup (see above).",
                allReady ? _ok : _bad);

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Re-check", GUILayout.Height(26))) Recheck();
                using (new EditorGUI.DisabledScope(!allReady))
                    if (GUILayout.Button("Open Convert Window", GUILayout.Height(26))) ConvertFromWeb.ShowWindow();
            }

            if (_addRequest != null && !_addRequest.IsCompleted)
                EditorGUILayout.HelpBox("Installing package… (Package Manager)", MessageType.Info);
        }

        private void Row(string label, bool ok, string detail, System.Action fix, string fixLabel)
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(ok ? "✓" : "✗", ok ? _ok : _bad, GUILayout.Width(18));
                using (new EditorGUILayout.VerticalScope())
                {
                    EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
                    EditorGUILayout.LabelField(detail, EditorStyles.miniLabel);
                }
                if (!ok && fix != null && !string.IsNullOrEmpty(fixLabel))
                    if (GUILayout.Button(fixLabel, GUILayout.Width(72), GUILayout.Height(30))) fix();
            }
        }

        // --- fixes ---------------------------------------------------------

        private void InstallPackage(string name)
        {
            _addRequest = Client.Add(name);
            EditorApplication.update += PollAdd;
        }

        private void PollAdd()
        {
            if (_addRequest == null || !_addRequest.IsCompleted) return;
            EditorApplication.update -= PollAdd;
            if (_addRequest.Status == StatusCode.Success) Debug.Log($"[HtmlToUgui] Installed {_addRequest.Result?.packageId}");
            else Debug.LogError($"[HtmlToUgui] Install failed: {_addRequest.Error?.message}");
            _addRequest = null;
            Recheck();
        }

        private void ImportTmpEssentials()
        {
            string proj = Directory.GetParent(Application.dataPath).FullName;
            string cache = Path.Combine(proj, "Library", "PackageCache");
            var pkgs = Directory.Exists(cache)
                ? Directory.GetFiles(cache, "TMP Essential Resources.unitypackage", SearchOption.AllDirectories)
                : System.Array.Empty<string>();
            if (pkgs.Length == 0)
            {
                EditorUtility.DisplayDialog("HtmlToUgui",
                    "Couldn't find the TMP Essentials package. Use Window ▸ TextMeshPro ▸ Import TMP Essential Resources.", "OK");
                return;
            }
            AssetDatabase.importPackageCompleted += _ => Recheck();
            AssetDatabase.ImportPackage(pkgs[0], interactive: true); // interactive: do NOT Exit the editor
        }

        private void BuildCli()
        {
            if (!_dotnet)
            {
                EditorUtility.DisplayDialog("HtmlToUgui", "Install the .NET 8 SDK first (needed to build the CLI).", "OK");
                return;
            }
            var pkg = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(SetupWindow).Assembly);
            if (pkg == null) { EditorUtility.DisplayDialog("HtmlToUgui", "Could not locate the package on disk.", "OK"); return; }

            // CLI source lives at <repo>/cli; the package is at <repo>/unity/com.htmltougui.importer.
            string repoRoot = Path.GetFullPath(Path.Combine(pkg.resolvedPath, "..", ".."));
            string cliProj = Path.Combine(repoRoot, "cli", "HtmlToUgui.Cli.csproj");
            string outDir = Path.Combine(pkg.resolvedPath, "Tools~", "cli");
            if (!File.Exists(cliProj))
            {
                EditorUtility.DisplayDialog("HtmlToUgui",
                    $"CLI source not found next to the package.\nPublish it manually:\n  dotnet publish cli -c Release -o \"{outDir}\"", "OK");
                return;
            }
            EditorUtility.DisplayProgressBar("HtmlToUgui", "Publishing CLI (dotnet publish)…", 0.5f);
            try
            {
                int code = TryRun("dotnet", $"publish \"{cliProj}\" -c Release -o \"{outDir}\"", out string outp, 240000);
                if (code == 0) Debug.Log("[HtmlToUgui] CLI published.\n" + outp);
                else Debug.LogError($"[HtmlToUgui] dotnet publish failed (exit {code}):\n{outp}");
            }
            finally { EditorUtility.ClearProgressBar(); }
            Recheck();
        }

        // --- helpers -------------------------------------------------------

        private static System.Collections.Generic.HashSet<string> SafeRegisteredPackages()
        {
            try
            {
                return UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().Select(p => p.name).ToHashSet();
            }
            catch { return new System.Collections.Generic.HashSet<string>(); }
        }

        private static int TryRun(string file, string args, out string output, int timeoutMs)
        {
            output = "";
            try
            {
                var psi = new ProcessStartInfo(file, args)
                {
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    UseShellExecute = false, CreateNoWindow = true,
                };
                var sb = new System.Text.StringBuilder();
                using var p = new Process { StartInfo = psi };
                p.OutputDataReceived += (_, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } lock (sb) output = sb.ToString(); return -1; }
                p.WaitForExit(1000);
                lock (sb) output = sb.ToString();
                return p.ExitCode;
            }
            catch (System.Exception e) { output = e.Message; return -1; }
        }
    }
}
