using System.Collections.Generic;
using Mircurius.Core;
using UnityEngine;

namespace Mircurius.View
{
    /// <summary>Отрисовка карты мира: океан, сетка, суша, морские линии, узлы, порты, подсветка ходов.</summary>
    public sealed class MapView : MonoBehaviour
    {
        public const float Scale = 0.1f;            // мировых единиц на градус
        public const float MinLat = -62f, MaxLat = 84f;

        Game _game;
        Material _base, _glow;
        MeshFilter _highlight, _portState;
        readonly MeshBuilder _mb = new MeshBuilder();

        public static Vector2 ToWorld(float lon, float lat) => new Vector2(lon * Scale, lat * Scale);
        public Vector2 NodePos(int node) { var n = _game.Map.Nodes[node]; return ToWorld(n.Lon, n.Lat); }

        public static Rect WorldRect => Rect.MinMaxRect(-180f * Scale, MinLat * Scale, 180f * Scale, MaxLat * Scale);

        public void Build(Game game)
        {
            _game = game;
            foreach (Transform t in transform) Destroy(t.gameObject);

            var shader = Shader.Find("Mircurius/Unlit Vertex Color");
            if (shader == null) { Debug.LogError("[Mircurius] Шейдер Mircurius/Unlit Vertex Color не найден"); return; }
            _base = new Material(shader) { name = "MapBase" };
            _glow = new Material(shader) { name = "MapGlow" };
            _glow.SetFloat("_Intensity", 2.4f);

            BuildOcean();
            BuildLand();
            BuildRoutes();
            BuildNodes();
            BuildPorts();
            _portState = Layer("PortState", 6, _glow);
            _highlight = Layer("Highlight", 7, _glow);
            RefreshPortState();
        }

        MeshFilter Layer(string name, int order, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.sortingOrder = order;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return mf;
        }

        void Commit(string name, int order, Material mat)
        {
            var mf = Layer(name, order, mat);
            mf.sharedMesh = _mb.ToMesh();
            _mb.Clear();
        }

        void BuildOcean()
        {
            var r = WorldRect;
            float pad = 40f * Scale;
            // Градиент «экрана»: к полюсам темнее.
            var top = Palette.OceanDeep; var mid = Palette.Ocean;
            AddGradientBand(r.xMin - pad, r.xMax + pad, r.yMax + pad, 50f * Scale, top, mid);
            AddGradientBand(r.xMin - pad, r.xMax + pad, 50f * Scale, -40f * Scale, mid, mid);
            AddGradientBand(r.xMin - pad, r.xMax + pad, -40f * Scale, r.yMin - pad, mid, top);

            for (int lon = -180; lon <= 180; lon += 15)
                _mb.Line(ToWorld(lon, MinLat), ToWorld(lon, MaxLat), lon % 45 == 0 ? 0.018f : 0.01f, Palette.Grid);
            for (int lat = -60; lat <= 80; lat += 15)
                _mb.Line(ToWorld(-180, lat), ToWorld(180, lat), lat == 0 ? 0.02f : 0.01f, Palette.Grid);
            // Рамка карты
            _mb.Outline(new[] { ToWorld(-180, MinLat), ToWorld(180, MinLat), ToWorld(180, MaxLat), ToWorld(-180, MaxLat) },
                0.03f, Palette.WithA(Palette.Route, 0.35f));
            Commit("Ocean", 0, _base);
        }

        void AddGradientBand(float x0, float x1, float yTop, float yBottom, Color cTop, Color cBottom)
        {
            // Две вершины сверху одного цвета, две снизу — другого: собираем квадом из двух треугольников.
            _mb.Quad(new Vector2(x0, yBottom), new Vector2(x0, yTop), new Vector2(x1, yTop), new Vector2(x1, yBottom), cBottom);
            if (cTop != cBottom)
            {
                // Плавный переход: несколько полупрозрачных полос.
                const int steps = 8;
                for (int i = 0; i < steps; i++)
                {
                    float t0 = i / (float)steps, t1 = (i + 1) / (float)steps;
                    float y0 = Mathf.Lerp(yTop, yBottom, t0), y1 = Mathf.Lerp(yTop, yBottom, t1);
                    var c = Palette.WithA(cTop, 1f - t0);
                    _mb.Quad(new Vector2(x0, y1), new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), c);
                }
            }
        }

        void BuildLand()
        {
            var pts = new List<Vector2>();
            foreach (var poly in WorldData.Land)
            {
                pts.Clear();
                for (int i = 0; i + 1 < poly.Length; i += 2) pts.Add(ToWorld((float)poly[i], (float)poly[i + 1]));
                _mb.Polygon(pts, Palette.Land);
            }
            Commit("Land", 1, _base);

            foreach (var poly in WorldData.Land)
            {
                pts.Clear();
                for (int i = 0; i + 1 < poly.Length; i += 2) pts.Add(ToWorld((float)poly[i], (float)poly[i + 1]));
                _mb.Outline(pts, 0.022f, Palette.Coast);
            }
            Commit("Coast", 2, _base);
        }

        void BuildRoutes()
        {
            foreach (var e in _game.Map.Edges)
            {
                var a = _game.Map.Nodes[e.A]; var b = _game.Map.Nodes[e.B];
                var col = e.Tag == "nsr" ? Palette.WithA(Palette.Nsr, 0.55f) : Palette.WithA(Palette.Route, 0.55f);
                float w = e.Tag == "suez" || e.Tag == "panama" ? 0.07f : 0.035f;
                if (e.Tag == "suez" || e.Tag == "panama") col = Palette.Accent;
                foreach (var (p, q) in WrappedSegment(a.Lon, a.Lat, b.Lon, b.Lat))
                {
                    if (e.Tag == "nsr") _mb.DashedLine(p, q, w, 0.08f, 0.06f, col);
                    else _mb.Line(p, q, w, col);
                }
            }
            Commit("Routes", 3, _base);
        }

        /// <summary>Отрезок с учётом перехода через 180-й меридиан (рисуется двумя кусками).</summary>
        public static IEnumerable<(Vector2, Vector2)> WrappedSegment(float lonA, float latA, float lonB, float latB)
        {
            float d = lonB - lonA;
            if (Mathf.Abs(d) <= 180f)
            {
                yield return (ToWorld(lonA, latA), ToWorld(lonB, latB));
                yield break;
            }
            float lonB2 = d > 0 ? lonB - 360f : lonB + 360f;
            yield return (ToWorld(lonA, latA), ToWorld(lonB2, latB));
            float lonA2 = d > 0 ? lonA + 360f : lonA - 360f;
            yield return (ToWorld(lonA2, latA), ToWorld(lonB, latB));
        }

        void BuildNodes()
        {
            foreach (var n in _game.Map.Nodes)
            {
                var p = ToWorld(n.Lon, n.Lat);
                switch (n.Kind)
                {
                    case NodeKind.Sea:
                        _mb.Circle(p, 0.075f, Palette.OceanDeep, 12);
                        _mb.Ring(p, 0.075f, 0.025f, Palette.Route, 16);
                        break;
                    case NodeKind.Event:
                        _mb.Circle(p, 0.095f, Palette.WithA(Palette.Danger, 0.9f), 14);
                        _mb.Ring(p, 0.095f, 0.02f, Palette.Text, 16);
                        break;
                    case NodeKind.Strait:
                        _mb.Diamond(p, 0.12f, Palette.Route);
                        _mb.Diamond(p, 0.06f, Palette.OceanDeep);
                        break;
                }
            }
            Commit("Nodes", 4, _base);
        }

        void BuildPorts()
        {
            foreach (var n in _game.Map.Nodes)
            {
                if (n.Kind != NodeKind.Port) continue;
                var p = ToWorld(n.Lon, n.Lat);
                int size = WorldData.Ports[n.Port].Size;
                float r = 0.12f + 0.03f * size;
                _mb.Circle(p, r, Palette.Panel, 20);
                _mb.Ring(p, r, 0.04f, Palette.Accent, 24);
                _mb.Circle(p, r * 0.4f, Palette.Accent, 12);
            }
            Commit("Ports", 5, _glow);
        }

        /// <summary>Закрытые порты — красное кольцо.</summary>
        public void RefreshPortState()
        {
            if (_portState == null) return;
            _mb.Clear();
            for (int p = 0; p < WorldData.Ports.Length; p++)
            {
                if (!_game.PortClosed(p)) continue;
                var pos = NodePos(_game.Map.PortNode[p]);
                _mb.Ring(pos, 0.3f, 0.05f, Palette.Danger);
                _mb.Line(pos + new Vector2(-0.18f, -0.18f), pos + new Vector2(0.18f, 0.18f), 0.05f, Palette.Danger);
            }
            _portState.sharedMesh = _mb.ToMesh(_portState.sharedMesh);
            _mb.Clear();
        }

        /// <summary>Подсветить конечные точки ходов и (опционально) один путь.</summary>
        public void ShowMoves(IList<MapGraph.Move> moves, MapGraph.Move preview, Color color, float pulse)
        {
            _mb.Clear();
            if (moves != null)
            {
                foreach (var m in moves)
                {
                    var p = NodePos(m.End);
                    bool sel = preview != null && preview.End == m.End;
                    _mb.Ring(p, (sel ? 0.26f : 0.2f) + pulse * 0.03f, sel ? 0.06f : 0.04f, color);
                }
            }
            if (preview != null)
            {
                for (int i = 0; i + 1 < preview.Path.Count; i++)
                {
                    var a = _game.Map.Nodes[preview.Path[i]]; var b = _game.Map.Nodes[preview.Path[i + 1]];
                    foreach (var (p, q) in WrappedSegment(a.Lon, a.Lat, b.Lon, b.Lat))
                        _mb.Line(p, q, 0.06f, Palette.WithA(color, 0.85f));
                }
                foreach (int n in preview.Path) _mb.Circle(NodePos(n), 0.06f, color, 10);
            }
            _highlight.sharedMesh = _mb.ToMesh(_highlight.sharedMesh);
            _mb.Clear();
        }

        public void ClearMoves() => ShowMoves(null, null, Color.clear, 0);

        /// <summary>Ближайший к точке узел из списка ходов (или -1).</summary>
        public MapGraph.Move PickMove(Vector2 world, IList<MapGraph.Move> moves, float radius = 0.4f)
        {
            MapGraph.Move best = null; float bestD = radius * radius;
            if (moves == null) return null;
            foreach (var m in moves)
            {
                float d = (NodePos(m.End) - world).sqrMagnitude;
                if (d < bestD) { bestD = d; best = m; }
            }
            return best;
        }

        /// <summary>Ближайший узел карты к точке (для подсказок).</summary>
        public int PickNode(Vector2 world, float radius = 0.25f)
        {
            int best = -1; float bestD = radius * radius;
            foreach (var n in _game.Map.Nodes)
            {
                float d = (ToWorld(n.Lon, n.Lat) - world).sqrMagnitude;
                if (d < bestD) { bestD = d; best = n.Id; }
            }
            return best;
        }
    }
}
