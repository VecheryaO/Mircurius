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
        public readonly List<int> Edges = new List<int>();
    }

    public sealed class MapEdge
    {
        public int Id, A, B;
        public string Tag;              // null | "suez" | "panama" | "nsr"
        public int Other(int n) => n == A ? B : A;
    }

    /// <summary>Граф морских линий: порты и ориентиры + промежуточные «кружки».</summary>
    public sealed class MapGraph
    {
        public const float StepDegrees = 7.5f;

        public readonly List<MapNode> Nodes = new List<MapNode>();
        public readonly List<MapEdge> Edges = new List<MapEdge>();
        public readonly int[] PortNode;                         // порт → узел
        public readonly Dictionary<string, int> ByKey = new Dictionary<string, int>();
        /// <summary>Порты и ориентиры идут первыми, их номера не зависят от линий; дальше — промежуточные узлы.</summary>
        public readonly int FixedNodes;

        /// <summary>Ближайший к точке узел (кроме портов) — куда переносится судно со старой карты.</summary>
        public int NearestSeaNode(float lon, float lat)
        {
            int best = -1;
            float bestD = float.MaxValue;
            foreach (var n in Nodes)
            {
                if (n.Port >= 0) continue;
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

        public MapGraph() : this(WorldData.Waypoints, WorldData.Routes) { }

        /// <summary>
        /// Граф по заданным ориентирам и линиям (прежние версии карты — для чтения старых сохранений).
        /// portCount — сколько первых портов было на той карте (-1 — все).
        /// </summary>
        public MapGraph(WaypointDef[] waypoints, RouteDef[] routes, int portCount = -1)
        {
            int ports = portCount < 0 ? WorldData.Ports.Length : portCount;
            PortNode = new int[ports];
            for (int i = 0; i < ports; i++)
            {
                var p = WorldData.Ports[i];
                PortNode[i] = AddNode(p.Lon, p.Lat, NodeKind.Port, "port." + p.Id, p.Id, i);
            }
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
                    Subdivide(a, b, r.Tag, ref generated);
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

        void Subdivide(int a, int b, string tag, ref int generated)
        {
            var na = Nodes[a]; var nb = Nodes[b];
            float dLon = WrapLon(nb.Lon - na.Lon);
            float dLat = nb.Lat - na.Lat;
            float midLat = (na.Lat + nb.Lat) * 0.5f;
            float dist = MathF.Sqrt(Sq(dLon * MathF.Cos(midLat * MathF.PI / 180f)) + Sq(dLat));
            int segs = tag == "suez" || tag == "panama" ? 1 : Math.Max(1, (int)MathF.Round(dist / StepDegrees));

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
                Link(prev, id, tag);
                prev = id;
            }
            Link(prev, b, tag);
        }

        void Link(int a, int b, string tag)
        {
            var e = new MapEdge { Id = Edges.Count, A = a, B = b, Tag = tag };
            Edges.Add(e);
            Nodes[a].Edges.Add(e.Id);
            Nodes[b].Edges.Add(e.Id);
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
