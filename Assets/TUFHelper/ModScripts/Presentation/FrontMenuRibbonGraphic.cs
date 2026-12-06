using UnityEngine;
using UnityEngine.UI;

namespace TUFHelper.Presentation
{
    // Small UI mesh: no replacement texture, material, font or background bundle.
    internal sealed class FrontMenuRibbonGraphic : MaskableGraphic
    {
        private Color ink, surface;
        private float emphasis, reveal = 1, sweep = 1;

        internal void Paint(Color tint, Color nativeSurface, float focus, float visible, float highlight)
        {
            if (ink == tint && surface == nativeSurface && Mathf.Abs(emphasis - focus) < .001f && Mathf.Abs(reveal - visible) < .001f && Mathf.Abs(sweep - highlight) < .001f) return;
            ink = tint; surface = nativeSurface; emphasis = focus; reveal = visible; sweep = highlight; SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); var r = rectTransform.rect;
            var right = Mathf.Lerp(r.xMin, r.xMax, reveal);
            if (right <= r.xMin) return;
            // Match FrontPageButton's native 60/255 idle and 80/255 hover alpha.
            var fill = surface; fill.a = Mathf.Lerp(60f, 80f, emphasis) / 255f;
            Quad(mesh, r.xMin, right, r.yMin, r.yMax, fill, fill);
            var stripe = ink; stripe.a = .48f + emphasis * .52f;
            Quad(mesh, r.xMin, Mathf.Min(r.xMin + 5, right), r.yMin, r.yMax, stripe, stripe);
            var seam = ink; seam.a = .15f + emphasis * .36f;
            Quad(mesh, r.xMin + 5, right, r.yMin, r.yMin + 1.25f, seam, seam);
            var edge = ink; edge.a = emphasis * .28f;
            Quad(mesh, r.xMin + 5, right, r.yMax - 1, r.yMax, edge, edge);
            if (sweep > 0 && sweep < 1)
            {
                var middle = Mathf.Lerp(r.xMin - 110, r.xMax + 110, sweep);
                var light = ink; light.a = .07f * Mathf.Sin(sweep * Mathf.PI);
                var clear = light; clear.a = 0;
                // Narrow bands stay inside the parallelogram, including its slanted ends.
                var left = Mathf.Clamp(middle - 110, r.xMin, right); var center = Mathf.Clamp(middle, r.xMin, right);
                var end = Mathf.Clamp(middle + 110, r.xMin, right);
                Quad(mesh, left, center, r.yMin, r.yMax, clear, clear, light, light);
                Quad(mesh, center, end, r.yMin, r.yMax, light, light, clear, clear);
            }
        }

        private static void Quad(VertexHelper mesh, float left, float right, float bottom, float top, Color low, Color high) =>
            Quad(mesh, left, right, bottom, top, low, high, low, high);

        private static void Quad(VertexHelper mesh, float left, float right, float bottom, float top, Color bl, Color tl, Color br, Color tr)
        {
            if (right <= left || top <= bottom) return;
            var first = mesh.currentVertCount;
            mesh.AddVert(new Vector3(left + bottom * FrontMenuLayout.Slant, bottom), bl, Vector2.zero);
            mesh.AddVert(new Vector3(left + top * FrontMenuLayout.Slant, top), tl, Vector2.zero);
            mesh.AddVert(new Vector3(right + top * FrontMenuLayout.Slant, top), tr, Vector2.zero);
            mesh.AddVert(new Vector3(right + bottom * FrontMenuLayout.Slant, bottom), br, Vector2.zero);
            mesh.AddTriangle(first, first + 1, first + 2); mesh.AddTriangle(first, first + 2, first + 3);
        }
    }
}
