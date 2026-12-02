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
    }
}
