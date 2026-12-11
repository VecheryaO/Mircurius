using System;
using System.Collections.Generic;
using System.Linq;
using Mircurius.Core;

namespace Mircurius.CoreCheck
{
    /// <summary>Геометрия карты: линии маршрутов не должны пересекать сушу.</summary>
    public static class MapTests
    {
        /// <summary>Отрезки рёбер графа, которые пересекают контур суши (кроме участков у портов — порты стоят на берегу).</summary>
        public static List<string> LandCrossings()
        {
            var map = new MapGraph();
            var bad = new List<string>();
            foreach (var e in map.Edges)
            {
                var a = map.Nodes[e.A]; var b = map.Nodes[e.B];
                if (Math.Abs(a.Lon - b.Lon) > 180) continue;            // шов карты на ±180°
                if (e.Tag == "suez" || e.Tag == "panama") continue;     // каналы идут по суше по определению
                bool nearPort = a.Port >= 0 || b.Port >= 0;
                foreach (var poly in WorldData.Land)
                {
                    if (Crosses(poly, a.Lon, a.Lat, b.Lon, b.Lat, nearPort))
                    {
                        bad.Add($"{Name(a)} — {Name(b)}");
                        break;
                    }
                }
            }
            return bad.Distinct().ToList();
        }

        static string Name(MapNode n) => n.Key ?? (n.NameKey + "~" + n.Id);

        static bool Crosses(double[] poly, double ax, double ay, double bx, double by, bool nearPort)
        {
            int n = poly.Length / 2;
            // Середина отрезка внутри суши — точно плохо.
            if (!nearPort && Inside(poly, (ax + bx) / 2, (ay + by) / 2)) return true;
            if (nearPort)
            {
                // У порта прощаем касание берега: проверяем только среднюю часть отрезка.
                double t0 = 0.3, t1 = 0.7;
                double cx = ax + (bx - ax) * t0, cy = ay + (by - ay) * t0, dx = ax + (bx - ax) * t1, dy = ay + (by - ay) * t1;
                ax = cx; ay = cy; bx = dx; by = dy;
                if (Inside(poly, (ax + bx) / 2, (ay + by) / 2)) return true;
            }
            for (int i = 0; i < n; i++)
            {
                double px = poly[2 * i], py = poly[2 * i + 1];
                double qx = poly[2 * ((i + 1) % n)], qy = poly[2 * ((i + 1) % n) + 1];
                if (SegInt(ax, ay, bx, by, px, py, qx, qy)) return true;
            }
            return false;
        }

        static bool Inside(double[] poly, double x, double y)
        {
            int n = poly.Length / 2; bool c = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double xi = poly[2 * i], yi = poly[2 * i + 1], xj = poly[2 * j], yj = poly[2 * j + 1];
                if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi) c = !c;
            }
            return c;
        }

        static bool SegInt(double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy)
        {
            double d1 = Cross(cx, cy, dx, dy, ax, ay), d2 = Cross(cx, cy, dx, dy, bx, by);
            double d3 = Cross(ax, ay, bx, by, cx, cy), d4 = Cross(ax, ay, bx, by, dx, dy);
            return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
        }

        static double Cross(double ax, double ay, double bx, double by, double px, double py) => (bx - ax) * (py - ay) - (by - ay) * (px - ax);

        [Test]
        public static void Routes_DoNotCrossLand()
        {
            // Проверка чувствительна: прямая Лагос → Дурбан идёт через Африку.
            Check.True(WorldData.Land.Any(p => Crosses(p, 3.4, 6.43, 31.03, -29.87, false)), "проверка не видит сушу");
            var bad = LandCrossings();
            Check.True(bad.Count <= KnownCrossings, $"линий через сушу: {bad.Count} (допускается {KnownCrossings}):\n" + string.Join("\n", bad));
        }

        public const int KnownCrossings = 0;

        /// <summary>
        /// Короткие петли графа: кольца не длиннее maxSteps шагов. По такому кольцу судно за один бросок
        /// обходит круг (например, выходит из порта и возвращается в него же), а на карте видны две почти
        /// параллельные линии. Возвращает кольца ориентирами (порты и точки WorldData) с длиной в шагах.
        /// </summary>
        public static List<string> ShortLoops(int maxSteps)
        {
            var map = new MapGraph();
            var found = new Dictionary<string, string>();
            foreach (var e in map.Edges)
            {
                // Кратчайший обход без этого ребра: вместе с ним — кольцо.
                var path = map.ShortestPath(e.A, e.B, x => x.Id == e.Id);
                if (path == null || path.PathEdges.Count + 1 > maxSteps) continue;
                var edges = path.PathEdges.Append(e.Id).OrderBy(x => x).ToList();
                string sig = string.Join(",", edges);
                if (found.ContainsKey(sig)) continue;
                var keys = path.Path.Select(n => map.Nodes[n].Key).Where(k => k != null).Distinct();
                found[sig] = $"{edges.Count} шагов: {string.Join(" → ", keys)}";
            }
            return found.Values.Distinct().OrderBy(s => s).ToList();
        }

        /// <summary>Самая короткая допустимая петля: дальше, чем судно уходит за один бросок (6 + скоростной двигатель).</summary>
        public const int MinLoopSteps = 8;

        [Test]
        public static void Moves_NeverRepeatANode()
        {
            var map = new MapGraph();
            for (int start = 0; start < map.Nodes.Count; start += 3)
                foreach (int steps in new[] { 3, 6, 9, 12 })
                    foreach (var m in map.Destinations(start, steps, null))
                    {
                        Check.Equal(m.Path.Count, m.Path.Distinct().Count(), $"петля в ходе из {Name(map.Nodes[start])} на {steps}");
                        Check.True(m.End != start, "ход не возвращается в точку выхода");
                    }
        }

        [Test]
        public static void OldSaves_ShipsMoveToNearestNodeOfNewMap()
        {
            var map = new MapGraph();
            var old = MapLegacy.V5;
            Check.True(map.FixedNodes >= old.FixedNodes, "новые порты и ориентиры только добавляются");
            for (int i = 0; i < old.FixedNodes; i++) Check.Equal(old.Nodes[i].Key, map.Nodes[MapLegacy.RemapV5(map, i)].Key, "порт/ориентир переносится в себя же");
            for (int i = old.FixedNodes; i < old.Nodes.Count; i++)
            {
                int n = MapLegacy.RemapV5(map, i);
                Check.True(n >= 0 && n < map.Nodes.Count && map.Nodes[n].Port < 0, "узел " + i + " переносится в море");
                var a = old.Nodes[i]; var b = map.Nodes[n];
                float d = MathF.Sqrt(MapGraph.WrapLon(a.Lon - b.Lon) * MapGraph.WrapLon(a.Lon - b.Lon) + (a.Lat - b.Lat) * (a.Lat - b.Lat));
                Check.True(d <= MapGraph.StepDegrees * 1.5f, $"узел {i} переносится недалеко ({d:0.0}°)");
            }
            Check.Equal(-1, MapLegacy.RemapV5(map, old.Nodes.Count + 5), "чужой номер не переносится");
        }

        [Test]
        public static void Legacy_V7NodesMoveToNearbySea() => LegacyMovesNearby(MapLegacy.V7, MapLegacy.RemapV7);

        [Test]
        public static void Legacy_V8NodesMoveToNearbySea() => LegacyMovesNearby(MapLegacy.V8, MapLegacy.RemapV8);

        static void LegacyMovesNearby(MapGraph old, Func<MapGraph, int, int> remap)
        {
            var map = new MapGraph();
            Check.True(map.FixedNodes >= old.FixedNodes, "новые порты и ориентиры только добавляются");
            for (int i = 0; i < old.FixedNodes; i++) Check.Equal(old.Nodes[i].Key, map.Nodes[remap(map, i)].Key, "порт/ориентир переносится в себя же");
            for (int i = old.FixedNodes; i < old.Nodes.Count; i++)
            {
                int n = remap(map, i);
                Check.True(n >= 0 && n < map.Nodes.Count && map.Nodes[n].Port < 0, "узел " + i + " переносится в море");
                var a = old.Nodes[i]; var b = map.Nodes[n];
                float d = MathF.Sqrt(MapGraph.WrapLon(a.Lon - b.Lon) * MapGraph.WrapLon(a.Lon - b.Lon) + (a.Lat - b.Lat) * (a.Lat - b.Lat));
                Check.True(d <= MapGraph.StepDegrees * 1.5f, $"узел {i} переносится недалеко ({d:0.0}°)");
            }
        }

        /// <summary>
        /// Как карта выглядит: из одной точки две линии не уходят почти вплотную (на экране это петля),
        /// линии не пересекаются и нет маленьких колец — даже если шагов в них много.
        /// </summary>
        [Test]
        public static void Map_LooksWithoutLoops()
        {
            var sharp = MapAudit.SharpTurns(30f);
            Check.True(sharp.Count == 0, "узкие развилки:\n" + string.Join("\n", sharp));
            var cross = MapAudit.Crossings();
            Check.True(cross.Count == 0, "пересечения линий:\n" + string.Join("\n", cross));
            var near = MapAudit.PortNearMisses(1.2f);
            Check.True(near.Count == 0, "порт вплотную к чужой линии (ветка в порт и линия рядом читаются как петля):\n" + string.Join("\n", near));
            var rings = MapAudit.SmallRings(60f);
            Check.True(rings.Count == 0, "маленькие кольца:\n" + string.Join("\n", rings.Select(r => r.text)));
        }

        [Test]
        public static void Map_HasNoShortLoops()
        {
            var loops = ShortLoops(MinLoopSteps - 1);
            Check.True(loops.Count == 0, $"коротких петель: {loops.Count}:\n" + string.Join("\n", loops));
        }
    }
}
