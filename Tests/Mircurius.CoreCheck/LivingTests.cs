using System;
using System.Linq;
using Mircurius.Core;

namespace Mircurius.CoreCheck
{
    /// <summary>v1.3: терминалы, выгодные фрахты, тактические карты, опасности, кампания, ранги.</summary>
    public static class LivingTests
    {
        static Game NewGame(Action<GameSettings> tweak = null, int players = 2, int seed = 5) => new Game(AiDriver.Settings(players, seed, tweak));

        static int PortOf(Game g, Ship s) => g.Map.Nodes[s.Node].Port;

        [Test]
        public static void Terminal_Buy_FeeFromRivals_OwnBerth_Income()
        {
            var g = NewGame(s => s.Events = false);
            var me = g.Active; var ship = g.ActiveShip;
            int port = PortOf(g, ship);
            me.Money = 5_000_000;
            long price = Game.TerminalPrice(port);
            Check.True(g.CanBuyTerminal(me, out _), "можно купить терминал в порту");
            Check.True(g.BuyTerminal(me), "купили");
            Check.Equal(5_000_000L - price, me.Money, "списана цена");
            Check.Equal(price * Rules.TerminalValuePct / 100, me.TerminalValue, "в стоимость компании — 70%");
            Check.Equal(me.Money + me.FleetValue + me.TerminalValue - me.Debt, me.NetWorth, "стоимость компании учитывает терминал");
            Check.True(!g.CanBuyTerminal(me, out _), "второй раз нельзя");

            // Соперник заходит в порт с чужим терминалом: платит владельцу сбор.
            var rival = g.Companies[1]; var rs = rival.Ships[0];
            long rivalBefore = rival.Money, meBefore = me.Money;
            int prev = g.Map.Edges[g.Map.Nodes[g.Map.PortNode[port]].Edges[0]].Other(g.Map.PortNode[port]);
            rs.Node = prev;
            var rivalMove = g.Map.ShortestPath(prev, g.Map.PortNode[port], null);
            var rep = g.ApplyMove(rs, rivalMove);
            long fee = Game.TerminalFee(port);
            Check.Equal(meBefore + fee, me.Money, "владелец получил сбор");
            Check.True(rep.Lines.Any(l => l.Key == "rep.terminalFee"), "в отчёте соперника — сбор терминала");
            long portFee = g.Settings.Fees ? WorldData.Ports[port].Fee + (WorldData.Ports[port].Eu ? Rules.EuEtsFee : 0) : 0;
            Check.Equal(rivalBefore - fee - portFee - Game.FuelCost(g.Map.Miles(rivalMove), 100), rival.Money, "соперник заплатил сбор, портовый сбор и топливо");

            // Своё судно у своего причала портовый сбор не платит.
            ship.Node = prev;
            meBefore = me.Money;
            rep = g.ApplyMove(ship, g.Map.ShortestPath(prev, g.Map.PortNode[port], null));
            Check.True(rep.Lines.Any(l => l.Key == "rep.ownBerth"), "свой причал");
            Check.True(!rep.Lines.Any(l => l.Key == "rep.portFee"), "без портового сбора");

            // Доход причала — в начале каждого раунда.
            long m0 = me.Money;
            while (g.Round == 1) g.EndShipTurn();
            Check.Equal(m0 + Game.TerminalIncome(port), g.Companies[0].Money, "доход причала за раунд");
            Check.Equal(fee + Game.TerminalIncome(port), me.TerminalIncome, "учтён доход терминала");
        }

        [Test]
        public static void Terminal_LimitAndModuleOff()
        {
            var off = NewGame(s => s.Terminals = false);
            off.Active.Money = 9_000_000;
            Check.True(!off.CanBuyTerminal(off.Active, out _), "модуль выключен");

            var g = NewGame();
            var me = g.Active; var ship = g.ActiveShip;
            me.Money = 50_000_000;
            for (int p = 0, bought = 0; p < WorldData.Ports.Length && bought < Rules.MaxTerminals; p++)
            {
                ship.Node = g.Map.PortNode[p];
                if (g.PortClosed(p)) continue;
                Check.True(g.BuyTerminal(me), "терминал " + p);
                bought++;
            }
            Check.Equal(Rules.MaxTerminals, g.TerminalCount(me), "куплено по лимиту");
            ship.Node = g.Map.PortNode[WorldData.Ports.Length - 1];
            Check.True(!g.CanBuyTerminal(me, out _), "больше лимита нельзя");
        }

        [Test]
        public static void HotContract_RaceAndWatch()
        {
            var g = NewGame();
            var hot = g.HotContracts.ToList();
            Check.Equal(1, hot.Count, "в начале партии один выгодный фрахт");
            var c = hot[0];
            Check.True(c.ExpiresRound >= g.Round, "срок выгодного фрахта");
            Check.True(g.Log.Any(e => e.Text.Key == "log.hot"), "в журнале объявлен");

            var me = g.Companies[0];
            g.ToggleWatch(me, c);
            Check.Equal(c.Id, me.WatchId, "игрок следит");
            // Соперник успел первым.
            while (g.CurrentCompany != 1) g.EndShipTurn();
            var rs = g.ActiveShip;
            rs.Node = g.Map.PortNode[c.From];
            Check.True(g.TakeContract(rs, c), "соперник забрал выгодный фрахт");
            Check.Equal(1, g.Companies[1].HotTaken, "засчитан сопернику");
            Check.Equal(0, me.WatchId, "слежка снята");
            Check.True(g.Log.Any(e => e.Company == 0 && e.Text.Key == "log.sniped"), "игрок узнал, кто увёл груз");
            Check.Equal(Rules.ContractsPerPort, g.Market[c.From].Count, "биржа пополнилась");

            // Брокер не выбрасывает выгодный фрахт.
            var g2 = NewGame(seed: 9);
            var h2 = g2.HotContracts.First();
            g2.ActiveShip.Node = g2.Map.PortNode[h2.From];
            g2.BrokerReroll(g2.ActiveShip);
            Check.True(g2.Market[h2.From].Contains(h2), "выгодный фрахт пережил смену брокера");
        }

        [Test]
        public static void HotContracts_ExpireAndStayLimited()
        {
            var g = NewGame(s => { s.Rounds = 40; s.Events = false; }, 3, 11);
            int maxHot = 0, seen = 0;
            var ids = new System.Collections.Generic.HashSet<int>();
            while (!g.IsOver)
            {
                AiDriver.PlayTurn(g);
                var hot = g.HotContracts.ToList();
                maxHot = Math.Max(maxHot, hot.Count);
                foreach (var c in hot)
                {
                    ids.Add(c.Id);
                    Check.True(c.ExpiresRound >= g.Round || g.IsOver, "просроченный фрахт убран");
                }
            }
            seen = ids.Count;
            Check.True(maxHot <= Rules.MaxHot, "не больше двух выгодных фрахтов");
            Check.True(seen >= 5, "за партию появилось несколько выгодных фрахтов: " + seen);
        }

        [Test]
        public static void Cards_BoostPilotRushShield()
        {
            var g = NewGame(s => { s.Events = false; s.Hazards = false; });
            var me = g.Active; var ship = g.ActiveShip;
            Check.True(me.Hand.SequenceEqual(new[] { Tactic.Boost }), "в начале на руке «Форсаж»");
            Check.True(g.PlayCard(ship, Tactic.Boost), "сыграли «Форсаж»");
            Check.Equal(0, me.Hand.Count, "карта ушла с руки");
            int r = g.RollDice();
            Check.Equal(g.LastDie + g.LastDoubleBonus + Rules.BoostBonus, r, "+" + Rules.BoostBonus + " к броску");
            Check.True(!g.PlayCard(ship, Tactic.Boost), "второй «Форсаж» — нет карты");

            // Рука не больше трёх карт.
            for (int i = 0; i < 5; i++) g.GiveCard(me, Tactic.Pilot, null);
            Check.Equal(Rules.HandSize, me.Hand.Count, "рука — три карты");

            // «Лоцман»: канал без сбора.
            int suezA = -1, suezB = -1;
            foreach (var e in g.Map.Edges) if (e.Tag == "suez") { suezA = e.A; suezB = e.B; break; }
            ship.Node = suezA;
            g.PlayCard(ship, Tactic.Pilot);
            long before = me.Money;
            var suezMove = g.Map.ShortestPath(suezA, suezB, null);
            var rep = g.ApplyMove(ship, suezMove);
            Check.True(rep.Lines.Any(l => l.Key == "rep.pilotCanal") && !rep.Lines.Any(l => l.Key == "rep.suez"), "Суэц без сбора");
            Check.True(!ship.Pilot, "«Лоцман» на один переход");
            int fee = g.Map.Nodes[suezB].Port >= 0 && g.Settings.Fees ? WorldData.Ports[g.Map.Nodes[suezB].Port].Fee : 0;
            Check.Equal(before - Game.FuelCost(g.Map.Miles(suezMove), 100) - fee, me.Money, "заплачено только топливо (и сбор порта)");

            // «Срочный фрахт»: двойная оплата, короткий срок, первым в очереди.
            var g2 = NewGame(seed: 21);
            var s2 = g2.ActiveShip; int port = PortOf(g2, s2);
            g2.GiveCard(g2.Active, Tactic.Rush, null);
            Check.True(g2.PlayCard(s2, Tactic.Rush), "сыграли «Срочный фрахт»");
            var rush = g2.Market[port][0];
            Check.True(rush.Rush, "срочный — первый на бирже");
            Check.Equal(Rules.ContractsPerPort, g2.Market[port].Count, "на бирже по-прежнему три");
            Check.Equal(Game.RushDeadlineFor(rush.Distance), rush.DeadlineTurns, "короткий срок");
            Check.Equal(0, g2.TakeCost(s2, rush, out _), "без брокера");

            // «Полис»: ущерб от события не списан.
            int shielded = 0;
            for (int seed = 0; seed < 300 && shielded == 0; seed++)
            {
                var g3 = NewGame(s => { s.Finance = false; s.Hazards = false; }, 2, seed);
                var ship3 = g3.ActiveShip;
                g3.GiveCard(g3.Active, Tactic.Shield, null);
                g3.PlayCard(ship3, Tactic.Shield);
                var ev = g3.Map.Nodes.First(n => n.Kind == NodeKind.Event);
                int prev = g3.Map.Edges[ev.Edges[0]].Other(ev.Id);
                ship3.Node = prev;
                long b = g3.Active.Money;
                var move3 = g3.Map.ShortestPath(prev, ev.Id, null);
                var rep3 = g3.ApplyMove(ship3, move3);
                if (!ship3.Shield)
                {
                    shielded++;
                    Check.Equal(b - Game.FuelCost(g3.Map.Miles(move3), 100), g3.Active.Money, "ущерб покрыт «Полисом»");
                }
            }
            Check.True(shielded > 0, "нашлось событие с убытком");
        }

        [Test]
        public static void Hazards_ZonesStrikeAndPilotProtects()
        {
            var g = NewGame(s => s.Events = false);
            Check.True(g.Hazards.Count(h => h.Kind == HazardKind.Storm) == 1, "в начале партии один шторм");
            var storm = g.Hazards[0];
            Check.True(storm.Nodes.Contains(storm.Center), "центр шторма в зоне");
            Check.True(storm.Nodes.All(n => g.Map.Nodes[n].Port < 0), "порты не в зоне");
            Check.Equal(HazardKind.Storm, g.HazardAt(storm.Center), "опасность в центре");

            // Много переходов через центр шторма: доля ударов около 50%.
            int hits = 0, trials = 400;
            int from = g.Map.Edges[g.Map.Nodes[storm.Center].Edges[0]].Other(storm.Center);
            var ship = g.ActiveShip;
            for (int i = 0; i < trials; i++)
            {
                ship.Node = from; ship.SkipTurns = 0;
                var rep = g.ApplyMove(ship, g.Map.ShortestPath(from, storm.Center, null));
                if (rep.EventTitle?.Key == "hz.Storm.title") { hits++; Check.Equal(1, ship.SkipTurns, "шторм: потеря хода"); }
            }
            Check.True(hits > trials * 0.38 && hits < trials * 0.62, "шторм бьёт примерно в половине случаев: " + hits);

            ship.Node = from; ship.Wear = 0;   // после сотни штормов судно изношено — поломка не про «Лоцмана»
            g.GiveCard(g.Active, Tactic.Pilot, null);
            g.PlayCard(ship, Tactic.Pilot);
            var safe = g.ApplyMove(ship, g.Map.ShortestPath(from, storm.Center, null));
            Check.True(safe.Lines.Any(l => l.Key == "rep.pilotSafe") && safe.EventTitle == null, "«Лоцман» проводит без потерь: " + string.Join(",", safe.Lines.Select(l => l.Key)) + " / " + safe.EventTitle?.Key + " hand=" + string.Join(",", g.Active.Hand) + " pilot=" + ship.Pilot);

            // Лёд — только в июле и октябре на СМП.
            var arctic = NewGame(s => s.Scenario = Scenario.ArcticSummer);
            AiDriver.PlayUntilRound(arctic, 3);
            Check.Equal(7, arctic.Date.Month, "июль");
            Check.True(arctic.IceSeason, "лёд на СМП в июле");
            int nsr = arctic.NsrNodes.First();
            Check.Equal(HazardKind.Ice, arctic.HazardAt(nsr), "узел СМП во льдах");
            AiDriver.PlayUntilRound(arctic, 6);
            Check.True(!arctic.IceSeason, "в августе льда нет");

            var off = NewGame(s => s.Hazards = false);
            Check.Equal(0, off.Hazards.Count, "модуль выключен — опасностей нет");
        }

        [Test]
        public static void Save_V5_KeepsLivingState()
        {
            var g = new Game(AiDriver.Settings(3, 77, s => s.Rounds = 30));
            AiDriver.PlayUntilRound(g, 10);
            var me = g.Companies[0];
            me.Money = 9_000_000;
            g.GiveCard(me, Tactic.Shield, null);
            var hot = g.HotContracts.FirstOrDefault();
            if (hot != null) g.ToggleWatch(me, hot);
            while (g.CurrentCompany != 0) AiDriver.PlayTurn(g);
            if (g.Map.Nodes[g.ActiveShip.Node].Port >= 0) g.BuyTerminal(me);
            g.ActiveShip.Pilot = true; g.ActiveShip.Shield = true;

            string s1 = g.Serialize();
            var g2 = Game.Deserialize(s1);
            Check.True(g2 != null, "читается");
            Check.Equal(s1, g2.Serialize(), "побайтно");
            Check.True(g2.Companies[0].Hand.SequenceEqual(me.Hand), "карты на руке");
            Check.Equal(me.WatchId, g2.Companies[0].WatchId, "слежка");
            Check.True(g2.TerminalOwner.SequenceEqual(g.TerminalOwner), "терминалы");
            Check.Equal(g.Hazards.Count, g2.Hazards.Count, "опасности");
            for (int i = 0; i < g.Hazards.Count; i++) Check.True(g.Hazards[i].Nodes.SetEquals(g2.Hazards[i].Nodes), "зона опасности " + i);
            Check.Equal(g.HotContracts.Count(), g2.HotContracts.Count(), "выгодные фрахты");
            Check.Equal(me.NetWorth, g2.Companies[0].NetWorth, "стоимость с терминалами");
            AiDriver.PlayToEnd(g); AiDriver.PlayToEnd(g2);
            Check.Equal(g.Serialize(), g2.Serialize(), "партия после загрузки идёт так же");
        }

        [Test]
        public static void Campaign_MissionsFinishOnGoal_AndStars()
        {
            for (int i = 0; i < Campaign.Missions.Length; i++)
            {
                var m = Campaign.Missions[i];
                Check.True(m.Star3 < m.Star2 && m.Star2 < m.Rounds, "звёзды по порядку: " + m.Id);
                var s = m.Build("Игрок", 100 + i, i);
                Check.Equal(1 + m.Rivals, s.Players.Count, "соперников: " + m.Id);
                Check.True(!s.Players[0].IsAI && s.Players.Skip(1).All(p => p.IsAI), "игрок первый: " + m.Id);
                Check.Equal(i, s.Mission, "номер задания");
                // ИИ за игрока (сильный) проходит задание.
                s.Players[0].IsAI = true; s.Players[0].AiLevel = 2;
                var g = new Game(s);
                Check.True(g.Log.Any(e => e.Text.Parts != null && e.Text.Parts.Any(p => p?.Key == "mis." + m.Id + ".title")), "задание объявлено: " + m.Id);
                AiDriver.PlayToEnd(g);
                Check.True(g.IsOver, "партия закончилась");
                if (g.MissionRound > 0)
                {
                    Check.True(Campaign.Progress(g, g.Companies[0]) >= m.Target, "цель достигнута: " + m.Id);
                    Check.Equal(g.MissionRound, g.Round, "партия закончилась в раунде выполнения: " + m.Id);
                    Check.True(g.Log.Any(e => e.Text.Key == "log.missionDone"), "в журнале — задание выполнено");
                }
                else Check.True(g.Log.Any(e => e.Text.Key == "log.missionFail"), "в журнале — задание провалено");
            }
            var mm = Campaign.Missions[0];
            Check.Equal(3, Campaign.Stars(mm, mm.Star3), "три звезды");
            Check.Equal(2, Campaign.Stars(mm, mm.Star3 + 1), "две звезды");
            Check.Equal(1, Campaign.Stars(mm, mm.Star2 + 1), "одна звезда");
            Check.Equal(0, Campaign.Stars(mm, 0), "не выполнено");
        }

        [Test]
        public static void Captain_RankGrowsWithXp()
        {
            Check.Equal(0, Captain.Rank(0), "кадет");
            Check.Equal(1, Captain.Rank(Captain.Thresholds[1]), "второй ранг");
            Check.Equal(Captain.RankCount - 1, Captain.Rank(1_000_000), "высший ранг");
            Check.Equal(-1, Captain.NextAt(Captain.RankCount - 1), "дальше некуда");
            var s = AiDriver.Settings(2, 3, x => x.Rounds = 16);
            s.Players[0].IsAI = false;
            var g = new Game(s);
            // Человек не ходит в тестовом драйвере — играем за него тем же ИИ.
            g.Companies[0].IsAI = true;
            AiDriver.PlayToEnd(g);
            g.Companies[0].IsAI = false;
            int xp = Captain.GameXp(g, 0);
            Check.True(xp >= 20 && xp <= 900, "опыт за партию: " + xp);
            Check.Equal(Math.Min(900, xp + 180), Captain.GameXp(g, 3), "звёзды дают опыт");
        }
    }
}
