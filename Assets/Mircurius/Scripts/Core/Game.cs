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
        public string Title;
    }

    public sealed class StepReport
    {
        public readonly List<string> Lines = new List<string>();
        public string EventTitle, EventText;
        public bool EventIsBad;
        public void Add(string s) => Lines.Add(s);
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

        static readonly string[] ShipNames =
        {
            "Байкал", "Полярная звезда", "Альбатрос", "Капитан Грант", "Ладога", "Онега", "Енисей",
            "Северный ветер", "Акватория", "Пассат", "Муссон", "Бриз", "Меридиан", "Пеленг",
            "Фарватер", "Лоция", "Норд", "Зюйд", "Галс", "Кильватер"
        };

        public Game(GameSettings settings)
        {
            Settings = settings;
            Rng = new Random(settings.Seed);
            Map = new MapGraph();
            Market = new List<Contract>[WorldData.Ports.Length];
            for (int i = 0; i < Market.Length; i++) Market[i] = new List<Contract>();

            var names = ShipNames.OrderBy(_ => Rng.Next()).ToList();
            var startPorts = Enumerable.Range(0, WorldData.Ports.Length)
                .Where(p => WorldData.Ports[p].Size >= 2).OrderBy(_ => Rng.Next()).ToList();

            for (int i = 0; i < settings.Players.Count; i++)
            {
                var ps = settings.Players[i];
                var c = new Company { Index = i, Name = ps.Name, IsAI = ps.IsAI, Money = Rules.StartMoney };
                var ship = new Ship
                {
                    Id = _nextShipId++, Name = names[i % names.Count], Owner = i,
                    Class = settings.Specialization ? ps.StartClass : ShipClass.Universal,
                    Node = Map.PortNode[startPorts[i % startPorts.Count]]
                };
                c.Ships.Add(ship);
                Companies.Add(c);
            }

            for (int p = 0; p < Market.Length; p++) RefillMarket(p);
            AddLog(-1, LogKind.News, $"{DateLabel}. Биржа фрахта открыта. Удачи и семь футов под килем!");
        }

        // ───────────────────────── время и сезоны ─────────────────────────

        public DateTime Date => Rules.StartDate.AddDays((Round - 1) * Rules.DaysPerRound);

        static readonly string[] Months =
            { "январь", "февраль", "март", "апрель", "май", "июнь", "июль", "август", "сентябрь", "октябрь", "ноябрь", "декабрь" };

        public string DateLabel => $"{Date.Day} {MonthGen(Date.Month)} {Date.Year}";
        static string MonthGen(int m) => new[] { "января", "февраля", "марта", "апреля", "мая", "июня", "июля", "августа", "сентября", "октября", "ноября", "декабря" }[m - 1];
        public string MonthName => Months[Date.Month - 1];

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
            if (port < 0 || port != c.From) { reason = "Судно не в этом порту"; return -1; }
            if (PortClosed(port)) { reason = "Порт закрыт"; return -1; }
            if (ship.FreeHolds == 0) { reason = "Трюмы заняты"; return -1; }
            if (Settings.Specialization && !CargoInfo.CanCarry(ship.Class, c.Cargo))
            { reason = $"{CargoInfo.ClassName(ship.Class)} не берёт этот груз"; return -1; }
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
            AddLog(comp.Index, LogKind.Info,
                $"{comp.Name}: «{ship.Name}» принял груз ({CargoInfo.Name(c.Cargo)}) {PortName(c.From)} → {PortName(c.To)} за {Money.Fmt(c.Pay)}" +
                (cost > 0 ? $" (брокер {Money.Fmt(cost)})" : ""));
            return true;
        }

        public bool CanBuyShip(Company c, out string reason)
        {
            reason = null;
            if (c.Ships.Count(s => !s.Sunk) >= Rules.MaxShips) { reason = "Флот уже максимальный"; return false; }
            if (c.Money < Rules.ShipPrice) { reason = $"Нужно {Money.Fmt(Rules.ShipPrice)}"; return false; }
            var at = Map.Nodes[ActiveShip.Node];
            if (at.Port < 0 || CurrentCompanyIs(c) == false) { reason = "Покупка — только в порту"; return false; }
            return true;
        }

        bool CurrentCompanyIs(Company c) => Companies[CurrentCompany] == c;

        public Ship BuyShip(Company c, ShipClass cls)
        {
            if (!CanBuyShip(c, out _)) return null;
            Spend(c, Rules.ShipPrice);
            var used = new HashSet<string>(Companies.SelectMany(x => x.Ships).Select(s => s.Name));
            string name = ShipNames.FirstOrDefault(n => !used.Contains(n)) ?? $"Судно-{_nextShipId}";
            var ship = new Ship
            {
                Id = _nextShipId++, Name = name, Owner = c.Index, Node = ActiveShip.Node,
                Class = Settings.Specialization ? cls : ShipClass.Universal
            };
            c.Ships.Add(ship);
            AddLog(c.Index, LogKind.Money, $"{c.Name} купила судно «{name}» ({CargoInfo.ClassName(ship.Class)}) за {Money.Fmt(Rules.ShipPrice)}");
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
            AddLog(comp.Index, LogKind.Info, $"{comp.Name}: брокер нашёл новые заказы в порту {PortName(port)}");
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
                rep.Add($"«{ship.Name}» стоит: пропуск хода" + (ship.SkipTurns > 0 ? $" (ещё {ship.SkipTurns})" : ""));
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
            if (fuel > 0) { Spend(comp, fuel); rep.Add($"Топливо: −{Money.Fmt(fuel)}"); }

            foreach (int ei in move.PathEdges)
            {
                var e = Map.Edges[ei];
                if (e.Tag == "suez") { Spend(comp, Rules.SuezFee); rep.Add($"Суэцкий канал: −{Money.Fmt(Rules.SuezFee)}"); }
                if (e.Tag == "panama")
                {
                    long fee = Has(GlobalEffect.PanamaDrought) ? (long)(Rules.PanamaFee * 2.5f) : Rules.PanamaFee;
                    Spend(comp, fee); rep.Add($"Панамский канал: −{Money.Fmt(fee)}");
                }
            }
            if (Has(GlobalEffect.RedSeaRisk) && move.Path.Skip(1).Any(n => Map.Nodes[n].Key == "BAB"))
            {
                Spend(comp, Rules.RedSeaInsurance);
                rep.Add($"Страховка за Баб-эль-Мандеб: −{Money.Fmt(Rules.RedSeaInsurance)}");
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
                rep.Add($"Порт {pd.Name} закрыт — разгрузка невозможна");
                return;
            }
            if (Settings.Fees)
            {
                Spend(comp, pd.Fee); rep.Add($"Портовый сбор {pd.Name}: −{Money.Fmt(pd.Fee)}");
                if (pd.Eu) { Spend(comp, Rules.EuEtsFee); rep.Add($"Углеродный сбор ЕС (ETS): −{Money.Fmt(Rules.EuEtsFee)}"); }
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
                string msg = $"Доставлено: {CargoInfo.Name(c.Cargo)} из {PortName(c.From)} → +{Money.Fmt(pay)}" + (late ? " (с опозданием)" : "");
                rep.Add(msg);
                AddLog(comp.Index, late ? LogKind.Money : LogKind.Good, $"{comp.Name}: «{ship.Name}» — {msg}");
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

            void Ev(string title, string text, bool bad, int skip = 0, long money = 0, int bonus = 0)
            {
                rep.EventTitle = title; rep.EventText = text; rep.EventIsBad = bad;
                if (skip > 0) ship.SkipTurns += skip;
                if (money < 0) Spend(comp, -money); else if (money > 0) Earn(comp, money);
                ship.RollBonus += bonus;
                string fx = (skip > 0 ? $" Пропуск хода: {skip}." : "") + (money != 0 ? $" {(money > 0 ? "+" : "−")}{Money.Fmt(Math.Abs(money))}." : "") + (bonus > 0 ? $" +{bonus} к следующему броску." : "");
                rep.Add($"Событие: {title}.{fx}");
                AddLog(comp.Index, bad ? LogKind.Bad : LogKind.Good, $"{comp.Name}: «{ship.Name}» — {title}.{fx}");
            }

            if (pirateZone && roll < 4)
            {
                if (ship.HasCargo) Ev("Нападение пиратов", "Вооружённые лодки догнали судно. Страховая компания договорилась о выкупе.", true, 1, -90_000);
                else Ev("Пираты отступили", "Пустое судно пиратам неинтересно — они ушли искать добычу побогаче.", false);
                return;
            }
            if (cold && roll < 5)
            {
                Ev("Ледовая обстановка", "Судно затёрло льдами. Пришлось вызывать ледокол.", true, 1, -25_000);
                return;
            }
            switch (roll)
            {
                case 0: Ev("Шторм", "Девятибалльный шторм. Повреждены леерные ограждения, нужен ремонт.", true, 1, -30_000); break;
                case 1: Ev("Сигнал SOS", "Вы приняли сигнал бедствия и спасли экипаж рыболовецкого судна. Береговая охрана выплатила премию.", false, 1, 20_000); break;
                case 2: Ev("Поломка главного двигателя", "Механики сутки чинят топливный насос.", true, 1, -40_000); break;
                case 3: Ev("Попутное течение", "Штурман поймал сильное попутное течение.", false, 0, 0, 2); break;
                case 4: Ev("Кибератака на навигацию", "ECDIS и AIS сбоят — идём по бумажным картам, медленно.", true, 1); break;
                case 5:
                    if (ship.HasCargo) Ev("Досмотр груза", "Таможенный катер провёл внеплановый досмотр контейнеров.", true, 1);
                    else Ev("Тихая вахта", "Ничего не произошло. Экипаж пьёт чай.", false);
                    break;
                case 6: Ev("Густой туман", "Видимость ноль, капитан снизил ход.", true, 1); break;
                case 7: Ev("Медицинская эвакуация", "У члена экипажа аппендицит, вертолёт забрал его на берег.", true, 1); break;
                case 8:
                    if (ship.HasCargo) Ev("Смещение груза", "Плохо закрепили груз — часть повреждена, штраф грузоотправителя.", true, 0, -35_000);
                    else Ev("Учебная тревога", "Экипаж отлично отработал учебную тревогу.", false);
                    break;
                case 9: Ev("Экономичный ход", "Новая система оптимизации маршрута сэкономила топливо.", false, 0, 30_000); break;
                case 10: Ev("Спутниковый прогноз", "Точный прогноз погоды позволил срезать путь.", false, 0, 0, 1); break;
                case 11: Ev("Столкновение с контейнером", "Судно задело плавающий контейнер. Осмотр корпуса в доке.", true, 1, -50_000); break;
                case 12: Ev("Спот-фрахт", "Попутно взяли срочную почтовую партию.", false, 0, 45_000); break;
                case 13: Ev("Сбой спутниковой связи", "Нет связи с офисом, ждём инструкций.", true, 1); break;
                case 14: Ev("Учения ВМФ", "Район закрыт для судоходства на время учений.", true, 1); break;
                default: Ev("Попутный ветер", "Ветер в корму — лишний узел скорости.", false, 0, 0, 1); break;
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
                AddLog(-1, LogKind.News, "Открыта летняя навигация по Северному морскому пути.");
            if (Date.Month == 11 && Rules.StartDate.AddDays((Round - 2) * Rules.DaysPerRound).Month == 10)
                AddLog(-1, LogKind.News, "Северный морской путь закрыт до лета.");
            if (Settings.Events && Round % 3 == 0) DrawNews();
        }

        void DrawNews()
        {
            int r = Rng.Next(11);
            ActiveEffect E(GlobalEffect t, int rounds, string title) =>
                new ActiveEffect { Type = t, UntilRound = Round + rounds - 1, Title = title };
            ActiveEffect fx = null;
            string text;
            switch (r)
            {
                case 0: fx = E(GlobalEffect.PanamaDrought, 4, "Засуха в Панаме"); text = "Засуха в Панаме: озеро Гатун обмелело, плата за канал ×2,5 на 4 раунда."; break;
                case 1: fx = E(GlobalEffect.RedSeaRisk, 4, "Риски в Красном море"); text = $"Военные риски у Баб-эль-Мандеба: страховка {Money.Fmt(Rules.RedSeaInsurance)} за проход, 4 раунда."; break;
                case 2: fx = E(GlobalEffect.SuezBlocked, 2, "Суэц перекрыт"); text = "Контейнеровоз сел на мель в Суэцком канале — канал закрыт на 2 раунда."; break;
                case 3: fx = E(GlobalEffect.FuelSpike, 3, "Дорогое топливо"); text = "Цены на бункерное топливо выросли на 60% на 3 раунда."; break;
                case 4: fx = E(GlobalEffect.FuelDrop, 3, "Дешёвое топливо"); text = "Цены на топливо упали на 30% на 3 раунда."; break;
                case 5: fx = E(GlobalEffect.CargoBoom, 4, "Бум контейнерных ставок"); fx.Cargo = CargoType.Container; text = "Предпраздничный спрос: новые контейнерные и рефрижераторные контракты дороже на 40%."; break;
                case 6: fx = E(GlobalEffect.CargoBoom, 4, "Нефтяной ралли"); fx.Cargo = CargoType.Oil; text = "ОПЕК+ сократила добычу: нефтяные фрахты дороже на 40%."; break;
                case 7: fx = E(GlobalEffect.CargoBoom, 4, "Рекордный урожай"); fx.Cargo = CargoType.Bulk; text = "Рекордный урожай зерна: навалочные фрахты дороже на 40%."; break;
                case 8:
                    {
                        int p = Rng.Next(WorldData.Ports.Length);
                        fx = E(GlobalEffect.PortClosed, 2, $"Забастовка: {PortName(p)}"); fx.Port = p;
                        text = $"Забастовка докеров в порту {PortName(p)}: порт не работает 2 раунда.";
                        break;
                    }
                case 9:
                    {
                        int p = Rng.Next(WorldData.Ports.Length);
                        fx = E(GlobalEffect.PortClosed, 1, $"Кибератака: {PortName(p)}"); fx.Port = p;
                        text = $"Кибератака на терминальную систему порта {PortName(p)}: порт закрыт на раунд.";
                        break;
                    }
                default: text = "Спокойные новости: рынок фрахта стабилен."; break;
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
            AddLog(-1, LogKind.News, $"Партия окончена. Победитель — {w.Name}!");
        }

        public void ForceFinish() { if (!IsOver) FinishGame(); }

        public IEnumerable<Company> Standings() => Settings.Mode == VictoryMode.Record
            ? Companies.OrderByDescending(c => c.Delivered).ThenByDescending(c => c.NetWorth)
            : Companies.OrderByDescending(c => c.NetWorth).ThenByDescending(c => c.Delivered);

        public Company Winner() => Standings().First();

        // ───────────────────────── утилиты ─────────────────────────

        public static string PortName(int p) => WorldData.Ports[p].Name;

        void Spend(Company c, long v) { c.Money -= v; c.Expenses += v; }
        void Earn(Company c, long v) { c.Money += v; c.Revenue += v; }

        public void AddLog(int company, LogKind kind, string text)
        {
            var e = new LogEntry(Round, company, kind, text);
            Log.Add(e);
            Logged?.Invoke(e);
        }
    }
}
