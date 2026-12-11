using System;
using System.Linq;
using Mircurius.Core;

namespace Mircurius.CoreCheck
{
    /// <summary>v1.1: модернизация, продажа, кредит, страховка, сценарии, «Соло», «Партия дня».</summary>
    public static class FleetTests
    {
        static Game NewGame(Action<GameSettings> tweak = null, int players = 2, int seed = 5) => new Game(AiDriver.Settings(players, seed, tweak));

        [Test]
        public static void Upgrades_CostMoney_AddHalfToValue_AndWork()
        {
            var g = NewGame();
            var comp = g.Active; var ship = g.ActiveShip;
            comp.Money = 5_000_000;
            Check.True(g.CanUpgrade(ship, Upgrade.ExtraHold, out _), "можно купить трюм в порту");
            Check.True(g.BuyUpgrade(ship, Upgrade.ExtraHold), "купили трюм");
            Check.Equal(5_000_000L - Rules.UpgradeHoldPrice, comp.Money, "списана цена");
            Check.Equal((long)Rules.UpgradeHoldPrice / 2, comp.FleetValue, "в стоимость компании — половина");
            Check.True(!g.CanUpgrade(ship, Upgrade.ExtraHold, out _), "второй раз нельзя");
            Check.Equal(3, ship.HoldCount, "три трюма");

            int port = g.Map.Nodes[ship.Node].Port;
            for (int i = 0; i < 3; i++) Check.True(g.TakeContract(ship, g.Market[port][0]), "груз в трюм " + (i + 1));
            Check.Equal(0, ship.FreeHolds, "все три трюма заняты");
            Check.Equal(-1, g.TakeCost(ship, g.Market[port][0], out _), "четвёртый не влезает");

            g.BuyUpgrade(ship, Upgrade.FastEngine);
            int min = int.MaxValue, max = 0;
            for (int i = 0; i < 300; i++) { int r = g.RollDice(); min = Math.Min(min, r); max = Math.Max(max, r); }
            Check.Equal(3 + Rules.FastEngineBonus, min, "скоростной двигатель: минимум 3 + " + Rules.FastEngineBonus);
            Check.Equal(12 + Rules.DoubleBonus + Rules.FastEngineBonus, max, "скоростной двигатель: максимум 6+6, дубль и двигатель");

            var plain = NewGame(s => s.Fees = false);
            var eco = NewGame(s => s.Fees = false);
            eco.Active.Money = 5_000_000;
            eco.BuyUpgrade(eco.ActiveShip, Upgrade.EcoEngine);
            var c = plain.Market[plain.Map.Nodes[plain.ActiveShip.Node].Port][0];
            var e1 = plain.EstimateDelivery(plain.ActiveShip, c);
            var c2 = eco.Market[eco.Map.Nodes[eco.ActiveShip.Node].Port][0];
            var e2 = eco.EstimateDelivery(eco.ActiveShip, c2);
            Check.Equal(e1.Distance, e2.Distance, "тот же рейс");
            Check.Equal(e1.Net + Game.FuelCost(e1.Miles, 100) - Game.FuelCost(e1.Miles, Rules.EcoFuelPct), e2.Net, "СПГ экономит 40% топлива");
        }

        [Test]
        public static void AdBonus_OnlyHumanVsAi_EveryFiveRounds_SavedAndNotInRecords()
        {
            var g = NewGame(s => s.Players[0].IsAI = false);
            var me = g.Active;
            long money = me.Money;
            Check.True(g.CanTakeAdBonus(me), "человек против ИИ, свой ход — можно");
            Check.True(g.TakeAdBonus(me), "взяли бонус");
            Check.Equal(money + Rules.AdBonus, me.Money, "деньги зачислены");
            Check.True(!g.CanTakeAdBonus(me), "второй раз в том же раунде нельзя");
            Check.Equal(g.Round + Rules.AdBonusEvery, g.NextAdBonusRound(me), "следующий — через 5 раундов");
            Check.Equal(me.NetWorth - Rules.AdBonus, me.EarnedWorth, "в рекорды бонус не идёт");

            var g2 = Game.Deserialize(g.Serialize());
            Check.True(g2 != null, "сохранение читается");
            Check.Equal(Rules.AdBonus, g2.Companies[0].AdBonus, "бонус сохранён");
            Check.Equal(me.AdBonusRound, g2.Companies[0].AdBonusRound, "раунд бонуса сохранён");

            int start = g.Round;
            while (g.Round < start + Rules.AdBonusEvery && !g.IsOver) g.EndShipTurn();
            while (g.Active != me && !g.IsOver) g.EndShipTurn();
            Check.True(g.CanTakeAdBonus(me), "через 5 раундов снова можно");
            Check.True(!g.CanTakeAdBonus(g.Companies[1]), "ИИ не берёт");

            var hotseat = NewGame(s => { s.Players[0].IsAI = false; s.Players[1].IsAI = false; });
            Check.True(!hotseat.CanTakeAdBonus(hotseat.Active), "против живого соперника нельзя");
            var solo = NewGame(s => { s.Players[0].IsAI = false; s.Mode = VictoryMode.Solo; }, players: 1);
            Check.True(!solo.CanTakeAdBonus(solo.Active), "в «Соло» нельзя");
            var daily = NewGame(s => { s.Players[0].IsAI = false; s.Daily = true; });
            Check.True(!daily.CanTakeAdBonus(daily.Active), "в партии дня нельзя");
        }

        [Test]
        public static void Upgrades_OnlyInPortAndOnOwnTurn()
        {
            var g = NewGame();
            g.Active.Money = 5_000_000;
            var other = g.Companies[1].Ships[0];
            Check.True(!g.CanUpgrade(other, Upgrade.EcoEngine, out _), "чужой ход");
            var ship = g.ActiveShip;
            ship.Node = g.Map.Nodes.First(n => n.Port < 0).Id;
            Check.True(!g.CanUpgrade(ship, Upgrade.EcoEngine, out _), "в море нельзя");
            g.Active.Money = 100;
            ship.Node = g.Map.PortNode[0];
            Check.True(!g.CanUpgrade(ship, Upgrade.EcoEngine, out _), "без денег нельзя");
        }

        [Test]
        public static void SellShip_AtBookValue_NetWorthUnchanged()
        {
            var g = NewGame();
            var comp = g.Active;
            comp.Money = 6_000_000;
            Check.True(!g.CanSellShip(comp.Ships[0], out _), "стартовое судно не продаётся");
            var bought = g.BuyShip(comp, ShipClass.Universal);
            Check.True(bought != null, "купили судно");
            g.BuyUpgrade(g.ActiveShip, Upgrade.EcoEngine);
            Check.True(!g.CanSellShip(g.ActiveShip, out _), "нельзя продать судно, которое ходит");
            long worth = comp.NetWorth;
            Check.True(g.CanSellShip(bought, out string why), "можно продать купленное: " + why);
            long price = g.SellShip(bought);
            Check.Equal(g.BookValue(new Ship { BoughtRound = g.Round }), price, "цена = остаточная стоимость");
            Check.Equal(worth, comp.NetWorth, "стоимость компании не изменилась");
            Check.Equal(1, comp.Ships.Count, "осталось одно судно");
        }

        [Test]
        public static void Loans_InterestEachRound_AndRepay()
        {
            var g = NewGame(s => s.Events = false);
            var comp = g.Active;
            for (int i = 0; i < 10; i++) g.Borrow(comp);
            Check.Equal(Rules.MaxDebt, comp.Debt, "кредит не больше лимита");
            Check.Equal(Rules.StartMoney + Rules.MaxDebt, comp.Money, "деньги на счёте");
            Check.Equal(Rules.StartMoney, comp.NetWorth, "долг вычитается из стоимости");
            long before = comp.Money;
            while (g.Round == 1) g.EndShipTurn();
            Check.Equal(before - Rules.MaxDebt * Rules.LoanInterestPct / 100, comp.Money, "проценты за раунд");
            while (g.CurrentCompany != comp.Index) g.EndShipTurn();
            while (g.CanRepay(comp)) g.Repay(comp);
            Check.Equal(0L, comp.Debt, "долг погашен");
            Check.True(!g.CanBorrow(g.Companies[1]), "брать кредит можно только в свой ход");

            var off = NewGame(s => s.Finance = false);
            Check.True(!off.CanBorrow(off.Active), "без модуля финансов кредита нет");
        }

        [Test]
        public static void Overdraft_CoversNegativeCash()
        {
            var g = NewGame(s => s.Events = false);
            var comp = g.Companies[0];
            comp.Money = -700_000;
            while (g.Round == 1) g.EndShipTurn();
            Check.True(comp.Money >= 0, "овердрафт закрыл минус");
            Check.Equal(1_000_000L, comp.Debt, "два шага кредита");
        }

        [Test]
        public static void Insurance_CoversEventLosses_AndCostsPremium()
        {
            int covered = 0;
            for (int seed = 0; seed < 200 && covered == 0; seed++)
            {
                var g = NewGame(seed: seed);
                var comp = g.Active;
                g.SetInsured(comp, true);
                var ship = g.ActiveShip;
                // Ищем узел события и ставим судно рядом, пока не выпадет событие с убытком.
                var ev = g.Map.Nodes.First(n => n.Kind == NodeKind.Event);
                var prev = g.Map.Edges[ev.Edges[0]].Other(ev.Id);
                ship.Node = prev;
                var move = g.Map.ShortestPath(prev, ev.Id, null);
                long before = comp.Money;
                var rep = g.ApplyMove(ship, move);
                long fuel = Game.FuelCost(g.Map.Miles(move), 100);
                if (comp.InsurancePaidOut > 0)
                {
                    covered++;
                    Check.Equal(before - fuel, comp.Money, "ущерб не списан — покрыт страховкой");
                    Check.True(rep.Lines.Any(l => l.Parts != null && l.Parts.Any(p => p?.Parts?.Any(q => q?.Key == "fx.insured") == true)) ||
                               rep.Lines.Any(l => l.Args != null && l.Args.OfType<LocText>().Any(a => a.Parts != null && a.Parts.Any(p => p?.Key == "fx.insured"))),
                               "в отчёте отмечено «покрыто страховкой»");
                }
            }
            Check.True(covered > 0, "нашлось событие с убытком");

            var g2 = NewGame(s => s.Events = false);
            g2.SetInsured(g2.Active, true);
            long m = g2.Active.Money;
            while (g2.Round == 1) g2.EndShipTurn();
            Check.Equal(m - Rules.InsurancePerShip, g2.Companies[0].Money, "взнос за одно судно");
        }

        [Test]
        public static void Scenarios_ApplyStartingConditions()
        {
            var suez = NewGame(s => s.Scenario = Scenario.SuezCrisis);
            Check.True(suez.Has(GlobalEffect.SuezBlocked) && suez.Has(GlobalEffect.RedSeaRisk), "Суэц закрыт, Красное море опасно");
            var panama = NewGame(s => { s.Scenario = Scenario.PanamaDrought; s.Rounds = 20; });
            Check.True(panama.Effects.Any(e => e.Type == GlobalEffect.PanamaDrought && e.UntilRound == 20), "засуха всю партию");
            var arctic = NewGame(s => s.Scenario = Scenario.ArcticSummer);
            Check.Equal(6, arctic.Date.Month, "арктическое лето начинается в июне");
            Check.True(!arctic.NsrOpen && arctic.DateOf(3).Month == 7, "СМП откроется в третьем раунде");
            var boom = NewGame(s => s.Scenario = Scenario.ContainerBoom);
            Check.True(boom.Effects.Any(e => e.Type == GlobalEffect.CargoBoom && e.Cargo == CargoType.Container), "контейнерный бум");
            Check.True(boom.Log.Any(e => e.Text.Key == "scen.ContainerBoom.news"), "новость сценария в журнале");
        }

        [Test]
        public static void Solo_EndsWhenTargetReached()
        {
            var g = NewGame(s => { s.Mode = VictoryMode.Solo; s.Rounds = 40; }, players: 1);
            Check.Equal(1, g.Companies.Count, "одна компания");
            g.Active.Money = Rules.SoloTarget;
            g.EndShipTurn();
            Check.True(g.IsOver, "цель достигнута — партия окончена");
            Check.Equal(1, g.SoloRound, "в первом раунде");
            Check.True(g.Log.Any(e => e.Text.Key == "log.soloDone"), "запись в журнале");

            var fail = NewGame(s => { s.Mode = VictoryMode.Solo; s.Rounds = 3; s.Events = false; }, players: 1);
            while (!fail.IsOver) fail.EndShipTurn();
            Check.Equal(0, fail.SoloRound, "цель не достигнута");
            Check.True(fail.Log.Any(e => e.Text.Key == "log.soloFail"), "запись о неудаче");
        }

        [Test]
        public static void Daily_SameForEveryone_DifferentNextDay()
        {
            var day = new DateTime(2026, 12, 2);
            string a = new Game(Game.DailySettings(day, "A")).Serialize();
            string b = new Game(Game.DailySettings(day, "A")).Serialize();
            Check.Equal(a, b, "одна и та же партия в один день");
            var s1 = Game.DailySettings(day, "A");
            var s2 = Game.DailySettings(day.AddDays(1), "A");
            Check.True(s1.Seed != s2.Seed, "завтра другая партия");
            Check.Equal(VictoryMode.Solo, s1.Mode, "партия дня — «Соло»");
            Check.True(s1.Daily, "флаг партии дня");
        }

        [Test]
        public static void Save_KeepsNewState()
        {
            var g = NewGame(s => { s.Scenario = Scenario.ArcticSummer; s.AiLevel = 2; }, players: 3);
            g.Players(0).AiLevel = 2;
            var comp = g.Active;
            comp.Money = 9_000_000;
            g.Borrow(comp);
            g.SetInsured(comp, true);
            g.BuyUpgrade(g.ActiveShip, Upgrade.FastEngine);
            g.BuyShip(comp, ShipClass.Universal);
            var g2 = Game.Deserialize(g.Serialize());
            Check.True(g2 != null, "читается");
            var c2 = g2.Companies[comp.Index];
            Check.Equal(comp.Debt, c2.Debt, "долг");
            Check.True(c2.Insured, "страховка");
            Check.True(c2.Ships[0].Has(Upgrade.FastEngine), "модернизация");
            Check.Equal(comp.FleetValue, c2.FleetValue, "стоимость флота");
            Check.Equal(Scenario.ArcticSummer, g2.Settings.Scenario, "сценарий");
            Check.Equal(g.Date, g2.Date, "дата со сдвигом сценария");
            Check.Equal(g.Serialize(), g2.Serialize(), "побайтно");
        }

        static PlayerSetup Players(this Game g, int i) => g.Settings.Players[i];
    }
}
