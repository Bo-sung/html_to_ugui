namespace HtmlToUgui.Converter
{
    /// <summary>
    /// Engine-independent RGBA color with normalized [0,1] components. Mirrors the
    /// converter's <c>IrColor</c> shape but avoids any dependency on UnityEngine so
    /// the logic modules stay pure .NET and testable.
    /// </summary>
    public struct RgbaColor
    {
        public float r, g, b, a;
    }
}
