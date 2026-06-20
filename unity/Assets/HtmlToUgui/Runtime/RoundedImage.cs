using UnityEngine;
using UnityEngine.UI;

namespace HtmlToUgui.Runtime
{
    /// <summary>
    /// A UGUI Image that renders a rounded rectangle with independent per-corner
    /// radii (spec section 14, MVP "RoundedImage custom component" path).
    ///
    /// Fill is tinted by <see cref="Graphic.color"/>; if a sprite is assigned its
    /// outer UV rect is mapped across the quad so sprite-backed fills still work.
    /// Borders are not drawn here — the importer composes a border by layering a
    /// second RoundedImage behind this one when needed.
    /// </summary>
    [AddComponentMenu("HtmlToUgui/Rounded Image")]
    public class RoundedImage : Image
    {
        [SerializeField] private float topLeft;
        [SerializeField] private float topRight;
        [SerializeField] private float bottomRight;
        [SerializeField] private float bottomLeft;

        [Tooltip("Triangle segments per corner arc. Higher = smoother.")]
        [SerializeField, Range(1, 24)] private int cornerSegments = 8;

        public void SetRadii(float tl, float tr, float br, float bl)
        {
            topLeft = tl; topRight = tr; bottomRight = br; bottomLeft = bl;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();

            Rect r = GetPixelAdjustedRect();
            float w = r.width, h = r.height;
            float maxR = Mathf.Min(w, h) * 0.5f;

            float tl = Mathf.Clamp(topLeft, 0f, maxR);
            float tr = Mathf.Clamp(topRight, 0f, maxR);
            float br = Mathf.Clamp(bottomRight, 0f, maxR);
            float bl = Mathf.Clamp(bottomLeft, 0f, maxR);

            // Outer UV rect (sprite outer uv, or 0..1 when no sprite).
            Vector4 uv = overrideSprite != null
                ? UnityEngine.Sprites.DataUtility.GetOuterUV(overrideSprite)
                : new Vector4(0f, 0f, 1f, 1f);

            float xMin = r.xMin, xMax = r.xMax, yMin = r.yMin, yMax = r.yMax;
            Color32 col = color;

            // Center vertex for a triangle fan.
            Vector2 center = r.center;
            vh.AddVert(ToVert(center, r, uv, col));
            int centerIndex = 0;

            // Walk the outline clockwise starting at the top edge, emitting arc points.
            // Corner centers:
            Vector2 cTL = new Vector2(xMin + tl, yMax - tl);
            Vector2 cTR = new Vector2(xMax - tr, yMax - tr);
            Vector2 cBR = new Vector2(xMax - br, yMin + br);
            Vector2 cBL = new Vector2(xMin + bl, yMin + bl);

            int firstOutline = vh.currentVertCount;

            // Top-left: 180° -> 90°
            AddArc(vh, r, uv, col, cTL, tl, 180f, 90f);
            // Top-right: 90° -> 0°
            AddArc(vh, r, uv, col, cTR, tr, 90f, 0f);
            // Bottom-right: 0° -> -90°
            AddArc(vh, r, uv, col, cBR, br, 0f, -90f);
            // Bottom-left: -90° -> -180°
            AddArc(vh, r, uv, col, cBL, bl, -90f, -180f);

            int lastOutline = vh.currentVertCount - 1;
            for (int i = firstOutline; i < lastOutline; i++)
            {
                vh.AddTriangle(centerIndex, i, i + 1);
            }
            // Close the loop.
            vh.AddTriangle(centerIndex, lastOutline, firstOutline);
        }

        private void AddArc(VertexHelper vh, Rect r, Vector4 uv, Color32 col, Vector2 c, float radius, float fromDeg, float toDeg)
        {
            if (radius <= 0.01f)
            {
                vh.AddVert(ToVert(c, r, uv, col));
                return;
            }
            for (int i = 0; i <= cornerSegments; i++)
            {
                float t = i / (float)cornerSegments;
                float ang = Mathf.Lerp(fromDeg, toDeg, t) * Mathf.Deg2Rad;
                Vector2 p = new Vector2(c.x + Mathf.Cos(ang) * radius, c.y + Mathf.Sin(ang) * radius);
                vh.AddVert(ToVert(p, r, uv, col));
            }
        }

        private static UIVertex ToVert(Vector2 p, Rect r, Vector4 uv, Color32 col)
        {
            float u = Mathf.Lerp(uv.x, uv.z, Mathf.InverseLerp(r.xMin, r.xMax, p.x));
            float v = Mathf.Lerp(uv.y, uv.w, Mathf.InverseLerp(r.yMin, r.yMax, p.y));
            return new UIVertex
            {
                position = new Vector3(p.x, p.y, 0f),
                color = col,
                uv0 = new Vector2(u, v),
            };
        }
    }
}
