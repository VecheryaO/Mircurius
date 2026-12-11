using System;
using System.Collections.Generic;

namespace Mircurius.Core
{
    public sealed class MapNode
    {
        public int Id;
        public float Lon, Lat;
        public NodeKind Kind;
        public int Port = -1;           // индекс порта, если это порт
        public string NameKey;          // ключ локализации: port.XXX / wp.XXX (у промежуточных — ближайшего ориентира)
        public string Name => Loc.T(NameKey);
        public string Key;              // id из WorldData (у промежуточных — null)
        /// <summary>Открытый океан: дальше <see cref="MapGraph.OceanNm"/> миль от берега — событий больше и они тяжелее.</summary>
        public bool Ocean;
        public readonly List<int> Edges = new List<int>();
    }

    public sealed class MapEdge
    {
        public int Id, A, B;
        public string Tag;              // null | "suez" | "panama" | "nsr"
        /// <summary>Длина ребра в морских милях.</summary>
        public float Nm;
        public int Other(int n) => n == A ? B : A;
    }

    /// <summary>
    /// Граф морских линий: порты и ориентиры + промежуточные «кружки».
    /// С 1.4.0 один шаг — равное число морских миль (<see cref="StepNm"/>): узлами остаются порты, развилки
    /// и проливы, а ориентиры внутри линии — только точки изгиба, на которые узлы раскладываются по длине пути.
    /// Длина шага зависит от уровня карты: короткие рейсы, обычные, дальние.
    /// </summary>
    public sealed class MapGraph
    {
        /// <summary>Шаг старых карт (до 1.4.0): 7,5° вдоль ребра, каждый ориентир — узел.</summary>
        public const float StepDegrees = 7.5f;
        /// <summary>Длина шага в милях по уровню карты: 0 — короткие рейсы, 1 — обычные, 2 — дальние.</summary>
        public static readonly float[] StepNmByScale = { 270f, 215f, 170f };
        public const int NormalScale = 1;
        /// <summary>Дальше этого от берега — открытый океан.</summary>
        public const float OceanNm = 300f;
        /// <summary>Изгиб линии круче этого — в точке изгиба обязательно узел (ребро не срезает мыс).</summary>
        public const float HardBendDeg = 10f;
        /// <summary>Узел-событие: в океане каждый N-й промежуточный узел, у берега — каждый M-й.</summary>
        public const int OceanEventEvery = 8, CoastEventEvery = 20;

        public readonly List<MapNode> Nodes = new List<MapNode>();
        public readonly List<MapEdge> Edges = new List<MapEdge>();
        public readonly int[] PortNode;                         // порт → узел
        public readonly Dictionary<string, int> ByKey = new Dictionary<string, int>();
        /// <summary>Порты и ориентиры-узлы идут первыми, их номера не зависят от линий; дальше — промежуточные узлы.</summary>
        public readonly int FixedNodes;
        /// <summary>Длина шага в милях (у старых карт — средняя длина ребра).</summary>
        public readonly float StepNm;
        public readonly int Scale;

        /// <summary>Ближайший к точке узел (кроме портов) — куда переносится судно со старой карты.</summary>
        public int NearestSeaNode(float lon, float lat)
        {
            int best = -1;
            float bestD = float.MaxValue;
            foreach (var n in Nodes)
            {
                if (n.Port >= 0 || n.Edges.Count == 0) continue;
                float dLon = WrapLon(n.Lon - lon) * MathF.Cos(lat * MathF.PI / 180f), dLat = n.Lat - lat;
                float d = dLon * dLon + dLat * dLat;
                if (d < bestD) { bestD = d; best = n.Id; }
            }
            return best;
        }

        static readonly HashSet<string> Straits = new HashSet<string>
        {
            "MAL", "BAB", "HRM", "GIBW", "BOSP", "DARD", "DOVR", "ORES", "TORR", "SUND", "LOMB",
            "LUZ", "TWS", "KOR", "BERG", "VILK", "MONA", "KGAT", "SKAG", "SUEZ", "BALB", "HORC", "CAPE"
        };

        /// <summary>Ориентиры, на которые ссылаются правила (пираты, Красное море) — всегда узлы.</summary>
        static readonly HashSet<string> RuleKeys = new HashSet<string> { "ADEN", "GUIN", "BAB" };

        public MapGraph() : this(NormalScale) { }

        /// <summary>Текущая карта с шагом по уровню карты (0 — короткие рейсы, 1 — обычные, 2 — дальние).</summary>
        public MapGraph(int scale) : this(WorldData.Waypoints, WorldData.Routes, -1, Math.Clamp(scale, 0, StepNmByScale.Length - 1)) { }

        /// <summary>Карта прежних версий (до 1.4.0) — только для чтения старых сохранений.</summary>
        public static MapGraph Legacy(WaypointDef[] waypoints, RouteDef[] routes, int portCount) =>
            new MapGraph(waypoints, routes, portCount, -1);

        /// <summary>scale &lt; 0 — старый способ построения (шаг 7,5°, все ориентиры — узлы).</summary>
        MapGraph(WaypointDef[] waypoints, RouteDef[] routes, int portCount, int scale)
        {
            int ports = portCount < 0 ? WorldData.Ports.Length : portCount;
            PortNode = new int[ports];
            for (int i = 0; i < ports; i++)
            {
                var p = WorldData.Ports[i];
                PortNode[i] = AddNode(p.Lon, p.Lat, NodeKind.Port, "port." + p.Id, p.Id, i);
            }
            Scale = scale;

            if (scale < 0)
            {
                foreach (var w in waypoints)
                    AddNode(w.Lon, w.Lat, Straits.Contains(w.Id) ? NodeKind.Strait : NodeKind.Sea, "wp." + w.Id, w.Id, -1);
                FixedNodes = Nodes.Count;
                int generated = 0;
                var seen = new HashSet<(int, int)>();
                foreach (var r in routes)
                {
                    for (int i = 0; i + 1 < r.Points.Length; i++)
                    {
                        int a = ByKey[r.Points[i]], b = ByKey[r.Points[i + 1]];
                        var pair = a < b ? (a, b) : (b, a);
                        if (!seen.Add(pair)) continue;
                        SubdivideLegacy(a, b, r.Tag, ref generated);
                    }
                }
                float total = 0; foreach (var e in Edges) total += e.Nm;
                StepNm = Edges.Count > 0 ? total / Edges.Count : StepNmByScale[NormalScale];
                return;
            }

            StepNm = StepNmByScale[scale];
            // Узлы — порты, концы линий, развилки, проливы и ориентиры правил. Остальные ориентиры — точки изгиба.
            var uses = new Dictionary<string, int>();
            var anchors = new HashSet<string>(Straits);
            anchors.UnionWith(RuleKeys);
            foreach (var r in routes)
            {
                anchors.Add(r.Points[0]);
                anchors.Add(r.Points[r.Points.Length - 1]);
                foreach (var k in r.Points) uses[k] = uses.TryGetValue(k, out int u) ? u + 1 : 1;
            }
            foreach (var kv in uses) if (kv.Value >= 2) anchors.Add(kv.Key);
            var shape = new Dictionary<string, (float lon, float lat)>();
            foreach (var w in waypoints)
            {
                shape[w.Id] = (w.Lon, w.Lat);
                if (anchors.Contains(w.Id) && uses.ContainsKey(w.Id))
                    AddNode(w.Lon, w.Lat, Straits.Contains(w.Id) ? NodeKind.Strait : NodeKind.Sea, "wp." + w.Id, w.Id, -1);
            }
            foreach (var p in WorldData.Ports) shape[p.Id] = (p.Lon, p.Lat);
            FixedNodes = Nodes.Count;

            var land = LandSegments();
            int oceanCount = 0, coastCount = 0;
            var done = new HashSet<string>();
            foreach (var r in routes)
            {
                int s = 0;
                for (int j = 1; j < r.Points.Length; j++)
                {
                    if (!ByKey.ContainsKey(r.Points[j])) continue;     // точка изгиба
                    var section = new string[j - s + 1];
                    Array.Copy(r.Points, s, section, 0, section.Length);
                    s = j;
                    string fwd = string.Join(">", section);
                    Array.Reverse(section);
                    string back = string.Join(">", section);
                    Array.Reverse(section);
                    if (!done.Add(fwd) || done.Contains(back)) continue;
                    SubdivideByMiles(section, shape, r.Tag, land, ref oceanCount, ref coastCount);
                }
            }
        }

        int AddNode(float lon, float lat, NodeKind kind, string nameKey, string key, int port)
        {
            var n = new MapNode { Id = Nodes.Count, Lon = lon, Lat = lat, Kind = kind, NameKey = nameKey, Key = key, Port = port };
            Nodes.Add(n);
            if (key != null) ByKey[key] = n.Id;
            return n.Id;
        }

        /// <summary>Расстояние по большому кругу в морских милях.</summary>
        public static float DistanceNm(float lon1, float lat1, float lon2, float lat2)
        {
            const float rad = MathF.PI / 180f;
            float dLat = (lat2 - lat1) * rad, dLon = WrapLon(lon2 - lon1) * rad;
            float a = MathF.Sin(dLat / 2) * MathF.Sin(dLat / 2)
                    + MathF.Cos(lat1 * rad) * MathF.Cos(lat2 * rad) * MathF.Sin(dLon / 2) * MathF.Sin(dLon / 2);
            return 2f * MathF.Asin(MathF.Min(1f, MathF.Sqrt(a))) * 3440.065f;
        }

        /// <summary>
        /// Участок линии между двумя узлами (с точками изгиба внутри): узлы ставятся через равные мили.
        /// В открытом океане событие — каждый восьмой узел, у берега — каждый двадцатый (на старой карте — около 8% узлов).
        /// </summary>
        void SubdivideByMiles(string[] section, Dictionary<string, (float lon, float lat)> shape, string tag,
                              List<(float x1, float y1, float x2, float y2)> land, ref int oceanCount, ref int coastCount)
        {
            int n = section.Length;
            var lon = new float[n]; var lat = new float[n]; var cum = new float[n];
            for (int i = 0; i < n; i++)
            {
                var p = shape[section[i]];
                lat[i] = p.lat;
                // Долготу разворачиваем относительно предыдущей точки — линия через 180° идёт коротким путём.
                lon[i] = i == 0 ? p.lon : lon[i - 1] + WrapLon(p.lon - lon[i - 1]);
                if (i > 0) cum[i] = cum[i - 1] + DistanceNm(lon[i - 1], lat[i - 1], lon[i], lat[i]);
            }
            float total = cum[n - 1];
            bool canal = tag == "suez" || tag == "panama";
            // Крутой изгиб (от 20°) — обязательно узел: иначе ребро срежет угол, а там часто суша (мысы, проливы).
            var hard = new List<int> { 0 };
            for (int i = 1; i < n - 1; i++)
            {
                float ax = (lon[i] - lon[i - 1]) * MathF.Cos(lat[i] * MathF.PI / 180f), ay = lat[i] - lat[i - 1];
                float bx = (lon[i + 1] - lon[i]) * MathF.Cos(lat[i] * MathF.PI / 180f), by = lat[i + 1] - lat[i];
                float la = MathF.Sqrt(ax * ax + ay * ay), lb = MathF.Sqrt(bx * bx + by * by);
                if (la <= 0 || lb <= 0) continue;
                float cos = (ax * bx + ay * by) / (la * lb);
                if (!canal && cos < MathF.Cos(HardBendDeg * MathF.PI / 180f)) hard.Add(i);
            }
            hard.Add(n - 1);
            // Узлы участка; если ребро всё же срезает сушу — точки изгиба этого отрезка тоже становятся узлами.
            List<(float x, float y, float at, float edge)> pts;
            while (true)
            {
                pts = PlaceAlong(hard, cum, lon, lat, canal);
                int bad = -1;
                float px = lon[0], py = lat[0];
                for (int i = 0; i < pts.Count && bad < 0; i++)
                {
                    if (SegmentCrossesLand(px, py, pts[i].x, pts[i].y, land)) bad = i;
                    px = pts[i].x; py = pts[i].y;
                }
                if (bad < 0) break;
                float at = pts[bad].at;
                int h = 0; while (h + 1 < hard.Count && cum[hard[h + 1]] < at - 0.01f) h++;
                int added = 0;
                for (int i = hard[h] + 1; i < hard[Math.Min(h + 1, hard.Count - 1)]; i++) { hard.Add(i); added++; }
                if (added == 0) break;   // нечего добавить — оставляем как есть (тест карты покажет)
                hard.Sort();
            }
            int prev = ByKey[section[0]];
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                if (i == pts.Count - 1) { Link(prev, ByKey[section[n - 1]], tag, p.edge); break; }
                // Имя — ближайшего по пути ориентира или порта.
                int near = 0; float bestD = float.MaxValue;
                for (int j = 0; j < n; j++) { float d = MathF.Abs(cum[j] - p.at); if (d < bestD) { bestD = d; near = j; } }
                string key = section[near];
                string nameKey = ByKey.TryGetValue(key, out int kn) ? Nodes[kn].NameKey : "wp." + key;
                bool ocean = ShoreNm(p.x, p.y, land) > OceanNm;
                bool ev = ocean ? oceanCount++ % OceanEventEvery == 1 : coastCount++ % CoastEventEvery == 1;
                int id = AddNode(WrapLon(p.x), p.y, ev ? NodeKind.Event : NodeKind.Sea, nameKey, null, -1);
                Nodes[id].Ocean = ocean;
                Link(prev, id, tag, p.edge);
                prev = id;
            }
        }

        /// <summary>Точки узлов вдоль участка (последняя — конец участка): между узлами-изгибами — через равные мили.</summary>
        List<(float x, float y, float at, float edge)> PlaceAlong(List<int> hard, float[] cum, float[] lon, float[] lat, bool canal)
        {
            var res = new List<(float, float, float, float)>();
            for (int h = 0; h + 1 < hard.Count; h++)
            {
                int h1 = hard[h], h2 = hard[h + 1];
                // Число шагов — по накопленной длине, чтобы округления не копились.
                int segs = canal ? 1 : Math.Max(1, (int)MathF.Round(cum[h2] / StepNm) - (int)MathF.Round(cum[h1] / StepNm));
                float len = cum[h2] - cum[h1], edge = len / segs;
                int k = h1 + 1;
                for (int s = 1; s <= segs; s++)
                {
                    float at = cum[h1] + len * s / segs;
                    if (s == segs) { res.Add((lon[h2], lat[h2], cum[h2], edge)); break; }
                    while (k < h2 && cum[k] < at) k++;
                    float t = cum[k] > cum[k - 1] ? (at - cum[k - 1]) / (cum[k] - cum[k - 1]) : 1f;
                    res.Add((lon[k - 1] + (lon[k] - lon[k - 1]) * t, lat[k - 1] + (lat[k] - lat[k - 1]) * t, at, edge));
                }
            }
            return res;
        }

        /// <summary>Отрезок пересекает береговую линию (собственно пересечение, не касание).</summary>
        static bool SegmentCrossesLand(float x1, float y1, float x2, float y2, List<(float x1, float y1, float x2, float y2)> land)
        {
            static float Cr(float ax, float ay, float bx, float by) => ax * by - ay * bx;
            foreach (var s in land)
            {
                float sx1 = x1 + WrapLon(s.x1 - x1), sx2 = x1 + WrapLon(s.x2 - x1);
                float d1 = Cr(x2 - x1, y2 - y1, sx1 - x1, s.y1 - y1), d2 = Cr(x2 - x1, y2 - y1, sx2 - x1, s.y2 - y1);
                float d3 = Cr(sx2 - sx1, s.y2 - s.y1, x1 - sx1, y1 - s.y1), d4 = Cr(sx2 - sx1, s.y2 - s.y1, x2 - sx1, y2 - s.y1);
                if (((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0))) return true;
            }
            return false;
        }
        /// <summary>Отрезки береговых линий (в градусах) — для расстояния до берега.</summary>
        static List<(float x1, float y1, float x2, float y2)> LandSegments()
        {
            var list = new List<(float, float, float, float)>();
            foreach (var poly in WorldData.Land)
            {
                int m = poly.Length / 2;
                for (int i = 0; i < m; i++)
                {
                    int j = (i + 1) % m;
                    list.Add(((float)poly[2 * i], (float)poly[2 * i + 1], (float)poly[2 * j], (float)poly[2 * j + 1]));
                }
            }
            return list;
        }

        /// <summary>Расстояние от точки до ближайшего берега в милях (плоское приближение у точки).</summary>
        static float ShoreNm(float lon, float lat, List<(float x1, float y1, float x2, float y2)> land)
        {
            float k = MathF.Cos(lat * MathF.PI / 180f), best = float.MaxValue;
            foreach (var s in land)
            {
                float ax = WrapLon(s.x1 - lon) * k, ay = s.y1 - lat, bx = WrapLon(s.x2 - lon) * k, by = s.y2 - lat;
                float dx = bx - ax, dy = by - ay, len = dx * dx + dy * dy;
                float t = len > 0 ? Math.Clamp(-(ax * dx + ay * dy) / len, 0f, 1f) : 0f;
                float px = ax + dx * t, py = ay + dy * t;
                best = MathF.Min(best, px * px + py * py);
            }
            return MathF.Sqrt(best) * 60f;
        }

        void SubdivideLegacy(int a, int b, string tag, ref int generated)
        {
            var na = Nodes[a]; var nb = Nodes[b];
            float dLon = WrapLon(nb.Lon - na.Lon);
            float dLat = nb.Lat - na.Lat;
            float midLat = (na.Lat + nb.Lat) * 0.5f;
            float dist = MathF.Sqrt(Sq(dLon * MathF.Cos(midLat * MathF.PI / 180f)) + Sq(dLat));
            int segs = tag == "suez" || tag == "panama" ? 1 : Math.Max(1, (int)MathF.Round(dist / StepDegrees));
            float edge = DistanceNm(na.Lon, na.Lat, nb.Lon, nb.Lat) / segs;

            int prev = a;
            for (int s = 1; s < segs; s++)
            {
                float t = s / (float)segs;
                float lon = WrapLon(na.Lon + dLon * t);
                float lat = na.Lat + dLat * t;
                // Детерминированно ~каждый третий промежуточный узел — «событие».
                var kind = generated % 3 == 1 ? NodeKind.Event : NodeKind.Sea;
                string name = t < 0.5f ? na.NameKey : nb.NameKey;
                int id = AddNode(lon, lat, kind, name, null, -1);
                generated++;
                Link(prev, id, tag, edge);
                prev = id;
            }
            Link(prev, b, tag, edge);
        }

        void Link(int a, int b, string tag, float nm)
        {
            var e = new MapEdge { Id = Edges.Count, A = a, B = b, Tag = tag, Nm = nm };
            Edges.Add(e);
            Nodes[a].Edges.Add(e.Id);
            Nodes[b].Edges.Add(e.Id);
        }

        /// <summary>Длина пути хода в милях.</summary>
        public float Miles(Move m)
        {
            float s = 0;
            if (m?.PathEdges != null) foreach (int ei in m.PathEdges) s += Edges[ei].Nm;
            return s;
        }

        /// <summary>Кратчайшие расстояния в милях от узла до всех узлов (Дейкстра).</summary>
        public float[] MilesFrom(int from, Func<MapEdge, bool> blocked)
        {
            var dist = new float[Nodes.Count];
            for (int i = 0; i < dist.Length; i++) dist[i] = float.MaxValue;
            var done = new bool[Nodes.Count];
            var q = new SortedSet<(float d, int n)>();
            dist[from] = 0; q.Add((0, from));
            while (q.Count > 0)
            {
                var (d, n) = q.Min; q.Remove(q.Min);
                if (done[n]) continue;
                done[n] = true;
                foreach (int ei in Nodes[n].Edges)
                {
                    var e = Edges[ei];
                    if (blocked != null && blocked(e)) continue;
                    int m = e.Other(n);
                    float nd = d + e.Nm;
                    if (nd < dist[m]) { dist[m] = nd; q.Add((nd, m)); }
                }
            }
            return dist;
        }
        public static float WrapLon(float lon)
        {
            while (lon > 180f) lon -= 360f;
            while (lon < -180f) lon += 360f;
            return lon;
        }

        static float Sq(float x) => x * x;

        /// <summary>Кратчайшие расстояния (в узлах) от узла до всех узлов. blocked(edge) → ребро закрыто.</summary>
        public int[] Bfs(int from, Func<MapEdge, bool> blocked)
        {
            var dist = new int[Nodes.Count];
            for (int i = 0; i < dist.Length; i++) dist[i] = int.MaxValue;
            var q = new Queue<int>();
            dist[from] = 0; q.Enqueue(from);
            while (q.Count > 0)
            {
                int n = q.Dequeue();
                foreach (int ei in Nodes[n].Edges)
                {
                    var e = Edges[ei];
                    if (blocked != null && blocked(e)) continue;
                    int m = e.Other(n);
                    if (dist[m] != int.MaxValue) continue;
                    dist[m] = dist[n] + 1;
                    q.Enqueue(m);
                }
            }
            return dist;
        }

        /// <summary>Кратчайший путь между узлами (BFS) или null, если пути нет.</summary>
        public Move ShortestPath(int from, int to, Func<MapEdge, bool> blocked)
        {
            if (from == to) return new Move { End = to, Path = new List<int> { from }, PathEdges = new List<int>() };
            var prevEdge = new int[Nodes.Count];
            for (int i = 0; i < prevEdge.Length; i++) prevEdge[i] = -2;
            prevEdge[from] = -1;
            var q = new Queue<int>();
            q.Enqueue(from);
            while (q.Count > 0)
            {
                int n = q.Dequeue();
                if (n == to) break;
                foreach (int ei in Nodes[n].Edges)
                {
                    var e = Edges[ei];
                    if (blocked != null && blocked(e)) continue;
                    int m = e.Other(n);
                    if (prevEdge[m] != -2) continue;
                    prevEdge[m] = ei;
                    q.Enqueue(m);
                }
            }
            if (prevEdge[to] == -2) return null;
            var path = new List<int>(); var edges = new List<int>();
            for (int n = to; n != from;)
            {
                path.Add(n);
                int ei = prevEdge[n];
                edges.Add(ei);
                n = Edges[ei].Other(n);
            }
            path.Add(from);
            path.Reverse(); edges.Reverse();
            return new Move { End = to, Path = path, PathEdges = edges };
        }

        public sealed class Move
        {
            public int End;
            public List<int> Path;   // включая стартовый узел
            public List<int> PathEdges;
        }

        /// <summary>
        /// Куда может прийти судно ровно за steps шагов (без разворота на месте и без петель — каждая точка пути одна).
        /// Заход в порт — обязательная остановка. Если ровно steps не выходит (тупик), берутся самые длинные пути.
        /// </summary>
        public List<Move> Destinations(int start, int steps, Func<MapEdge, bool> blocked, bool passPorts = false)
        {
            var best = new Dictionary<int, Move>();
            var path = new List<int> { start };
            var pathEdges = new List<int>();
            int longest = 0;
            var stuck = new List<Move>();

            void Dfs(int node, int prevEdge, int depth)
            {
                bool atPort = depth > 0 && Nodes[node].Port >= 0;
                bool terminal = depth == steps || (atPort && !passPorts);
                // Модуль «проход портов»: в порту можно остановиться (вариант хода) или идти дальше.
                if (terminal || atPort)
                {
                    if (!best.ContainsKey(node))
                        best[node] = new Move { End = node, Path = new List<int>(path), PathEdges = new List<int>(pathEdges) };
                    if (terminal) return;
                }
                bool moved = false;
                foreach (int ei in Nodes[node].Edges)
                {
                    if (ei == prevEdge) continue;
                    var e = Edges[ei];
                    if (blocked != null && blocked(e)) continue;
                    int m = e.Other(node);
                    // Без петель: за один ход судно не проходит одну точку дважды и не возвращается в порт выхода.
                    if (path.Contains(m)) continue;
                    moved = true;
                    path.Add(m); pathEdges.Add(ei);
                    Dfs(m, ei, depth + 1);
                    path.RemoveAt(path.Count - 1); pathEdges.RemoveAt(pathEdges.Count - 1);
                }
                if (!moved && depth > 0)
                {
                    if (depth > longest) { longest = depth; stuck.Clear(); }
                    if (depth == longest)
                        stuck.Add(new Move { End = node, Path = new List<int>(path), PathEdges = new List<int>(pathEdges) });
                }
            }

            Dfs(start, -1, 0);
            var result = new List<Move>(best.Values);
            if (result.Count == 0) result.AddRange(stuck);
            return result;
        }
    }
}
