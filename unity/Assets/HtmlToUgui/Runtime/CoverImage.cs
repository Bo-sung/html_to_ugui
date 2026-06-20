using UnityEngine;
using UnityEngine.UI;

namespace HtmlToUgui.Runtime
{
    /// <summary>
    /// Approximates CSS <c>background-size: cover</c> (spec section 12): scales the
    /// sprite to fill the RectTransform while preserving aspect ratio, cropping the
    /// overflow via the sprite's UV. Pair with a RectMask2D for hard clipping.
    /// </summary>
    [AddComponentMenu("HtmlToUgui/Cover Image")]
    public class CoverImage : Image
    {
        [Range(0f, 1f)] public float focusX = 0.5f;
        [Range(0f, 1f)] public float focusY = 0.5f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (overrideSprite == null)
            {
                base.OnPopulateMesh(vh);
                return;
            }

            Rect r = GetPixelAdjustedRect();
            Vector4 outer = UnityEngine.Sprites.DataUtility.GetOuterUV(overrideSprite);

            Vector2 sprite = overrideSprite.rect.size;
            float rectAspect = r.width / Mathf.Max(0.0001f, r.height);
            float spriteAspect = sprite.x / Mathf.Max(0.0001f, sprite.y);

            // Fraction of the sprite UV visible along each axis (cover crop).
            float uW = 1f, uH = 1f;
            if (spriteAspect > rectAspect) uW = rectAspect / spriteAspect; // crop horizontally
            else uH = spriteAspect / rectAspect;                          // crop vertically

            float uMin = Mathf.Lerp(outer.x, outer.z, (1f - uW) * focusX);
            float uMax = Mathf.Lerp(outer.x, outer.z, 1f - (1f - uW) * (1f - focusX));
            float vMin = Mathf.Lerp(outer.y, outer.w, (1f - uH) * focusY);
            float vMax = Mathf.Lerp(outer.y, outer.w, 1f - (1f - uH) * (1f - focusY));

            Color32 c = color;
            vh.AddVert(MakeVert(new Vector2(r.xMin, r.yMin), new Vector2(uMin, vMin), c));
            vh.AddVert(MakeVert(new Vector2(r.xMin, r.yMax), new Vector2(uMin, vMax), c));
            vh.AddVert(MakeVert(new Vector2(r.xMax, r.yMax), new Vector2(uMax, vMax), c));
            vh.AddVert(MakeVert(new Vector2(r.xMax, r.yMin), new Vector2(uMax, vMin), c));
            vh.AddTriangle(0, 1, 2);
            vh.AddTriangle(2, 3, 0);
        }

        private static UIVertex MakeVert(Vector2 pos, Vector2 uv, Color32 col)
        {
            return new UIVertex { position = pos, uv0 = uv, color = col };
        }
    }
}
