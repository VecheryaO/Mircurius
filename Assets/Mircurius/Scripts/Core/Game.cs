using System;
using System.Collections.Generic;
using System.Linq;

namespace Mircurius.Core
{
    public static class Rules
    {
        public const long StartMoney = 1_500_000;
        public const long ShipPrice = 2_500_000;
        public const int MaxShips = 2;
        public const int FuelPerStep = 6_000;
        public const int RatePerNode = 22_000;
        public const int SuezFee = 150_000;
        public const int PanamaFee = 120_000;
        public const int EuEtsFee = 40_000;
        public const int BrokerFee = 20_000;
        public const int RedSeaInsurance = 120_000;
        public const int ContractsPerPort = 3;
        public const int MinContractDistance = 5;
        public static readonly DateTime StartDate = new DateTime(2026, 1, 5);
        public const int DaysPerRound = 14;
    }

    public enum GlobalEffect { PanamaDrought, RedSeaRisk, SuezBlocked, FuelSpike, FuelDrop, CargoBoom, PortClosed }

    public sealed class ActiveEffect
    {
        public GlobalEffect Type;
        public int UntilRound;      // включительно
        public CargoType Cargo;     // для CargoBoom
        public int Port = -1;       // для PortClosed
        public LocText Title;
    }

    public sealed class StepReport
    {
        public readonly List<LocText> Lines = new List<LocText>();
        public LocText EventTitle, EventText;
        public bool EventIsBad;
        public void Add(LocText s) => Lines.Add(s);
        public void Add(string key, params object[] args) => Lines.Add(new LocText(key, args));
    }

    /// <summary>Состояние партии и все правила. Чистый C#, без Unity.</summary>
    public sealed class Game
    {
        public readonly GameSettings Settings;
        public readonly MapGraph Map;
        public readonly List<Company> Companies = new List<Company>();
        public readonly List<Contract>[] Market;
        public readonly List<ActiveEffect> Effects = new List<ActiveEffect>();
        public readonly List<LogEntry> Log = new List<LogEntry>();
        public readonly Random Rng;

        public int Round { get; private set; } = 1;
        public int CurrentCompany { get; private set; }
        public int CurrentShip { get; private set; }
        public bool IsOver { get; private set; }
        public int LastRoll { get; private set; }

        public event Action<LogEntry> Logged;

        int _nextContractId = 1, _nextShipId = 1;
        int[][] _portDist;          // [порт][узел] — с учётом текущих блокировок
        int _portDistRound = -1;
        int[][] _baseDist;          // [порт][узел] — круглогодичные линии, для расчёта ставок

        /// <summary>Число имён судов в таблицах локализации (ship.0 … ship.N-1).</summary>
        public const int ShipNameCount = 20;

        public Game(GameSettings settings)
        {
            Settings = settings;
            Rng = new Random(settings.Seed);
            Map = new MapGraph();
            Market = new List<Contract>[WorldData.Ports.Length];
            for (int i = 0; i < Market.Length; i++) Market[i] = new List<Contract>();

            var names = Enumerable.Range(0, ShipNameCount).OrderBy(_ => Rng.Next()).ToList();
            var startPorts = Enumerable.Range(0, WorldData.Ports.Length)
                .Where(p => WorldData.Ports[p].Size >= 2).OrderBy(_ => Rng.Next()).ToList();

            for (int i = 0; i < settings.Players.Count; i++)
            {
                var ps = settings.Players[i];
                var c = new Company { Index = i, Name = ps.Name, IsAI = ps.IsAI, Money = Rules.StartMoney };
                var ship = new Ship
                {
                    Id = _nextShipId++, NameIndex = names[i % names.Count], Owner = i,
                    Class = settings.Specialization ? ps.StartClass : ShipClass.Universal,
                    Node = Map.PortNode[startPorts[i % startPorts.Count]]
                };
                c.Ships.Add(ship);
                Companies.Add(c);
            }

            for (int p = 0; p < Market.Length; p++) RefillMarket(p);
            AddLog(-1, LogKind.News, new LocText("log.start", new DateArg(Date)));
        }

        // ───────────────────────── время и сезоны ─────────────────────────

        public DateTime Date => Rules.StartDate.AddDays((Round - 1) * Rules.DaysPerRound);

        public string DateLabel => Loc.Date(Date);

        /// <summary>Дата-аргумент для LocText: форматируется на языке момента показа.</summary>
        public readonly struct DateArg
        {
            readonly DateTime _d;
            public DateArg(DateTime d) { _d = d; }
            public override string ToString() => Loc.Date(_d);
        }

        public bool NsrOpen => Date.Month >= 7 && Date.Month <= 10;

        public Company Active => Companies[CurrentCompany];
        public Ship ActiveShip => Active.Ships[CurrentShip];

        // ───────────────────────── блокировки и расстояния ─────────────────────────

        public bool Has(GlobalEffect t) => Effects.Any(e => e.Type == t);
        public bool PortClosed(int port) => Effects.Any(e => e.Type == GlobalEffect.PortClosed && e.Port == port);

        public bool EdgeBlocked(MapEdge e)
        {
            if (e.Tag == "nsr" && !NsrOpen) return true;
            if (e.Tag == "suez" && Has(GlobalEffect.SuezBlocked)) return true;
            return false;
        }

        public int PortDistance(int port, int node)
        {
            if (_portDistRound != Round || _portDist == null)
            {
                _portDist = new int[WorldData.Ports.Length][];
                for (int p = 0; p < _portDist.Length; p++) _portDist[p] = Map.Bfs(Map.PortNode[p], EdgeBlocked);
                _portDistRound = Round;
            }
            return _portDist[port][node];
        }

        // ───────────────────────── биржа контрактов ─────────────────────────

        static readonly Dictionary<string, CargoType> PortSpecialty = new Dictionary<string, CargoType>
        {
            { "DXB", CargoType.Oil }, { "JED", CargoType.Oil }, { "NVS", CargoType.Oil }, { "MMK", CargoType.Oil },
            { "SSZ", CargoType.Bulk }, { "SYD", CargoType.Bulk }, { "DUR", CargoType.Bulk }, { "VVO", CargoType.Bulk },
            { "YOK", CargoType.RoRo }, { "PUS", CargoType.RoRo }, { "HAM", CargoType.RoRo },
            { "CMB", CargoType.Reefer }, { "LOS", CargoType.Oil }, { "ONX", CargoType.Reefer },
        };

        public void RefillMarket(int port)
        {
            var list = Market[port];
            int guard = 0;
            while (list.Count < Rules.ContractsPerPort && guard++ < 50)
            {
                var c = MakeContract(port);
                if (c != null) list.Add(c);
            }
        }

        Contract MakeContract(int from)
        {
            if (_baseDist == null)
            {
                _baseDist = new int[WorldData.Ports.Length][];
                for (int p = 0; p < _baseDist.Length; p++) _baseDist[p] = Map.Bfs(Map.PortNode[p], e => e.Tag == "nsr");
            }
            var candidates = new List<(int port, int dist, float w)>();
            for (int p = 0; p < WorldData.Ports.Length; p++)
            {
                if (p == from) continue;
                int d = _baseDist[from][Map.PortNode[p]];
                if (d == int.MaxValue || d < Rules.MinContractDistance) continue;
                candidates.Add((p, d, WorldData.Ports[p].Size));
            }
            if (candidates.Count == 0) return null;
            float total = candidates.Sum(c => c.w);
            float r = (float)Rng.NextDouble() * total;
            var pick = candidates[0];
            foreach (var c in candidates) { r -= c.w; if (r <= 0) { pick = c; break; } }

            var cargo = RollCargo(from);
            float mult = CargoInfo.RateMult(cargo) * (0.85f + 0.35f * (float)Rng.NextDouble());
            mult *= 1f + 0.05f * WorldData.Ports[from].Size;
            if (Effects.Any(e => e.Type == GlobalEffect.CargoBoom && (e.Cargo == cargo ||
                (e.Cargo == CargoType.Container && cargo == CargoType.Reefer)))) mult *= 1.4f;
            int pay = (int)(pick.dist * Rules.RatePerNode * mult / 1000f) * 1000;

            return new Contract
            {
                Id = _nextContractId++, Cargo = cargo, From = from, To = pick.port, Pay = pay,
                Distance = pick.dist,
                DeadlineTurns = (int)Math.Ceiling(pick.dist / 2.5) + 2,
            };
        }

        CargoType RollCargo(int port)
        {
            if (PortSpecialty.TryGetValue(WorldData.Ports[port].Id, out var spec) && Rng.NextDouble() < 0.45) return spec;
            double r = Rng.NextDouble();
            if (r < 0.40) return CargoType.Container;
            if (r < 0.58) return CargoType.Oil;
            if (r < 0.76) return CargoType.Bulk;
            if (r < 0.88) return CargoType.RoRo;
            return CargoType.Reefer;
        }

        /// <summary>Сколько стоит взять контракт (брокер). -1 — нельзя.</summary>
        public int TakeCost(Ship ship, Contract c, out string reason)
        {
            reason = null;
            int port = Map.Nodes[ship.Node].Port;
            if (port < 0 || port != c.From) { reason = Loc.T("err.notInPort"); return -1; }
            if (PortClosed(port)) { reason = Loc.T("err.portClosed"); return -1; }
            if (ship.FreeHolds == 0) { reason = Loc.T("err.holdsFull"); return -1; }
            if (Settings.Specialization && !CargoInfo.CanCarry(ship.Class, c.Cargo))
            { reason = Loc.F("err.wrongClass", CargoInfo.ClassName(ship.Class)); return -1; }
            if (!Settings.Broker) return 0;
            return Market[port].IndexOf(c) == 0 ? 0 : Rules.BrokerFee;
        }

        public bool TakeContract(Ship ship, Contract c)
        {
            int cost = TakeCost(ship, c, out _);
            if (cost < 0) return false;
            var comp = Companies[ship.Owner];
            if (cost > 0) Spend(comp, cost);
            int slot = ship.Holds[0] == null ? 0 : 1;
            ship.Holds[slot] = c;
            c.TurnsElapsed = 0;
            Market[c.From].Remove(c);
            RefillMarket(c.From);
            var line = new LocText("log.take", comp.Name, ship.NameL, CargoL(c.Cargo), PortL(c.From), PortL(c.To), new Cash(c.Pay));
            AddLog(comp.Index, LogKind.Info, cost > 0 ? LocText.Concat(line, new LocText("log.take.broker", new Cash(cost))) : line);
            return true;
        }

        public bool CanBuyShip(Company c, out string reason)
        {
            reason = null;
            if (c.Ships.Count(s => !s.Sunk) >= Rules.MaxShips) { reason = Loc.T("err.fleetMax"); return false; }
            if (c.Money < Rules.ShipPrice) { reason = Loc.F("err.needMoney", new Cash(Rules.ShipPrice)); return false; }
            var at = Map.Nodes[ActiveShip.Node];
            if (at.Port < 0 || CurrentCompanyIs(c) == false) { reason = Loc.T("err.buyOnlyInPort"); return false; }
            return true;
        }

        bool CurrentCompanyIs(Company c) => Companies[CurrentCompany] == c;

        public Ship BuyShip(Company c, ShipClass cls)
        {
            if (!CanBuyShip(c, out _)) return null;
            Spend(c, Rules.ShipPrice);
            var used = new HashSet<int>(Companies.SelectMany(x => x.Ships).Select(s => s.NameIndex));
            int name = Enumerable.Range(0, ShipNameCount).Where(n => !used.Contains(n)).DefaultIfEmpty(-1).First();
            var ship = new Ship
            {
                Id = _nextShipId++, NameIndex = name, Owner = c.Index, Node = ActiveShip.Node,
                Class = Settings.Specialization ? cls : ShipClass.Universal
            };
            c.Ships.Add(ship);
            AddLog(c.Index, LogKind.Money, new LocText("log.buy", c.Name, ship.NameL, new LocText("class." + ship.Class), new Cash(Rules.ShipPrice)));
            return ship;
        }

        public bool CanReroll(Ship ship) =>
            Settings.Broker && Map.Nodes[ship.Node].Port >= 0 && !PortClosed(Map.Nodes[ship.Node].Port);

        public void BrokerReroll(Ship ship)
        {
            int port = Map.Nodes[ship.Node].Port;
            if (port < 0) return;
            var comp = Companies[ship.Owner];
            Spend(comp, Rules.BrokerFee);
            Market[port].Clear();
            RefillMarket(port);
            AddLog(comp.Index, LogKind.Info, new LocText("log.reroll", comp.Name, PortL(port)));
        }

        // ───────────────────────── ход ─────────────────────────

        /// <summary>Начало хода судна. Возвращает false, если судно пропускает ход.</summary>
        public bool BeginShipTurn(StepReport rep)
        {
            var ship = ActiveShip;
            foreach (var h in ship.Holds) if (h != null) h.TurnsElapsed++;
            if (ship.Sunk) return false;
            if (ship.SkipTurns > 0)
            {
                ship.SkipTurns--;
                var skip = new LocText("rep.skip", ship.NameL);
                rep.Add(ship.SkipTurns > 0 ? LocText.Concat(skip, new LocText("rep.skipMore", ship.SkipTurns)) : skip);
                return false;
            }
            return true;
        }

        public int RollDice()
        {
            var ship = ActiveShip;
            LastRoll = Rng.Next(1, 7) + ship.RollBonus;
            ship.RollBonus = 0;
            return LastRoll;
        }

        public List<MapGraph.Move> Destinations(Ship ship, int steps) => Map.Destinations(ship.Node, steps, EdgeBlocked);

        /// <summary>Перемещение по выбранному пути + все последствия прибытия.</summary>
        public StepReport ApplyMove(Ship ship, MapGraph.Move move)
        {
            var rep = new StepReport();
            var comp = Companies[ship.Owner];
            int steps = move.Path.Count - 1;

            float fuelMult = 1f;
            if (Has(GlobalEffect.FuelSpike)) fuelMult *= 1.6f;
            if (Has(GlobalEffect.FuelDrop)) fuelMult *= 0.7f;
            long fuel = (long)(steps * Rules.FuelPerStep * fuelMult);
            if (fuel > 0) { Spend(comp, fuel); rep.Add("rep.fuel", new Cash(fuel)); }

            foreach (int ei in move.PathEdges)
            {
                var e = Map.Edges[ei];
                if (e.Tag == "suez") { Spend(comp, Rules.SuezFee); rep.Add("rep.suez", new Cash(Rules.SuezFee)); }
                if (e.Tag == "panama")
                {
                    long fee = Has(GlobalEffect.PanamaDrought) ? (long)(Rules.PanamaFee * 2.5f) : Rules.PanamaFee;
                    Spend(comp, fee); rep.Add("rep.panama", new Cash(fee));
                }
            }
            if (Has(GlobalEffect.RedSeaRisk) && move.Path.Skip(1).Any(n => Map.Nodes[n].Key == "BAB"))
            {
                Spend(comp, Rules.RedSeaInsurance);
                rep.Add("rep.redsea", new Cash(Rules.RedSeaInsurance));
            }

            ship.Node = move.End;
            var node = Map.Nodes[move.End];
            if (node.Port >= 0) ArriveAtPort(ship, node.Port, rep);
            else if (node.Kind == NodeKind.Event && Settings.Events) DrawEvent(ship, rep);

            return rep;
        }

        void ArriveAtPort(Ship ship, int port, StepReport rep)
        {
            var comp = Companies[ship.Owner];
            var pd = WorldData.Ports[port];
            if (PortClosed(port))
            {
                rep.Add("rep.portClosed", PortL(port));
                return;
            }
            if (Settings.Fees)
            {
                Spend(comp, pd.Fee); rep.Add("rep.portFee", PortL(port), new Cash(pd.Fee));
                if (pd.Eu) { Spend(comp, Rules.EuEtsFee); rep.Add("rep.ets", new Cash(Rules.EuEtsFee)); }
            }
            for (int i = 0; i < ship.Holds.Length; i++)
            {
                var c = ship.Holds[i];
                if (c == null || c.To != port) continue;
                ship.Holds[i] = null;
                float k = 1f;
                bool late = Settings.Deadlines && c.IsLate;
                if (late) k = Math.Max(0.3f, 1f - 0.1f * (c.TurnsElapsed - c.DeadlineTurns));
                if (Settings.Specialization && ship.Class == ShipClass.Universal) k *= 0.85f;
                long pay = (long)(c.Pay * k);
                Earn(comp, pay);
                if (late) comp.DeliveredLate++; else comp.Delivered++;
                var msg = new LocText("rep.delivered", CargoL(c.Cargo), PortL(c.From), new Cash(pay));
                if (late) msg = LocText.Concat(msg, new LocText("rep.late"));
                rep.Add(msg);
                AddLog(comp.Index, late ? LogKind.Money : LogKind.Good, new LocText("log.shipMsg", comp.Name, ship.NameL, msg));
            }
        }

        // ───────────────────────── события ─────────────────────────

        void DrawEvent(Ship ship, StepReport rep)
        {
            var comp = Companies[ship.Owner];
            var n = Map.Nodes[ship.Node];
            bool cold = n.Lat > 55 || n.Lat < -45;
            bool pirateZone = (n.Lat > -5 && n.Lat < 15) && ((n.Lon > -12 && n.Lon < 12) || (n.Lon > 40 && n.Lon < 62));
            int roll = Rng.Next(16);

            void Ev(string id, bool bad, int skip = 0, long money = 0, int bonus = 0)
            {
                var title = new LocText($"ev.{id}.title");
                rep.EventTitle = title; rep.EventText = new LocText($"ev.{id}.text"); rep.EventIsBad = bad;
                if (skip > 0) ship.SkipTurns += skip;
                if (money < 0) Spend(comp, -money); else if (money > 0) Earn(comp, money);
                ship.RollBonus += bonus;
                var parts = new List<LocText> { title };
                if (skip > 0) parts.Add(new LocText("fx.skip", skip));
                if (money > 0) parts.Add(new LocText("fx.plus", new Cash(money)));
                if (money < 0) parts.Add(new LocText("fx.minus", new Cash(-money)));
                if (bonus > 0) parts.Add(new LocText("fx.bonus", bonus));
                var summary = LocText.Concat(parts.ToArray());
                rep.Add("rep.event", summary);
                AddLog(comp.Index, bad ? LogKind.Bad : LogKind.Good, new LocText("log.shipMsg", comp.Name, ship.NameL, summary));
            }

            if (pirateZone && roll < 4)
            {
                if (ship.HasCargo) Ev("pirates", true, 1, -90_000);
                else Ev("piratesGone", false);
                return;
            }
            if (cold && roll < 5)
            {
                Ev("ice", true, 1, -25_000);
                return;
            }
            switch (roll)
            {
                case 0: Ev("storm", true, 1, -30_000); break;
                case 1: Ev("sos", false, 1, 20_000); break;
                case 2: Ev("engine", true, 1, -40_000); break;
                case 3: Ev("current", false, 0, 0, 2); break;
                case 4: Ev("cyber", true, 1); break;
                case 5:
                    if (ship.HasCargo) Ev("inspection", true, 1);
                    else Ev("quiet", false);
                    break;
                case 6: Ev("fog", true, 1); break;
                case 7: Ev("medevac", true, 1); break;
                case 8:
                    if (ship.HasCargo) Ev("cargoShift", true, 0, -35_000);
                    else Ev("drill", false);
                    break;
                case 9: Ev("eco", false, 0, 30_000); break;
                case 10: Ev("forecast", false, 0, 0, 1); break;
                case 11: Ev("container", true, 1, -50_000); break;
                case 12: Ev("spot", false, 0, 45_000); break;
                case 13: Ev("satcom", true, 1); break;
                case 14: Ev("navy", true, 1); break;
                default: Ev("wind", false, 0, 0, 1); break;
            }
        }

        // ───────────────────────── очередность ─────────────────────────

        /// <summary>Закончить ход текущего судна. Возвращает true, если начался новый раунд.</summary>
        public bool EndShipTurn()
        {
            if (IsOver) return false;
            CurrentShip++;
            if (CurrentShip < Active.Ships.Count) return false;
            CurrentShip = 0;
            CurrentCompany++;
            if (CurrentCompany < Companies.Count) return false;
            CurrentCompany = 0;
            Round++;
            if (Round > Settings.Rounds) { Round = Settings.Rounds; FinishGame(); return false; }
            StartRound();
            return true;
        }

        void StartRound()
        {
            Effects.RemoveAll(e => e.UntilRound < Round);
            if (Date.Month == 7 && (Round == 1 || Rules.StartDate.AddDays((Round - 2) * Rules.DaysPerRound).Month == 6))
                AddLog(-1, LogKind.News, new LocText("news.nsrOpen"));
            if (Date.Month == 11 && Rules.StartDate.AddDays((Round - 2) * Rules.DaysPerRound).Month == 10)
                AddLog(-1, LogKind.News, new LocText("news.nsrClosed"));
            if (Settings.Events && Round % 3 == 0) DrawNews();
        }

        void DrawNews()
        {
            int r = Rng.Next(11);
            ActiveEffect E(GlobalEffect t, int rounds, LocText title) =>
                new ActiveEffect { Type = t, UntilRound = Round + rounds - 1, Title = title };
            ActiveEffect fx = null;
            LocText text;
            switch (r)
            {
                case 0: fx = E(GlobalEffect.PanamaDrought, 4, new LocText("news.panama.title")); text = new LocText("news.panama"); break;
                case 1: fx = E(GlobalEffect.RedSeaRisk, 4, new LocText("news.redsea.title")); text = new LocText("news.redsea", new Cash(Rules.RedSeaInsurance)); break;
                case 2: fx = E(GlobalEffect.SuezBlocked, 2, new LocText("news.suez.title")); text = new LocText("news.suez"); break;
                case 3: fx = E(GlobalEffect.FuelSpike, 3, new LocText("news.fuelUp.title")); text = new LocText("news.fuelUp"); break;
                case 4: fx = E(GlobalEffect.FuelDrop, 3, new LocText("news.fuelDown.title")); text = new LocText("news.fuelDown"); break;
                case 5: fx = E(GlobalEffect.CargoBoom, 4, new LocText("news.boomContainer.title")); fx.Cargo = CargoType.Container; text = new LocText("news.boomContainer"); break;
                case 6: fx = E(GlobalEffect.CargoBoom, 4, new LocText("news.boomOil.title")); fx.Cargo = CargoType.Oil; text = new LocText("news.boomOil"); break;
                case 7: fx = E(GlobalEffect.CargoBoom, 4, new LocText("news.boomBulk.title")); fx.Cargo = CargoType.Bulk; text = new LocText("news.boomBulk"); break;
                case 8:
                    {
                        int p = Rng.Next(WorldData.Ports.Length);
                        fx = E(GlobalEffect.PortClosed, 2, new LocText("news.strike.title", PortL(p))); fx.Port = p;
                        text = new LocText("news.strike", PortL(p));
                        break;
                    }
                case 9:
                    {
                        int p = Rng.Next(WorldData.Ports.Length);
                        fx = E(GlobalEffect.PortClosed, 1, new LocText("news.cyber.title", PortL(p))); fx.Port = p;
                        text = new LocText("news.cyber", PortL(p));
                        break;
                    }
                default: text = new LocText("news.calm"); break;
            }
            if (fx != null) Effects.Add(fx);
            if (fx != null && fx.Type == GlobalEffect.CargoBoom)
                for (int p = 0; p < Market.Length; p++) { Market[p].Clear(); RefillMarket(p); }
            AddLog(-1, LogKind.News, text);
        }

        void FinishGame()
        {
            IsOver = true;
            var w = Winner();
            AddLog(-1, LogKind.News, new LocText("log.over", w.Name));
        }

        public void ForceFinish() { if (!IsOver) FinishGame(); }

        public IEnumerable<Company> Standings() => Settings.Mode == VictoryMode.Record
            ? Companies.OrderByDescending(c => c.Delivered).ThenByDescending(c => c.NetWorth)
            : Companies.OrderByDescending(c => c.NetWorth).ThenByDescending(c => c.Delivered);

        public Company Winner() => Standings().First();

        // ───────────────────────── утилиты ─────────────────────────

        public static string PortName(int p) => Loc.T("port." + WorldData.Ports[p].Id);
        public static LocText PortL(int p) => new LocText("port." + WorldData.Ports[p].Id);
        public static LocText CargoL(CargoType t) => new LocText("cargo." + t);

        void Spend(Company c, long v) { c.Money -= v; c.Expenses += v; }
        void Earn(Company c, long v) { c.Money += v; c.Revenue += v; }

        public void AddLog(int company, LogKind kind, LocText text)
        {
            var e = new LogEntry(Round, company, kind, text);
            Log.Add(e);
            Logged?.Invoke(e);
        }
    }
}
