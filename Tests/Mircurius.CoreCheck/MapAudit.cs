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

        /// <summary>
        /// Порты, к которым вплотную подходит чужая линия или чужая точка: ветка в порт и линия мимо него
        /// на экране почти смыкаются и читаются как петля (так было у Кейптауна и Джакарты).
        /// </summary>
        public static List<string> PortNearMisses(float minDist)
        {
            var map = new MapGraph();
            var list = new List<string>();
            foreach (var p in map.Nodes)
            {
                if (p.Port < 0) continue;
                var near = new HashSet<int>(p.Edges.Select(ei => map.Edges[ei].Other(p.Id))) { p.Id };
                float best = float.MaxValue; string what = null;
                foreach (var e in map.Edges)
                {
                    if (e.A == p.Id || e.B == p.Id) continue;
                    var a = map.Nodes[e.A]; var b = map.Nodes[e.B];
                    float ax = Dx(p, a), ay = a.Lat - p.Lat, bx = Dx(p, b), by = b.Lat - p.Lat;
                    if (MathF.Abs(ax) > 30 || MathF.Abs(bx) > 30) continue;
                    float dx = bx - ax, dy = by - ay, len2 = dx * dx + dy * dy;
                    float t = len2 > 0 ? Math.Clamp(-(ax * dx + ay * dy) / len2, 0f, 1f) : 0f;
                    float px = ax + dx * t, py = ay + dy * t;
                    float d = MathF.Sqrt(px * px + py * py);
                    // Соседняя точка самого порта — не помеха, если линия идёт от неё прочь (t у её конца).
                    bool fromNeighbour = (near.Contains(e.A) && t < 0.02f) || (near.Contains(e.B) && t > 0.98f);
                    if (fromNeighbour) continue;
                    // Линии от соседей порта — углы того же пути (у тупика их проверяет угол ниже).
                    if (near.Contains(e.A) || near.Contains(e.B)) continue;
                    if (d < best) { best = d; what = $"{Name(map, e.A)}–{Name(map, e.B)}"; }
                }
                if (best < minDist) list.Add($"{p.Key}: {best:0.00}° до линии {what}");
                // Тупиковая ветка в порт под острым углом к линии от той же точки: ветка и линия смыкаются в петлю.
                if (p.Edges.Count == 1)
                {
                    int j = map.Edges[p.Edges[0]].Other(p.Id);
                    var jn = map.Nodes[j];
                    float sx = Dx(jn, p), sy = p.Lat - jn.Lat;
                    foreach (int ei in jn.Edges)
                    {
                        int o = map.Edges[ei].Other(j);
                        if (o == p.Id) continue;
                        var on = map.Nodes[o];
                        float ox = Dx(jn, on), oy = on.Lat - jn.Lat;
                        float cos = (sx * ox + sy * oy) / MathF.Sqrt((sx * sx + sy * sy) * (ox * ox + oy * oy));
                        float deg = MathF.Acos(Math.Clamp(cos, -1f, 1f)) * 180f / MathF.PI;
                        if (deg < 45f) list.Add($"{p.Key}: ветка из {Name(map, j)} под {deg:0}° к линии на {Name(map, o)}");
                    }
                }
            }
            return list;
        }

        /// <summary>
        /// Суша закрашивается тем же отсечением ушей, что и MeshBuilder.Polygon: контуры, у которых
        /// закрашено меньше 99% площади (часть суши пропадает с карты).
        /// </summary>
        public static List<string> LandFillGaps()
        {
            var list = new List<string>();
            for (int pi = 0; pi < WorldData.Land.Length; pi++)
            {
                var poly = WorldData.Land[pi];
                var pts = new List<(double x, double y)>();
                for (int i = 0; i + 1 < poly.Length; i += 2) pts.Add((poly[i], poly[i + 1]));
                int n = pts.Count;
                double Cr((double x, double y) a, (double x, double y) b) => a.x * b.y - a.y * b.x;
                double area = 0; for (int i = 0; i < n; i++) area += Cr(pts[i], pts[(i + 1) % n]);
                bool ccw = area > 0; area = Math.Abs(area) / 2;
                var idx = new List<int>(); for (int i = 0; i < n; i++) idx.Add(ccw ? i : n - 1 - i);
                double filled = 0; int guard = 0;
                bool InTri((double x, double y) p, (double x, double y) a, (double x, double y) b, (double x, double y) c)
                {
                    double d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
                    double d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
                    double d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
                    bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
                    return !(neg && pos);
                }
                double Tri((double x, double y) a, (double x, double y) b, (double x, double y) c) => Math.Abs((b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y)) / 2;
                while (idx.Count > 3 && guard++ < n * n)
                {
                    bool clipped = false;
                    for (int i = 0; i < idx.Count; i++)
                    {
                        int ia = idx[(i + idx.Count - 1) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                        var a = pts[ia]; var b = pts[ib]; var c = pts[ic];
                        if (Cr((b.x - a.x, b.y - a.y), (c.x - b.x, c.y - b.y)) <= 0) continue;
                        bool inside = false;
                        for (int j = 0; j < idx.Count && !inside; j++) { int k = idx[j]; if (k == ia || k == ib || k == ic) continue; inside = InTri(pts[k], a, b, c); }
                        if (inside) continue;
                        filled += Tri(a, b, c); idx.RemoveAt(i); clipped = true; break;
                    }
                    if (!clipped) break;
                }
                if (idx.Count == 3) filled += Tri(pts[idx[0]], pts[idx[1]], pts[idx[2]]);
                if (filled < area * 0.99) list.Add($"суша #{pi} ({n} точек, около {pts[0].x:0},{pts[0].y:0}): закрашено {filled / area:P0}");
            }
            return list;
        }

        /// <summary>Сравнение старой карты (1.3.7) и новой: мили на узел, узлы по уровням, отношение дальностей.</summary>
        public static void Calibrate()
        {
            var old = MapLegacy.V9;
            Console.WriteLine($"старая карта: узлов {old.Nodes.Count}, рёбер {old.Edges.Count}, средняя длина ребра {old.StepNm:0} миль");
            for (int sc = 0; sc < MapGraph.StepNmByScale.Length; sc++)
            {
                var map = new MapGraph(sc);
                double sumOld = 0, sumMiles = 0, sumNew = 0; int pairs = 0;
                for (int a = 0; a < MapLegacy.PortsV9; a++)
                {
                    var dOld = old.Bfs(old.PortNode[a], e => e.Tag == "nsr");
                    var dNew = map.Bfs(map.PortNode[a], e => e.Tag == "nsr");
                    var mi = map.MilesFrom(map.PortNode[a], e => e.Tag == "nsr");
                    for (int b = 0; b < MapLegacy.PortsV9; b++)
                    {
                        if (a == b) continue;
                        sumOld += dOld[old.PortNode[b]]; sumNew += dNew[map.PortNode[b]]; sumMiles += mi[map.PortNode[b]]; pairs++;
                    }
                }
                int ocean = 0, events = 0; foreach (var n in map.Nodes) { if (n.Ocean) ocean++; if (n.Kind == NodeKind.Event) events++; }
                Console.WriteLine($"уровень {sc} (шаг {map.StepNm:0}): узлов {map.Nodes.Count} (узлов-ориентиров {map.FixedNodes}), океан {ocean}, событий {events}; " +
                    $"среднее между портами: старых узлов {sumOld / pairs:0.0}, новых {sumNew / pairs:0.0}, миль {sumMiles / pairs:0}; миль на старый узел {sumMiles / sumOld:0}");
            }
        }

        sealed class PaceObserver : AiDriver.IObserver
        {
            public long Steps, Moves, Skips, Events, Hazards, Deliveries, Empty; public double Miles, CargoMiles;
            public void PortActions(Game g, Company c, long d, int b, long u) { }
            public void Move(Game g, Ship s, MapGraph.Move m, StepReport r, long d)
            {
                Moves++; Steps += m.Path.Count - 1; if (s.Holds.All(h => h == null)) Empty++; Miles += g.Map.Miles(m);
                if (r.EventTitle != null) { Events++; if (r.EventTitle.Key != null && r.EventTitle.Key.StartsWith("hz.")) Hazards++; }
            }
            public void Delivered(Game g, Ship s, Contract c, long p, bool l) { Deliveries++; CargoMiles += c.Miles; }
            public void Choice(Game g, Ship s, string id, int o, StepReport r, long d) { }
            public void Skipped(Game g, Ship s) => Skips++;
        }

        /// <summary>Темп партии по уровням карты: средний ход в узлах и милях, события, пропуски, доставки.</summary>
        public static void Pace(int games)
        {
            for (int sc = 0; sc < MapGraph.StepNmByScale.Length; sc++)
            {
                var o = new PaceObserver();
                for (int seed = 1; seed <= games; seed++)
                    AiDriver.PlayToEnd(new Game(AiDriver.Settings(4, seed, s => s.MapScale = sc)), o);
                double perGame = games * 4.0;
                Console.WriteLine($"уровень {sc}: узлов за ход {(double)o.Steps / o.Moves:0.00}, миль за ход {o.Miles / o.Moves:0}, " +
                    $"событий на компанию {o.Events / perGame:0.0} (опасностей {o.Hazards / perGame:0.0}), пропусков {o.Skips / perGame:0.0}, доставок {o.Deliveries / perGame:0.0}, миль груза {o.CargoMiles / Math.Max(1, o.Deliveries):0}, ходов {o.Moves / perGame:0.0}, порожних {100.0 * o.Empty / o.Moves:0}%");
            }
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
            Console.WriteLine("== Суша закрашена не полностью ==");
            foreach (var s in LandFillGaps()) Console.WriteLine(s);
            Console.WriteLine("== Порты впритык к чужой линии (меньше 2.5°) ==");
            foreach (var s in PortNearMisses(2.5f)) Console.WriteLine(s);
            Console.WriteLine($"== Углы меньше {minDeg}° ==");
            foreach (var s in SharpTurns(minDeg)) Console.WriteLine(s);
        }
    }
}
