using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace TUFHelper.Multiplayer
{
    internal sealed class MultiplayerDownloadBorder : MaskableGraphic
    {
        private string status = "";
        private float target, displayed, finishedAt;
        private bool unknown;
        private readonly List<Vector2> path = new();
        public void SetDownload(string next, int percent)
        {
            if (status == "DOWNLOADING" && next != status) finishedAt = Time.unscaledTime;
            if (status != "DOWNLOADING" && next == "DOWNLOADING") displayed = 0;
            status = next; unknown = percent < 0; target = Mathf.Clamp01(percent / 100f);
            gameObject.SetActive(status == "DOWNLOADING" || (finishedAt > 0 && Time.unscaledTime - finishedAt < .8f));
            if (next == "AVAILABLE") displayed = target = 1;
            raycastTarget = false; SetVerticesDirty();
        }
        private void Update()
        {
            displayed = Mathf.MoveTowards(displayed, target, Time.unscaledDeltaTime * 1.5f);
            if (status != "DOWNLOADING" && Time.unscaledTime - finishedAt >= .8f) { gameObject.SetActive(false); return; }
            SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); path.Clear(); var rect = rectTransform.rect;
            var left = rect.xMin + 1.5f; var right = rect.xMax - 1.5f; var top = rect.yMax - 1.5f; var bottom = rect.yMin + 1.5f;
            var radius = Mathf.Min(10, (bottom - top) * -.25f);
            Arc(new Vector2(left + radius, top - radius), radius, 180, 90);
            Arc(new Vector2(right - radius, top - radius), radius, 90, 0);
            Arc(new Vector2(right - radius, bottom + radius), radius, 0, -90);
            Arc(new Vector2(left + radius, bottom + radius), radius, -90, -180);
            path.Add(path[0]);
            var length = 0f; for (var i = 1; i < path.Count; i++) length += Vector2.Distance(path[i - 1], path[i]);
            Stroke(mesh, 0, length, new Color(.608f, .781f, 1, .12f));
            var ink = status == "ERROR" ? new Color(1, .45f, .48f) : status == "AVAILABLE" ? MultiplayerUI.Green : MultiplayerUI.Blue;
            if (status != "DOWNLOADING") ink.a *= 1 - Mathf.Clamp01((Time.unscaledTime - finishedAt) / .8f);
            if (unknown && status == "DOWNLOADING")
            {
                var start = Mathf.Repeat(Time.unscaledTime * .45f, 1) * length; var end = start + length * .28f;
                Stroke(mesh, start, Mathf.Min(length, end), ink); if (end > length) Stroke(mesh, 0, end - length, ink);
            }
            else Stroke(mesh, 0, length * displayed, ink);
        }
        private void Arc(Vector2 center, float radius, float from, float to)
        {
            for (var i = 0; i <= 6; i++) { var angle = Mathf.Lerp(from, to, i / 6f) * Mathf.Deg2Rad; path.Add(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius); }
        }
        private void Stroke(VertexHelper mesh, float from, float to, Color ink)
        {
            var offset = 0f;
            for (var i = 1; i < path.Count && offset < to; i++)
            {
                var a = path[i - 1]; var b = path[i]; var length = Vector2.Distance(a, b);
                if (offset + length > from && length > .001f)
                {
                    var start = Vector2.Lerp(a, b, Mathf.Clamp01((from - offset) / length)); var end = Vector2.Lerp(a, b, Mathf.Clamp01((to - offset) / length));
                    var direction = (b - a).normalized; var normal = new Vector2(-direction.y, direction.x) * 1.25f; var index = mesh.currentVertCount;
                    mesh.AddVert(start - normal, ink, Vector2.zero); mesh.AddVert(start + normal, ink, Vector2.zero);
                    mesh.AddVert(end + normal, ink, Vector2.zero); mesh.AddVert(end - normal, ink, Vector2.zero);
                    mesh.AddTriangle(index, index + 1, index + 2); mesh.AddTriangle(index, index + 2, index + 3);
                }
                offset += length;
            }
        }
    }
}
