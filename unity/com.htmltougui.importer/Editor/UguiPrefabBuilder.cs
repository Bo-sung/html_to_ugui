using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HtmlToUgui.Runtime;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace HtmlToUgui.Editor
{
    /// <summary>
    /// Builds the UGUI GameObject hierarchy from an IR document (spec sections
    /// 4.2, 18, 19). Layout uses the absolute top-left RectTransform mapping:
    /// anchor/pivot (0,1), anchoredPosition (x, -y), sizeDelta (w, h).
    /// </summary>
    public class UguiPrefabBuilder
    {
        private readonly AssetResolver resolver;
        private readonly Type handlerType;
        private readonly string outputAssetDir;
        private MonoBehaviour handlerInstance;

        private struct ComponentInfo { public GameObject prefab; public IrNode template; }
        private readonly Dictionary<string, ComponentInfo> components = new Dictionary<string, ComponentInfo>();
        private bool inTemplateBuild;

        public UguiPrefabBuilder(AssetResolver resolver, string pageName, string outputAssetDir)
        {
            this.resolver = resolver;
            this.handlerType = FindHandlerType($"{pageName}Handlers");
            this.outputAssetDir = outputAssetDir;
        }

        public GameObject Build(IrDocument doc)
        {
            if (doc.components != null && doc.components.Count > 0) BuildComponentPrefabs(doc);

            var root = BuildNode(doc.root, null);
            // Size the root to the viewport for predictable canvas placement.
            var rt = root.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(doc.root.bounds.width, doc.root.bounds.height);

            if (handlerType != null)
            {
                handlerInstance = (MonoBehaviour)root.AddComponent(handlerType);
            }
            WireHandlersPass(doc.root, root);
            return root;
        }

        // ------------------------------------------------------------------
        private GameObject BuildNode(IrNode node, RectTransform parent)
        {
            // A repeated-subtree instance: place a nested-prefab instance + overrides.
            if (!inTemplateBuild && !string.IsNullOrEmpty(node.componentId)
                && components.TryGetValue(node.componentId, out var comp))
            {
                return BuildComponentInstance(node, comp, parent);
            }

            var go = new GameObject(SafeName(node));
            var rt = go.AddComponent<RectTransform>();
            if (parent != null) rt.SetParent(parent, false);

            ApplyTransform(rt, node);

            switch (node.type)
            {
                case "text": BuildText(go, node); break;
                case "image": BuildImage(go, node); break;
                case "svg": BuildImage(go, node); break;
                case "button": BuildButton(go, node); break;
                case "input":
                case "textarea": BuildInput(go, node); break;
                case "dropdown": BuildDropdown(go, node); break;
                case "scroll": BuildScroll(go, node); break;
                default: BuildContainer(go, node); break;
            }

            if (node.style != null && node.style.opacity < 1f)
            {
                go.AddComponent<CanvasGroup>().alpha = node.style.opacity;
            }

            // Children (already z-ordered by the converter -> sibling order).
            // Scroll handles its own children via its content rect.
            if (node.type != "scroll" && node.type != "input" && node.type != "textarea" && node.type != "dropdown")
            {
                foreach (var child in node.children)
                {
                    BuildNode(child, rt);
                }
            }
            return go;
        }

        private void ApplyTransform(RectTransform rt, IrNode node)
        {
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            var b = node.bounds ?? new Bounds();
            rt.anchoredPosition = new Vector2(b.x, -b.y);
            rt.sizeDelta = new Vector2(b.width, b.height);
        }

        // ------------------------------------------------------------------
        private void BuildContainer(GameObject go, IrNode node)
        {
            AddBackground(go, node, raycast: node.clickable);
        }

        /// <summary>Adds the node's background fill (color/sprite/rounded), if any.</summary>
        private Image AddBackground(GameObject go, IrNode node, bool raycast)
        {
            string spriteId = node.assetRefs?.sprite ?? node.assetRefs?.backgroundImage;
            var bg = node.style?.backgroundColor;
            var radius = node.style?.borderRadius;
            bool hasFill = (bg != null && bg.a > 0f) || !string.IsNullOrEmpty(spriteId) || (node.style != null && node.style.borderWidth > 0 && node.style.borderColor != null);
            if (!hasFill) return null;

            Sprite sprite = spriteId != null ? resolver.GetSprite(spriteId) : null;

            Image img;
            if (radius != null && !radius.IsZero)
            {
                var ri = go.AddComponent<RoundedImage>();
                ri.SetRadii(radius.topLeft, radius.topRight, radius.bottomRight, radius.bottomLeft);
                img = ri;
            }
            else
            {
                img = go.AddComponent<Image>();
            }

            if (sprite != null)
            {
                img.sprite = sprite;
                if (node.assetRefs?.sprite != null && resolver.IsTintableIcon(node.assetRefs.sprite, out var tint))
                    img.color = tint;
                else
                    img.color = (bg != null) ? bg.ToColor() : Color.white;
            }
            else
            {
                img.color = bg != null ? bg.ToColor() : Color.white;
            }

            img.raycastTarget = raycast;
            return img;
        }

        private void BuildText(GameObject go, IrNode node)
        {
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = node.text?.text ?? string.Empty;
            tmp.fontSize = node.style?.fontSize ?? 16f;
            tmp.color = node.style?.color?.ToColor() ?? Color.black;
            tmp.raycastTarget = false;

            var font = resolver.GetFont(node.assetRefs?.font);
            if (font != null) tmp.font = font;

            tmp.fontStyle = ResolveFontStyle(node.style);
            bool isLabel = node.tag == "#text"; // synthesized control label -> vertically centered
            tmp.alignment = ResolveAlignment(node.style?.textAlign, isLabel);
            tmp.enableWordWrapping = true;
            tmp.overflowMode = TextOverflowModes.Overflow;
        }

        private void BuildImage(GameObject go, IrNode node)
        {
            string spriteId = node.assetRefs?.sprite;
            Sprite sprite = spriteId != null ? resolver.GetSprite(spriteId) : null;
            var radius = node.style?.borderRadius;
            bool cover = node.image?.backgroundSize != null && node.image.backgroundSize.Contains("cover");

            Image img;
            if (radius != null && !radius.IsZero)
            {
                var ri = go.AddComponent<RoundedImage>();
                ri.SetRadii(radius.topLeft, radius.topRight, radius.bottomRight, radius.bottomLeft);
                img = ri;
            }
            else if (cover)
            {
                go.AddComponent<RectMask2D>();
                img = go.AddComponent<CoverImage>();
            }
            else
            {
                img = go.AddComponent<Image>();
            }

            img.sprite = sprite;
            img.preserveAspect = node.image?.preserveAspect ?? false;
            img.raycastTarget = node.clickable;

            if (spriteId != null && resolver.IsTintableIcon(spriteId, out var tint))
                img.color = tint;
            else
                img.color = sprite != null ? Color.white : (node.style?.backgroundColor?.ToColor() ?? Color.clear);
        }

        private void BuildButton(GameObject go, IrNode node)
        {
            var img = AddBackground(go, node, raycast: true);
            if (img == null) { img = go.AddComponent<Image>(); img.color = Color.white; }

            var button = go.AddComponent<Button>();
            button.targetGraphic = img;

            Color normal = node.button?.normalColor?.ToColor() ?? img.color;
            var cb = button.colors;
            cb.normalColor = normal;
            cb.highlightedColor = node.button?.hoverColor?.ToColor() ?? Scale(normal, 1.08f);
            cb.pressedColor = node.button?.pressedColor?.ToColor() ?? Scale(normal, 0.9f);
            cb.disabledColor = node.button?.disabledColor?.ToColor() ?? new Color(0.78f, 0.78f, 0.78f, normal.a);
            cb.fadeDuration = 0.1f;
            button.colors = cb;
        }

        private void BuildInput(GameObject go, IrNode node)
        {
            var bg = AddBackground(go, node, raycast: true);
            if (bg == null) { bg = go.AddComponent<Image>(); bg.color = Color.white; }

            var input = go.AddComponent<TMP_InputField>();
            input.lineType = node.input != null && node.input.multiline ? TMP_InputField.LineType.MultiLineNewline : TMP_InputField.LineType.SingleLine;
            if (node.input?.inputType == "password") input.contentType = TMP_InputField.ContentType.Password;

            float pad = 8f;
            var rt = go.GetComponent<RectTransform>();
            float w = rt.sizeDelta.x, h = rt.sizeDelta.y;

            var textArea = CreateChildRect(go.transform, "Text Area", pad, pad, w - 2 * pad, h - 2 * pad);
            textArea.gameObject.AddComponent<RectMask2D>();

            var textGo = CreateChildFull(textArea, "Text");
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.fontSize = node.style?.fontSize ?? 14f;
            text.color = node.style?.color?.ToColor() ?? Color.black;
            text.font = resolver.GetFont(node.assetRefs?.font);
            text.alignment = TextAlignmentOptions.Left;

            var phGo = CreateChildFull(textArea, "Placeholder");
            var ph = phGo.AddComponent<TextMeshProUGUI>();
            ph.text = node.input?.placeholder ?? string.Empty;
            ph.fontSize = text.fontSize;
            ph.color = new Color(0.6f, 0.6f, 0.6f, 1f);
            ph.font = text.font;
            ph.alignment = TextAlignmentOptions.Left;

            input.textViewport = textArea;
            input.textComponent = text;
            input.placeholder = ph;
            if (!string.IsNullOrEmpty(node.input?.value)) input.text = node.input.value;
        }

        private void BuildDropdown(GameObject go, IrNode node)
        {
            // MVP: render the control surface; a full TMP_Dropdown template/options
            // list is left to the developer (logged by the importer).
            var bg = AddBackground(go, node, raycast: true);
            if (bg == null) { bg = go.AddComponent<Image>(); bg.color = Color.white; }
            var labelGo = CreateChildFull(go.transform, "Label");
            var label = labelGo.AddComponent<TextMeshProUGUI>();
            label.text = node.text?.text ?? "Select";
            label.fontSize = node.style?.fontSize ?? 14f;
            label.color = node.style?.color?.ToColor() ?? Color.black;
            label.alignment = TextAlignmentOptions.Left;
            label.font = resolver.GetFont(node.assetRefs?.font);
        }

        private void BuildScroll(GameObject go, IrNode node)
        {
            AddBackground(go, node, raycast: false);
            var scroll = go.AddComponent<ScrollRect>();
            scroll.horizontal = node.scroll?.horizontal ?? false;
            scroll.vertical = node.scroll?.vertical ?? true;

            var rt = go.GetComponent<RectTransform>();
            var viewport = CreateChildRect(go.transform, "Viewport", 0, 0, rt.sizeDelta.x, rt.sizeDelta.y);
            viewport.gameObject.AddComponent<RectMask2D>();
            var viewportImg = viewport.gameObject.AddComponent<Image>();
            viewportImg.color = new Color(1, 1, 1, 0.0f);

            var content = CreateChildRect(viewport, "Content", 0, 0,
                node.scroll?.contentSize?.width ?? rt.sizeDelta.x,
                node.scroll?.contentSize?.height ?? rt.sizeDelta.y);

            scroll.viewport = viewport;
            scroll.content = content;

            foreach (var child in node.children)
            {
                BuildNode(child, content);
            }
        }

        // ------------------------------------------------------------------
        // Event wiring
        // ------------------------------------------------------------------
        private void WireHandlersPass(IrNode node, GameObject built)
        {
            // Component instances are nested prefabs; v1 doesn't wire handlers inside them.
            if (!string.IsNullOrEmpty(node.componentId) && components.ContainsKey(node.componentId)) return;

            // Re-walk in lockstep: built children mirror node children order.
            if (node.type == "button" && node.button?.onClickHandlerName != null && handlerInstance != null)
            {
                var button = built.GetComponent<Button>();
                var method = handlerType.GetMethod(node.button.onClickHandlerName, BindingFlags.Public | BindingFlags.Instance);
                if (button != null && method != null)
                {
                    var action = (UnityAction)Delegate.CreateDelegate(typeof(UnityAction), handlerInstance, method);
                    UnityEventTools.AddPersistentListener(button.onClick, action);
                }
            }

            // For scroll, node.children live under Viewport/Content, not directly.
            Transform childRoot = built.transform;
            if (node.type == "scroll")
            {
                var sr = built.GetComponent<ScrollRect>();
                if (sr != null && sr.content != null) childRoot = sr.content;
            }
            else if (node.type == "input" || node.type == "textarea" || node.type == "dropdown")
            {
                return; // synthetic children only; nothing to wire
            }

            int childCount = childRoot.childCount;
            for (int i = 0; i < node.children.Count && i < childCount; i++)
            {
                WireHandlersPass(node.children[i], childRoot.GetChild(i).gameObject);
            }
        }

        // ------------------------------------------------------------------
        // Reusable components (nested prefabs)
        // ------------------------------------------------------------------
        private void BuildComponentPrefabs(IrDocument doc)
        {
            var byId = new Dictionary<string, IrNode>();
            IndexById(doc.root, byId);
            string dir = $"{outputAssetDir}/Components";
            Directory.CreateDirectory(dir);

            foreach (var c in doc.components)
            {
                if (c == null || string.IsNullOrEmpty(c.id) || string.IsNullOrEmpty(c.templateNodeId)) continue;
                if (!byId.TryGetValue(c.templateNodeId, out var tmpl)) continue;

                inTemplateBuild = true;
                var go = BuildNode(tmpl, null);
                inTemplateBuild = false;

                // Template root sits at origin; each instance overrides its position.
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
                rt.anchoredPosition = Vector2.zero;

                var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{dir}/{SafeFile(c.name)}.prefab");
                UnityEngine.Object.DestroyImmediate(go);
                if (prefab != null) components[c.id] = new ComponentInfo { prefab = prefab, template = tmpl };
            }
        }

        private GameObject BuildComponentInstance(IrNode node, ComponentInfo comp, RectTransform parent)
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(comp.prefab);
            var rt = inst.GetComponent<RectTransform>();
            if (parent != null) rt.SetParent(parent, false);
            ApplyTransform(rt, node);                 // per-instance position/size
            inst.name = SafeName(node);
            OverrideWalk(inst.transform, node, comp.template);  // per-instance content
            return inst;
        }

        /// <summary>Apply value differences (text/sprite/color) of an instance vs its template, in lockstep.</summary>
        private void OverrideWalk(Transform go, IrNode inst, IrNode tmpl)
        {
            ApplyNodeOverride(go.gameObject, inst, tmpl);
            int ic = inst.children?.Count ?? 0, tc = tmpl.children?.Count ?? 0;
            int n = Math.Min(go.childCount, Math.Min(ic, tc));
            for (int i = 0; i < n; i++) OverrideWalk(go.GetChild(i), inst.children[i], tmpl.children[i]);
        }

        private void ApplyNodeOverride(GameObject go, IrNode inst, IrNode tmpl)
        {
            string it = inst.text?.text, tt = tmpl.text?.text;
            if (it != tt)
            {
                var tmp = go.GetComponent<TextMeshProUGUI>();
                if (tmp != null) tmp.text = it ?? string.Empty;
            }
            if (!ColorEq(inst.style?.color, tmpl.style?.color))
            {
                var tmp = go.GetComponent<TextMeshProUGUI>();
                if (tmp != null && inst.style?.color != null) tmp.color = inst.style.color.ToColor();
            }

            string isp = inst.assetRefs?.sprite, tsp = tmpl.assetRefs?.sprite;
            if (isp != tsp)
            {
                var img = go.GetComponent<Image>();
                if (img != null)
                {
                    var s = !string.IsNullOrEmpty(isp) ? resolver.GetSprite(isp) : null;
                    if (s != null) img.sprite = s;
                    if (!string.IsNullOrEmpty(isp) && resolver.IsTintableIcon(isp, out var tint)) img.color = tint;
                }
            }
            else if (string.IsNullOrEmpty(isp) && !ColorEq(inst.style?.backgroundColor, tmpl.style?.backgroundColor))
            {
                var img = go.GetComponent<Image>();
                if (img != null) img.color = inst.style?.backgroundColor != null ? inst.style.backgroundColor.ToColor() : Color.clear;
            }
        }

        private static void IndexById(IrNode n, Dictionary<string, IrNode> map)
        {
            if (!string.IsNullOrEmpty(n.id)) map[n.id] = n;
            if (n.children != null) foreach (var c in n.children) IndexById(c, map);
        }

        private static bool ColorEq(IrColor a, IrColor b)
        {
            if (a == null && b == null) return true;
            if (a == null || b == null) return false;
            return a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
        }

        private static string SafeFile(string s)
        {
            foreach (var ch in Path.GetInvalidFileNameChars()) s = s.Replace(ch, '_');
            return string.IsNullOrEmpty(s) ? "Component" : s;
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------
        private static RectTransform CreateChildRect(Transform parent, string name, float x, float y, float w, float h)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        private static GameObject CreateChildFull(Transform parent, string name)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return go;
        }

        private static Color Scale(Color c, float f) => new Color(Mathf.Clamp01(c.r * f), Mathf.Clamp01(c.g * f), Mathf.Clamp01(c.b * f), c.a);

        private static FontStyles ResolveFontStyle(IrStyle style)
        {
            if (style == null) return FontStyles.Normal;
            FontStyles fs = FontStyles.Normal;
            if (style.fontWeight >= 600) fs |= FontStyles.Bold;
            if (style.fontStyle == "italic") fs |= FontStyles.Italic;
            return fs;
        }

        private static TextAlignmentOptions ResolveAlignment(string textAlign, bool vCenter)
        {
            switch (textAlign)
            {
                case "center": return vCenter ? TextAlignmentOptions.Center : TextAlignmentOptions.Top;
                case "right": return vCenter ? TextAlignmentOptions.Right : TextAlignmentOptions.TopRight;
                case "justify": return vCenter ? TextAlignmentOptions.Justified : TextAlignmentOptions.TopJustified;
                default: return vCenter ? TextAlignmentOptions.Left : TextAlignmentOptions.TopLeft;
            }
        }

        private static string SafeName(IrNode node)
        {
            string n = string.IsNullOrEmpty(node.name) ? node.tag : node.name;
            return string.IsNullOrEmpty(n) ? "Node" : n;
        }

        private static Type FindHandlerType(string typeName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType($"Generated.{typeName}");
                if (t != null) return t;
            }
            return null;
        }
    }
}
