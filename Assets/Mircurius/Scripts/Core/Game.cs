using System;
using System.Collections.Generic;
using System.Linq;

namespace Mircurius.Core
{
    public static class Rules
    {
        public const long StartMoney = 1_500_000;
        public const long ShipPrice = 2_500_000;
        public const int MaxShips = 3;
        public const int MaxShipsFree = 2;      // без полной версии
        // 1.4.0: топливо и ставка — за пройденные мили (раньше — за узел, в среднем 321 миля).
        public const int FuelPer100Nm = 1_870;
        public const int RatePer100Nm = 6_850;
        public const int SuezFee = 150_000;
        public const int PanamaFee = 120_000;
        public const int EuEtsFee = 40_000;
        public const int BrokerFee = 20_000;
        public const int RedSeaInsurance = 120_000;
        public const int ContractsPerPort = 3;
        /// <summary>
        /// Оплата универсала при специализации, % от ставки. Подобрано симуляцией (Tests/balance-report.md):
        /// при 85% универсал выигрывал чаще профильных судов — он возит всё и не ходит порожняком.
        /// </summary>
        public const int UniversalPayPct = 85;
        public const int MinContractNm = 1_600;
        public static readonly DateTime StartDate = new DateTime(2026, 1, 5);
        public const int DaysPerRound = 14;

        // ── v1.1: модернизация, финансы, «Соло» ──
        // Цены подобраны экспериментом «подарок» (dotnet run … -- value): окупаемость каждой — около 17–19 раундов.
        public const int UpgradeHoldPrice = 500_000;   // третий трюм
        public const int UpgradeFastPrice = 1_200_000; // скоростной двигатель: +1 к каждому броску
        public const int UpgradeEcoPrice = 300_000;    // двигатель на СПГ: топливо −40%, без углеродного сбора ЕС
        public const int EcoFuelPct = 60;
        public const long LoanStep = 500_000;
        public const long MaxDebt = 2_000_000;
        public const int LoanInterestPct = 1;          // за раунд (две недели)
        public const int InsurancePerShip = 2_500;     // взнос за судно за раунд
        public const long SoloTarget = 5_000_000;      // цель режима «Соло»
        /// <summary>Сценарий «Арктическое лето»: партия начинается 15 июня (5 января + 161 день), СМП открывается в 3-м раунде.</summary>
        public const int ArcticStartOffsetDays = 161;

        // ── v1.3: терминалы, выгодные фрахты, тактические карты ──
        // Терминал окупается примерно за 10 раундов: 70% цены остаётся в стоимости компании.
        public const int TerminalBasePrice = 500_000, TerminalSizePrice = 250_000;
        public const int TerminalValuePct = 70;
        public const int TerminalFeeBase = 15_000, TerminalFeeSize = 15_000;
        public const int TerminalIncomeBase = 6_000, TerminalIncomeSize = 12_000;
        public const int MaxTerminals = 4;
        public const int HandSize = 3;
        public const int HotPayPct = 150, HotLifeRounds = 6, MaxHot = 2;
        public const int RushPayPct = 200, RushPayPctNoDeadlines = 150;

        // ── v1.3.4: бесплатная версия — деньги за видео в партии против ИИ ──
        public const long AdBonus = 150_000;           // 10% стартового капитала
        public const int AdBonusEvery = 5;             // не чаще раза в 5 раундов

        // ── v1.3.5: умения классов, новые модернизации, опыт экипажа, износ ──
        public const int ContainerMinRoll = 6;         // контейнеровоз: на двух кубиках не меньше 5
        public const int TankerLongHaulNm = 6_400, TankerLongPct = 110;   // танкер: +10% за рейс от 6 400 миль
        public const int BulkerFuelPct = 75, BulkerFeePct = 50;      // балкер: топливо −25%, портовые сборы −50%
        public const int RoRoQuickBonus = 4;           // ро-ро: +4 к броску после доставки
        public const int UpgradeIcePrice = 400_000, UpgradeSecurityPrice = 350_000, UpgradeHullPrice = 450_000, UpgradeReeferPrice = 300_000;
        public const int ReeferPlantPct = 125;         // рефустановка: рефгрузы +25%
        public const int CrewSkilledXp = 3, CrewVeteranXp = 7;
        public const int CrewHazardCut = 15;           // опытный экипаж: шанс удара опасности −15 п.п.
        public const int CrewVeteranPct = 105;         // ветераны: +5% к оплате
        public const int WearMax = 100, WearOnStrike = 10;
        public const int WearBreakFrom = 40;           // с износа 40 судно может сломаться
        public const int RepairPerWear = 3_000;        // ремонт: 3 тыс за единицу износа
        public const long BreakdownCost = 30_000;      // поломка в море: ход потерян и буксир

        // ── 1.4.0: два кубика, шаг карты в милях ──
        public const int DoubleBonus = 2;              // дубль на кубиках: +2 шага
        public const int FastEngineBonus = 2;          // скоростной двигатель: +2 к броску
        public const int BoostBonus = 4;               // карта «Форсаж»
        public const int HazardRadiusNm = 350;         // радиус опасной зоны (за единицу радиуса)
        public const int OceanDamagePct = 150;         // в открытом океане ущерб от событий в полтора раза больше
        public const int OceanStormPct = 10;           // и чаще шторм

        // ── 1.4.0: модели с уровнями (газовоз, автовоз, лайнер) ──
        public const long ModelPrice = 3_000_000;      // новая модель I уровня
        /// <summary>Цена перехода на уровень (индекс — новый уровень): II, III, IV.</summary>
        public static readonly int[] LevelUpPrice = { 0, 0, 700_000, 1_000_000, 1_400_000 };
        public const int LevelFourPayPct = 110;        // IV уровень: +10% к оплате
        public const int GasFuelPct = 60;              // газовоз идёт на отпарном газе: топливо −40%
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
        public PendingChoice Choice;    // событие ждёт решения игрока (Game.ResolveChoice)
        public void Add(LocText s) => Lines.Add(s);
        public void Add(string key, params object[] args) => Lines.Add(new LocText(key, args));
    }

    /// <summary>Состояние партии и все правила. Чистый C#, без Unity.</summary>
    public sealed partial class Game
    {
        public readonly GameSettings Settings;
        public readonly MapGraph Map;
        public readonly List<Company> Companies = new List<Company>();
        public readonly List<Contract>[] Market;
        public readonly List<ActiveEffect> Effects = new List<ActiveEffect>();
        public readonly List<LogEntry> Log = new List<LogEntry>();
        public readonly GameRandom Rng;

        public int Round { get; private set; } = 1;
        public int CurrentCompany { get; private set; }
        public int CurrentShip { get; private set; }
        public bool IsOver { get; private set; }
        public int LastRoll { get; private set; }
        /// <summary>«Соло»: раунд, в котором достигнута цель (0 — ещё нет или не достигнута).</summary>
        public int SoloRound { get; private set; }

        public event Action<LogEntry> Logged;

        int _nextContractId = 1, _nextShipId = 1;
        int[][] _portDist;          // [порт][узел] — с учётом текущих блокировок
        int _portDistRound = -1;
        int[][] _baseDist;          // [порт][узел] — круглогодичные линии, для расчёта ставок
        float[][] _baseMiles;       // [порт][узел] — то же в милях

        /// <summary>Число имён судов в таблицах локализации (ship.0 … ship.N-1).</summary>
        public const int ShipNameCount = 20;

        /// <summary>Пустая партия для загрузки сохранения.</summary>
        Game(GameSettings settings, bool _)
        {
            Settings = settings;
            Rng = new GameRandom(settings.Seed);
            Map = new MapGraph(settings.MapScale);
            Market = new List<Contract>[WorldData.Ports.Length];
            for (int i = 0; i < Market.Length; i++) Market[i] = new List<Contract>();
        }

        public Game(GameSettings settings) : this(settings, false)
        {

            var names = Enumerable.Range(0, ShipNameCount).OrderBy(_ => Rng.Next()).ToList();
            var startPorts = Enumerable.Range(0, WorldData.Ports.Length)
                .Where(p => WorldData.Ports[p].Size >= 2).OrderBy(_ => Rng.Next()).ToList();

            for (int i = 0; i < settings.Players.Count; i++)
            {
                var ps = settings.Players[i];
                var c = new Company { Index = i, Name = ps.Name, IsAI = ps.IsAI, Money = Rules.StartMoney,
                                      AiLevel = ps.AiLevel >= 0 ? ps.AiLevel : settings.AiLevel };
                var ship = new Ship
                {
                    Id = _nextShipId++, NameIndex = names[i % names.Count], Owner = i,
                    Class = settings.Specialization || CargoInfo.HasLevels(ps.StartClass) ? ps.StartClass : ShipClass.Universal,
                    Node = Map.PortNode[startPorts[i % startPorts.Count]]
                };
                c.Ships.Add(ship);
                c.PortsVisited.Add(Map.Nodes[ship.Node].Port);
                Companies.Add(c);
            }

            ApplyScenarioEffects();
            for (int p = 0; p < Market.Length; p++) RefillMarket(p);
            InitLiving();
            AddLog(-1, LogKind.News, new LocText("log.start", new DateArg(Date)));
            var mission = Campaign.Of(this);
            if (mission != null) AddLog(-1, LogKind.News, LocText.Concat(new LocText("mis." + mission.Id + ".title"), new LocText("fx.sep"), Campaign.GoalText(mission)));
            if (Settings.Scenario != Scenario.None) AddLog(-1, LogKind.News, new LocText("scen." + Settings.Scenario + ".news"));
            if (Settings.Mode == VictoryMode.Solo) AddLog(-1, LogKind.News, new LocText("log.soloGoal", new Cash(Rules.SoloTarget), Settings.Rounds));
        }

        // ───────────────────────── время и сезоны ─────────────────────────

        public DateTime Date => DateOf(Round);

        public DateTime DateOf(int round) =>
            Rules.StartDate.AddDays((Settings.Scenario == Scenario.ArcticSummer ? Rules.ArcticStartOffsetDays : 0) + (round - 1) * Rules.DaysPerRound);

        public string DateLabel => Loc.Date(Date);

        /// <summary>Дата-аргумент для LocText: форматируется на языке момента показа.</summary>
        public readonly struct DateArg
        {
            readonly DateTime _d;
            public DateArg(DateTime d) { _d = d; }
            public DateTime Value => _d;
            public override string ToString() => Loc.Date(_d);
        }

        public bool NsrOpen => Date.Month >= 7 && Date.Month <= 10;

        /// <summary>Сколько судов может быть у компании: три в полной версии, два в бесплатной.</summary>
        public int MaxShips => Settings.FullVersion ? Rules.MaxShips : Rules.MaxShipsFree;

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
            { "HOU", CargoType.Oil }, { "FRE", CargoType.Bulk }, { "BUE", CargoType.Bulk }, { "VAP", CargoType.Reefer },
            { "MBA", CargoType.Container }, { "JKT", CargoType.Container },
            { "LON", CargoType.Container }, { "DUB", CargoType.RoRo },
            // 1.4.0: газ — Катар/Австралия/США, пассажиры — круизные столицы.
            { "TAO", CargoType.Container }, { "TSN", CargoType.Bulk }, { "KHH", CargoType.Container }, { "PKG", CargoType.Container },
            { "LCH", CargoType.RoRo }, { "SAV", CargoType.Container }, { "VLC", CargoType.Container }, { "VCE", CargoType.Passengers },
            { "GOA", CargoType.Passengers }, { "LIS", CargoType.Passengers }, { "ALY", CargoType.Bulk }, { "CCU", CargoType.Bulk },
            { "HAV", CargoType.Passengers }, { "RIO", CargoType.Oil }, { "SFO", CargoType.Container }, { "LPL", CargoType.RoRo },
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

        /// <summary>
        /// Специализация: в порту, где стоит судно, должен быть хотя бы один груз под его класс —
        /// иначе танкер или балкер неделями ходят пустыми.
        /// </summary>
        public void EnsureCarriable(Ship ship)
        {
            int port = Map.Nodes[ship.Node].Port;
            if (!Settings.Specialization || port < 0 || ship.Class == ShipClass.Universal) return;
            var list = Market[port];
            if (list.Any(c => CargoInfo.CanCarry(ship.Class, c.Cargo))) return;
            var cargo = ship.Class switch
            {
                ShipClass.Tanker => CargoType.Oil,
                ShipClass.Bulker => CargoType.Bulk,
                ShipClass.RoRo => CargoType.RoRo,
                ShipClass.CarCarrier => CargoType.RoRo,
                ShipClass.Gas => CargoType.Gas,
                ShipClass.Cruise => CargoType.Passengers,
                _ => Rng.NextDouble() < 0.25 ? CargoType.Reefer : CargoType.Container
            };
            var c2 = MakeContract(port, cargo);
            if (c2 == null) return;
            // Выгодный и срочный фрахт не вытесняем.
            int drop = list.FindLastIndex(x => !x.Hot && !x.Rush);
            if (list.Count >= Rules.ContractsPerPort)
            {
                if (drop < 0) return;
                list.RemoveAt(drop);
            }
            list.Add(c2);
        }

        /// <summary>Сколько раундов осталось, включая текущий.</summary>
        public int RoundsLeft => Settings.Rounds - Round + 1;

        /// <summary>Средний ход судна в узлах (два кубика 7 и дубли минус вынужденные остановки в портах).</summary>
        public const float AvgNodesPerTurn = 6.5f;
        /// <summary>Средний ход, когда порты можно проходить насквозь.</summary>
        public const float AvgRollPass = 7.33f;

        /// <summary>Срок доставки в ходах по длине пути в узлах.</summary>
        public static int DeadlineFor(int nodes) => (int)Math.Ceiling(nodes / (AvgNodesPerTurn * 0.78)) + 2;
        /// <summary>Короткий срок срочного фрахта.</summary>
        public static int RushDeadlineFor(int nodes) => (int)Math.Ceiling(nodes / AvgNodesPerTurn) + 1;

        /// <summary>Стоимость топлива за мили при расходе pct%.</summary>
        public static long FuelCost(float miles, long pct) => (long)Math.Round(miles) * Rules.FuelPer100Nm * pct / 10_000;

        public sealed class Estimate
        {
            public int Distance = int.MaxValue;   // узлов по кратчайшему открытому пути
            public int Miles;                     // миль по этому пути
            public int Turns;                     // ≈ ходов
            public long Net;                      // ставка − топливо − каналы − сбор порта назначения
            public bool TooLate;                  // не успеть до конца партии
            public bool LikelyLate;               // вероятно опоздание по сроку
            public MapGraph.Move Path;            // путь для подсветки на карте
        }

        /// <summary>Оценка рейса для игрока: сколько ходов, сколько чистыми, успеть ли.</summary>
        public Estimate EstimateDelivery(int fromNode, Contract c, bool loaded = false) => EstimateDelivery(fromNode, c, loaded, null);

        /// <summary>Оценка рейса конкретного судна: учитывает скоростной и экономичный двигатели.</summary>
        public Estimate EstimateDelivery(Ship ship, Contract c, bool loaded = false) => EstimateDelivery(ship.Node, c, loaded, ship);

        Estimate EstimateDelivery(int fromNode, Contract c, bool loaded, Ship ship)
        {
            var est = new Estimate();
            int toNode = Map.PortNode[c.To];
            var path = Map.ShortestPath(fromNode, toNode, EdgeBlocked) ?? Map.ShortestPath(fromNode, toNode, null);
            if (path == null) { est.TooLate = true; return est; }
            est.Path = path;
            est.Distance = path.Path.Count - 1;
            est.Miles = (int)Math.Round(Map.Miles(path));
            float perTurn = (Settings.PassPorts ? AvgRollPass : AvgNodesPerTurn) + SpeedBonus(ship);
            est.Turns = Math.Max(1, (int)Math.Ceiling(est.Distance / perTurn));
            long cost = FuelCost(est.Miles, ShipFuelPct(ship));
            foreach (int ei in path.PathEdges)
            {
                var tag = Map.Edges[ei].Tag;
                if (tag == "suez") cost += Rules.SuezFee;
                if (tag == "panama") cost += Has(GlobalEffect.PanamaDrought) ? Rules.PanamaFee * 5 / 2 : Rules.PanamaFee;
            }
            int owner = Settings.Terminals ? TerminalOwner[c.To] : -1;
            bool ownBerth = ship != null && owner == ship.Owner;
            if (Settings.Fees)
            {
                if (!ownBerth) cost += PortFeeFor(ship, c.To);
                if (WorldData.Ports[c.To].Eu && !(ship != null && ship.Has(Upgrade.EcoEngine))) cost += Rules.EuEtsFee;
            }
            if (owner >= 0 && !ownBerth && ship != null) cost += TerminalFee(c.To);
            est.Net = c.Pay * PayPct(ship, c) / 100 - cost;
            est.TooLate = est.Turns > RoundsLeft;
            int left = loaded ? c.TurnsLeft : c.DeadlineTurns;
            est.LikelyLate = Settings.Deadlines && est.Turns > left;
            return est;
        }

        void EnsureBaseDist()
        {
            if (_baseDist == null)
            {
                _baseDist = new int[WorldData.Ports.Length][];
                _baseMiles = new float[WorldData.Ports.Length][];
                for (int p = 0; p < _baseDist.Length; p++)
                {
                    _baseDist[p] = Map.Bfs(Map.PortNode[p], e => e.Tag == "nsr");
                    _baseMiles[p] = Map.MilesFrom(Map.PortNode[p], e => e.Tag == "nsr");
                }
            }
        }

        /// <summary>Миль между портами по круглогодичным линиям.</summary>
        public int PortMiles(int from, int to)
        {
            EnsureBaseDist();
            float m = _baseMiles[from][Map.PortNode[to]];
            return m < float.MaxValue ? (int)Math.Round(m) : 0;
        }

        Contract MakeContract(int from, CargoType? forced = null)
        {
            EnsureBaseDist();
            var candidates = new List<(int port, int dist, float w)>();
            for (int p = 0; p < WorldData.Ports.Length; p++)
            {
                if (p == from) continue;
                int d = _baseDist[from][Map.PortNode[p]];
                if (d == int.MaxValue || _baseMiles[from][Map.PortNode[p]] < Rules.MinContractNm) continue;
                candidates.Add((p, d, WorldData.Ports[p].Size));
            }
            if (candidates.Count == 0) return null;
            float total = candidates.Sum(c => c.w);
            float r = (float)Rng.NextDouble() * total;
            var pick = candidates[0];
            foreach (var c in candidates) { r -= c.w; if (r <= 0) { pick = c; break; } }

            var cargo = forced ?? RollCargo(from);
            float mult = CargoInfo.RateMult(cargo) * (0.85f + 0.35f * (float)Rng.NextDouble());
            mult *= 1f + 0.05f * WorldData.Ports[from].Size;
            if (Effects.Any(e => e.Type == GlobalEffect.CargoBoom && (e.Cargo == cargo ||
                (e.Cargo == CargoType.Container && cargo == CargoType.Reefer)))) mult *= 1.4f;
            int miles = (int)Math.Round(_baseMiles[from][Map.PortNode[pick.port]]);
            int pay = (int)(miles * (Rules.RatePer100Nm / 100f) * mult / 1000f) * 1000;

            return new Contract
            {
                Id = _nextContractId++, Cargo = cargo, From = from, To = pick.port, Pay = pay,
                Distance = pick.dist, Miles = miles,
                DeadlineTurns = DeadlineFor(pick.dist),
            };
        }

        /// <summary>Дальность контракта по текущей карте (для сохранений прежних версий).</summary>
        void FixLegacyContract(Contract c)
        {
            EnsureBaseDist();
            int to = Map.PortNode[c.To];
            if (_baseDist[c.From][to] != int.MaxValue) c.Distance = _baseDist[c.From][to];
            if (_baseMiles[c.From][to] < float.MaxValue) c.Miles = (int)Math.Round(_baseMiles[c.From][to]);
        }

        CargoType RollCargo(int port)
        {
            // Задание «доставить N грузов такого-то типа»: этих грузов на биржах заметно больше.
            var mission = Campaign.Of(this);
            if (mission != null && mission.Goal == GoalKind.Cargo && Rng.NextDouble() < 0.2) return mission.Cargo;
            if (PortSpecialty.TryGetValue(WorldData.Ports[port].Id, out var spec) && Rng.NextDouble() < 0.45) return spec;
            double r = Rng.NextDouble();
            if (r < 0.34) return CargoType.Container;
            if (r < 0.49) return CargoType.Oil;
            if (r < 0.65) return CargoType.Bulk;
            if (r < 0.76) return CargoType.RoRo;
            if (r < 0.86) return CargoType.Reefer;
            if (r < 0.93) return CargoType.Gas;
            return CargoType.Passengers;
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
            int slot = 0;
            while (ship.Holds[slot] != null) slot++;
            ship.Holds[slot] = c;
            c.TurnsElapsed = 0;
            Market[c.From].Remove(c);
            RefillMarket(c.From);
            var line = new LocText("log.take", comp.Name, ship.NameL, CargoL(c.Cargo), PortL(c.From), PortL(c.To), new Cash(c.Pay));
            AddLog(comp.Index, LogKind.Info, cost > 0 ? LocText.Concat(line, new LocText("log.take.broker", new Cash(cost))) : line);
            ContractTaken(comp, c);
            return true;
        }

        /// <summary>Можно ли купить судно класса cls (цена модели с уровнями выше).</summary>
        public bool CanBuyShip(Company c, out string reason, ShipClass cls = ShipClass.Universal)
        {
            reason = null;
            long price = ShipPriceOf(cls);
            if (c.Ships.Count(s => !s.Sunk) >= MaxShips) { reason = Loc.T(Settings.FullVersion ? "err.fleetMax" : "err.fleetMaxFree"); return false; }
            if (c.Money < price) { reason = Loc.F("err.needMoney", new Cash(price)); return false; }
            var at = Map.Nodes[ActiveShip.Node];
            if (at.Port < 0 || CurrentCompanyIs(c) == false) { reason = Loc.T("err.buyOnlyInPort"); return false; }
            return true;
        }

        bool CurrentCompanyIs(Company c) => Companies[CurrentCompany] == c;

        public Ship BuyShip(Company c, ShipClass cls)
        {
            // Без специализации все суда — универсалы, кроме моделей с уровнями: их можно взять всегда.
            if (!Settings.Specialization && !CargoInfo.HasLevels(cls)) cls = ShipClass.Universal;
            if (!CanBuyShip(c, out _, cls)) return null;
            long price = ShipPriceOf(cls);
            Spend(c, price);
            var used = new HashSet<int>(Companies.SelectMany(x => x.Ships).Select(s => s.NameIndex));
            int name = Enumerable.Range(0, ShipNameCount).Where(n => !used.Contains(n)).DefaultIfEmpty(-1).First();
            var ship = new Ship
            {
                Id = _nextShipId++, NameIndex = name, Owner = c.Index, Node = ActiveShip.Node,
                Class = cls,
                BoughtRound = Round
            };
            c.Ships.Add(ship);
            UpdateFleetValues();
            AddLog(c.Index, LogKind.Money, new LocText("log.buy", c.Name, ship.NameL, new LocText("class." + ship.Class), new Cash(price)));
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
            // Выгодный и срочный фрахт брокер не трогает.
            Market[port].RemoveAll(c => !c.Hot && !c.Rush);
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
            // Судно пришло в порт назначения, пока тот был закрыт (забастовка, кибератака), и ждёт в нём:
            // порт открылся — выгружаемся сразу, а не уходим и возвращаемся. Сборы берутся сейчас,
            // при заходе в закрытый порт их не было.
            int port = Map.Nodes[ship.Node].Port;
            if (HasCargoFor(ship, port) && !PortClosed(port))
            {
                ArriveAtPort(ship, port, rep);
                return true;
            }
            EnsureCarriable(ship);
            return true;
        }

        static bool HasCargoFor(Ship ship, int port)
        {
            if (port < 0) return false;
            foreach (var h in ship.Holds) if (h != null && h.To == port) return true;
            return false;
        }

        public int RollDice()
        {
            var ship = ActiveShip;
            // 1.4.0: два кубика; дубль даёт ещё два шага.
            LastDie1 = Rng.Next(1, 7);
            LastDie2 = Rng.Next(1, 7);
            LastDie = LastDie1 + LastDie2;
            LastDoubleBonus = LastDie1 == LastDie2 ? Rules.DoubleBonus : 0;
            LastEventBonus = ship.RollBonus;
            LastEngineBonus = SpeedBonus(ship);
            // Контейнеровоз ходит по линейному графику: на кубиках меньше 5 — всё равно 5.
            LastClassBonus = HasPerk(ship, ShipClass.Container) ? Math.Max(0, Rules.ContainerMinRoll - LastDie) : 0;
            LastRoll = LastDie + LastDoubleBonus + LastEventBonus + LastEngineBonus + LastClassBonus;
            ship.RollBonus = 0;
            return LastRoll;
        }

        /// <summary>Слагаемые последнего броска — для показа кубика (не сохраняются).</summary>
        public int LastDie { get; private set; }
        public int LastDie1 { get; private set; }
        public int LastDie2 { get; private set; }
        public int LastDoubleBonus { get; private set; }
        public int LastEventBonus { get; private set; }
        public int LastEngineBonus { get; private set; }
        public int LastClassBonus { get; private set; }

        /// <summary>
        /// Варианты хода. Если все пути закрыты (например, судно на Северном морском пути, а он закрылся),
        /// судну разрешается идти по закрытым линиям — иначе оно застрянет до конца партии.
        /// </summary>
        public List<MapGraph.Move> Destinations(Ship ship, int steps)
        {
            var moves = Map.Destinations(ship.Node, steps, EdgeBlocked, Settings.PassPorts);
            if (moves.Count == 0) moves = Map.Destinations(ship.Node, steps, null, Settings.PassPorts);
            return moves;
        }

        /// <summary>Перемещение по выбранному пути + все последствия прибытия.</summary>
        public StepReport ApplyMove(Ship ship, MapGraph.Move move)
        {
            var rep = new StepReport();
            var comp = Companies[ship.Owner];
            int steps = move.Path.Count - 1;

            // Деньги считаем в целых, без float (иначе на счету появляются «1 538 003 $»).
            long fuelPct = 100;
            if (Has(GlobalEffect.FuelSpike)) fuelPct = fuelPct * 160 / 100;
            if (Has(GlobalEffect.FuelDrop)) fuelPct = fuelPct * 70 / 100;
            fuelPct = fuelPct * ShipFuelPct(ship) / 100;
            long fuel = FuelCost(Map.Miles(move), fuelPct);
            if (fuel > 0) { Spend(comp, fuel); rep.Add("rep.fuel", new Cash(fuel)); }

            // Карта «Лоцман»: проводка без канальных сборов, страховки Красного моря и опасностей.
            bool pilot = ship.Pilot;
            ship.Pilot = false;
            foreach (int ei in move.PathEdges)
            {
                var e = Map.Edges[ei];
                if (e.Tag == "nsr") comp.UsedNsr = true;
                if (e.Tag == "suez")
                {
                    comp.UsedSuez = true;
                    if (pilot) rep.Add("rep.pilotCanal");
                    else { Spend(comp, Rules.SuezFee); rep.Add("rep.suez", new Cash(Rules.SuezFee)); }
                }
                if (e.Tag == "panama") comp.UsedPanama = true;
                if (e.Tag == "panama")
                {
                    long fee = Has(GlobalEffect.PanamaDrought) ? (long)(Rules.PanamaFee * 2.5f) : Rules.PanamaFee;
                    if (pilot) rep.Add("rep.pilotCanal");
                    else { Spend(comp, fee); rep.Add("rep.panama", new Cash(fee)); }
                }
            }
            if (!pilot && Has(GlobalEffect.RedSeaRisk) && move.Path.Skip(1).Any(n => Map.Nodes[n].Key == "BAB"))
            {
                Spend(comp, Rules.RedSeaInsurance);
                rep.Add("rep.redsea", new Cash(Rules.RedSeaInsurance));
            }

            ship.Node = move.End;
            AddWear(ship, steps);
            var node = Map.Nodes[move.End];
            // Опасная зона на пути: шторм, лёд или пираты. Если ударила — событие на конечном узле не тянем.
            bool struck = false;
            var hz = HazardOnPath(move);
            if (hz != null)
            {
                if (pilot) rep.Add("rep.pilotSafe", new LocText("hz." + hz.Value));
                else struck = HazardStrike(ship, hz.Value, rep);
            }
            // Изношенное судно может сломаться на переходе (если опасность уже ударила — не добиваем).
            if (!struck) struck = CheckBreakdown(ship, rep);
            if (node.Port >= 0) ArriveAtPort(ship, node.Port, rep);
            else if (!struck && node.Kind == NodeKind.Event && Settings.Events) DrawEvent(ship, rep);

            return rep;
        }

        /// <summary>
        /// Сколько заплатят, если доставить сейчас: опоздание −10% за ход (не ниже 30%),
        /// плюс поправки судна (<see cref="PayPct"/>). В целых процентах — без float.
        /// </summary>
        public long PayOnDelivery(Ship ship, Contract c)
        {
            long pct = 100;
            if (Settings.Deadlines && c.IsLate) pct = Math.Max(30, 100 - 10 * (c.TurnsElapsed - c.DeadlineTurns));
            pct = pct * PayPct(ship, c) / 100;
            return c.Pay * pct / 100;
        }

        void ArriveAtPort(Ship ship, int port, StepReport rep)
        {
            var comp = Companies[ship.Owner];
            var pd = WorldData.Ports[port];
            comp.PortsVisited.Add(port);
            if (PortClosed(port))
            {
                rep.Add("rep.portClosed", PortL(port));
                return;
            }
            bool ownBerth = TerminalArrival(ship, port, rep);
            if (Settings.Fees)
            {
                if (!ownBerth) { long fee = PortFeeFor(ship, port); Spend(comp, fee); rep.Add("rep.portFee", PortL(port), new Cash(fee)); }
                if (pd.Eu && !ship.Has(Upgrade.EcoEngine)) { Spend(comp, Rules.EuEtsFee); rep.Add("rep.ets", new Cash(Rules.EuEtsFee)); }
            }
            int delivered = 0;
            for (int i = 0; i < ship.Holds.Length; i++)
            {
                var c = ship.Holds[i];
                if (c == null || c.To != port) continue;
                ship.Holds[i] = null;
                bool late = Settings.Deadlines && c.IsLate;
                long pay = PayOnDelivery(ship, c);
                Earn(comp, pay);
                if (late) comp.DeliveredLate++; else comp.Delivered++;
                if (!late) GainXp(ship, rep);
                comp.DeliveredCargo[(int)c.Cargo]++;
                delivered++;
                comp.BestDelivery = Math.Max(comp.BestDelivery, pay);
                var msg = new LocText("rep.delivered", CargoL(c.Cargo), PortL(c.From), new Cash(pay), PortL(c.To));
                if (late) msg = LocText.Concat(msg, new LocText("rep.late"));
                rep.Add(msg);
                AddLog(comp.Index, late ? LogKind.Money : LogKind.Good, new LocText("log.shipMsg", comp.Name, ship.NameL, msg));
            }
            // Ро-ро выгружается своим ходом и быстрее уходит в рейс.
            if (delivered > 0 && HasPerk(ship, ShipClass.RoRo)) { ship.RollBonus += Rules.RoRoQuickBonus; rep.Add("rep.roroQuick", Rules.RoRoQuickBonus); }
            // Довольный грузополучатель иногда даёт тактическую карту.
            if (delivered > 0 && Settings.Tactics && Rng.Next(100) < 40) DrawCard(comp, rep);
            EnsureCarriable(ship);
        }

        // ───────────────────────── события ─────────────────────────

        void DrawEvent(Ship ship, StepReport rep)
        {
            var comp = Companies[ship.Owner];
            var n = Map.Nodes[ship.Node];
            bool cold = n.Lat > 55 || n.Lat < -45;
            bool pirateZone = (n.Lat > -5 && n.Lat < 15) && ((n.Lon > -12 && n.Lon < 12) || (n.Lon > 40 && n.Lon < 62));
            int roll = Rng.Next(16);
            // Открытый океан: чаще шторм, ущерб в полтора раза больше.
            if (n.Ocean && Rng.Next(100) < Rules.OceanStormPct) roll = 0;
            long dmgPct = n.Ocean ? Rules.OceanDamagePct : 100;
            // Ущерб растёт с ценностью груза в трюмах: шторм с полными трюмами обходится дороже.
            long Dmg(long fixedLoss, int cargoPct) => -(fixedLoss + ship.CargoValue * cargoPct / 100) * dmgPct / 100;

            void Ev(string id, bool bad, int skip = 0, long money = 0, int bonus = 0)
            {
                var title = new LocText($"ev.{id}.title");
                rep.EventTitle = title; rep.EventText = new LocText($"ev.{id}.text"); rep.EventIsBad = bad;
                ApplyEventEffects(ship, rep, title, bad, skip, money, bonus);
                // Удачное событие иногда приносит тактическую карту.
                if (!bad && Settings.Tactics && Rng.Next(100) < 35) DrawCard(comp, rep);
            }

            void Choice(string id, bool bad)
            {
                rep.EventTitle = new LocText($"ev.{id}.title"); rep.EventText = new LocText($"ev.{id}.text");
                rep.EventIsBad = bad;
                rep.Choice = new PendingChoice { Id = id };
            }

            if (pirateZone && roll < 4)
            {
                if (!ship.HasCargo) Ev("piratesGone", false);
                else if (ship.Has(Upgrade.Security)) Ev("guarded", false);
                else Choice("pirateThreat", true);
                return;
            }
            if (roll == 1) { Choice("sosCall", false); return; }
            if (cold && roll < 5)
            {
                if (ship.Has(Upgrade.IceClass)) Ev("iceSafe", false);
                else Ev("ice", true, 1, Dmg(25_000, 5));
                return;
            }
            // Усиленный корпус: шторм, смещение груза и потеря контейнеров обходятся вдвое дешевле, шторм — без потери хода.
            bool hull = ship.Has(Upgrade.StrongHull);
            long Hull(long dmg) => hull ? dmg / 2 : dmg;
            switch (roll)
            {
                case 0: Ev("storm", true, hull ? 0 : 1, Hull(Dmg(30_000, 6))); break;
                case 1: Ev("sos", false, 1, 20_000); break;
                case 2: Ev("engine", true, 1, Dmg(40_000, 0)); AddWear(ship, Rules.WearOnStrike); break;
                case 3: Ev("current", false, 0, 0, 4); break;
                case 4: Ev("cyber", true, 1); break;
                case 5:
                    if (ship.HasCargo) Ev("inspection", true, 1);
                    else Ev("quiet", false);
                    break;
                case 6: Ev("fog", true, 1); break;
                case 7: Ev("medevac", true, 1); break;
                case 8:
                    if (ship.HasCargo) Ev("cargoShift", true, 0, Hull(Dmg(35_000, 10)));
                    else Ev("drill", false);
                    break;
                case 9: Ev("eco", false, 0, 30_000); break;
                case 10: Ev("forecast", false, 0, 0, 2); break;
                case 11: Ev("container", true, 1, Hull(Dmg(50_000, 15))); break;
                case 12: Ev("spot", false, 0, 45_000); break;
                case 13: Ev("satcom", true, 1); break;
                case 14: Ev("navy", true, 1); break;
                default: Ev("wind", false, 0, 0, 2); break;
            }
        }

        void ApplyEventEffects(Ship ship, StepReport rep, LocText title, bool bad, int skip, long money, int bonus)
        {
            var comp = Companies[ship.Owner];
            if (skip > 0) ship.SkipTurns += skip;
            // Страховка покрывает денежный ущерб от событий (но не потерю хода).
            bool insured = money < 0 && comp.Insured && Settings.Finance;
            // Карта «Полис» срабатывает, только если ущерб не покрыт обычной страховкой.
            bool shield = money < 0 && !insured && ship.Shield;
            if (shield) ship.Shield = false;
            bool covered = insured || shield;
            if (insured) comp.InsurancePaidOut += -money;
            if (covered) { }
            else if (money < 0) Spend(comp, -money);
            else if (money > 0) Earn(comp, money);
            ship.RollBonus += bonus;
            var parts = new List<LocText> { title };
            if (skip > 0) parts.Add(new LocText("fx.skip", skip));
            if (money > 0) parts.Add(new LocText("fx.plus", new Cash(money)));
            if (money < 0) parts.Add(new LocText(shield ? "fx.shield" : covered ? "fx.insured" : "fx.minus", new Cash(-money)));
            if (bonus > 0) parts.Add(new LocText("fx.bonus", bonus));
            var summary = LocText.Concat(parts.ToArray());
            rep.Add("rep.event", summary);
            AddLog(comp.Index, bad ? LogKind.Bad : LogKind.Good, new LocText("log.shipMsg", comp.Name, ship.NameL, summary));
        }

        /// <summary>
        /// Решение по событию с выбором. Вариант 0 — «осторожный/помочь», 1 — «рискнуть/пройти мимо».
        /// Возвращает строки отчёта, в EventText — чем всё кончилось.
        /// </summary>
        public StepReport ResolveChoice(Ship ship, PendingChoice ch, int option)
        {
            var rep = new StepReport();
            int skip = 0; long money = 0; bool bad = false;
            string result = $"ev.{ch.Id}.r{option}";
            switch (ch.Id)
            {
                case "sosCall":
                    if (option == 0) { skip = 1; money = 70_000; }
                    break;
                case "pirateThreat":
                    if (option == 0) { money = -50_000; }
                    else if (Rng.Next(2) == 0) { money = -(90_000 + ship.CargoValue * 15 / 100); skip = 1; bad = true; result = "ev.pirateThreat.hit"; }
                    else result = "ev.pirateThreat.lucky";
                    break;
            }
            rep.EventTitle = new LocText($"ev.{ch.Id}.title");
            rep.EventText = new LocText(result);
            rep.EventIsBad = bad;
            ApplyEventEffects(ship, rep, LocText.Concat(new LocText($"ev.{ch.Id}.title"), new LocText("fx.sep"), new LocText($"ev.{ch.Id}.opt{option}")), bad, skip, money, 0);
            return rep;
        }

        /// <summary>Решение ИИ по событию с выбором.</summary>
        public int AiChoice(Ship ship, PendingChoice ch)
        {
            if (ch.Id == "sosCall")   // помогаем, если груз не горит по срокам
                return ship.Holds.Any(h => h != null && Settings.Deadlines && h.TurnsLeft <= 2) ? 1 : 0;
            if (ch.Id == "pirateThreat")
            {
                var comp = Companies[ship.Owner];
                if (comp.Insured && Settings.Finance) return 1;      // ущерб покроет страховка
                // Охрана (50 тыс) против риска 50% потерять 90 тыс + 10% груза и ход.
                long risk = (90_000 + ship.CargoValue * 15 / 100) / 2;
                return comp.Money > 400_000 && (risk > 50_000 || comp.AiLevel < 2) ? 0 : 1;
            }
            return 0;
        }

        // ───────────────────────── очередность ─────────────────────────

        /// <summary>Закончить ход текущего судна. Возвращает true, если начался новый раунд.</summary>
        public bool EndShipTurn()
        {
            if (IsOver) return false;
            CurrentShip++;
            if (CurrentShip < Active.Ships.Count) return false;
            CurrentShip = 0;
            // «Соло»: цель проверяется после хода всех судов компании.
            if (Settings.Mode == VictoryMode.Solo)
            {
                UpdateFleetValues();
                if (Active.NetWorth >= Rules.SoloTarget) { SoloRound = Round; FinishGame(); return false; }
            }
            // Кампания: задание проверяется после хода игрока.
            if (CheckMission()) { UpdateFleetValues(); FinishGame(); return false; }
            CurrentCompany++;
            if (CurrentCompany < Companies.Count) return false;
            CurrentCompany = 0;
            Round++;
            if (Round > Settings.Rounds) { Round = Settings.Rounds; FinishGame(); return false; }
            StartRound();
            return true;
        }

        /// <summary>
        /// Купленное судно входит в стоимость компании по полной цене с износом 2% за раунд (не ниже 50%),
        /// модернизация — за половину вложенного.
        /// </summary>
        public void UpdateFleetValues()
        {
            foreach (var c in Companies)
            {
                long v = 0;
                foreach (var s in c.Ships) if (!s.Sunk) v += BookValue(s);
                c.FleetValue = v;
                long t = 0;
                for (int p = 0; p < TerminalOwner.Length; p++) if (TerminalOwner[p] == c.Index) t += TerminalPrice(p) * Rules.TerminalValuePct / 100;
                c.TerminalValue = t;
            }
        }

        /// <summary>Остаточная стоимость судна: столько же дают при продаже.</summary>
        public long BookValue(Ship s)
        {
            long v = s.UpgradeSpent / 2;
            if (s.BoughtRound > 0) v += ShipPriceOf(s.Class) * Math.Max(50, 100 - 2 * (Round - s.BoughtRound)) / 100;
            return v;
        }

        void StartRound()
        {
            UpdateFleetValues();
            Effects.RemoveAll(e => e.UntilRound < Round);
            if (Settings.Finance) ChargeFinance();
            if (Date.Month == 7 && DateOf(Round - 1).Month == 6)
                AddLog(-1, LogKind.News, new LocText("news.nsrOpen"));
            if (Date.Month == 11 && DateOf(Round - 1).Month == 10)
                AddLog(-1, LogKind.News, new LocText("news.nsrClosed"));
            // Предупреждение: это последний раунд навигации по Северному морскому пути.
            if (Date.Month == 10 && Date.AddDays(Rules.DaysPerRound).Month == 11)
                AddLog(-1, LogKind.News, new LocText("news.nsrClosing"));
            if (Settings.Events && Round % 3 == 0) DrawNews();
            LivingRound();
            UpdateFleetValues();
        }

        void DrawNews()
        {
            int r = Rng.Next(11);
            ActiveEffect E(GlobalEffect t, int rounds, LocText title) =>
                new ActiveEffect { Type = t, UntilRound = Math.Min(Settings.Rounds, Round + rounds - 1), Title = title };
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
                for (int p = 0; p < Market.Length; p++) { Market[p].RemoveAll(c => !c.Hot && !c.Rush); RefillMarket(p); }
            AddLog(-1, LogKind.News, text);
        }

        void FinishGame()
        {
            IsOver = true;
            UpdateFleetValues();
            var w = Winner();
            var mission = Campaign.Of(this);
            if (mission != null)
                AddLog(-1, LogKind.News, MissionRound > 0
                    ? new LocText("log.missionDone", new LocText("mis." + mission.Id + ".title"), MissionRound, Campaign.Stars(mission, MissionRound))
                    : new LocText("log.missionFail", new LocText("mis." + mission.Id + ".title")));
            else if (Settings.Mode == VictoryMode.Solo)
                AddLog(-1, LogKind.News, SoloRound > 0
                    ? new LocText("log.soloDone", w.Name, SoloRound)
                    : new LocText("log.soloFail", w.Name, new Cash(w.NetWorth)));
            else AddLog(-1, LogKind.News, new LocText("log.over", w.Name));
        }

        public void ForceFinish() { if (!IsOver) FinishGame(); }

        public IEnumerable<Company> Standings() => Settings.Mode == VictoryMode.Record
            ? Companies.OrderByDescending(c => c.RecordPoints).ThenByDescending(c => c.NetWorth)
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
