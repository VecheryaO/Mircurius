using System;
using System.Collections.Generic;
using System.Linq;
using Mircurius.Core;

namespace Mircurius.CoreCheck
{
    /// <summary>
    /// Как карта выглядит на экране (прямые отрезки по долготе и широте): маленькие по площади кольца,
    /// пересечения линий и острые «шпильки» — то, что игрок видит как петлю, даже если шагов в кольце много.
    /// </summary>
    public static class MapAudit
    {
        static float Dx(MapNode a, MapNode b) => MapGraph.WrapLon(b.Lon - a.Lon);

        /// <summary>Длина отрезка в градусах на плоской карте (так, как его видит игрок).</summary>
        static float Len(MapNode a, MapNode b)
        {
            float dx = Dx(a, b), dy = b.Lat - a.Lat;
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        static string Name(MapGraph map, int n)
        {
            var node = map.Nodes[n];
            return node.Key ?? ("~" + node.NameKey?.Split('.').Last());
        }

        /// <summary>Кольца, у которых периметр на карте меньше maxPerimeter градусов (по кратчайшему обходу каждой линии).</summary>
        public static List<(float perimeter, float area, string text)> SmallRings(float maxPerimeter)
        {
            var map = new MapGraph();
            var found = new Dictionary<string, (float, float, string)>();
            foreach (var e in map.Edges)
            {
                var path = Dijkstra(map, e.A, e.B, e.Id);
                if (path == null) continue;
                float per = Len(map.Nodes[e.A], map.Nodes[e.B]);
                for (int i = 0; i + 1 < path.Count; i++) per += Len(map.Nodes[path[i]], map.Nodes[path[i + 1]]);
                if (per > maxPerimeter) continue;
                var sig = string.Join(",", path.OrderBy(x => x));
                if (found.ContainsKey(sig)) continue;
                // Площадь (шнурок) в развёрнутых координатах от первой точки.
                float x = 0, y = map.Nodes[path[0]].Lat, area = 0;
                var pts = new List<(float, float)> { (x, y) };
                for (int i = 1; i < path.Count; i++)
                {
                    x += Dx(map.Nodes[path[i - 1]], map.Nodes[path[i]]);
                    y = map.Nodes[path[i]].Lat;
                    pts.Add((x, y));
                }
                for (int i = 0; i < pts.Count; i++)
                {
                    var (x1, y1) = pts[i]; var (x2, y2) = pts[(i + 1) % pts.Count];
                    area += x1 * y2 - x2 * y1;
                }
                area = MathF.Abs(area) / 2f;
                var keys = path.Select(n => map.Nodes[n].Key).Where(k => k != null).Distinct();
                found[sig] = (per, area, $"периметр {per:0}°, площадь {area:0} кв.°, шагов {path.Count}: {string.Join(" → ", keys)}");
            }
            return found.Values.OrderBy(v => v.Item1).ToList();
        }

        static List<int> Dijkstra(MapGraph map, int from, int to, int skipEdge)
        {
            var dist = new Dictionary<int, float> { [from] = 0 };
            var prev = new Dictionary<int, int>();
            var open = new SortedSet<(float, int)> { (0, from) };
            while (open.Count > 0)
            {
                var (d, n) = open.Min;
                open.Remove(open.Min);
                if (n == to) break;
                foreach (int ei in map.Nodes[n].Edges)
                {
                    if (ei == skipEdge) continue;
                    var e = map.Edges[ei];
                    int m = e.Other(n);
                    float nd = d + Len(map.Nodes[n], map.Nodes[m]);
                    if (dist.TryGetValue(m, out float old) && old <= nd) continue;
                    if (dist.ContainsKey(m)) open.Remove((old, m));
                    dist[m] = nd; prev[m] = n;
                    open.Add((nd, m));
                }
            }
            if (!dist.ContainsKey(to)) return null;
            var path = new List<int> { to };
            while (path[^1] != from) path.Add(prev[path[^1]]);
            path.Reverse();
            return path;
        }

        /// <summary>Пары линий, которые пересекаются на карте не в общей точке.</summary>
        public static List<string> Crossings()
        {
            var map = new MapGraph();
            var list = new List<string>();
            var E = map.Edges;
            for (int i = 0; i < E.Count; i++)
                for (int j = i + 1; j < E.Count; j++)
                {
                    var a = E[i]; var b = E[j];
                    if (a.A == b.A || a.A == b.B || a.B == b.A || a.B == b.B) continue;
                    var p1 = map.Nodes[a.A]; var p2 = map.Nodes[a.B]; var q1 = map.Nodes[b.A]; var q2 = map.Nodes[b.B];
                    // Всё в координатах относительно p1, чтобы не мешал 180-й меридиан.
                    (float, float) P(MapNode n) => (Dx(p1, n), n.Lat - p1.Lat);
                    if (MathF.Abs(Dx(p1, q1)) > 60f || MathF.Abs(Dx(p1, p2)) > 60f || MathF.Abs(Dx(q1, q2)) > 60f) continue;
                    if (Intersect((0, 0), P(p2), P(q1), P(q2)))
                        list.Add($"{Name(map, a.A)}–{Name(map, a.B)} × {Name(map, b.A)}–{Name(map, b.B)}");
                }
            return list;
        }

        static bool Intersect((float x, float y) a, (float x, float y) b, (float x, float y) c, (float x, float y) d)
        {
            float Cross((float x, float y) o, (float x, float y) p, (float x, float y) q) => (p.x - o.x) * (q.y - o.y) - (p.y - o.y) * (q.x - o.x);
            float d1 = Cross(c, d, a), d2 = Cross(c, d, b), d3 = Cross(a, b, c), d4 = Cross(a, b, d);
            return d1 * d2 < 0 && d3 * d4 < 0;
        }

        /// <summary>Острые углы между двумя линиями из одной точки (меньше minDeg) — на карте выглядят как разворот.</summary>
        public static List<string> SharpTurns(float minDeg)
        {
            var map = new MapGraph();
            var list = new List<string>();
            foreach (var n in map.Nodes)
            {
                var nb = n.Edges.Select(ei => map.Edges[ei].Other(n.Id)).Distinct().ToList();
                for (int i = 0; i < nb.Count; i++)
                    for (int j = i + 1; j < nb.Count; j++)
                    {
                        var a = map.Nodes[nb[i]]; var b = map.Nodes[nb[j]];
                        float ax = Dx(n, a), ay = a.Lat - n.Lat, bx = Dx(n, b), by = b.Lat - n.Lat;
                        float cos = (ax * bx + ay * by) / MathF.Sqrt((ax * ax + ay * ay) * (bx * bx + by * by));
                        float deg = MathF.Acos(Math.Clamp(cos, -1f, 1f)) * 180f / MathF.PI;
                        if (deg < minDeg)
                            list.Add($"{deg:0}° в {Name(map, n.Id)}{(n.Port >= 0 ? " (порт)" : "")}: к {Name(map, nb[i])} и {Name(map, nb[j])}");
                    }
            }
            return list;
        }

        /// <summary>Узлы и линии в текстовый файл — чтобы нарисовать карту вне Unity.</summary>
        public static void Dump(string path)
        {
            var map = new MapGraph();
            var sb = new System.Text.StringBuilder();
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var n in map.Nodes) sb.AppendLine(string.Format(inv, "N\t{0}\t{1}\t{2}\t{3}\t{4}", n.Id, n.Lon, n.Lat, n.Kind, n.Key ?? ""));
            foreach (var e in map.Edges) sb.AppendLine(string.Format(inv, "E\t{0}\t{1}\t{2}", e.A, e.B, e.Tag ?? ""));
            System.IO.File.WriteAllText(path, sb.ToString());
        }

        public static void Print(float maxPerimeter, float minDeg)
        {
            Console.WriteLine($"== Кольца с периметром до {maxPerimeter}° ==");
            foreach (var r in SmallRings(maxPerimeter)) Console.WriteLine(r.text);
            Console.WriteLine("== Пересечения линий ==");
            foreach (var c in Crossings()) Console.WriteLine(c);
            Console.WriteLine($"== Углы меньше {minDeg}° ==");
            foreach (var s in SharpTurns(minDeg)) Console.WriteLine(s);
        }
    }
}
