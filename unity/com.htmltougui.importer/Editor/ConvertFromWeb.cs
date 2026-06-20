using System.Diagnostics;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace HtmlToUgui.Editor
{
    /// <summary>
    /// One-click flow: run the bundled .NET CLI converter on an HTML file/URL to a
    /// temp page folder, then import it into a UGUI prefab. The CLI (PuppeteerSharp)
    /// handles everything that does not need Unity (render → IR + assets); Unity
    /// only does the AssetDatabase-bound part.
    /// </summary>
    public class ConvertFromWeb : EditorWindow
    {
        private const string CliPrefKey = "HtmlToUgui.CliPath";

        private string input = "";
        private string pageName = "";
        private int width = 1920, height = 1080;
        private string waitUntil = "networkidle";
        private int settleMs = 1500;
        private string outputBase = "Assets/Generated";
        private string cliOverride = "";
        private TMP_FontAsset fallbackFont;

        [MenuItem("Tools/HtmlToUgui/Convert && Import from HTML or URL…")]
        public static void ShowWindow()
        {
            var w = GetWindow<ConvertFromWeb>("HtmlToUgui · Convert");
            w.minSize = new Vector2(480, 300);
            w.cliOverride = EditorPrefs.GetString(CliPrefKey, "");
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Render an HTML file/URL and import it as a UGUI prefab.", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Runs the bundled .NET CLI (Chromium) → page folder → import.", EditorStyles.miniLabel);
            EditorGUILayout.Space();

            using (new EditorGUILayout.HorizontalScope())
            {
                input = EditorGUILayout.TextField("HTML file or URL", input);
                if (GUILayout.Button("File…", GUILayout.Width(54)))
                {
                    var p = EditorUtility.OpenFilePanel("Select HTML file", "", "html,htm");
                    if (!string.IsNullOrEmpty(p)) input = p;
                }
            }
            pageName = EditorGUILayout.TextField("Page Name", pageName);
            using (new EditorGUILayout.HorizontalScope())
            {
                width = EditorGUILayout.IntField("Viewport", width);
                height = EditorGUILayout.IntField("×", height);
            }
            waitUntil = EditorGUILayout.TextField("Wait Until", waitUntil);
            settleMs = EditorGUILayout.IntField("Settle (ms)", settleMs);
            outputBase = EditorGUILayout.TextField("Output Base (under Assets)", outputBase);
            fallbackFont = (TMP_FontAsset)EditorGUILayout.ObjectField("Fallback Font (optional)", fallbackFont, typeof(TMP_FontAsset), false);

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                cliOverride = EditorGUILayout.TextField("CLI Path (auto if empty)", cliOverride);
                if (GUILayout.Button("…", GUILayout.Width(28)))
                {
                    var p = EditorUtility.OpenFilePanel("Select html-to-ugui CLI", "", "exe");
                    if (!string.IsNullOrEmpty(p)) cliOverride = p;
                }
            }

            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(input) || string.IsNullOrWhiteSpace(pageName)))
            {
                if (GUILayout.Button("Convert && Import", GUILayout.Height(32)))
                {
                    EditorPrefs.SetString(CliPrefKey, cliOverride ?? "");
                    ConvertAndImport(ResolveCli(cliOverride), input, pageName, width, height, waitUntil, settleMs, outputBase, fallbackFont, true);
                }
            }
        }

        /// <summary>Batch: -input &lt;file|url&gt; -pageName &lt;Name&gt; [-outputBase ..] [-viewport WxH] [-cli &lt;exe&gt;]</summary>
        public static void ConvertFromCommandLine()
        {
            string input = "", page = "", outBase = "Assets/Generated", cli = "", vp = "1920x1080";
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                switch (args[i])
                {
                    case "-input": input = args[i + 1]; break;
                    case "-pageName": page = args[i + 1]; break;
                    case "-outputBase": outBase = args[i + 1]; break;
                    case "-cli": cli = args[i + 1]; break;
                    case "-viewport": vp = args[i + 1]; break;
                }
            }
            var wh = vp.Split('x');
            int w = wh.Length == 2 ? int.Parse(wh[0]) : 1920;
            int h = wh.Length == 2 ? int.Parse(wh[1]) : 1080;
            var prefab = ConvertAndImport(ResolveCli(cli), input, page, w, h, "networkidle", 1500, outBase, null, false);
            Debug.Log(prefab != null ? "[HtmlToUgui] Convert+Import OK" : "[HtmlToUgui] Convert+Import FAILED");
        }

        public static GameObject ConvertAndImport(string cliExe, string input, string pageName, int w, int h,
            string waitUntil, int settleMs, string outputBase, TMP_FontAsset fallback, bool backup)
        {
            if (string.IsNullOrEmpty(cliExe) || !File.Exists(cliExe))
            {
                EditorUtility.DisplayDialog("HtmlToUgui",
                    "CLI converter not found. Build it with:\n  dotnet publish cli -c Release -o <pkg>/Tools~/cli\nor set the CLI Path field.", "OK");
                return null;
            }

            string tmp = Path.Combine(Path.GetTempPath(), "htmltougui-src", SanitizeFolder(pageName));
            try
            {
                EditorUtility.DisplayProgressBar("HtmlToUgui", "Running converter (Chromium render)…", 0.3f);
                int code = RunCli(cliExe, input, tmp, pageName, w, h, waitUntil, settleMs, out string output);
                if (code != 0)
                {
                    Debug.LogError($"[HtmlToUgui] CLI failed (exit {code}):\n{output}");
                    EditorUtility.DisplayDialog("HtmlToUgui", $"Converter failed (exit {code}). See Console.", "OK");
                    return null;
                }
                Debug.Log("[HtmlToUgui] CLI output:\n" + output);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            // Hand the produced page folder to the importer (writes assets under Assets/).
            return HtmlToUguiImporter.Import(tmp, outputBase, fallback, backup);
        }

        private static int RunCli(string cliExe, string input, string outDir, string pageName, int w, int h,
            string waitUntil, int settleMs, out string output)
        {
            var psi = new ProcessStartInfo
            {
                FileName = cliExe,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(cliExe),
            };
            foreach (var arg in new[] { "convert", "--input", input, "--output", outDir, "--page-name", pageName,
                "--viewport", $"{w}x{h}", "--wait-until", waitUntil, "--settle-ms", settleMs.ToString(), "--clean" })
                psi.ArgumentList.Add(arg);

            // The CLI spawns Chrome, which inherits the redirected stdout/stderr
            // pipe handles. A parameterless WaitForExit() would block until those
            // pipes hit EOF — which never happens while Chrome holds them — so use
            // the bounded overload (waits for process exit only) and kill on timeout.
            const int TimeoutMs = 180000;
            var sb = new System.Text.StringBuilder();
            using var proc = new Process { StartInfo = psi };
            proc.OutputDataReceived += (_, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
            proc.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            if (!proc.WaitForExit(TimeoutMs))
            {
                try { proc.Kill(); } catch { /* ignore */ }
                output = sb.ToString() + $"\n[timed out after {TimeoutMs / 1000}s]";
                return -1;
            }
            // Process exited; give async readers a brief, bounded chance to flush.
            proc.WaitForExit(1500);
            lock (sb) output = sb.ToString();
            return proc.ExitCode;
        }

        /// <summary>EditorPrefs override → CLI bundled in the package's Tools~/cli → null.</summary>
        public static string ResolveCli(string overridePath)
        {
            if (!string.IsNullOrWhiteSpace(overridePath) && File.Exists(overridePath)) return overridePath;
            var saved = EditorPrefs.GetString(CliPrefKey, "");
            if (!string.IsNullOrWhiteSpace(saved) && File.Exists(saved)) return saved;

            var pkg = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(ConvertFromWeb).Assembly);
            if (pkg != null)
            {
                string exe = Path.Combine(pkg.resolvedPath, "Tools~", "cli", "html-to-ugui.exe");
                if (File.Exists(exe)) return exe;
            }
            return null;
        }

        private static string SanitizeFolder(string s)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s;
        }
    }
}
