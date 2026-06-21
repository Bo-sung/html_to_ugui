using System.Security.Cryptography;
using System.Text;

namespace HtmlToUgui.Converter;

/// <summary>One detected group of structurally-identical repeated subtrees.</summary>
public sealed class ComponentGroup
{
    public string id { get; set; } = "";
    public string name { get; set; } = "";
    public string dominantClass { get; set; } = "";
    public int count { get; set; }
    public int subtreeSize { get; set; }
    public bool nested { get; set; }          // every instance sits inside another group's instance
    public string signature { get; set; } = ""; // short hash of the structural signature
    public List<string> sampleNodeIds { get; set; } = new();
}

/// <summary>
/// Milestone 1 (report only): finds repeated UI structures by hashing each node's
/// STRUCTURE (tag + classes + type + child structure), ignoring text/assets/values.
/// Groups sharing a signature ≥ threshold times are reusable-component candidates.
/// Deterministic; emits a report, makes no change to the prefab output.
/// </summary>
public static class ComponentDetector
{
    public static List<ComponentGroup> Detect(IrDocument doc, int threshold, int minDescendants)
    {
        var sigCache = new Dictionary<IrNode, string>();
        var sizeCache = new Dictionary<IrNode, int>();

        int Size(IrNode n)
        {
            if (sizeCache.TryGetValue(n, out var s)) return s;
            s = 1;
            if (n.Children != null) foreach (var c in n.Children) s += Size(c);
            sizeCache[n] = s;
            return s;
        }

        string Sig(IrNode n)
        {
            if (sigCache.TryGetValue(n, out var v)) return v;
            var sb = new StringBuilder();
            sb.Append(n.Tag).Append('|').Append(n.Type).Append('|');
            if (n.ClassList != null && n.ClassList.Count > 0)
                sb.Append(string.Join(',', n.ClassList.OrderBy(x => x, StringComparer.Ordinal)));
            sb.Append("|[");
            if (n.Children != null) foreach (var c in n.Children) sb.Append(Sig(c)).Append(';');
            sb.Append(']');
            var sig = sb.ToString();
            sigCache[n] = sig;
            return sig;
        }

        // Group candidate nodes (big enough subtrees) by structural signature.
        var bySig = new Dictionary<string, List<IrNode>>();
        void Walk(IrNode n)
        {
            if (Size(n) >= minDescendants)
            {
                var sig = Sig(n);
                if (!bySig.TryGetValue(sig, out var list)) bySig[sig] = list = new List<IrNode>();
                list.Add(n);
            }
            if (n.Children != null) foreach (var c in n.Children) Walk(c);
        }
        Walk(doc.Root);

        var groups = bySig.Where(kv => kv.Value.Count >= threshold).ToList();

        // Mark group-instance roots that are nested inside another group's instance.
        var groupRoots = new HashSet<IrNode>(groups.SelectMany(g => g.Value));
        var insideAnother = new HashSet<IrNode>();
        foreach (var root in groupRoots)
            foreach (var d in Descendants(root))
                if (!ReferenceEquals(d, root) && groupRoots.Contains(d)) insideAnother.Add(d);

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<ComponentGroup>();
        foreach (var kv in groups
                     .OrderByDescending(g => Size(g.Value[0]))
                     .ThenByDescending(g => g.Value.Count))
        {
            var nodes = kv.Value;
            var dominant = nodes[0].ClassList != null && nodes[0].ClassList.Count > 0 ? nodes[0].ClassList[0] : nodes[0].Tag;
            var name = UniqueName(PascalCase(dominant), used);
            result.Add(new ComponentGroup
            {
                id = "cmp_" + PathUtil.Slug(name),
                name = name,
                dominantClass = dominant,
                count = nodes.Count,
                subtreeSize = Size(nodes[0]),
                nested = nodes.All(insideAnother.Contains),
                signature = ShortHash(kv.Key),
                sampleNodeIds = nodes.Take(3).Select(n => n.Id).ToList(),
            });
        }
        return result;
    }

    private static IEnumerable<IrNode> Descendants(IrNode n)
    {
        if (n.Children == null) yield break;
        foreach (var c in n.Children)
        {
            yield return c;
            foreach (var d in Descendants(c)) yield return d;
        }
    }

    private static string PascalCase(string s)
    {
        var parts = s.Split(new[] { '-', '_', ' ', '.' }, StringSplitOptions.RemoveEmptyEntries);
        var sb = new StringBuilder();
        foreach (var p in parts) sb.Append(char.ToUpperInvariant(p[0])).Append(p.Length > 1 ? p[1..] : "");
        var name = sb.ToString();
        return name.Length > 0 ? name : "Component";
    }

    private static string UniqueName(string baseName, HashSet<string> used)
    {
        var name = baseName;
        int i = 2;
        while (!used.Add(name)) name = baseName + i++;
        return name;
    }

    private static string ShortHash(string s)
    {
        var bytes = SHA1.HashData(Encoding.UTF8.GetBytes(s));
        return Convert.ToHexString(bytes)[..12].ToLowerInvariant();
    }
}
