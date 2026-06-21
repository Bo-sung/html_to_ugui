using System.Collections.Generic;

namespace HtmlToUgui.Converter
{
    /// <summary>Category of a warning collected during a conversion run.</summary>
    public enum WarningCategory
    {
        Font,
        Asset,
        Cors,
        UnsupportedCss,
        UnsupportedSvg,
        Canvas,
        Video,
        Animation,
        Layout,
        General,
    }

    /// <summary>A single warning entry with optional context reference.</summary>
    public class WarningEntry
    {
        public WarningCategory Category;
        public string Message;
        /// <summary>Optional node id / asset id / css property for context.</summary>
        public string Ref;
    }

    /// <summary>A record of an asset that could not be resolved.</summary>
    public class MissingAssetEntry
    {
        public string Id;
        public string Source;
        public string Reason;
    }

    /// <summary>An unsupported CSS property and how many times it was encountered.</summary>
    public class UnsupportedProperty
    {
        public string Property;
        public int Count;
    }

    /// <summary>The three grouped report objects produced by <see cref="WarningReporter.ToFiles"/>.</summary>
    public class WarningReportFiles
    {
        public int WarningsCount;
        public List<WarningEntry> Warnings;
        public int MissingCount;
        public List<MissingAssetEntry> Missing;
        public List<UnsupportedProperty> UnsupportedProperties;
    }

    /// <summary>
    /// Collects warnings / missing-asset / unsupported-css entries during a run.
    /// The pipeline keeps going on warnings; only fatal errors throw.
    /// </summary>
    public class WarningReporter
    {
        private readonly List<WarningEntry> warnings = new List<WarningEntry>();
        private readonly List<MissingAssetEntry> missingAssets = new List<MissingAssetEntry>();

        // Insertion-ordered count of unsupported CSS properties (mirrors JS Map iteration order).
        private readonly Dictionary<string, int> unsupportedCss = new Dictionary<string, int>();
        private readonly List<string> unsupportedOrder = new List<string>();

        public void Warn(WarningCategory category, string message, string @ref = null)
        {
            warnings.Add(new WarningEntry { Category = category, Message = message, Ref = @ref });
        }

        public void MissingAsset(string id, string source, string reason)
        {
            missingAssets.Add(new MissingAssetEntry { Id = id, Source = source, Reason = reason });
            Warn(WarningCategory.Asset, $"Missing asset {id}: {reason}", source);
        }

        public void Unsupported(string property, string @ref = null)
        {
            if (unsupportedCss.TryGetValue(property, out var c))
            {
                unsupportedCss[property] = c + 1;
            }
            else
            {
                unsupportedCss[property] = 1;
                unsupportedOrder.Add(property);
            }
            if (@ref != null) Warn(WarningCategory.UnsupportedCss, $"Unsupported CSS: {property}", @ref);
        }

        /// <summary>Number of warnings collected so far.</summary>
        public int Count => warnings.Count;

        /// <summary>Build the three grouped report objects (serialization handled elsewhere).</summary>
        public WarningReportFiles ToFiles()
        {
            var props = new List<UnsupportedProperty>();
            foreach (var property in unsupportedOrder)
            {
                props.Add(new UnsupportedProperty { Property = property, Count = unsupportedCss[property] });
            }

            return new WarningReportFiles
            {
                WarningsCount = warnings.Count,
                Warnings = warnings,
                MissingCount = missingAssets.Count,
                Missing = missingAssets,
                UnsupportedProperties = props,
            };
        }

        /// <summary>Print a short per-category summary via the supplied log callback.</summary>
        public void PrintSummary(System.Action<string> log)
        {
            if (warnings.Count == 0)
            {
                log("No warnings.");
                return;
            }

            // Insertion-ordered category counts (mirrors JS Map iteration order).
            var byCat = new Dictionary<WarningCategory, int>();
            var catOrder = new List<WarningCategory>();
            foreach (var w in warnings)
            {
                if (byCat.TryGetValue(w.Category, out var n))
                {
                    byCat[w.Category] = n + 1;
                }
                else
                {
                    byCat[w.Category] = 1;
                    catOrder.Add(w.Category);
                }
            }

            log($"{warnings.Count} warning(s):");
            foreach (var cat in catOrder) log($"  - {cat}: {byCat[cat]}");
        }
    }
}
