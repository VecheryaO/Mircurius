using System;
using System.Collections.Generic;
using System.Linq;

namespace Mircurius.Core
{
    /// <summary>
    /// Диспетчер компаний под управлением ИИ. Уровни:
    /// 0 «Лёгкий» — выбирает грузы на глаз, не покупает суда и ходит неточно;
    /// 1 «Обычный» — жадная оценка каждого контракта, до двух судов;
    /// 2 «Сильный» — подбирает грузы на все трюмы сразу с лучшим порядком захода, считает окупаемость
    ///   судов, модернизации и кредита, страхуется, когда в трюмах дорогой груз.
    /// </summary>
    public static class AiPlanner
    {
        /// <summary>Оценки для решений «сильного» ИИ (подобраны по симуляции, Tests/balance-report.md).</summary>
        const long ShipEarnPerRound = 80_000, HoldEarnPerRound = 16_000, FastEarnPerRound = 32_000, EcoEarnPerRound = 8_500;
        const long CashReserve = 300_000, ShipReserve = 600_000;

        static int Level(Game g, Ship ship) => g.Companies[ship.Owner].AiLevel;

        /// <summary>Действия в порту: финансы, флот, выбор контрактов. Вызывается до броска и после прихода.</summary>
        public static void PortActions(Game g, Ship ship)
        {
            var comp = g.Companies[ship.Owner];
            int level = Level(g, ship);
            if (level >= 2) Finance(g, comp);

            int port = g.Map.Nodes[ship.Node].Port;
            if (port < 0 || g.PortClosed(port)) return;

            if (level == 1)
            {
                if (comp.Money > Rules.ShipPrice + 800_000 && comp.Ships.Count < 2 && g.CanBuyShip(comp, out _) && g.Round < g.Settings.Rounds - 6)
                    g.BuyShip(comp, BestClassFor(g));
            }
            else if (level >= 2)
            {
                StrongFleet(g, comp, ship);
            }

            if (level >= 2) StrongContracts(g, ship);
            else GreedyContracts(g, ship, level == 0);

            // Если пусто и брокер доступен — попробовать найти заказы получше.
            if (!ship.HasCargo && g.CanReroll(ship) && comp.Money > 300_000 &&
                !g.Market[port].Any(c => g.TakeCost(ship, c, out _) >= 0))
            {
                g.BrokerReroll(ship);
                if (level >= 2) StrongContracts(g, ship);
                else
                    foreach (var c in g.Market[port].ToList())
                        if (ship.FreeHolds > 0 && g.TakeCost(ship, c, out _) == 0) g.TakeContract(ship, c);
            }
            if (level >= 2) Insurance(g, comp);
        }

        // ───────────────────────── лёгкий и обычный ─────────────────────────

        static void GreedyContracts(Game g, Ship ship, bool easy)
        {
            int port = g.Map.Nodes[ship.Node].Port;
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
        }

        static ShipClass BestClassFor(Game g)
        {
            var counts = new Dictionary<CargoType, int>();
            foreach (var list in g.Market) foreach (var c in list) counts[c.Cargo] = counts.TryGetValue(c.Cargo, out var n) ? n + 1 : 1;
            var top = counts.OrderByDescending(kv => kv.Value).First().Key;
            switch (top)
            {
                case CargoType.Oil: return ShipClass.Tanker;
                case CargoType.Bulk: return ShipClass.Bulker;
                case CargoType.RoRo: return ShipClass.RoRo;
                default: return ShipClass.Container;
            }
        }

        /// <summary>Ценность контракта с учётом пути и попутности с уже взятым грузом.</summary>
        static float Score(Game g, Ship ship, Contract c)
        {
            var est = g.EstimateDelivery(ship, c);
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

        // ───────────────────────── сильный: грузы ─────────────────────────

        /// <summary>
        /// Перебор наборов контрактов на свободные трюмы (вместе с уже взятым грузом) и порядка захода в порты:
        /// максимум чистой выручки за ход рейса.
        /// </summary>
        static void StrongContracts(Game g, Ship ship)
        {
            int port = g.Map.Nodes[ship.Node].Port;
            var comp = g.Companies[ship.Owner];
            var market = g.Market[port].Where(c => g.TakeCost(ship, c, out _) >= 0).ToList();
            if (market.Count == 0 || ship.FreeHolds == 0) return;

            var loaded = ship.Holds.Where(h => h != null).ToList();
            double baseRate = TourRate(g, ship, loaded, out _);
            List<Contract> best = null; double bestRate = baseRate;

            int n = market.Count;
            for (int mask = 1; mask < (1 << n); mask++)
            {
                var pick = new List<Contract>();
                for (int i = 0; i < n; i++) if ((mask & (1 << i)) != 0) pick.Add(market[i]);
                if (pick.Count > ship.FreeHolds) continue;
                // Брокер: первый в очереди бесплатно, остальные — за сбор (порядок взятия не меняет первого).
                long broker = g.Settings.Broker ? pick.Count(c => g.Market[port].IndexOf(c) != 0) * (long)Rules.BrokerFee : 0;
                if (comp.Money < broker) continue;
                var all = loaded.Concat(pick).ToList();
                double rate = TourRate(g, ship, all, out double net) - broker / Math.Max(1.0, TourTurns(g, ship, all));
                if (net - broker <= 0) continue;
                if (rate > bestRate * 1.02 + 1) { bestRate = rate; best = pick; }
            }
            if (best == null) return;
            // Сначала бесплатный (первый в очереди), иначе после его ухода сдвинется очередь.
            foreach (var c in best.OrderBy(c => g.Market[port].IndexOf(c) == 0 ? 0 : 1))
                if (ship.FreeHolds > 0 && g.Market[port].Contains(c)) g.TakeContract(ship, c);
        }

        static double TourTurns(Game g, Ship ship, List<Contract> cargo)
        {
            if (cargo.Count == 0) return 1;
            BestTour(g, ship, cargo, out _, out double turns);
            return turns;
        }

        /// <summary>Чистая выручка за ход для набора грузов при лучшем порядке захода.</summary>
        static double TourRate(Game g, Ship ship, List<Contract> cargo, out double net)
        {
            net = 0;
            if (cargo.Count == 0) return 0;
            net = BestTour(g, ship, cargo, out _, out double turns);
            return net / (turns + 1.0);
        }

        /// <summary>Перебор порядка портов назначения (до 3 → 6 перестановок).</summary>
        static double BestTour(Game g, Ship ship, List<Contract> cargo, out List<int> order, out double bestTurns)
        {
            var ports = cargo.Select(c => c.To).Distinct().ToList();
            order = null; bestTurns = 1;
            double bestNet = double.MinValue;
            float speed = Game.AvgNodesPerTurn + (ship.Has(Upgrade.FastEngine) ? 1f : 0f);
            long fuelPerNode = Rules.FuelPerStep * (ship.Has(Upgrade.EcoEngine) ? Rules.EcoFuelPct : 100) / 100;
            foreach (var perm in Permutations(ports))
            {
                double net = 0; int node = ship.Node; int dist = 0;
                bool ok = true;
                foreach (int p in perm)
                {
                    var leg = g.Map.ShortestPath(node, g.Map.PortNode[p], g.EdgeBlocked) ?? g.Map.ShortestPath(node, g.Map.PortNode[p], null);
                    if (leg == null) { ok = false; break; }
                    int d = leg.Path.Count - 1;
                    dist += d;
                    net -= d * fuelPerNode;
                    foreach (int ei in leg.PathEdges)
                    {
                        var tag = g.Map.Edges[ei].Tag;
                        if (tag == "suez") net -= Rules.SuezFee;
                        if (tag == "panama") net -= g.Has(GlobalEffect.PanamaDrought) ? Rules.PanamaFee * 5 / 2 : Rules.PanamaFee;
                    }
                    if (g.Settings.Fees)
                    {
                        net -= WorldData.Ports[p].Fee;
                        if (WorldData.Ports[p].Eu && !ship.Has(Upgrade.EcoEngine)) net -= Rules.EuEtsFee;
                    }
                    int turns = Math.Max(1, (int)Math.Ceiling(dist / speed));
                    foreach (var c in cargo.Where(c => c.To == p))
                    {
                        if (turns > g.RoundsLeft) continue;              // не успеть до конца партии
                        double pay = c.Pay;
                        int late = turns - c.TurnsLeft;
                        if (g.Settings.Deadlines && late > 0) pay *= Math.Max(0.3, 1 - 0.1 * late);
                        if (g.Settings.Specialization && ship.Class == ShipClass.Universal) pay = pay * Rules.UniversalPayPct / 100;
                        // Режим «Рекорд»: доставка в срок даёт очки — ценим её выше.
                        if (g.Settings.Mode == VictoryMode.Record) pay += (late > 0 && g.Settings.Deadlines ? 1 : 2) * 150_000;
                        net += pay;
                    }
                    node = g.Map.PortNode[p];
                }
                if (!ok) continue;
                double totalTurns = Math.Max(1, dist / speed);
                if (net / (totalTurns + 1) > bestNet / (bestTurns + 1) || order == null)
                {
                    bestNet = net; bestTurns = totalTurns; order = perm;
                }
            }
            return order == null ? 0 : bestNet;
        }

        static IEnumerable<List<int>> Permutations(List<int> items)
        {
            if (items.Count <= 1) { yield return new List<int>(items); yield break; }
            for (int i = 0; i < items.Count; i++)
            {
                var rest = new List<int>(items); rest.RemoveAt(i);
                foreach (var p in Permutations(rest)) { p.Insert(0, items[i]); yield return p; }
            }
        }

        // ───────────────────────── сильный: флот и финансы ─────────────────────────

        static void StrongFleet(Game g, Company comp, Ship ship)
        {
            int left = g.RoundsLeft;
            bool record = g.Settings.Mode == VictoryMode.Record;

            // Новое судно: окупится ли до конца партии (с учётом износа и процентов, если брать в долг)?
            int ships = comp.Ships.Count(s => !s.Sunk);
            if (ships < Rules.MaxShips)
            {
                long need = Rules.ShipPrice + ShipReserve - comp.Money;
                long borrow = need > 0 ? ((need + Rules.LoanStep - 1) / Rules.LoanStep) * Rules.LoanStep : 0;
                bool canFinance = borrow == 0 || (g.Settings.Finance && comp.Debt + borrow <= Rules.MaxDebt);
                long depreciation = Math.Min(Rules.ShipPrice / 50 * left, Rules.ShipPrice / 2);
                long gain = ShipEarnPerRound * Math.Max(0, left - 2) - depreciation - borrow * Rules.LoanInterestPct / 100 * left;
                bool worth = record ? left > 8 : gain > 200_000;
                if (worth && canFinance)
                {
                    for (long b = 0; b < borrow; b += Rules.LoanStep) g.Borrow(comp);
                    if (g.CanBuyShip(comp, out _)) g.BuyShip(comp, g.Settings.Specialization ? BestClassFor(g) : ShipClass.Universal);
                }
            }

            // Модернизация текущего судна.
            foreach (var u in Game.AllUpgrades)
            {
                if (!g.CanUpgrade(ship, u, out _)) continue;
                long price = Game.UpgradePrice(u);
                if (comp.Money - price < CashReserve) continue;
                long perRound = u == Upgrade.ExtraHold ? HoldEarnPerRound
                              : u == Upgrade.FastEngine ? FastEarnPerRound
                              : EcoEarnPerRound;
                long gain = perRound * Math.Max(0, left - 1) - price / 2;   // половина цены остаётся в стоимости компании
                if (record && u != Upgrade.EcoEngine) gain += left * 10_000;
                if (gain > 100_000) g.BuyUpgrade(ship, u);
            }
        }

        /// <summary>Кредит: гасить, когда деньги лишние или партия кончается (проценты идут каждый раунд).</summary>
        static void Finance(Game g, Company comp)
        {
            if (!g.Settings.Finance || comp.Debt == 0) return;
            bool endgame = g.RoundsLeft <= 2;
            while (g.CanRepay(comp) && (endgame || comp.Money - g.RepayAmount(comp) > 1_200_000)) g.Repay(comp);
        }

        static void Insurance(Game g, Company comp)
        {
            if (!g.Settings.Finance) return;
            long cargo = comp.Ships.Sum(s => s.CargoValue);
            // Ожидаемый ущерб от событий растёт с грузом; взнос — 6 тыс за судно за раунд.
            bool want = g.Settings.Events && cargo > 900_000 * Math.Max(1, comp.Ships.Count);
            g.SetInsured(comp, want);
        }

        // ───────────────────────── ход по карте ─────────────────────────

        /// <summary>Выбрать ход из доступных вариантов.</summary>
        public static MapGraph.Move ChooseMove(Game g, Ship ship, List<MapGraph.Move> moves)
        {
            if (moves.Count == 0) return null;
            int level = Level(g, ship);
            var comp = g.Companies[ship.Owner];
            int target = level >= 2 ? StrongTarget(g, ship) : TargetPort(g, ship);
            // Сильный ИИ обходит узлы событий, когда в трюмах дорогой незастрахованный груз.
            float eventPenalty = level >= 2 && !comp.Insured && ship.CargoValue > 800_000 ? 0.6f : 0.2f;
            MapGraph.Move best = null; float bestScore = float.MaxValue;
            foreach (var m in moves)
            {
                int d = Dist(g, target, m.End);
                if (d == int.MaxValue) d = 999;
                float s = d;
                var n = g.Map.Nodes[m.End];
                if (n.Port == target && !g.PortClosed(target)) s -= 100;   // приход в цель — лучший вариант
                else if (n.Port >= 0 && ship.Holds.Any(h => h != null && h.To == n.Port)) s -= 50;
                if (n.Kind == NodeKind.Event) s += eventPenalty;           // чуть избегаем событий
                if (m.PathEdges.Any(e => g.Map.Edges[e].Tag == "panama" || g.Map.Edges[e].Tag == "suez")) s += 0.3f;
                s += (float)g.Rng.NextDouble() * (level == 0 ? 2.5f : 0.1f);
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
            return EmptyTarget(g, ship, false);
        }

        /// <summary>Сильный ИИ идёт по лучшему порядку захода, а не к ближайшему порту.</summary>
        static int StrongTarget(Game g, Ship ship)
        {
            var cargo = ship.Holds.Where(h => h != null).ToList();
            if (cargo.Count == 0) return EmptyTarget(g, ship, true);
            BestTour(g, ship, cargo, out var order, out _);
            return order != null && order.Count > 0 ? order[0] : TargetPort(g, ship);
        }

        /// <summary>Пустое судно: ближайший порт с хорошим рынком (сильный ИИ смотрит на чистую выручку).</summary>
        static int EmptyTarget(Game g, Ship ship, bool strong)
        {
            int best = -1;
            float bestScore = float.MinValue;
            for (int p = 0; p < WorldData.Ports.Length; p++)
            {
                if (g.Map.PortNode[p] == ship.Node || g.PortClosed(p)) continue;
                int d = Dist(g, p, ship.Node);
                if (d == int.MaxValue) continue;
                var usable = g.Market[p].Where(c => !g.Settings.Specialization || CargoInfo.CanCarry(ship.Class, c.Cargo));
                float market = strong
                    ? usable.Select(c => (float)(c.Pay - c.Distance * Rules.FuelPerStep) / (c.Distance / Game.AvgNodesPerTurn + 1)).DefaultIfEmpty(0).Max() * 4
                    : usable.Select(c => (float)c.Pay).DefaultIfEmpty(0).Max();
                float s = market / (d + 3f);
                if (s > bestScore) { bestScore = s; best = p; }
            }
            return Math.Max(0, best);
        }
    }
}
