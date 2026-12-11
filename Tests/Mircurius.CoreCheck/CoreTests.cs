using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mircurius.Core;

namespace Mircurius.CoreCheck
{
    public static class CoreTests
    {
        // ───────────────────────── случайность и карта ─────────────────────────

        [Test]
        public static void Random_SameSeed_SameSequence_AndStateRestores()
        {
            var a = new GameRandom(42); var b = new GameRandom(42);
            for (int i = 0; i < 1000; i++) Check.Equal(a.Next(), b.Next(), "последовательность #" + i);
            ulong st = a.State;
            var first = Enumerable.Range(0, 50).Select(_ => a.Next(1, 7)).ToList();
            a.State = st;
            var again = Enumerable.Range(0, 50).Select(_ => a.Next(1, 7)).ToList();
            Check.True(first.SequenceEqual(again), "восстановление State повторяет поток");
            Check.True(first.All(v => v >= 1 && v <= 6), "кубик в пределах 1..6");
        }

        [Test]
        public static void Dice_IsRoughlyUniform()
        {
            var r = new GameRandom(7);
            var counts = new int[7];
            const int n = 60_000;
            for (int i = 0; i < n; i++) counts[r.Next(1, 7)]++;
            for (int f = 1; f <= 6; f++)
                Check.True(Math.Abs(counts[f] - n / 6) < n / 6 * 0.05, $"грань {f}: {counts[f]} из {n}");
        }

        [Test]
        public static void Map_AllPortsReachable_AllYearRound()
        {
            var map = new MapGraph();
            // Северный морской путь закрыт — остальная сеть должна быть связной.
            var dist = map.Bfs(map.PortNode[0], e => e.Tag == "nsr");
            for (int p = 0; p < WorldData.Ports.Length; p++)
                Check.True(dist[map.PortNode[p]] != int.MaxValue, "порт недостижим без СМП: " + WorldData.Ports[p].Id);
            var all = map.Bfs(map.PortNode[0], null);
            for (int n = 0; n < map.Nodes.Count; n++)
                Check.True(all[n] != int.MaxValue, "узел оторван от сети: " + n);
        }

        [Test]
        public static void Map_PortsHaveDistinctNodes_AndEdgesAreConsistent()
        {
            var map = new MapGraph();
            Check.Equal(WorldData.Ports.Length, map.PortNode.Distinct().Count(), "у каждого порта свой узел");
            foreach (var e in map.Edges)
            {
                Check.True(e.A != e.B, "петля в ребре " + e.Id);
                Check.True(map.Nodes[e.A].Edges.Contains(e.Id) && map.Nodes[e.B].Edges.Contains(e.Id), "ребро не записано в узлы: " + e.Id);
            }
            foreach (var n in map.Nodes) Check.True(n.Edges.Count > 0, "узел без рёбер: " + n.Id);
        }

        [Test]
        public static void Destinations_ExactSteps_OrForcedPortStop()
        {
            var g = new Game(AiDriver.Settings(2, 1));
            var map = g.Map;
            var starts = map.PortNode.Concat(Enumerable.Range(0, map.Nodes.Count).Where(i => i % 7 == 0)).Distinct().ToList();
            foreach (int start in starts)
                for (int steps = 1; steps <= 8; steps++)
                {
                    var moves = g.Destinations(new Ship { Node = start }, steps);
                    Check.True(moves.Count > 0, $"нет ходов из узла {start} на {steps}");
                    bool anyFull = moves.Any(m => m.Path.Count - 1 == steps);
                    foreach (var m in moves)
                    {
                        int len = m.Path.Count - 1;
                        Check.True(m.Path[0] == start && m.Path[len] == m.End, "путь начинается и кончается где надо");
                        Check.Equal(len, m.PathEdges.Count, "рёбер столько же, сколько шагов");
                        Check.True(len >= 1 && len <= steps, $"длина пути {len} при броске {steps}");
                        for (int i = 1; i < len; i++)
                            Check.True(map.Nodes[m.Path[i]].Port < 0, "проход сквозь порт без модуля «Проход портов»");
                        for (int i = 0; i + 1 < m.PathEdges.Count; i++)
                            Check.True(m.PathEdges[i] != m.PathEdges[i + 1], "разворот на месте");
                        for (int i = 0; i < len; i++)
                        {
                            var e = map.Edges[m.PathEdges[i]];
                            Check.True(e.Other(m.Path[i]) == m.Path[i + 1], "путь идёт по своим рёбрам");
                        }
                        if (len < steps)
                            Check.True(map.Nodes[m.End].Port >= 0 || !anyFull, "короткий путь без порта в конце");
                    }
                }
        }

        [Test]
        public static void Destinations_PassPorts_AllowsStopOrContinue()
        {
            var g = new Game(AiDriver.Settings(2, 1, s => s.PassPorts = true));
            int found = 0;
            for (int p = 0; p < WorldData.Ports.Length; p++)
            {
                var moves = g.Destinations(new Ship { Node = g.Map.PortNode[p] }, 6);
                found += moves.Count(m => m.Path.Skip(1).Take(m.Path.Count - 2).Any(n => g.Map.Nodes[n].Port >= 0));
            }
            Check.True(found > 0, "с модулем «Проход портов» должны быть пути сквозь порт");
        }

        [Test]
        public static void NorthernSeaRoute_OpenOnlyJulyToOctober()
        {
            var g = new Game(AiDriver.Settings(2, 3, s => s.Rounds = 52));
            var nsr = g.Map.Edges.Where(e => e.Tag == "nsr").ToList();
            Check.True(nsr.Count > 0, "на карте есть Северный морской путь");
            var seen = new HashSet<int>();
            while (g.Round < 52)
            {
                if (seen.Add(g.Round))
                {
                    bool open = g.Date.Month >= 7 && g.Date.Month <= 10;
                    Check.Equal(open, g.NsrOpen, "NsrOpen в " + g.Date.ToString("yyyy-MM-dd"));
                    Check.True(nsr.All(e => g.EdgeBlocked(e) == !open), "блокировка рёбер СМП в " + g.Date.ToString("yyyy-MM-dd"));
                }
                g.EndShipTurn();
            }
            Check.True(seen.Count >= 51, "прошли весь год");
        }

        // ───────────────────────── биржа и оплата ─────────────────────────

        [Test]
        public static void NewGame_StartStateAndMarkets()
        {
            var g = new Game(AiDriver.Settings(4, 11));
            Check.Equal(4, g.Companies.Count, "компаний");
            foreach (var c in g.Companies)
            {
                Check.Equal(Rules.StartMoney, c.Money, "стартовый капитал");
                Check.Equal(1, c.Ships.Count, "судов на старте");
                Check.True(g.Map.Nodes[c.Ships[0].Node].Port >= 0, "судно стартует в порту");
            }
            Check.Equal(4, g.Companies.Select(c => c.Ships[0].Node).Distinct().Count(), "компании стартуют в разных портах");
            for (int p = 0; p < g.Market.Length; p++)
            {
                Check.Equal(Rules.ContractsPerPort, g.Market[p].Count, "контрактов в порту " + WorldData.Ports[p].Id);
                foreach (var c in g.Market[p]) CheckContract(g, c, p);
            }
        }

        static void CheckContract(Game g, Contract c, int port)
        {
            Check.Equal(port, c.From, "контракт из своего порта");
            Check.True(c.To != c.From && c.To >= 0 && c.To < WorldData.Ports.Length, "порт назначения");
            Check.True(c.Miles >= Rules.MinContractNm, "минимальная дальность в милях");
            Check.Equal(g.PortMiles(c.From, c.To), c.Miles, "мили контракта — по карте");
            Check.True(c.Pay > 0 && c.Pay % 1000 == 0, "ставка круглая и положительная: " + c.Pay);
            Check.Equal(Game.DeadlineFor(c.Distance), c.DeadlineTurns, "срок доставки");
            // Ставка ≈ 6 850 $ за 100 миль × груз × (0,85…1,2) × (1 + 0,05 × размер порта) [× 1,4 при буме].
            double perMile = c.Pay / (double)c.Miles / (Rules.RatePer100Nm / 100.0);
            Check.True(perMile > 0.8 && perMile < 2.9, $"ставка за милю вне коридора: {perMile:0.00}");
        }

        [Test]
        public static void PayOnDelivery_LatePenaltyAndFloor()
        {
            var g = new Game(AiDriver.Settings(2, 1));
            var ship = new Ship { Class = ShipClass.Universal };
            var c = new Contract { Pay = 100_000, DeadlineTurns = 5 };
            int[] elapsed = { 0, 5, 6, 7, 10, 12, 50 };
            long[] expect = { 100_000, 100_000, 90_000, 80_000, 50_000, 30_000, 30_000 };
            for (int i = 0; i < elapsed.Length; i++)
            {
                c.TurnsElapsed = elapsed[i];
                Check.Equal(expect[i], g.PayOnDelivery(ship, c), $"оплата после {elapsed[i]} ходов");
            }

            var noDeadlines = new Game(AiDriver.Settings(2, 1, s => s.Deadlines = false));
            c.TurnsElapsed = 50;
            Check.Equal(100_000L, noDeadlines.PayOnDelivery(ship, c), "без сроков — полная оплата");

            var spec = new Game(AiDriver.Settings(2, 1, s => s.Specialization = true));
            c.TurnsElapsed = 0;
            Check.Equal(100_000L * Rules.UniversalPayPct / 100, spec.PayOnDelivery(ship, c), "универсал при специализации получает меньше");
            Check.Equal(85_000L, spec.PayOnDelivery(ship, c), "универсал: 85% ставки");
            Check.Equal(100_000L, spec.PayOnDelivery(new Ship { Class = ShipClass.Container }, c), "профильное судно — полная оплата");
        }

        [Test]
        public static void Broker_FirstFree_OthersPaid()
        {
            var g = new Game(AiDriver.Settings(2, 5));
            var comp = g.Companies[0];
            var ship = comp.Ships[0];
            int port = g.Map.Nodes[ship.Node].Port;
            var m = g.Market[port];
            Check.Equal(0, g.TakeCost(ship, m[0], out _), "первый в очереди бесплатно");
            Check.Equal(Rules.BrokerFee, g.TakeCost(ship, m[1], out _), "второй через брокера");

            var second = m[1];
            Check.True(g.TakeContract(ship, second), "взять второй контракт");
            Check.Equal(Rules.StartMoney - Rules.BrokerFee, comp.Money, "списан сбор брокера");
            Check.True(ship.Holds.Contains(second), "груз в трюме");
            Check.Equal(Rules.ContractsPerPort, g.Market[port].Count, "биржа пополнилась");

            Check.True(g.TakeContract(ship, g.Market[port][0]), "взять первый");
            Check.Equal(0, ship.FreeHolds, "трюмы заняты");
            Check.Equal(-1, g.TakeCost(ship, g.Market[port][0], out _), "больше двух нельзя");

            var other = g.Companies[1].Ships[0];
            Check.Equal(-1, g.TakeCost(other, g.Market[port][0], out _), "нельзя взять груз из чужого порта");

            var noBroker = new Game(AiDriver.Settings(2, 5, s => s.Broker = false));
            var s0 = noBroker.Companies[0].Ships[0];
            int p0 = noBroker.Map.Nodes[s0.Node].Port;
            Check.Equal(0, noBroker.TakeCost(s0, noBroker.Market[p0][2], out _), "без модуля брокера — бесплатно");
        }

        [Test]
        public static void Specialization_WrongClassRejected_AndCarriableGuaranteed()
        {
            foreach (var cls in new[] { ShipClass.Tanker, ShipClass.Bulker, ShipClass.RoRo, ShipClass.Container })
                for (int seed = 0; seed < 20; seed++)
                {
                    var g = new Game(AiDriver.Settings(2, seed, s =>
                    {
                        s.Specialization = true;
                        foreach (var p in s.Players) p.StartClass = cls;
                    }));
                    var ship = g.ActiveShip;
                    Check.Equal(cls, ship.Class, "класс стартового судна");
                    g.BeginShipTurn(new StepReport());
                    int port = g.Map.Nodes[ship.Node].Port;
                    var m = g.Market[port];
                    Check.True(m.Any(c => CargoInfo.CanCarry(cls, c.Cargo)), $"{cls}: в порту есть груз под класс (seed {seed})");
                    Check.True(m.Count <= Rules.ContractsPerPort, "биржа не переполнена");
                    foreach (var c in m)
                        Check.Equal(CargoInfo.CanCarry(cls, c.Cargo), g.TakeCost(ship, c, out _) >= 0, $"{cls} и {c.Cargo}");
                }
        }

        [Test]
        public static void ClosedDestination_UnloadsWhenPortReopens()
        {
            var g = new Game(AiDriver.Settings(2, 21));
            var comp = g.Active;
            var ship = g.ActiveShip;
            int start = g.Map.Nodes[ship.Node].Port;
            int dest = Enumerable.Range(0, WorldData.Ports.Length).First(p => p != start);
            var cargo = new Contract { Id = 9999, Cargo = CargoType.Container, From = start, To = dest, Pay = 500_000, Distance = 10, DeadlineTurns = 20 };
            ship.Holds[0] = cargo;

            // Заход в закрытый порт назначения: ни выгрузки, ни сборов.
            var closure = new ActiveEffect { Type = GlobalEffect.PortClosed, Port = dest, UntilRound = g.Round };
            g.Effects.Add(closure);
            var path = g.Map.ShortestPath(ship.Node, g.Map.PortNode[dest], null);
            long before = comp.Money;
            g.ApplyMove(ship, path);
            Check.True(ship.Holds[0] == cargo, "в закрытом порту груз остаётся в трюме");
            long fuel = Game.FuelCost(g.Map.Miles(path), 100);
            long canals = path.PathEdges.Sum(e => g.Map.Edges[e].Tag == "suez" ? Rules.SuezFee : g.Map.Edges[e].Tag == "panama" ? Rules.PanamaFee : 0);
            Check.Equal(before - fuel - canals, comp.Money, "в закрытом порту платим только за переход");

            // Порт всё ещё закрыт — в начале хода ничего не происходит.
            Check.True(g.BeginShipTurn(new StepReport()), "судно может ходить");
            Check.True(ship.Holds[0] == cargo, "порт закрыт — груз ждёт");

            // Порт открылся — выгрузка в начале хода, со сборами порта.
            g.Effects.Remove(closure);
            before = comp.Money;
            var rep = new StepReport();
            Check.True(g.BeginShipTurn(rep), "после выгрузки судно ходит как обычно");
            Check.True(ship.Holds[0] == null, "груз выгружен");
            Check.Equal(1, comp.Delivered, "доставка засчитана");
            var pd = WorldData.Ports[dest];
            long fees = pd.Fee + (pd.Eu ? Rules.EuEtsFee : 0);
            Check.Equal(before + 500_000 - fees, comp.Money, "оплата минус сборы порта");
            Check.True(rep.Lines.Any(l => l.Key == "rep.delivered"), "в отчёте хода есть доставка");

            // Повторно не выгружает.
            g.BeginShipTurn(new StepReport());
            Check.Equal(1, comp.Delivered, "одна доставка");
        }

        [Test]
        public static void Estimate_MatchesPathAndCosts()
        {
            var g = new Game(AiDriver.Settings(2, 9, s => s.Fees = false));
            var ship = g.ActiveShip;
            foreach (var c in g.Market[g.Map.Nodes[ship.Node].Port])
            {
                var est = g.EstimateDelivery(ship.Node, c);
                Check.True(est.Path != null, "есть путь");
                int canals = est.Path.PathEdges.Count(e => g.Map.Edges[e].Tag == "suez") * Rules.SuezFee +
                             est.Path.PathEdges.Count(e => g.Map.Edges[e].Tag == "panama") * Rules.PanamaFee;
                Check.Equal(c.Pay - Game.FuelCost(est.Miles, 100) - canals, est.Net, "чистыми = ставка − топливо − каналы");
                Check.True(est.Turns >= 1, "хотя бы один ход");
            }
        }

        // ───────────────────────── сохранение ─────────────────────────

        [Test]
        public static void Save_RoundTrip_IsExact_AndContinuesIdentically()
        {
            foreach (var spec in new[] { false, true })
            {
                var g = new Game(AiDriver.Settings(4, 2026, s => { s.Specialization = spec; s.Rounds = 24; s.Mode = VictoryMode.Record; }));
                AiDriver.PlayUntilRound(g, 9);
                // Остановиться посреди раунда, на втором игроке.
                AiDriver.PlayTurn(g);
                string s1 = g.Serialize();
                var g2 = Game.Deserialize(s1);
                Check.True(g2 != null, "сохранение читается");
                Check.Equal(s1, g2.Serialize(), "повторное сохранение побайтно совпадает");
                Check.Equal(g.Round, g2.Round, "раунд");
                Check.Equal(g.CurrentCompany, g2.CurrentCompany, "чей ход");
                for (int i = 0; i < g.Companies.Count; i++)
                    Check.Equal(g.Companies[i].NetWorth, g2.Companies[i].NetWorth, "стоимость компании " + i);

                AiDriver.PlayToEnd(g);
                AiDriver.PlayToEnd(g2);
                Check.Equal(g.Serialize(), g2.Serialize(), "партия после загрузки идёт так же, как без неё");
            }
        }

        [Test]
        public static void Save_RejectsGarbageAndForeignVersions()
        {
            Check.True(Game.Deserialize("") == null, "пустая строка");
            Check.True(Game.Deserialize("hello\nworld") == null, "мусор");
            var g = new Game(AiDriver.Settings(3, 1));
            string s = g.Serialize();
            Check.True(Game.Deserialize(s.Substring(0, s.Length / 2)) == null, "обрезанный файл");
            Check.True(Game.Deserialize(s.Replace("MIRCURIUS-SAVE\n10\n", "MIRCURIUS-SAVE\n99\n")) == null, "версия из будущего");
            Check.True(Game.Deserialize(s.Replace("MIRCURIUS-SAVE\n10\n", "MIRCURIUS-SAVE\n2\n")) == null, "сохранение 1.0 (старая карта)");
        }

        // ───────────────────────── целые партии ─────────────────────────

        [Test]
        public static void FullGames_FinishWithConsistentBooks()
        {
            int games = 0;
            foreach (bool spec in new[] { false, true })
                foreach (bool ev in new[] { true, false })
                    foreach (bool pass in new[] { false, true })
                        foreach (int ai in new[] { 0, 1, 2 })
                            for (int seed = 0; seed < 3; seed++)
                            {
                                int players = 1 + (seed + games) % 6;
                                var g = new Game(AiDriver.Settings(players, 1000 + games, s =>
                                {
                                    s.Specialization = spec; s.Events = ev; s.PassPorts = pass; s.AiLevel = ai;
                                    s.Rounds = 16 + 12 * seed;
                                    s.Mode = players == 1 ? VictoryMode.Solo : seed % 2 == 0 ? VictoryMode.Capital : VictoryMode.Record;
                                    s.Scenario = (Scenario)((seed + games) % 5);
                                    s.Finance = (games % 4) != 3;
                                    var classes = new[] { ShipClass.Container, ShipClass.Tanker, ShipClass.Bulker, ShipClass.RoRo, ShipClass.Universal };
                                    for (int i = 0; i < s.Players.Count; i++) s.Players[i].StartClass = classes[i % classes.Length];
                                }));
                                AiDriver.PlayToEnd(g);
                                games++;
                                string tag = $"[spec={spec} events={ev} pass={pass} ai={ai} seed={seed}]";
                                Check.True(g.IsOver, "партия закончилась " + tag);
                                if (g.SoloRound > 0)
                                {
                                    Check.True(g.Companies[0].NetWorth >= Rules.SoloTarget, "«Соло» закончено по цели " + tag);
                                    Check.Equal(g.SoloRound, g.Round, "раунд достижения цели " + tag);
                                }
                                else Check.Equal(g.Settings.Rounds, g.Round, "сыграны все раунды " + tag);
                                foreach (var c in g.Companies)
                                {
                                    Check.Equal(Rules.StartMoney + c.Revenue - c.Expenses + c.Debt + c.ShipSales, c.Money, "деньги = старт + доходы − расходы + кредит + продажи " + tag);
                                    Check.True(c.Debt >= 0 && c.Debt <= Rules.MaxDebt, "кредит в пределах лимита " + tag);
                                    Check.True(c.Ships.Count <= Rules.MaxShips, "не больше двух судов " + tag);
                                    foreach (var sh in c.Ships)
                                    {
                                        Check.True(sh.Node >= 0 && sh.Node < g.Map.Nodes.Count, "судно на карте " + tag);
                                        Check.True(sh.SkipTurns >= 0 && sh.SkipTurns <= 3, "пропуски ходов не копятся " + tag);
                                    }
                                }
                                for (int p = 0; p < g.Market.Length; p++)
                                    Check.Equal(Rules.ContractsPerPort, g.Market[p].Count, "биржа полна " + tag);
                                Check.True(g.Winner() == g.Standings().First(), "победитель — первый в таблице");
                            }
        }

        // ───────────────────────── локализация ─────────────────────────

        [Test]
        public static void Loc_AllKeysProducedByGamesExistInEveryLanguage()
        {
            string dir = Path.Combine(RepoRoot(), "Assets", "Mircurius", "Resources", "Localization");
            foreach (var lang in Loc.Languages)
            {
                string file = Path.Combine(dir, lang.Code + ".txt");
                Check.True(File.Exists(file), "нет таблицы " + file);
                Loc.LoadTable(lang.Code, File.ReadAllText(file));
            }

            var keys = new HashSet<string>();
            var collector = new KeyCollector(keys);
            for (int seed = 0; seed < 12; seed++)
            {
                var g = new Game(AiDriver.Settings(4, 500 + seed, s =>
                {
                    s.Specialization = seed % 2 == 0; s.Rounds = 40;
                    s.Players[0].StartClass = ShipClass.Tanker; s.Players[1].StartClass = ShipClass.Bulker;
                }));
                AiDriver.PlayToEnd(g, collector);
                foreach (var e in g.Log) Collect(e.Text, keys);
                foreach (var fx in g.Effects) Collect(fx.Title, keys);
            }
            // Ключи, которые строятся из перечислений.
            foreach (var t in CargoInfo.All) { keys.Add("cargo." + t); keys.Add("cargo.short." + t); }
            foreach (ShipClass c in Enum.GetValues(typeof(ShipClass))) keys.Add("class." + c);
            for (int p = 0; p < WorldData.Ports.Length; p++) keys.Add("port." + WorldData.Ports[p].Id);
            foreach (var n in new MapGraph().Nodes) keys.Add(n.NameKey);
            foreach (var k in ExtraUiKeys) keys.Add(k);
            // v1.2: ключи, которые код собирает из частей.
            foreach (var id in Achievements.All) { keys.Add("ach." + id + ".title"); keys.Add("ach." + id + ".text"); }
            foreach (var k in new[] { "err.fleetMaxFree", "full.deferred", "full.unavailable", "full.failed", "full.f1", "full.f2", "full.f3", "full.f4", "full.f5",
                                      "full.title", "full.ownedTitle", "full.text", "full.ownedText", "menu.fullVersion", "menu.fullOwned" }) keys.Add(k);
            for (int i = 0; i < Game.ShipNameCount; i++) keys.Add("ship." + i);
            // v1.3: ключи «Живого моря», собранные из частей.
            foreach (var t in Game.AllTactics) { keys.Add("card." + t); keys.Add("card." + t + ".hint"); }
            foreach (HazardKind h in Enum.GetValues(typeof(HazardKind))) { keys.Add("hz." + h); keys.Add("hz." + h + ".title"); keys.Add("hz." + h + ".text"); }
            foreach (var m in Campaign.Missions) { keys.Add("mis." + m.Id + ".title"); keys.Add("mis." + m.Id + ".text"); Collect(Campaign.GoalText(m), keys); }
            for (int i = 0; i < Captain.RankCount; i++) keys.Add("rank." + i);
            foreach (var k in new[] { "rep.cardLost", "rep.ownBerth", "rep.terminalFee", "hot.watch", "hot.unwatch", "camp.play", "camp.replay",
                                      "guide.take", "guide.roll", "guide.sail", "guide.sail.touch", "guide.confirm", "guide.end", "guide.deliver" }) keys.Add(k);
            // v1.3.5: суда — модернизации, умения классов, звания экипажа, события поломки и защиты.
            foreach (var u in Game.AllUpgrades) { keys.Add("upg." + u); keys.Add("upg." + u + ".hint"); }
            foreach (ShipClass c in Enum.GetValues(typeof(ShipClass))) keys.Add(Game.PerkKey(c));
            for (int r = 0; r <= 2; r++) keys.Add(Game.CrewRankKey(r));
            foreach (var k in new[] { "perk.title", "ev.breakdown.title", "ev.breakdown.text", "ev.iceSafe.title", "ev.iceSafe.text",
                                      "ev.guarded.title", "ev.guarded.text", "rep.crewRank", "rep.roroQuick", "rep.hazardImmune", "tut.6.title", "tut.6.text" }) keys.Add(k);
            // Полный список недостающих ключей для одного языка: переменная окружения MIRCURIUS_MISSING=ru.
            string dumpLang = Environment.GetEnvironmentVariable("MIRCURIUS_MISSING");
            if (!string.IsNullOrEmpty(dumpLang))
            {
                var table = Loc.Table(dumpLang);
                foreach (var k in keys.OrderBy(x => x)) if (!table.ContainsKey(k)) Console.WriteLine("MISSING\t" + k);
            }

            var missing = new List<string>();
            foreach (var lang in Loc.Languages)
            {
                var table = Loc.Table(lang.Code);
                foreach (var k in keys) if (!table.ContainsKey(k)) missing.Add(lang.Code + ": " + k);
            }
            Check.True(missing.Count == 0, $"нет перевода ({missing.Count}):\n" + string.Join("\n", missing.Take(40)));
            Check.True(keys.Count > 80, "собрано ключей: " + keys.Count);

            // Форматирование не падает ни на одном языке.
            var sample = new Game(AiDriver.Settings(3, 77));
            AiDriver.PlayUntilRound(sample, 10);
            foreach (var lang in Loc.Languages)
            {
                Loc.SetLanguage(lang.Code);
                foreach (var e in sample.Log)
                {
                    string s = e.Text.ToString();
                    Check.True(!string.IsNullOrWhiteSpace(s), lang.Code + ": пустая строка журнала");
                    Check.True(s.IndexOf("{0", StringComparison.Ordinal) < 0, lang.Code + ": неподставленный аргумент в «" + s + "»");
                }
            }
            Loc.SetLanguage("ru");
        }

        /// <summary>Ключи-литералы из кода интерфейса: T("…"), F("…"), Loc.T("…"), Loc.F("…"), new LocText("…").</summary>
        static IEnumerable<string> ExtraUiKeys
        {
            get
            {
                var rx = new System.Text.RegularExpressions.Regex(@"(?:\bT|\bF|Loc\.T|Loc\.F|new LocText)\(""([A-Za-z0-9_.]+)""");
                string scripts = Path.Combine(RepoRoot(), "Assets", "Mircurius", "Scripts");
                foreach (var file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories))
                    foreach (System.Text.RegularExpressions.Match m in rx.Matches(File.ReadAllText(file)))
                    {
                        string k = m.Groups[1].Value;
                        // «port.» + id — префиксы склейки; money.wan есть только в языках с десятками тысяч.
                        if (k.EndsWith(".") || k == "money.wan") continue;
                        yield return k;
                    }
            }
        }

        sealed class KeyCollector : AiDriver.IObserver
        {
            readonly HashSet<string> _keys;
            public KeyCollector(HashSet<string> keys) { _keys = keys; }
            public void PortActions(Game g, Company c, long d, int b, long u) { }
            public void Move(Game g, Ship s, MapGraph.Move m, StepReport rep, long d)
            {
                foreach (var l in rep.Lines) Collect(l, _keys);
                Collect(rep.EventTitle, _keys); Collect(rep.EventText, _keys);
                if (rep.Choice != null) { _keys.Add($"ev.{rep.Choice.Id}.opt0"); _keys.Add($"ev.{rep.Choice.Id}.opt1"); }
            }
            public void Delivered(Game g, Ship s, Contract c, long pay, bool late) { }
            public void Choice(Game g, Ship s, string id, int option, StepReport res, long d)
            {
                foreach (var l in res.Lines) Collect(l, _keys);
                Collect(res.EventTitle, _keys); Collect(res.EventText, _keys);
            }
            public void Skipped(Game g, Ship s) { }
        }

        static void Collect(LocText t, HashSet<string> keys)
        {
            if (t == null) return;
            if (t.Parts != null) { foreach (var p in t.Parts) Collect(p, keys); return; }
            if (t.RawText != null) return;
            keys.Add(t.Key);
            if (t.Args != null) foreach (var a in t.Args) if (a is LocText lt) Collect(lt, keys);
        }

        public static string RepoRoot()
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Assets", "Mircurius"))) d = d.Parent;
            if (d == null) throw new CheckFailed("не найден корень репозитория");
            return d.FullName;
        }
    }
}
