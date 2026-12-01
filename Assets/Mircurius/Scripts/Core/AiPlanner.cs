using System;
using System.Collections.Generic;
using System.Linq;

namespace Mircurius.Core
{
    /// <summary>Простой «жадный» диспетчер для компаний под управлением ИИ.</summary>
    public static class AiPlanner
    {
        /// <summary>Действия в порту: покупка судна, выбор контрактов. Вызывается до броска.</summary>
        public static void PortActions(Game g, Ship ship)
        {
            int port = g.Map.Nodes[ship.Node].Port;
            if (port < 0 || g.PortClosed(port)) return;
            var comp = g.Companies[ship.Owner];

            bool easy = g.Settings.AiLevel == 0;
            if (!easy && comp.Money > Rules.ShipPrice + 800_000 && g.CanBuyShip(comp, out _) && g.Round < g.Settings.Rounds - 6)
                g.BuyShip(comp, BestClassFor(g, port));

            for (int guard = 0; guard < 3 && ship.FreeHolds > 0; guard++)
            {
                Contract best = null; float bestScore = 0;
                foreach (var c in g.Market[port])
                {
                    int cost = g.TakeCost(ship, c, out _);
                    if (cost < 0) continue;
                    float s = Score(g, ship, c) - cost;
                    if (easy) s *= 0.5f + (float)g.Rng.NextDouble();   // лёгкий ИИ выбирает «на глаз»
                    if (s > bestScore) { bestScore = s; best = c; }
                }
                if (best == null) break;
                // Порог: не брать совсем копеечное, если уже что-то везём.
                if (ship.HasCargo && bestScore < 60_000) break;
                g.TakeContract(ship, best);
            }

            // Если пусто и брокер доступен — попробовать найти заказы получше.
            if (!ship.HasCargo && g.CanReroll(ship) && comp.Money > 300_000 &&
                !g.Market[port].Any(c => g.TakeCost(ship, c, out _) >= 0))
            {
                g.BrokerReroll(ship);
                foreach (var c in g.Market[port].ToList())
                    if (ship.FreeHolds > 0 && g.TakeCost(ship, c, out _) == 0) g.TakeContract(ship, c);
            }
        }

        static ShipClass BestClassFor(Game g, int port)
        {
            var counts = new Dictionary<CargoType, int>();
            foreach (var list in g.Market) foreach (var c in list) counts[c.Cargo] = counts.TryGetValue(c.Cargo, out var n) ? n + 1 : 1;
            var top = counts.OrderByDescending(kv => kv.Value).First().Key;
            return top switch
            {
                CargoType.Oil => ShipClass.Tanker,
                CargoType.Bulk => ShipClass.Bulker,
                CargoType.RoRo => ShipClass.RoRo,
                _ => ShipClass.Container
            };
        }

        /// <summary>Ценность контракта с учётом пути и попутности с уже взятым грузом.</summary>
        static float Score(Game g, Ship ship, Contract c)
        {
            var est = g.EstimateDelivery(ship.Node, c);
            if (est.TooLate) return 0;                       // не успеть до конца партии — груз ничего не стоит
            float profit = est.Net;
            if (est.LikelyLate) profit *= 0.75f;
            float perTurn = profit / (est.Turns + 1f);
            var other = ship.Holds.FirstOrDefault(h => h != null);
            if (other != null)
            {
                int between = g.PortDistance(other.To, g.Map.PortNode[c.To]);
                if (between == int.MaxValue) return 0;
                perTurn *= Math.Max(0.2f, 1f - between / 30f);
            }
            return perTurn * 4f;
        }

        /// <summary>Выбрать ход из доступных вариантов.</summary>
        public static MapGraph.Move ChooseMove(Game g, Ship ship, List<MapGraph.Move> moves)
        {
            if (moves.Count == 0) return null;
            int target = TargetPort(g, ship);
            MapGraph.Move best = null; float bestScore = float.MaxValue;
            foreach (var m in moves)
            {
                int d = Dist(g, target, m.End);
                if (d == int.MaxValue) d = 999;
                float s = d;
                var n = g.Map.Nodes[m.End];
                if (n.Port == target && !g.PortClosed(target)) s -= 100;   // приход в цель — лучший вариант
                else if (n.Port >= 0 && ship.Holds.Any(h => h != null && h.To == n.Port)) s -= 50;
                if (n.Kind == NodeKind.Event) s += 0.2f;             // чуть избегаем событий
                if (m.PathEdges.Any(e => g.Map.Edges[e].Tag == "panama" || g.Map.Edges[e].Tag == "suez")) s += 0.3f;
                s += (float)g.Rng.NextDouble() * (g.Settings.AiLevel == 0 ? 2.5f : 0.1f);
                if (s < bestScore) { bestScore = s; best = m; }
            }
            return best;
        }

        /// <summary>Расстояние с учётом закрытых линий; если судно отрезано (зима на СМП) — по всем линиям.</summary>
        static int Dist(Game g, int port, int node)
        {
            int d = g.PortDistance(port, node);
            if (d != int.MaxValue) return d;
            var p = g.Map.ShortestPath(node, g.Map.PortNode[port], null);
            return p == null ? int.MaxValue : p.Path.Count - 1;
        }

        static int TargetPort(Game g, Ship ship)
        {
            // Ближайший порт назначения из трюмов.
            int best = -1, bestD = int.MaxValue;
            foreach (var h in ship.Holds)
            {
                if (h == null) continue;
                int d = Dist(g, h.To, ship.Node);
                if (d < bestD) { bestD = d; best = h.To; }
            }
            if (best >= 0) return best;

            // Пустое судно: ближайший порт с хорошим рынком.
            float bestScore = float.MinValue;
            for (int p = 0; p < WorldData.Ports.Length; p++)
            {
                if (g.Map.PortNode[p] == ship.Node || g.PortClosed(p)) continue;
                int d = Dist(g, p, ship.Node);
                if (d == int.MaxValue) continue;
                float market = g.Market[p].Where(c => !g.Settings.Specialization || CargoInfo.CanCarry(ship.Class, c.Cargo))
                    .Select(c => (float)c.Pay).DefaultIfEmpty(0).Max();
                float s = market / (d + 3f);
                if (s > bestScore) { bestScore = s; best = p; }
            }
            return Math.Max(0, best);
        }
    }
}
