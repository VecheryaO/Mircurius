using System.Collections.Generic;
using Mircurius.Core;
using UnityEngine;

namespace Mircurius.View
{
    /// <summary>
    /// Отрисовка карты мира: океан, сетка, суша, морские линии, узлы, порты, подсветка ходов и маршрутов.
    /// Карта бесшовная по долготе: каждый слой рисуется трижды (со сдвигом ±360°), камера и фишки
    /// переносятся к ближайшей копии — Тихий океан больше не разрезан краем карты.
    /// </summary>
    public sealed class MapView : MonoBehaviour
    {
        public const float Scale = 0.185f;            // мировых единиц на градус
        public const float MinLat = -62f, MaxLat = 84f;
        public const float Period = 360f * Scale;   // ширина мира в мировых единицах

        Game _game;
        Material _base, _glow, _landMaterial;
        Layer _highlight, _portState, _routes, _hazards;
        /// <summary>Опасность в узле (задаёт контроллер): для отметки рискованных ходов.</summary>
        public System.Func<int, HazardKind?> HazardAt;
        readonly MeshBuilder _mb = new MeshBuilder();

        /// <summary>Набор из трёх копий слоя (−360°, 0, +360°), у всех один и тот же меш.</summary>
        sealed class Layer
        {
            public readonly MeshFilter[] Filters = new MeshFilter[3];
            public Mesh Mesh => Filters[0].sharedMesh;
            public void Set(Mesh m) { foreach (var f in Filters) f.sharedMesh = m; }
        }

        public static Vector2 ToWorld(float lon, float lat) => new Vector2(lon * Scale, lat * Scale);
        public Vector2 NodePos(int node) { var n = _game.Map.Nodes[node]; return ToWorld(n.Lon, n.Lat); }

        public static Rect WorldRect => Rect.MinMaxRect(-180f * Scale, MinLat * Scale, 180f * Scale, MaxLat * Scale);

        static Camera _cam;
        static float CamX
        {
            get
            {
                if (_cam == null) _cam = Camera.main;
                return _cam != null ? _cam.transform.position.x : 0f;
            }
        }

        /// <summary>Та копия точки, что ближе всего к камере (для фишек, подписей, перелёта камеры).</summary>
        public static Vector2 NearCam(Vector2 p) => NearX(p, CamX);

        public static Vector2 NearX(Vector2 p, float x)
        {
            float k = Mathf.Round((x - p.x) / Period);
            p.x += k * Period;
            return p;
        }

        MapLook _look;
        Material _paper;
        readonly List<Material> _decorMaterials = new List<Material>();
        /// <summary>Все слои карты лежат под одним узлом: смена стиля пересобирает только их, фишки судов остаются.</summary>
        Transform _layers;

        /// <summary>Стиль, которым нарисована карта сейчас.</summary>
        public MapLook Look => _look ?? MapLook.Current;

        public void Build(Game game)
        {
            _game = game;
            foreach (Transform t in transform) Destroy(t.gameObject);
            _layers = null;
            BuildLayers();
        }

        /// <summary>Перерисовать карту в текущем стиле, не трогая фишки судов.</summary>
        public void Restyle()
        {
            if (_game == null) return;
            BuildLayers();
        }

        void BuildLayers()
        {
            _look = MapLook.Current;
            if (_layers != null) Destroy(_layers.gameObject);
            _layers = new GameObject("Layers").transform;
            _layers.SetParent(transform, false);
            DestroyMaterials();

            var shader = Shader.Find("Mircurius/Unlit Vertex Color");
            if (shader == null) { Debug.LogError("[Mircurius] Шейдер Mircurius/Unlit Vertex Color не найден"); return; }
            _base = new Material(shader) { name = "MapBase" };
            _glow = new Material(shader) { name = "MapGlow" };
            _glow.SetFloat("_Intensity", _look.Glow);
            var cam = Camera.main;
            if (cam != null) cam.backgroundColor = _look.Background;

            BuildOcean();
            BuildDecor();
            BuildLand();
            BuildRoutes();
            BuildNodes();
            BuildPorts();
            _hazards = MakeLayer("Hazards", 3, _base);
            _portState = MakeLayer("PortState", 6, _glow);
            _routes = MakeLayer("CargoRoutes", 6, _glow);
            _highlight = MakeLayer("Highlight", 7, _glow);
            RefreshPortState();
        }

        Layer MakeLayer(string name, int order, Material mat)
        {
            var layer = new Layer();
            for (int i = 0; i < 3; i++)
            {
                var go = new GameObject(i == 0 ? name : $"{name} {(i == 1 ? "-360" : "+360")}");
                go.transform.SetParent(_layers != null ? _layers : transform, false);
                go.transform.localPosition = new Vector3(i == 0 ? 0 : i == 1 ? -Period : Period, 0, 0);
                var mf = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.sortingOrder = order;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                layer.Filters[i] = mf;
            }
            return layer;
        }

        void Commit(string name, int order, Material mat)
        {
            var layer = MakeLayer(name, order, mat);
            layer.Set(_mb.ToMesh());
            _mb.Clear();
        }

        void Flush(Layer layer)
        {
            layer.Set(_mb.ToMesh(layer.Mesh));
            _mb.Clear();
        }

        void BuildOcean()
        {
            var r = WorldRect;
            float pad = 40f * Scale;
            // Градиент «экрана»: к полюсам темнее. По горизонтали без запаса — копии стыкуются встык.
            var top = _look.OceanTop; var mid = _look.Ocean;
            AddGradientBand(r.xMin, r.xMax, r.yMax + pad, 50f * Scale, top, mid);
            AddGradientBand(r.xMin, r.xMax, 50f * Scale, -40f * Scale, mid, mid);
            AddGradientBand(r.xMin, r.xMax, -40f * Scale, r.yMin - pad, mid, top);
            Material oceanMat = _base;
            var paper = PaperTexture();
            if (paper != null)
            {
                // Светлые стили: океан — бумага, тонированная цветом вершин.
                _paper = new Material(_base) { name = "MapPaper" };
                _paper.EnableKeyword("PAPER");
                SetPaper(_paper, paper);
                oceanMat = _paper;
            }
            Commit("Ocean", -2, oceanMat);

            // Сетка — отдельным слоем поверх бумаги.
            for (int lon = -180; lon < 180; lon += 15)
                _mb.Line(ToWorld(lon, MinLat), ToWorld(lon, MaxLat), lon % 45 == 0 ? 0.018f : 0.01f, lon % 45 == 0 ? _look.GridMajor : _look.Grid);
            for (int lat = -60; lat <= 80; lat += 15)
                _mb.Line(ToWorld(-180, lat), ToWorld(180, lat), lat == 0 ? 0.02f : 0.01f, lat == 0 ? _look.GridMajor : _look.Grid);
            // Верхний и нижний край карты (боковых краёв больше нет).
            _mb.Line(ToWorld(-180, MinLat), ToWorld(180, MinLat), 0.03f, _look.Edge);
            _mb.Line(ToWorld(-180, MaxLat), ToWorld(180, MaxLat), 0.03f, _look.Edge);
            Commit("Grid", -1, _base);
        }

        Texture2D PaperTexture()
        {
            if (string.IsNullOrEmpty(_look.Paper)) return null;
            var tex = Resources.Load<Texture2D>(_look.Paper);
            // Зеркальный повтор: края листа всегда совпадают, шва нет.
            if (tex != null) tex.wrapMode = TextureWrapMode.Mirror;
            return tex;
        }

        void SetPaper(Material m, Texture2D paper)
        {
            m.SetTexture("_Paper", paper);
            m.SetFloat("_PaperTiles", _look.PaperTiles);
            m.SetFloat("_PaperAmount", _look.PaperAmount);
            m.SetFloat("_WorldWidth", Period);
        }

        /// <summary>
        /// Украшения светлых стилей: розы ветров с румбами, морской змей, галеон. Картинки умножаются на бумагу,
        /// поэтому их белый фон исчезает. Лежат под сушей, чтобы не закрывать берега.
        /// </summary>
        void BuildDecor()
        {
            if (_look.Decorations.Length == 0) return;
            foreach (var d in _look.Decorations)
            {
                if (!d.Rose || _look.Rhumb.a <= 0f) continue;
                var c = ToWorld(d.Lon, d.Lat);
                for (int i = 0; i < 16; i++)
                {
                    float a = i * Mathf.PI / 8f;
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    float len = (i % 2 == 0 ? 60f : 38f) * Scale;
                    _mb.Line(c + dir * d.Size * Scale * 0.42f, c + dir * len, i % 4 == 0 ? 0.016f : 0.01f, _look.Rhumb);
                }
            }
            Commit("Rhumbs", 0, _base);

            var shader = _base.shader;
            foreach (var d in _look.Decorations)
            {
                var tex = Resources.Load<Texture2D>(d.Texture);
                if (tex == null) continue;
                tex.wrapMode = TextureWrapMode.Clamp;
                var mat = new Material(shader) { name = "MapDecor " + tex.name };
                mat.EnableKeyword("DECOR");
                mat.SetTexture("_MainTex", tex);
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.DstColor);
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
                _decorMaterials.Add(mat);

                float h = d.Size * Scale, w = h * tex.width / Mathf.Max(1f, tex.height);
                var center = ToWorld(d.Lon, d.Lat);
                var rot = Quaternion.Euler(0, 0, d.Angle);
                var mesh = new Mesh { name = "Decor" };
                var corners = new[] { new Vector2(-w, -h), new Vector2(-w, h), new Vector2(w, h), new Vector2(w, -h) };
                var verts = new Vector3[4];
                for (int i = 0; i < 4; i++) verts[i] = center + (Vector2)(rot * (corners[i] * 0.5f));
                mesh.vertices = verts;
                mesh.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
                var col = new Color(1, 1, 1, d.Alpha);
                mesh.colors = new[] { col, col, col, col };
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                var layer = MakeLayer("Decor " + tex.name, 1, mat);
                layer.Set(mesh);
            }
        }

        void DestroyMaterials()
        {
            foreach (var m in new[] { _base, _glow, _landMaterial, _paper })
                if (m != null) Destroy(m);
            foreach (var m in _decorMaterials) if (m != null) Destroy(m);
            _decorMaterials.Clear();
            _base = _glow = _landMaterial = _paper = null;
        }

        void AddGradientBand(float x0, float x1, float yTop, float yBottom, Color cTop, Color cBottom)
        {
            _mb.Quad(new Vector2(x0, yBottom), new Vector2(x0, yTop), new Vector2(x1, yTop), new Vector2(x1, yBottom), cBottom);
            if (cTop != cBottom)
            {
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
            // Географические контуры и рельеф используют ту же проекцию, что порты и судоходные линии.
            var coast = Resources.Load<Texture2D>("Art/CoastDistance");
            var relief = Resources.Load<Texture2D>("Art/LandRelief");
            if (coast != null && relief != null)
            {
                _landMaterial = new Material(_base) { name = "Coast and relief" };
                _landMaterial.EnableKeyword("LAND_RELIEF");
                _landMaterial.SetTexture("_LandRelief", relief);
                _landMaterial.SetTexture("_CoastDistance", coast);
                _landMaterial.SetFloat("_WorldWidth", Period);
                var paper = PaperTexture();
                if (paper != null)
                {
                    SetPaper(_landMaterial, paper);
                    _landMaterial.SetFloat("_Style", 1f);
                    _landMaterial.SetColor("_LandTint", _look.LandTint);
                    _landMaterial.SetColor("_Ink", _look.Ink);
                    _landMaterial.SetColor("_Shallow", _look.Shallow);
                    _landMaterial.SetFloat("_ShallowWidth", _look.ShallowWidth);
                    _landMaterial.SetVector("_Ripples", _look.Ripples);
                    _landMaterial.SetFloat("_ReliefAmount", _look.ReliefAmount);
                    // Средняя яркость равнин на текстуре рельефа (линейное пространство): отмывка вокруг неё.
                    _landMaterial.SetFloat("_ReliefBase", 0.063f);
                }
                _mb.Quad(ToWorld(-180, -90), ToWorld(-180, 90), ToWorld(180, 90), ToWorld(180, -90), _look.Coast);
                Commit("Land", 2, _landMaterial);
                return;
            }

            var pts = new List<Vector2>();
            foreach (var poly in WorldData.Land)
            {
                pts.Clear();
                for (int i = 0; i + 1 < poly.Length; i += 2) pts.Add(ToWorld((float)poly[i], (float)poly[i + 1]));
                _mb.Polygon(pts, Palette.Land);
            }
            Commit("Land", 2, _base);

            foreach (var poly in WorldData.Land)
            {
                pts.Clear();
                for (int i = 0; i + 1 < poly.Length; i += 2) pts.Add(ToWorld((float)poly[i], (float)poly[i + 1]));
                _mb.Outline(pts, 0.16f, Palette.WithA(Palette.Route, 0.12f));
                _mb.Outline(pts, 0.07f, Palette.WithA(Palette.Coast, 0.32f));
                _mb.Outline(pts, 0.022f, Palette.Coast);
            }
            Commit("Coast", 2, _base);
        }

        void OnDestroy() => DestroyMaterials();

        void BuildRoutes()
        {
            foreach (var e in _game.Map.Edges)
            {
                var a = _game.Map.Nodes[e.A]; var b = _game.Map.Nodes[e.B];
                var col = e.Tag == "nsr" ? _look.Nsr : _look.Route;
                float w = e.Tag == "suez" || e.Tag == "panama" ? 0.07f : 0.035f;
                if (e.Tag == "suez" || e.Tag == "panama") col = _look.Canal;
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
                        _mb.Circle(p, 0.075f, _look.NodeFill, 12);
                        _mb.Ring(p, 0.075f, 0.025f, _look.NodeRing, 16);
                        break;
                    case NodeKind.Event:
                        _mb.Circle(p, 0.095f, _look.EventFill, 14);
                        _mb.Ring(p, 0.095f, 0.02f, _look.EventRing, 16);
                        break;
                    case NodeKind.Strait:
                        _mb.Diamond(p, 0.12f, _look.StraitOuter);
                        _mb.Diamond(p, 0.06f, _look.StraitInner);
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
                _mb.Circle(p, r + 0.055f, _look.PortHalo, 24);
                _mb.Ring(p, r + 0.04f, 0.018f, _look.PortOuterRing, 24);
                _mb.Circle(p, r, _look.PortFill, 20);
                _mb.Ring(p, r, 0.04f, _look.PortRing, 24);
                _mb.Circle(p, r * 0.4f, _look.PortDot, 12);
            }
            Commit("Ports", 5, _glow);
        }

        /// <summary>Закрытые порты — красное кольцо; порты с терминалом — кольцо цвета владельца.</summary>
        public void RefreshPortState()
        {
            if (_portState == null) return;
            _mb.Clear();
            for (int p = 0; p < WorldData.Ports.Length; p++)
            {
                var pos = NodePos(_game.Map.PortNode[p]);
                int owner = _game.Settings.Terminals ? _game.TerminalOwner[p] : -1;
                if (owner >= 0)
                {
                    var col = Palette.Company(owner);
                    _mb.Ring(pos, 0.36f, 0.075f, col, 28);
                    // Четыре «причала» вокруг кольца — терминал заметен и при мелком масштабе.
                    for (int i = 0; i < 4; i++)
                    {
                        float a = Mathf.PI * 0.25f + i * Mathf.PI * 0.5f;
                        _mb.Circle(pos + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.36f, 0.07f, col, 10);
                    }
                }
                if (!_game.PortClosed(p)) continue;
                _mb.Ring(pos, 0.3f, 0.05f, Palette.Danger);
                _mb.Line(pos + new Vector2(-0.18f, -0.18f), pos + new Vector2(0.18f, 0.18f), 0.05f, Palette.Danger);
            }
            Flush(_portState);
            RefreshHazards();
        }

        /// <summary>Опасные зоны: полупрозрачные пятна над узлами шторма, льда и пиратов.</summary>
        public void RefreshHazards()
        {
            if (_hazards == null) return;
            _mb.Clear();
            if (_game.Settings.Hazards)
            {
                foreach (var h in _game.Hazards)
                    DrawZone(h.Nodes, Palette.Hazard(h.Kind));
                if (_game.IceSeason) DrawZone(_game.NsrNodes, Palette.Hazard(HazardKind.Ice));
            }
            Flush(_hazards);
        }

        void DrawZone(IEnumerable<int> nodes, Color col)
        {
            var set = new HashSet<int>(nodes);
            // Связи между узлами зоны — широкая полоса, чтобы зона читалась пятном, а не горошинами.
            foreach (var e in _game.Map.Edges)
            {
                if (!set.Contains(e.A) || !set.Contains(e.B)) continue;
                var a = _game.Map.Nodes[e.A]; var b = _game.Map.Nodes[e.B];
                foreach (var (p, q) in WrappedSegment(a.Lon, a.Lat, b.Lon, b.Lat))
                    _mb.Line(p, q, 0.34f, Palette.WithA(col, 0.16f));
            }
            foreach (int n in set)
            {
                var p = NodePos(n);
                _mb.Circle(p, 0.34f, Palette.WithA(col, 0.2f), 20);
                _mb.Ring(p, 0.34f, 0.025f, Palette.WithA(col, 0.55f), 24);
            }
        }

        void DrawPath(MapGraph.Move m, float width, Color color, bool dashed)
        {
            for (int i = 0; i + 1 < m.Path.Count; i++)
            {
                var a = _game.Map.Nodes[m.Path[i]]; var b = _game.Map.Nodes[m.Path[i + 1]];
                foreach (var (p, q) in WrappedSegment(a.Lon, a.Lat, b.Lon, b.Lat))
                {
                    if (dashed) _mb.DashedLine(p, q, width, 0.12f, 0.08f, color);
                    else _mb.Line(p, q, width, color);
                }
            }
        }

        /// <summary>
        /// Маршруты грузов: пунктир от судна к портам назначения из трюмов и яркий путь
        /// для контракта, который игрок сейчас рассматривает на бирже.
        /// </summary>
        public void ShowCargoRoutes(IList<MapGraph.Move> holds, MapGraph.Move focus, Color color)
        {
            if (_routes == null) return;
            _mb.Clear();
            if (holds != null)
                foreach (var m in holds)
                {
                    if (m == null) continue;
                    DrawPath(m, 0.035f, Palette.WithA(color, 0.6f), true);
                    _mb.Ring(NodePos(m.End), 0.36f, 0.04f, Palette.WithA(color, 0.8f));
                }
            if (focus != null)
            {
                DrawPath(focus, 0.06f, Palette.WithA(Palette.Accent, 0.9f), true);
                var end = NodePos(focus.End);
                _mb.Ring(end, 0.42f, 0.06f, Palette.Accent);
                _mb.Ring(end, 0.56f, 0.025f, Palette.WithA(Palette.Accent, 0.6f));
            }
            Flush(_routes);
        }

        /// <summary>Подсветить конечные точки ходов и (опционально) один путь.</summary>
        public void ShowMoves(IList<MapGraph.Move> moves, MapGraph.Move preview, Color color, float pulse, float scale = 1f)
        {
            if (_highlight == null) return;
            _mb.Clear();
            if (moves != null)
            {
                foreach (var m in moves)
                {
                    var p = NodePos(m.End);
                    bool sel = preview != null && preview.End == m.End;
                    _mb.Ring(p, ((sel ? 0.26f : 0.2f) + pulse * 0.03f) * scale, (sel ? 0.06f : 0.04f) * scale, color);
                    if (!sel) _mb.Circle(p, 0.05f * scale, Palette.WithA(color, 0.8f), 10);
                    // Путь через опасную зону: второе кольцо цвета опасности.
                    var hz = PathHazard(m);
                    if (hz != null) _mb.Ring(p, ((sel ? 0.34f : 0.28f) + pulse * 0.03f) * scale, 0.03f * scale, Palette.Hazard(hz.Value));
                }
            }
            if (preview != null)
            {
                DrawPath(preview, 0.06f, Palette.WithA(color, 0.85f), false);
                foreach (int n in preview.Path)
                {
                    var hz = n == preview.Path[0] ? null : HazardAt?.Invoke(n);
                    if (hz != null) _mb.Circle(NodePos(n), 0.1f, Palette.Hazard(hz.Value), 12);
                    else _mb.Circle(NodePos(n), 0.06f, color, 10);
                }
            }
            Flush(_highlight);
        }

        /// <summary>Пройденный след, оставшиеся шаги и место прибытия. Обновляется на каждом узле.</summary>
        public void ShowTravel(MapGraph.Move move, int stepsLeft, Color color)
        {
            int reached = move.Path.Count - 1 - stepsLeft;
            _mb.Clear();
            for (int i = 1; i < move.Path.Count; i++)
            {
                var a = _game.Map.Nodes[move.Path[i - 1]];
                var b = _game.Map.Nodes[move.Path[i]];
                bool passed = i <= reached;
                foreach (var (p, q) in WrappedSegment(a.Lon, a.Lat, b.Lon, b.Lat))
                {
                    if (passed) _mb.Line(p, q, 0.045f, Palette.WithA(color, 0.38f));
                    else _mb.DashedLine(p, q, 0.055f, 0.13f, 0.065f, Palette.WithA(color, 0.88f));
                }
                var at = NodePos(b.Id);
                var hazard = HazardAt?.Invoke(b.Id);
                var ink = hazard.HasValue ? Palette.Hazard(hazard.Value) : color;
                if (passed) _mb.Circle(at, 0.065f, Palette.WithA(ink, 0.65f), 12);
                else _mb.Ring(at, 0.14f, 0.035f, ink, 20);
            }
            _mb.Ring(NodePos(move.End), 0.32f, 0.045f, Palette.Accent, 32);
            Flush(_highlight);
        }

        public void ClearMoves() => ShowMoves(null, null, Color.clear, 0);

        HazardKind? PathHazard(MapGraph.Move m)
        {
            if (HazardAt == null) return null;
            for (int i = 1; i < m.Path.Count; i++)
            {
                var h = HazardAt(m.Path[i]);
                if (h != null) return h;
            }
            return null;
        }

        /// <summary>Ближайший к точке узел из списка ходов (или null). Учитывает копии карты.</summary>
        public MapGraph.Move PickMove(Vector2 world, IList<MapGraph.Move> moves, float radius = 0.4f)
        {
            MapGraph.Move best = null; float bestD = radius * radius;
            if (moves == null) return null;
            foreach (var m in moves)
            {
                float d = (NearX(NodePos(m.End), world.x) - world).sqrMagnitude;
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
                float d = (NearX(ToWorld(n.Lon, n.Lat), world.x) - world).sqrMagnitude;
                if (d < bestD) { bestD = d; best = n.Id; }
            }
            return best;
        }
    }
}
