using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace HtmlToUgui.Editor
{
    /// <summary>Reads the IR document and asset manifest JSON files from disk.</summary>
    public static class AssetManifestLoader
    {
        private static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            NullValueHandling = NullValueHandling.Ignore,
            MissingMemberHandling = MissingMemberHandling.Ignore,
        };

        public static IrDocument LoadIr(string irJsonPath)
        {
            string json = File.ReadAllText(irJsonPath);
            return JsonConvert.DeserializeObject<IrDocument>(json, Settings);
        }

        public static AssetManifest LoadManifest(string manifestJsonPath)
        {
            string json = File.ReadAllText(manifestJsonPath);
            return JsonConvert.DeserializeObject<AssetManifest>(json, Settings);
        }

        /// <summary>Parse "#rgb" / "#rrggbb" / "#rrggbbaa" into a Color.</summary>
        public static bool TryParseHex(string hex, out Color color)
        {
            color = Color.magenta;
            if (string.IsNullOrEmpty(hex)) return false;
            if (ColorUtility.TryParseHtmlString(hex, out color)) return true;
            return false;
        }
    }
}
