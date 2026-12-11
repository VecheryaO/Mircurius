using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Mircurius.Core;

namespace Mircurius.CoreCheck
{
    /// <summary>
    /// Массовые партии ИИ против ИИ для проверки баланса. Каждая партия детерминирована своим seed,
    /// поэтому любой странный результат можно воспроизвести.
    /// </summary>
    public static class Simulator
    {
        public sealed class Scenario
        {
            public string Name;
            public int Players = 4;
            public Action<GameSettings> Tweak;
            /// <summary>Изменить партию после создания (эксперименты: подарить модернизацию и т. п.).</summary>
            public Action<Game> Setup;
        }

        /// <summary>
        /// Эксперимент «ценность»: в партии 4 обычных ИИ одна компания (место сдвигается) получает подарок
        /// с первого раунда. Прирост её стоимости относительно соперников, за вычетом такого же прироста без подарка,
        /// делённый на число раундов, — сколько подарок приносит за раунд.
        /// </summary>
        public static int ValueExperiment(int games)
        {
            Company Lucky(Game g) => g.Companies[g.Settings.Seed % g.Companies.Count];
            var gifts = new List<(string name, Action<Game> setup)>
            {
                ("без подарка (контроль)", g => { }),
                ("третий трюм", g => Lucky(g).Ships[0].Upgrades |= Upgrade.ExtraHold),
                ("скоростной двигатель", g => Lucky(g).Ships[0].Upgrades |= Upgrade.FastEngine),
                ("двигатель на СПГ", g => Lucky(g).Ships[0].Upgrades |= Upgrade.EcoEngine),
                ("страховка всю партию", g => Lucky(g).Insured = true),
                ("второе судно", g =>
                {
                    var c = Lucky(g);
                    c.Ships.Add(new Ship { Id = 900, NameIndex = -1, Owner = c.Index, Node = c.Ships[0].Node, Class = ShipClass.Universal });
                }),
            };
            double control = 0;
            Console.WriteLine($"Подарок одной из 4 компаний (обычный ИИ, 30 раундов), {games} партий:");
            foreach (var (name, setup) in gifts)
            {
                var sc = new Scenario { Name = name, Setup = setup };
                var diffs = new double[games];
                Parallel.For(0, games, i =>
                {
                    var rec = PlayOne(sc, i + 1);
                    int lucky = (i + 1) % rec.Companies.Length;
                    double others = rec.Companies.Where(c => c.Seat != lucky).Average(c => (double)c.NetWorth);
                    diffs[i] = rec.Companies[lucky].NetWorth - others;
                });
                double avg = diffs.Average();
                double se = Math.Sqrt(diffs.Select(d => (d - avg) * (d - avg)).Sum() / (games - 1) / games);
                if (name.StartsWith("без")) control = avg;
                Console.WriteLine($"  {name,-24} отрыв {avg / 1000,8:0} тыс ± {se / 1000:0}  → за раунд {(avg - control) / 30 / 1000,6:0.0} тыс");
            }
            return 0;
        }

        /// <summary>
        /// Кампания: за игрока играет ИИ (обычный и сильный). Доля выполненных заданий и раунд выполнения —
        /// по ним подбираются раунды звёзд (★★ — около медианы обычного ИИ, ★★★ — около медианы сильного).
        /// </summary>
        public static int Missions(int games)
        {
            Console.WriteLine($"Кампания, {games} партий на задание и уровень:");
            for (int i = 0; i < Mircurius.Core.Campaign.Missions.Length; i++)
            {
                var m = Mircurius.Core.Campaign.Missions[i];
                foreach (int level in new[] { 1, 2 })
                {
                    var rounds = new int[games];
                    var stars = new int[games];
                    var progress = new double[games];
                    Parallel.For(0, games, k =>
                    {
                        var s = m.Build("P", 5000 + k, i);
                        s.Players[0].IsAI = true; s.Players[0].AiLevel = level;
                        var g = new Game(s);
                        AiDriver.PlayToEnd(g);
                        rounds[k] = g.MissionRound;
                        stars[k] = Mircurius.Core.Campaign.Stars(m, g.MissionRound);
                        progress[k] = Mircurius.Core.Campaign.Progress(g, g.Companies[0]);
                    });
                    Console.WriteLine($"    прогресс к концу: медиана {Pct(progress, 0.5):0.#}, p75 {Pct(progress, 0.75):0.#} из {m.Target}");
                    var done = rounds.Where(r => r > 0).Select(r => (double)r).ToList();
                    string pct = done.Count == 0 ? "—" : $"p25 {Pct(done, 0.25):0} · медиана {Pct(done, 0.5):0} · p75 {Pct(done, 0.75):0}";
                    Console.WriteLine($"  {m.Id,-8} ИИ {level}: выполнено {P(done.Count / (double)games),6} ({pct}); звёзды 1/2/3: " +
                                      $"{stars.Count(x => x == 1)}/{stars.Count(x => x == 2)}/{stars.Count(x => x == 3)}  [★★ ≤{m.Star2}, ★★★ ≤{m.Star3}, всего {m.Rounds}]");
                }
            }
            return 0;
        }

        static readonly ShipClass[] SpecClasses = { ShipClass.Container, ShipClass.Tanker, ShipClass.Bulker, ShipClass.RoRo, ShipClass.Universal, ShipClass.Gas, ShipClass.CarCarrier, ShipClass.Cruise };

        /// <summary>Уровни ИИ по местам; место «сильного/лёгкого» сдвигается от партии к партии.</summary>
        static Action<GameSettings> Mixed(int odd, int others) => s =>
        {
            for (int i = 0; i < s.Players.Count; i++) s.Players[i].AiLevel = i == s.Seed % s.Players.Count ? odd : others;
        };

        public static List<Scenario> Scenarios() => new List<Scenario>
        {
            new Scenario { Name = "Сильный ИИ против трёх обычных", Tweak = Mixed(2, 1) },
            new Scenario { Name = "Обычный ИИ против трёх сильных", Tweak = Mixed(1, 2) },
            new Scenario { Name = "Лёгкий ИИ против трёх обычных", Tweak = Mixed(0, 1) },
            new Scenario { Name = "Четыре сильных ИИ", Tweak = s => s.AiLevel = 2 },
            new Scenario { Name = "«Соло», обычный ИИ, до 40 раундов", Players = 1, Tweak = s => { s.Mode = VictoryMode.Solo; s.Rounds = 40; } },
            new Scenario { Name = "«Соло», сильный ИИ, до 40 раундов", Players = 1, Tweak = s => { s.Mode = VictoryMode.Solo; s.Rounds = 40; s.AiLevel = 2; } },
            new Scenario { Name = "Сценарий «Суэцкий кризис» (сильные)", Tweak = s => { s.Scenario = Mircurius.Core.Scenario.SuezCrisis; s.AiLevel = 2; } },
            new Scenario { Name = "Сценарий «Засуха в Панаме» (сильные)", Tweak = s => { s.Scenario = Mircurius.Core.Scenario.PanamaDrought; s.AiLevel = 2; } },
            new Scenario { Name = "Сценарий «Арктическое лето» (сильные)", Tweak = s => { s.Scenario = Mircurius.Core.Scenario.ArcticSummer; s.AiLevel = 2; } },
            new Scenario { Name = "Сценарий «Контейнерный бум» (сильные)", Tweak = s => { s.Scenario = Mircurius.Core.Scenario.ContainerBoom; s.AiLevel = 2; } },
            new Scenario { Name = "Сильные без финансов (кредиты и страховка выключены)", Tweak = s => { s.AiLevel = 2; s.Finance = false; } },
            new Scenario { Name = "База: 4 ИИ, «Капитал», 30 раундов, модули по умолчанию" },
            new Scenario { Name = "Специализация: контейнеровоз / танкер / балкер / ро-ро / универсал", Players = 5,
                // Классы сдвигаются по кругу от партии к партии, чтобы не смешивать класс с очерёдностью хода.
                Tweak = s => { s.Specialization = true; for (int i = 0; i < s.Players.Count; i++) s.Players[i].StartClass = SpecClasses[(i + s.Seed) % SpecClasses.Length]; } },
            new Scenario { Name = "Специализация без износа", Players = 5,
                Tweak = s => { s.Specialization = true; s.Wear = false; for (int i = 0; i < s.Players.Count; i++) s.Players[i].StartClass = SpecClasses[(i + s.Seed) % SpecClasses.Length]; } },
            new Scenario { Name = "Без износа (сильные)", Tweak = s => { s.AiLevel = 2; s.Wear = false; } },
            new Scenario { Name = "С износом (сильные)", Tweak = s => s.AiLevel = 2 },
            new Scenario { Name = "«Рекорд», 30 раундов", Tweak = s => s.Mode = VictoryMode.Record },
            new Scenario { Name = "Короткая партия: 16 раундов", Tweak = s => s.Rounds = 16 },
            new Scenario { Name = "Длинная партия: 52 раунда", Tweak = s => s.Rounds = 52 },
            new Scenario { Name = "Без модулей (только карта и кубик)", Tweak = s => { s.Events = false; s.Deadlines = false; s.Broker = false; s.Fees = false; } },
            new Scenario { Name = "Лёгкий ИИ", Tweak = s => s.AiLevel = 0 },
            new Scenario { Name = "Проход портов включён", Tweak = s => s.PassPorts = true },
            new Scenario { Name = "Дуэль: 2 ИИ", Players = 2 },
            new Scenario { Name = "Шесть компаний", Players = 6 },
        };

        // ───────────────────────── сбор данных ─────────────────────────

        public sealed class CompanyRecord
        {
            public int Seat, AiLevel, Ships;
            public ShipClass StartClass;
            public long MaxDebt;
            public bool EverInsured;
            public Upgrade Upgrades;
            public long NetWorth, Money, MinMoney = long.MaxValue;
            public int Delivered, Late, RecordPoints;
            public int BoughtShipRound;       // 0 — не покупал
            public int Moves, EmptyMoves, SkippedTurns, StuckAtDestination;
            public bool Won;
            public readonly Dictionary<string, long> Costs = new Dictionary<string, long>();
            public readonly Dictionary<CargoType, (int n, long pay, long nodes)> Cargo = new Dictionary<CargoType, (int, long, long)>();
            public void Cost(string k, long v) => Costs[k] = (Costs.TryGetValue(k, out var x) ? x : 0) + v;
        }

        public sealed class GameRecord
        {
            public int Seed, Rounds, ShipTurns;
            public double Ms;
            public CompanyRecord[] Companies;
            public int HalfTimeLeader = -1, Winner, SoloRound;
            public long Margin;               // отрыв победителя от второго места (в стоимости или очках)
            public double MarginPct;
        }

        sealed class Recorder : AiDriver.IObserver
        {
            public readonly CompanyRecord[] C;
            public int HalfLeader = -1;
            readonly int _half;
            public Recorder(Game g)
            {
                C = g.Companies.Select(c => new CompanyRecord { Seat = c.Index, StartClass = c.Ships[0].Class, AiLevel = c.AiLevel }).ToArray();
                _half = g.Settings.Rounds / 2 + 1;
            }

            public void Tick(Game g)
            {
                foreach (var c in g.Companies)
                {
                    var r = C[c.Index];
                    r.MinMoney = Math.Min(r.MinMoney, c.Money);
                    r.MaxDebt = Math.Max(r.MaxDebt, c.Debt);
                    r.EverInsured |= c.Insured;
                }
                if (HalfLeader < 0 && g.Round >= _half) HalfLeader = g.Standings().First().Index;
                // Судно стоит в открытом порту назначения с грузом: значит, пришло, когда порт был закрыт.
                var s = g.ActiveShip;
                int port = g.Map.Nodes[s.Node].Port;
                if (port >= 0 && !g.PortClosed(port) && s.Holds.Any(h => h != null && h.To == port)) C[s.Owner].StuckAtDestination++;
            }

            public void PortActions(Game g, Company c, long delta, int bought, long upgrades)
            {
                var r = C[c.Index];
                if (bought > 0)
                {
                    if (r.BoughtShipRound == 0) r.BoughtShipRound = g.Round;
                    r.Cost("Покупка судов", bought * (long)Rules.ShipPrice); delta += bought * (long)Rules.ShipPrice;
                }
                if (upgrades > 0) { r.Cost("Модернизация", upgrades); delta += upgrades; }
                if (delta < 0) r.Cost("Брокер и ремонт", -delta);
            }

            public void Move(Game g, Ship ship, MapGraph.Move move, StepReport rep, long delta)
            {
                var r = C[ship.Owner];
                r.Moves++;
                // Груз в трюме на момент выхода: если доставка случилась, трюм уже пуст — смотрим по строкам отчёта.
                bool hadCargo = ship.HasCargo || rep.Lines.Any(IsDelivery);
                if (!hadCargo) r.EmptyMoves++;
                long known = 0;
                foreach (var l in rep.Lines)
                {
                    string key = KeyOf(l);
                    long v = CashOf(l);
                    switch (key)
                    {
                        case "rep.fuel": r.Cost("Топливо", v); known -= v; break;
                        case "rep.suez": r.Cost("Суэц", v); known -= v; break;
                        case "rep.panama": r.Cost("Панама", v); known -= v; break;
                        case "rep.redsea": r.Cost("Страховка Красное море", v); known -= v; break;
                        case "rep.portFee": r.Cost("Портовые сборы", v); known -= v; break;
                        case "rep.ets": r.Cost("ETS", v); known -= v; break;
                    }
                }
                _pendingKnown = known;
                _pendingDelta = delta;
                _pendingOwner = ship.Owner;
            }

            long _pendingKnown, _pendingDelta; int _pendingOwner = -1;

            public void Delivered(Game g, Ship ship, Contract c, long pay, bool late)
            {
                var r = C[ship.Owner];
                if (late) r.Late++; else r.Delivered++;
                var prev = r.Cargo.TryGetValue(c.Cargo, out var x) ? x : (0, 0L, 0L);
                r.Cargo[c.Cargo] = (prev.Item1 + 1, prev.Item2 + pay, prev.Item3 + c.Distance);
                if (_pendingOwner == ship.Owner) _pendingKnown += pay;
            }

            /// <summary>Остаток изменения денег за перемещение — это события на узлах.</summary>
            public void FlushMove()
            {
                if (_pendingOwner < 0) return;
                long ev = _pendingDelta - _pendingKnown;
                if (ev < 0) C[_pendingOwner].Cost("События (убытки)", -ev);
                else if (ev > 0) C[_pendingOwner].Cost("События (доход)", -ev);
                _pendingOwner = -1;
            }

            public void Choice(Game g, Ship ship, string id, int option, StepReport res, long delta)
            {
                if (delta != 0) C[ship.Owner].Cost(id == "sosCall" ? "SOS (доход)" : "Пираты", -delta);
            }

            public void Skipped(Game g, Ship ship) => C[ship.Owner].SkippedTurns++;

            static bool IsDelivery(LocText l) => KeyOf(l) == "rep.delivered";
            static string KeyOf(LocText l) => l.Key ?? l.Parts?.FirstOrDefault(p => p?.Key != null)?.Key;
            static long CashOf(LocText l)
            {
                var t = l.Key != null ? l : l.Parts?.FirstOrDefault(p => p?.Key != null);
                if (t?.Args == null) return 0;
                foreach (var a in t.Args) if (a is Cash c) return c.Value;
                return 0;
            }
        }

        public static GameRecord PlayOne(Scenario sc, int seed)
        {
            var sw = Stopwatch.StartNew();
            var g = new Game(AiDriver.Settings(sc.Players, seed, sc.Tweak));
            sc.Setup?.Invoke(g);
            var rec = new Recorder(g);
            int steps = 0;
            while (!g.IsOver)
            {
                if (++steps > AiDriver.MaxStepsPerGame) throw new InvalidOperationException($"зацикливание, seed {seed}");
                rec.Tick(g);
                AiDriver.PlayTurn(g, rec);
                rec.FlushMove();
            }
            var standings = g.Standings().ToList();
            foreach (var c in g.Companies)
            {
                var r = rec.C[c.Index];
                r.NetWorth = c.NetWorth; r.Money = c.Money; r.RecordPoints = c.RecordPoints;
                r.MinMoney = Math.Min(r.MinMoney, c.Money);
                r.Ships = c.Ships.Count;
                r.Upgrades = c.Ships.Aggregate(Upgrade.None, (a, s) => a | s.Upgrades);
                if (c.InterestPaid > 0) r.Cost("Проценты по кредиту", c.InterestPaid);
                if (c.PremiumsPaid > 0) r.Cost("Страховые взносы", c.PremiumsPaid);
                if (c.InsurancePaidOut > 0) r.Cost("Покрыто страховкой (не списано)", -c.InsurancePaidOut);
            }
            var w = standings[0];
            rec.C[w.Index].Won = true;
            var second = standings.Count > 1 ? standings[1] : w;
            long margin = standings.Count == 1 ? 0
                : g.Settings.Mode == VictoryMode.Record ? w.RecordPoints - second.RecordPoints
                : w.NetWorth - second.NetWorth;
            double basis = g.Settings.Mode == VictoryMode.Record ? Math.Max(1, w.RecordPoints) : Math.Max(1, w.NetWorth);
            return new GameRecord
            {
                Seed = seed, Rounds = g.Settings.Rounds, ShipTurns = steps, Ms = sw.Elapsed.TotalMilliseconds,
                Companies = rec.C, HalfTimeLeader = rec.HalfLeader, Winner = w.Index, Margin = margin, MarginPct = margin / basis,
                SoloRound = g.SoloRound
            };
        }

        // ───────────────────────── отчёт ─────────────────────────

        public static int Run(int gamesPerScenario, string scenarioFilter, string outFile)
        {
            var ci = CultureInfo.GetCultureInfo("ru-RU");
            var md = new StringBuilder();
            md.AppendLine("# Mircurius — симуляция баланса");
            md.AppendLine();
            md.AppendLine($"Партий на сценарий: {gamesPerScenario}. Все компании — ИИ (обычный, если не сказано иное). " +
                          "Seed партии = её номер, любую можно воспроизвести. Деньги — в тысячах $.");
            md.AppendLine();
            var total = Stopwatch.StartNew();

            foreach (var sc in Scenarios().Where(s => string.IsNullOrEmpty(scenarioFilter) || s.Name.IndexOf(scenarioFilter, StringComparison.OrdinalIgnoreCase) >= 0))
            {
                var recs = new GameRecord[gamesPerScenario];
                var sw = Stopwatch.StartNew();
                Parallel.For(0, gamesPerScenario, i => recs[i] = PlayOne(sc, i + 1));
                Console.WriteLine($"{sc.Name}: {gamesPerScenario} партий за {sw.Elapsed.TotalSeconds:0.0} с");
                Report(md, sc, recs, ci);
            }
            md.AppendLine($"_Время прогона: {total.Elapsed.TotalSeconds:0} с._");

            if (!string.IsNullOrEmpty(outFile))
            {
                File.WriteAllText(outFile, md.ToString(), new UTF8Encoding(false));
                Console.WriteLine("Отчёт: " + Path.GetFullPath(outFile));
            }
            else Console.WriteLine(md);
            return 0;
        }

        static string K(double v) => (v / 1000.0).ToString("#,0", CultureInfo.GetCultureInfo("ru-RU"));
        static string P(double v) => (v * 100).ToString("0.#", CultureInfo.InvariantCulture) + "%";
        static string F(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);

        static double Pct(IEnumerable<double> xs, double q)
        {
            var a = xs.OrderBy(x => x).ToArray();
            if (a.Length == 0) return 0;
            return a[Math.Min(a.Length - 1, (int)(q * a.Length))];
        }

        static void Report(StringBuilder md, Scenario sc, GameRecord[] games, CultureInfo ci)
        {
            var all = games.SelectMany(g => g.Companies).ToList();
            int n = games.Length, players = sc.Players;
            var probe = AiDriver.Settings(players, 0, sc.Tweak);
            bool record = probe.Mode == VictoryMode.Record;

            md.AppendLine("## " + sc.Name);
            md.AppendLine();
            md.AppendLine("| Показатель | Значение |");
            md.AppendLine("|---|---|");
            md.AppendLine($"| Раундов / ходов судов за партию | {probe.Rounds} / {F(games.Average(g => g.ShipTurns))} |");
            md.AppendLine($"| Время расчёта партии | {F(games.Average(g => g.Ms))} мс |");
            md.AppendLine($"| Стоимость компании в конце: медиана (p10…p90) | {K(Pct(all.Select(c => (double)c.NetWorth), 0.5))} ({K(Pct(all.Select(c => (double)c.NetWorth), 0.1))}…{K(Pct(all.Select(c => (double)c.NetWorth), 0.9))}) |");
            md.AppendLine($"| Стоимость победителя, в среднем | {K(all.Where(c => c.Won).Average(c => (double)c.NetWorth))} |");
            md.AppendLine($"| Закончили беднее стартовых 1 500 | {P(all.Count(c => c.NetWorth < Rules.StartMoney) / (double)all.Count)} |");
            md.AppendLine($"| Уходили в минус хотя бы раз | {P(all.Count(c => c.MinMoney < 0) / (double)all.Count)} |");
            md.AppendLine($"| Доставок на компанию (в срок + с опозданием) | {F(all.Average(c => c.Delivered))} + {F(all.Average(c => c.Late))} |");
            md.AppendLine($"| Доля опозданий | {P(all.Sum(c => c.Late) / Math.Max(1.0, all.Sum(c => c.Delivered + c.Late)))} |");
            md.AppendLine($"| Ходов порожняком | {P(all.Sum(c => c.EmptyMoves) / Math.Max(1.0, all.Sum(c => c.Moves)))} |");
            md.AppendLine($"| Пропущено ходов (события) на компанию | {F(all.Average(c => c.SkippedTurns))} |");
            int buyers = all.Count(c => c.BoughtShipRound > 0);
            md.AppendLine($"| Купили второе судно | {P(buyers / (double)all.Count)}" +
                          (buyers > 0 ? $", в среднем в раунде {F(all.Where(c => c.BoughtShipRound > 0).Average(c => c.BoughtShipRound))}" : "") + " |");
            if (buyers > 0 && buyers < all.Count)
                md.AppendLine($"| Побед: с двумя судами / с одним | {P(all.Where(c => c.BoughtShipRound > 0).Average(c => c.Won ? 1.0 : 0))} / {P(all.Where(c => c.BoughtShipRound == 0).Average(c => c.Won ? 1.0 : 0))} |");
            md.AppendLine($"| Лидер середины партии побеждает | {P(games.Count(g => g.HalfTimeLeader == g.Winner) / (double)n)} (случайно было бы {P(1.0 / players)}) |");
            md.AppendLine($"| Отрыв победителя от второго | медиана {P(Pct(games.Select(g => g.MarginPct), 0.5))}" + (record ? $" ({F(Pct(games.Select(g => (double)g.Margin), 0.5))} очк.)" : "") + $", ничьих {games.Count(g => g.Margin == 0)} |");
            md.AppendLine($"| Выгрузка после открытия порта (судно пришло, когда порт был закрыт) | {all.Sum(c => c.StuckAtDestination)} раз за {n} партий |");
            if (record) md.AppendLine($"| Очки «Рекорда»: в среднем / у победителя | {F(all.Average(c => c.RecordPoints))} / {F(all.Where(c => c.Won).Average(c => c.RecordPoints))} |");
            md.AppendLine($"| Судов в конце, в среднем | {F(all.Average(c => c.Ships))} (три судна у {P(all.Count(c => c.Ships >= 3) / (double)all.Count)}) |");
            md.AppendLine($"| Модернизация: трюм / скорость / СПГ | {P(all.Count(c => (c.Upgrades & Upgrade.ExtraHold) != 0) / (double)all.Count)} / {P(all.Count(c => (c.Upgrades & Upgrade.FastEngine) != 0) / (double)all.Count)} / {P(all.Count(c => (c.Upgrades & Upgrade.EcoEngine) != 0) / (double)all.Count)} |");
            md.AppendLine($"| Брали кредит / страховались | {P(all.Count(c => c.MaxDebt > 0) / (double)all.Count)} / {P(all.Count(c => c.EverInsured) / (double)all.Count)} |");
            if (probe.Mode == VictoryMode.Solo)
            {
                var done = games.Where(g => g.SoloRound > 0).ToList();
                md.AppendLine($"| «Соло»: цель {K(Rules.SoloTarget)} достигнута | {P(done.Count / (double)n)}" +
                              (done.Count > 0 ? $", медиана {F(Pct(done.Select(g => (double)g.SoloRound), 0.5))} раунда (p10…p90 {F(Pct(done.Select(g => (double)g.SoloRound), 0.1))}…{F(Pct(done.Select(g => (double)g.SoloRound), 0.9))})" : "") + " |");
            }
            md.AppendLine();

            if (all.Select(c => c.AiLevel).Distinct().Count() > 1)
            {
                string[] names = { "лёгкий", "обычный", "сильный" };
                md.AppendLine("**Победы по уровню ИИ:** " + string.Join(" · ", all.GroupBy(c => c.AiLevel).OrderBy(gr => gr.Key)
                    .Select(gr => $"{names[gr.Key]} {P(gr.Average(c => c.Won ? 1.0 : 0))} (стоимость, медиана {K(Pct(gr.Select(c => (double)c.NetWorth), 0.5))})")));
                md.AppendLine();
            }

            // Победы по месту за столом.
            if (players > 1)
            {
                md.Append("**Победы по очерёдности хода** (ожидается " + P(1.0 / players) + "): ");
                md.AppendLine(string.Join(" · ", Enumerable.Range(0, players).Select(s => $"{s + 1}-й {P(games.Count(g => g.Winner == s) / (double)n)}")));
                md.AppendLine();
            }

            if (probe.Specialization)
            {
                md.AppendLine("**По классу стартового судна:**");
                md.AppendLine();
                md.AppendLine("| Класс | Побед | Стоимость, медиана | Доставок | Порожняком |");
                md.AppendLine("|---|---|---|---|---|");
                foreach (var grp in all.GroupBy(c => c.StartClass).OrderByDescending(gr => gr.Average(c => c.Won ? 1.0 : 0)))
                    md.AppendLine($"| {grp.Key} | {P(grp.Average(c => c.Won ? 1.0 : 0))} | {K(Pct(grp.Select(c => (double)c.NetWorth), 0.5))} | {F(grp.Average(c => c.Delivered + c.Late))} | {P(grp.Sum(c => c.EmptyMoves) / Math.Max(1.0, grp.Sum(c => c.Moves)))} |");
                md.AppendLine();
            }

            // Грузы.
            md.AppendLine("**Грузы:**");
            md.AppendLine();
            md.AppendLine("| Груз | Доля доставок | Средняя оплата | За узел |");
            md.AppendLine("|---|---|---|---|");
            var cargoTotals = CargoInfo.All.Select(t => (t, n: all.Sum(c => c.Cargo.TryGetValue(t, out var x) ? x.n : 0),
                pay: all.Sum(c => c.Cargo.TryGetValue(t, out var x) ? x.pay : 0), nodes: all.Sum(c => c.Cargo.TryGetValue(t, out var x) ? x.nodes : 0))).ToList();
            int deliveries = Math.Max(1, cargoTotals.Sum(x => x.n));
            foreach (var x in cargoTotals)
                md.AppendLine($"| {x.t} | {P(x.n / (double)deliveries)} | {K(x.n == 0 ? 0 : x.pay / (double)x.n)} | {K(x.nodes == 0 ? 0 : x.pay / (double)x.nodes)} |");
            md.AppendLine();

            // Расходы.
            md.AppendLine("**Деньги на компанию за партию:**");
            md.AppendLine();
            md.AppendLine("| Статья | Среднее |");
            md.AppendLine("|---|---|");
            md.AppendLine($"| Выручка за доставки | +{K(all.Average(c => (double)c.Cargo.Values.Sum(v => v.pay)))} |");
            foreach (var key in all.SelectMany(c => c.Costs.Keys).Distinct().OrderByDescending(k => all.Average(c => c.Costs.TryGetValue(k, out var v) ? (double)v : 0)))
            {
                double avg = all.Average(c => c.Costs.TryGetValue(key, out var v) ? (double)v : 0);
                md.AppendLine($"| {key} | {(avg > 0 ? "−" : "+")}{K(Math.Abs(avg))} |");
            }
            md.AppendLine();
        }
    }
}
