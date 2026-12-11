using System;
using System.Collections.Generic;
using System.Linq;

namespace Mircurius.Core
{
    /// <summary>
    /// v1.3 «Живое море»: терминалы в портах, выгодные фрахты (гонка за контрактом), тактические карты,
    /// опасности на карте (шторм, лёд, пираты) и задания кампании.
    /// </summary>
    public sealed partial class Game
    {
        /// <summary>Владелец терминала в порту (индекс компании, −1 — свободен).</summary>
        public readonly int[] TerminalOwner = NewOwners();
        public readonly List<Hazard> Hazards = new List<Hazard>();
        /// <summary>Кампания: раунд, в котором выполнено задание (0 — ещё нет или не выполнено).</summary>
        public int MissionRound { get; private set; }

        static int[] NewOwners()
        {
            var a = new int[WorldData.Ports.Length];
            for (int i = 0; i < a.Length; i++) a[i] = -1;
            return a;
        }

        /// <summary>Начало партии: карта «Форсаж» каждому, первый выгодный фрахт и первый шторм.</summary>
        void InitLiving()
        {
            if (Settings.Tactics) foreach (var c in Companies) c.Hand.Add(Tactic.Boost);
            if (Settings.Hazards) SpawnStorm();
            SpawnHotContract();
        }

        /// <summary>Каждый раунд: доход причалов, выгодные фрахты, дрейф штормов.</summary>
        void LivingRound()
        {
            TerminalRound();
            ExpireHotContracts();
            // Задание «выгодный фрахт»: новый фрахт каждый раунд.
            if (Rng.Next(100) < (HotMission ? 100 : 55)) SpawnHotContract();
            HazardRound();
        }

        // ───────────────────────── терминалы ─────────────────────────

        public static long TerminalPrice(int port) => Rules.TerminalBasePrice + (long)Rules.TerminalSizePrice * WorldData.Ports[port].Size;
        /// <summary>Сбор с чужого судна за заход к терминалу.</summary>
        public static long TerminalFee(int port) => Rules.TerminalFeeBase + (long)Rules.TerminalFeeSize * WorldData.Ports[port].Size;
        /// <summary>Доход причала за раунд.</summary>
        public static long TerminalIncome(int port) => Rules.TerminalIncomeBase + (long)Rules.TerminalIncomeSize * WorldData.Ports[port].Size;
        public int TerminalCount(Company c) { int n = 0; foreach (int o in TerminalOwner) if (o == c.Index) n++; return n; }
        public IEnumerable<int> TerminalsOf(Company c) => Enumerable.Range(0, TerminalOwner.Length).Where(p => TerminalOwner[p] == c.Index);

        public bool CanBuyTerminal(Company c, out string reason)
        {
            reason = null;
            if (!Settings.Terminals) { reason = ""; return false; }
            if (c != Active || IsOver) { reason = Loc.T("err.notYourTurn"); return false; }
            int port = Map.Nodes[ActiveShip.Node].Port;
            if (port < 0) { reason = Loc.T("err.terminalInPort"); return false; }
            if (PortClosed(port)) { reason = Loc.T("err.portClosed"); return false; }
            if (TerminalOwner[port] >= 0) { reason = Loc.F("err.terminalOwned", Companies[TerminalOwner[port]].Name); return false; }
            if (TerminalCount(c) >= Rules.MaxTerminals) { reason = Loc.F("err.terminalMax", Rules.MaxTerminals); return false; }
            if (c.Money < TerminalPrice(port)) { reason = Loc.F("err.needMoney", new Cash(TerminalPrice(port))); return false; }
            return true;
        }

        public bool BuyTerminal(Company c)
        {
            if (!CanBuyTerminal(c, out _)) return false;
            int port = Map.Nodes[ActiveShip.Node].Port;
            long price = TerminalPrice(port);
            Spend(c, price);
            TerminalOwner[port] = c.Index;
            UpdateFleetValues();
            AddLog(c.Index, LogKind.Money, new LocText("log.terminal", c.Name, PortL(port), new Cash(price)));
            return true;
        }

        /// <summary>Заход в порт с терминалом: чужие платят владельцу, у своего причала портовый сбор не берётся.</summary>
        bool TerminalArrival(Ship ship, int port, StepReport rep)
        {
            if (!Settings.Terminals) return false;
            int owner = TerminalOwner[port];
            if (owner < 0) return false;
            var comp = Companies[ship.Owner];
            if (owner == comp.Index) { rep.Add("rep.ownBerth", PortL(port)); return true; }
            var o = Companies[owner];
            long fee = TerminalFee(port);
            Spend(comp, fee);
            Earn(o, fee);
            o.TerminalIncome += fee;
            rep.Add("rep.terminalFee", o.Name, new Cash(fee));
            AddLog(owner, LogKind.Good, new LocText("log.terminalFee", o.Name, comp.Name, PortL(port), new Cash(fee)));
            return false;
        }

        void TerminalRound()
        {
            if (!Settings.Terminals) return;
            foreach (var c in Companies)
            {
                long income = 0;
                for (int p = 0; p < TerminalOwner.Length; p++) if (TerminalOwner[p] == c.Index) income += TerminalIncome(p);
                if (income <= 0) continue;
                Earn(c, income);
                c.TerminalIncome += income;
                AddLog(c.Index, LogKind.Money, new LocText("log.terminalIncome", c.Name, new Cash(income)));
            }
        }

        // ───────────────────────── выгодный фрахт ─────────────────────────

        public IEnumerable<Contract> HotContracts => Market.SelectMany(l => l).Where(c => c.Hot);

        public Contract FindMarketContract(int id)
        {
            if (id <= 0) return null;
            foreach (var l in Market) foreach (var c in l) if (c.Id == id) return c;
            return null;
        }

        /// <summary>Следить за контрактом: если соперник заберёт его первым, игрок узнает об этом.</summary>
        public void ToggleWatch(Company c, Contract ct)
        {
            if (ct == null) return;
            c.WatchId = c.WatchId == ct.Id ? 0 : ct.Id;
        }

        bool HotMission => Campaign.Of(this)?.Goal == GoalKind.Hot;

        void SpawnHotContract()
        {
            int hot = 0;
            foreach (var l in Market) foreach (var c in l) if (c.Hot) hot++;
            if (hot >= Rules.MaxHot + (HotMission ? 1 : 0)) return;
            var ports = Enumerable.Range(0, Market.Length).Where(p => !PortClosed(p) && !Market[p].Any(c => c.Hot)).ToList();
            if (ports.Count == 0) return;
            float total = ports.Sum(p => (float)WorldData.Ports[p].Size);
            float r = (float)Rng.NextDouble() * total;
            int port = ports[0];
            foreach (int p in ports) { r -= WorldData.Ports[p].Size; if (r <= 0) { port = p; break; } }
            var ct = MakeContract(port);
            if (ct == null) return;
            ct.Pay = (int)((long)ct.Pay * Rules.HotPayPct / 100 / 1000) * 1000;
            ct.Hot = true;
            ct.ExpiresRound = Math.Min(Settings.Rounds, Round + Rules.HotLifeRounds - 1);
            var list = Market[port];
            int idx = list.FindLastIndex(x => !x.Hot && !x.Rush);
            if (idx < 0) return;
            list.RemoveAt(idx);
            list.Add(ct);
            AddLog(-1, LogKind.Info, new LocText("log.hot", CargoL(ct.Cargo), PortL(port), PortL(ct.To), new Cash(ct.Pay), ct.ExpiresRound));
        }

        void ExpireHotContracts()
        {
            for (int p = 0; p < Market.Length; p++)
                if (Market[p].RemoveAll(c => c.Hot && c.ExpiresRound < Round) > 0) RefillMarket(p);
            foreach (var c in Companies) if (c.WatchId != 0 && FindMarketContract(c.WatchId) == null) c.WatchId = 0;
        }

        /// <summary>Контракт ушёл с биржи: компании, которые за ним следили, узнают, кто его забрал.</summary>
        void ContractTaken(Company taker, Contract c)
        {
            if (c.Hot)
            {
                taker.HotTaken++;
                AddLog(taker.Index, LogKind.Good, new LocText("log.hotTaken", taker.Name, CargoL(c.Cargo), PortL(c.From), new Cash(c.Pay)));
            }
            foreach (var o in Companies)
            {
                if (o.WatchId != c.Id) continue;
                o.WatchId = 0;
                if (o != taker) AddLog(o.Index, LogKind.Bad, new LocText("log.sniped", o.Name, taker.Name, CargoL(c.Cargo), PortL(c.From)));
            }
        }

        // ───────────────────────── тактические карты ─────────────────────────

        public static readonly Tactic[] AllTactics = { Tactic.Boost, Tactic.Pilot, Tactic.Rush, Tactic.Shield };
        public static LocText CardL(Tactic t) => new LocText("card." + t);

        /// <summary>Получить карту (если рука полна — карта сгорает).</summary>
        public void GiveCard(Company c, Tactic t, StepReport rep)
        {
            if (!Settings.Tactics) return;
            if (c.Hand.Count >= Rules.HandSize) { rep?.Add("rep.cardLost", CardL(t)); return; }
            c.Hand.Add(t);
            rep?.Add("rep.card", CardL(t));
            AddLog(c.Index, LogKind.Good, new LocText("log.card", c.Name, CardL(t)));
        }

        void DrawCard(Company c, StepReport rep)
        {
            if (!Settings.Tactics) return;
            GiveCard(c, AllTactics[Rng.Next(AllTactics.Length)], rep);
        }

        public bool CanPlay(Ship ship, Tactic t, out string reason)
        {
            reason = null;
            var comp = Companies[ship.Owner];
            if (!Settings.Tactics || !comp.Hand.Contains(t)) { reason = ""; return false; }
            if (comp != Active || ship != ActiveShip || IsOver) { reason = Loc.T("err.notYourTurn"); return false; }
            switch (t)
            {
                case Tactic.Boost: if (ship.RollBonus >= Rules.BoostBonus) { reason = Loc.T("err.cardActive"); return false; } break;
                case Tactic.Pilot: if (ship.Pilot) { reason = Loc.T("err.cardActive"); return false; } break;
                case Tactic.Shield: if (ship.Shield) { reason = Loc.T("err.cardActive"); return false; } break;
                case Tactic.Rush:
                    {
                        int port = Map.Nodes[ship.Node].Port;
                        if (port < 0 || PortClosed(port)) { reason = Loc.T("err.rushInPort"); return false; }
                        if (Market[port].Any(c => c.Rush)) { reason = Loc.T("err.cardActive"); return false; }
                        break;
                    }
            }
            return true;
        }

        public bool PlayCard(Ship ship, Tactic t)
        {
            if (!CanPlay(ship, t, out _)) return false;
            var comp = Companies[ship.Owner];
            switch (t)
            {
                case Tactic.Boost: ship.RollBonus += Rules.BoostBonus; break;
                case Tactic.Pilot: ship.Pilot = true; break;
                case Tactic.Shield: ship.Shield = true; break;
                case Tactic.Rush:
                    {
                        int port = Map.Nodes[ship.Node].Port;
                        var c = MakeContract(port);
                        if (c == null) return false;
                        int pct = Settings.Deadlines ? Rules.RushPayPct : Rules.RushPayPctNoDeadlines;
                        c.Pay = (int)((long)c.Pay * pct / 100 / 1000) * 1000;
                        c.DeadlineTurns = RushDeadlineFor(c.Distance);
                        c.Rush = true;
                        var list = Market[port];
                        int idx = list.FindLastIndex(x => !x.Hot);
                        if (idx >= 0 && list.Count >= Rules.ContractsPerPort) list.RemoveAt(idx);
                        list.Insert(0, c);   // первый в очереди — без сбора брокера
                        break;
                    }
            }
            comp.Hand.Remove(t);
            AddLog(comp.Index, LogKind.Info, new LocText("log.playCard", comp.Name, CardL(t)));
            return true;
        }

        // ───────────────────────── опасности ─────────────────────────

        HashSet<int> _nsrNodes;

        /// <summary>Лёд на Северном морском пути: первый и последний месяц навигации.</summary>
        public bool IceSeason => Settings.Hazards && NsrOpen && (Date.Month == 7 || Date.Month == 10);

        public HashSet<int> NsrNodes
        {
            get
            {
                if (_nsrNodes != null) return _nsrNodes;
                _nsrNodes = new HashSet<int>();
                foreach (var e in Map.Edges)
                {
                    if (e.Tag != "nsr") continue;
                    if (Map.Nodes[e.A].Port < 0) _nsrNodes.Add(e.A);
                    if (Map.Nodes[e.B].Port < 0) _nsrNodes.Add(e.B);
                }
                return _nsrNodes;
            }
        }

        public HazardKind? HazardAt(int node)
        {
            if (!Settings.Hazards) return null;
            foreach (var h in Hazards) if (h.Nodes.Contains(node)) return h.Kind;
            if (IceSeason && NsrNodes.Contains(node)) return HazardKind.Ice;
            return null;
        }

        /// <summary>Первая опасность на пути хода (стартовый узел не считается).</summary>
        public HazardKind? HazardOnPath(MapGraph.Move m)
        {
            if (m == null || !Settings.Hazards) return null;
            for (int i = 1; i < m.Path.Count; i++)
            {
                var h = HazardAt(m.Path[i]);
                if (h != null) return h;
            }
            return null;
        }

        void RebuildHazard(Hazard h)
        {
            h.Nodes.Clear();
            // 1.4.0: зона — в милях, а не в узлах: на любом уровне карты она одного размера.
            var d = Map.MilesFrom(h.Center, null);
            float r = h.Radius * Rules.HazardRadiusNm + 1f;
            for (int i = 0; i < d.Length; i++)
                if (d[i] <= r && Map.Nodes[i].Port < 0) h.Nodes.Add(i);
        }

        /// <summary>Шанс, что опасность ударит по судну, в процентах.</summary>
        public static int HazardChance(HazardKind k) => k == HazardKind.Storm ? 50 : k == HazardKind.Ice ? 45 : 35;

        /// <summary>Судно прошло через опасную зону. true — опасность ударила.</summary>
        bool HazardStrike(Ship ship, HazardKind kind, StepReport rep)
        {
            var name = new LocText("hz." + kind);
            // Ледовый класс и охрана: эта опасность судну не страшна.
            if (HazardImmune(ship, kind)) { rep.Add("rep.hazardImmune", name, new LocText("upg." + ImmunityTo(kind))); return false; }
            if (Rng.Next(100) >= HazardChanceFor(ship, kind)) { rep.Add("rep.hazardPassed", name); return false; }
            long money = kind == HazardKind.Storm ? -(25_000 + ship.CargoValue * 4 / 100)
                       : kind == HazardKind.Pirates ? -(70_000 + ship.CargoValue * 10 / 100) : 0;
            int skip = kind == HazardKind.Pirates ? 0 : 1;
            // Усиленный корпус: шторм вдвое слабее и без потери хода.
            if (kind == HazardKind.Storm && ship.Has(Upgrade.StrongHull)) { money /= 2; skip = 0; }
            if (kind != HazardKind.Pirates) AddWear(ship, Rules.WearOnStrike);
            var title = new LocText("hz." + kind + ".title");
            rep.EventTitle = title;
            rep.EventText = new LocText("hz." + kind + ".text");
            rep.EventIsBad = true;
            ApplyEventEffects(ship, rep, title, true, skip, money, 0);
            return true;
        }

        void HazardRound()
        {
            if (!Settings.Hazards) return;
            Hazards.RemoveAll(h => h.UntilRound < Round);
            foreach (var h in Hazards)
            {
                if (h.Kind != HazardKind.Storm) continue;
                // Шторм дрейфует примерно на радиус зоны за раунд — на любом уровне карты одинаково.
                int hops = Math.Max(1, (int)Math.Round(Rules.HazardRadiusNm / Map.StepNm)), prev = -1;
                for (int k = 0; k < hops; k++)
                {
                    var options = Map.Nodes[h.Center].Edges.Select(e => Map.Edges[e].Other(h.Center))
                        .Where(x => Map.Nodes[x].Port < 0 && x != prev).ToList();
                    if (options.Count == 0) break;
                    prev = h.Center;
                    h.Center = options[Rng.Next(options.Count)];
                }
                RebuildHazard(h);
            }
            if (Hazards.Count(h => h.Kind == HazardKind.Storm) < 2 && Rng.Next(100) < 35) SpawnStorm();
            if (!Hazards.Any(h => h.Kind == HazardKind.Pirates) && Rng.Next(100) < 14) SpawnPirates();
            if ((Date.Month == 7 && DateOf(Round - 1).Month == 6) || (Date.Month == 10 && DateOf(Round - 1).Month == 9))
                AddLog(-1, LogKind.Info, new LocText("log.ice"));
        }

        void SpawnStorm()
        {
            var nodes = Map.Nodes.Where(n => (n.Kind == NodeKind.Sea || n.Kind == NodeKind.Event) && !NsrNodes.Contains(n.Id)).ToList();
            if (nodes.Count == 0) return;
            var c = nodes[Rng.Next(nodes.Count)];
            var h = new Hazard { Kind = HazardKind.Storm, Center = c.Id, Radius = 1, UntilRound = Math.Min(Settings.Rounds, Round + 2 + Rng.Next(3)) };
            RebuildHazard(h);
            Hazards.Add(h);
            AddLog(-1, LogKind.Info, new LocText("log.storm", new LocText(c.NameKey), h.UntilRound));
        }

        void SpawnPirates()
        {
            bool aden = Rng.Next(100) < 60;
            if (!Map.ByKey.TryGetValue(aden ? "ADEN" : "GUIN", out int center)) return;
            var h = new Hazard { Kind = HazardKind.Pirates, Center = center, Radius = aden ? 2 : 1, UntilRound = Math.Min(Settings.Rounds, Round + 4 + Rng.Next(3)) };
            RebuildHazard(h);
            Hazards.Add(h);
            AddLog(-1, LogKind.Info, new LocText("log.pirates", new LocText(Map.Nodes[center].NameKey), h.UntilRound));
        }

        // ───────────────────────── кампания ─────────────────────────

        /// <summary>Задание выполнено после хода компании-игрока (место 0)?</summary>
        bool CheckMission()
        {
            var m = Campaign.Of(this);
            if (m == null || Active.Index != 0) return false;
            if (Campaign.Progress(this, Active) < m.Target) return false;
            MissionRound = Round;
            return true;
        }
    }
}
