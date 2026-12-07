using System.Collections.Generic;
using UnityEngine;

namespace Mircurius.View
{
    /// <summary>Сборщик плоских мешей с цветом вершин: полигоны, линии, круги, кольца.</summary>
    public sealed class MeshBuilder
    {
        readonly List<Vector3> _v = new List<Vector3>();
        readonly List<Color> _c = new List<Color>();
        readonly List<int> _t = new List<int>();

        public void Clear() { _v.Clear(); _c.Clear(); _t.Clear(); }

        public Mesh ToMesh(Mesh mesh = null)
        {
            if (mesh == null) mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.Clear();
            mesh.SetVertices(_v);
            mesh.SetColors(_c);
            mesh.SetTriangles(_t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // Цвета вершин шейдер не переводит из sRGB, поэтому в Linear-проекте конвертируем сами.
        // Значение читается лениво: QualitySettings нельзя трогать из инициализаторов полей MonoBehaviour.
        static int _linear = -1;
        static bool Linear => (_linear < 0 ? (_linear = QualitySettings.activeColorSpace == ColorSpace.Linear ? 1 : 0) : _linear) == 1;

        int V(Vector2 p, Color c)
        {
            _v.Add(p);
            _c.Add(Linear ?new Color(Mathf.GammaToLinearSpace(c.r), Mathf.GammaToLinearSpace(c.g), Mathf.GammaToLinearSpace(c.b), c.a) : c);
            return _v.Count - 1;
        }

        public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color col)
        {
            int i = V(a, col); V(b, col); V(c, col); V(d, col);
            _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
            _t.Add(i); _t.Add(i + 2); _t.Add(i + 3);
        }

        public void Line(Vector2 a, Vector2 b, float width, Color col)
        {
            Vector2 dir = b - a;
            if (dir.sqrMagnitude < 1e-8f) return;
            Vector2 n = new Vector2(-dir.y, dir.x).normalized * (width * 0.5f);
            Quad(a - n, a + n, b + n, b - n, col);
        }

        public void DashedLine(Vector2 a, Vector2 b, float width, float dash, float gap, Color col)
        {
            float len = Vector2.Distance(a, b);
            Vector2 dir = (b - a) / len;
            for (float s = 0; s < len; s += dash + gap)
                Line(a + dir * s, a + dir * Mathf.Min(len, s + dash), width, col);
        }

        public void Circle(Vector2 c, float r, Color col, int segs = 20)
        {
            int center = V(c, col);
            for (int i = 0; i <= segs; i++)
            {
                float a = i / (float)segs * Mathf.PI * 2f;
                V(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, col);
                if (i > 0) { _t.Add(center); _t.Add(center + i); _t.Add(center + i + 1); }
            }
        }

        public void Ring(Vector2 c, float r, float width, Color col, int segs = 28)
        {
            float r0 = r - width * 0.5f, r1 = r + width * 0.5f;
            int start = _v.Count;
            for (int i = 0; i <= segs; i++)
            {
                float a = i / (float)segs * Mathf.PI * 2f;
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                V(c + d * r0, col); V(c + d * r1, col);
                if (i > 0)
                {
                    int k = start + i * 2;
                    _t.Add(k - 2); _t.Add(k - 1); _t.Add(k + 1);
                    _t.Add(k - 2); _t.Add(k + 1); _t.Add(k);
                }
            }
        }

        public void Diamond(Vector2 c, float r, Color col) =>
            Quad(c + new Vector2(0, r), c + new Vector2(r, 0), c + new Vector2(0, -r), c + new Vector2(-r, 0), col);

        /// <summary>Залитый простой многоугольник (ear clipping).</summary>
        public void Polygon(IList<Vector2> pts, Color col)
        {
            int n = pts.Count;
            if (n < 3) return;
            int baseIdx = _v.Count;
            foreach (var p in pts) V(p, col);

            var idx = new List<int>(n);
            bool ccw = SignedArea(pts) > 0;
            for (int i = 0; i < n; i++) idx.Add(ccw ? i : n - 1 - i);

            int guard = 0;
            while (idx.Count > 3 && guard++ < n * n)
            {
                bool clipped = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int ia = idx[(i + idx.Count - 1) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                    Vector2 a = pts[ia], b = pts[ib], c = pts[ic];
                    if (Cross(b - a, c - b) <= 0) continue;           // вогнутая вершина
                    bool inside = false;
                    for (int j = 0; j < idx.Count && !inside; j++)
                    {
                        int k = idx[j];
                        if (k == ia || k == ib || k == ic) continue;
                        inside = InTri(pts[k], a, b, c);
                    }
                    if (inside) continue;
                    _t.Add(baseIdx + ia); _t.Add(baseIdx + ib); _t.Add(baseIdx + ic);
                    idx.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped) break;   // вырожденный контур — оставшееся пропускаем
            }
            if (idx.Count == 3) { _t.Add(baseIdx + idx[0]); _t.Add(baseIdx + idx[1]); _t.Add(baseIdx + idx[2]); }
        }

        /// <summary>Замкнутый контур линией.</summary>
        public void Outline(IList<Vector2> pts, float width, Color col)
        {
            int count = pts.Count;
            if (count > 1 && pts[0] == pts[count - 1]) count--;
            if (count < 3) return;
            int first = _v.Count;
            for (int i = 0; i < count; i++)
            {
                Vector2 p = pts[i];
                Vector2 incoming = (p - pts[(i + count - 1) % count]).normalized;
                Vector2 outgoing = (pts[(i + 1) % count] - p).normalized;
                Vector2 tangent = (incoming + outgoing).normalized;
                if (tangent == Vector2.zero) tangent = outgoing;
                Vector2 normal = new Vector2(-tangent.y, tangent.x);
                // Ограниченный стык: острые мысы не вытягивают береговую линию в море.
                float extent = width * 0.5f / Mathf.Max(0.5f, Vector2.Dot(tangent, outgoing));
                V(p - normal * extent, col);
                V(p + normal * extent, col);
            }
            for (int i = 0; i < count; i++)
            {
                int a = first + i * 2, b = first + ((i + 1) % count) * 2;
                _t.Add(a); _t.Add(a + 1); _t.Add(b + 1);
                _t.Add(a); _t.Add(b + 1); _t.Add(b);
            }
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        static float SignedArea(IList<Vector2> p)
        {
            float s = 0;
            for (int i = 0; i < p.Count; i++) { var a = p[i]; var b = p[(i + 1) % p.Count]; s += a.x * b.y - b.x * a.y; }
            return s * 0.5f;
        }

        static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(b - a, p - a), d2 = Cross(c - b, p - b), d3 = Cross(a - c, p - c);
            return d1 >= 0 && d2 >= 0 && d3 >= 0;
        }
    }
}
