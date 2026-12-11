using System;
using System.Linq;

namespace Mircurius.Core
{
    /// <summary>v1.1: модернизация и продажа судов, кредиты, страховка, сценарии, «Партия дня».</summary>
    public sealed partial class Game
    {
        // ───────────────────────── модернизация ─────────────────────────

        public static readonly Upgrade[] AllUpgrades =
        {
            Upgrade.ExtraHold, Upgrade.FastEngine, Upgrade.EcoEngine,
            Upgrade.StrongHull, Upgrade.Security, Upgrade.IceClass, Upgrade.ReeferPlant,
        };

        public static int UpgradePrice(Upgrade u)
        {
            switch (u)
            {
                case Upgrade.ExtraHold: return Rules.UpgradeHoldPrice;
                case Upgrade.FastEngine: return Rules.UpgradeFastPrice;
                case Upgrade.EcoEngine: return Rules.UpgradeEcoPrice;
                case Upgrade.IceClass: return Rules.UpgradeIcePrice;
                case Upgrade.Security: return Rules.UpgradeSecurityPrice;
                case Upgrade.StrongHull: return Rules.UpgradeHullPrice;
                case Upgrade.ReeferPlant: return Rules.UpgradeReeferPrice;
                default: return 0;
            }
        }

        /// <summary>Модернизация — на верфи порта, только судно, которое сейчас ходит.</summary>
        public bool CanUpgrade(Ship ship, Upgrade u, out string reason)
        {
            reason = null;
            var comp = Companies[ship.Owner];
            if (ship.Has(u)) { reason = Loc.T("err.upgradeOwned"); return false; }
            // У моделей с уровнями третий трюм и скоростной двигатель даёт уровень.
            if (ship.Leveled && (u == Upgrade.ExtraHold || u == Upgrade.FastEngine)) { reason = Loc.T("err.upgradeByLevel"); return false; }
            // Рефустановка нужна только судну, которое берёт рефгрузы.
            if (u == Upgrade.ReeferPlant && Settings.Specialization && !CargoInfo.CanCarry(ship.Class, CargoType.Reefer))
            { reason = Loc.T("err.upgradeNoReefer"); return false; }
            if (comp != Active || ship != ActiveShip) { reason = Loc.T("err.notYourTurn"); return false; }
            int port = Map.Nodes[ship.Node].Port;
            if (port < 0) { reason = Loc.T("err.upgradeInPort"); return false; }
            if (PortClosed(port)) { reason = Loc.T("err.portClosed"); return false; }
            if (comp.Money < UpgradePrice(u)) { reason = Loc.F("err.needMoney", new Cash(UpgradePrice(u))); return false; }
            return true;
        }

        public bool BuyUpgrade(Ship ship, Upgrade u)
        {
            if (!CanUpgrade(ship, u, out _)) return false;
            var comp = Companies[ship.Owner];
            int price = UpgradePrice(u);
            Spend(comp, price);
            ship.Upgrades |= u;
            ship.UpgradeSpent += price;
            UpdateFleetValues();
            AddLog(comp.Index, LogKind.Money, new LocText("log.upgrade", comp.Name, ship.NameL, new LocText("upg." + u), new Cash(price)));
            return true;
        }

        // ───────────────────────── продажа судна ─────────────────────────

        /// <summary>
        /// Продать можно купленное судно (не стартовое), пустое, стоящее в порту, если у компании останется
        /// хотя бы одно судно и сейчас ходит другое. Цена = остаточная стоимость, поэтому стоимость компании не меняется.
        /// </summary>
        public bool CanSellShip(Ship ship, out string reason)
        {
            reason = null;
            var comp = Companies[ship.Owner];
            if (comp != Active) { reason = Loc.T("err.notYourTurn"); return false; }
            if (ship.BoughtRound <= 0) { reason = Loc.T("err.sellStarter"); return false; }
            if (ship == ActiveShip) { reason = Loc.T("err.sellActive"); return false; }
            if (comp.Ships.Count(s => !s.Sunk) <= 1) { reason = Loc.T("err.sellLast"); return false; }
            if (ship.HasCargo) { reason = Loc.T("err.sellCargo"); return false; }
            if (Map.Nodes[ship.Node].Port < 0) { reason = Loc.T("err.sellAtSea"); return false; }
            return true;
        }

        public long SellShip(Ship ship)
        {
            if (!CanSellShip(ship, out _)) return 0;
            var comp = Companies[ship.Owner];
            long price = BookValue(ship);
            int idx = comp.Ships.IndexOf(ship);
            comp.Ships.RemoveAt(idx);
            if (idx < CurrentShip) CurrentShip--;
            comp.Money += price;
            comp.ShipSales += price;
            UpdateFleetValues();
            AddLog(comp.Index, LogKind.Money, new LocText("log.sell", comp.Name, ship.NameL, new Cash(price)));
            return price;
        }

        // ───────────────────────── кредит и страховка ─────────────────────────

        public bool CanBorrow(Company c) => Settings.Finance && c == Active && !IsOver && c.Debt + Rules.LoanStep <= Rules.MaxDebt;

        public void Borrow(Company c)
        {
            if (!CanBorrow(c)) return;
            c.Debt += Rules.LoanStep;
            c.Money += Rules.LoanStep;
            AddLog(c.Index, LogKind.Money, new LocText("log.loan", c.Name, new Cash(Rules.LoanStep), new Cash(c.Debt)));
        }

        public long RepayAmount(Company c) => Math.Min(Rules.LoanStep, c.Debt);

        public bool CanRepay(Company c) => Settings.Finance && c == Active && !IsOver && c.Debt > 0 && c.Money >= RepayAmount(c);

        public void Repay(Company c)
        {
            if (!CanRepay(c)) return;
            long v = RepayAmount(c);
            c.Debt -= v;
            c.Money -= v;
            AddLog(c.Index, LogKind.Money, new LocText("log.repay", c.Name, new Cash(v), new Cash(c.Debt)));
        }

        // ───────────────────────── деньги за видео (бесплатная версия) ─────────────────────────

        /// <summary>
        /// Видео за деньги: только человек в обычной партии против ИИ (не «Соло», не партия дня, не задание кампании),
        /// в свой ход и не чаще раза в <see cref="Rules.AdBonusEvery"/> раундов.
        /// </summary>
        public bool CanTakeAdBonus(Company c) =>
            c != null && c == Active && !c.IsAI && !IsOver
            && Settings.Mode != VictoryMode.Solo && !Settings.Daily && Settings.Mission < 0
            && Companies.All(o => o == c || o.IsAI)
            && (c.AdBonusRound == 0 || Round - c.AdBonusRound >= Rules.AdBonusEvery);

        /// <summary>Раунд, с которого снова можно взять деньги за видео.</summary>
        public int NextAdBonusRound(Company c) => c.AdBonusRound == 0 ? Round : c.AdBonusRound + Rules.AdBonusEvery;

        public bool TakeAdBonus(Company c)
        {
            if (!CanTakeAdBonus(c)) return false;
            c.Money += Rules.AdBonus;
            c.AdBonus += Rules.AdBonus;
            c.AdBonusRound = Round;
            AddLog(c.Index, LogKind.Money, new LocText("log.adBonus", c.Name, new Cash(Rules.AdBonus)));
            return true;
        }

        public long InsurancePremium(Company c) => (long)Rules.InsurancePerShip * c.Ships.Count(s => !s.Sunk);

        public void SetInsured(Company c, bool on)
        {
            if (!Settings.Finance || c != Active || c.Insured == on) return;
            c.Insured = on;
            AddLog(c.Index, LogKind.Info, new LocText(on ? "log.insureOn" : "log.insureOff", c.Name, new Cash(InsurancePremium(c))));
        }

        /// <summary>Начало раунда: проценты по кредиту и страховые взносы.</summary>
        void ChargeFinance()
        {
            foreach (var c in Companies)
            {
                // Овердрафт: если на счёте минус, банк сам выдаёт кредит (в пределах лимита).
                while (c.Money < 0 && c.Debt + Rules.LoanStep <= Rules.MaxDebt)
                {
                    c.Debt += Rules.LoanStep;
                    c.Money += Rules.LoanStep;
                    AddLog(c.Index, LogKind.Bad, new LocText("log.overdraft", c.Name, new Cash(Rules.LoanStep), new Cash(c.Debt)));
                }
                if (c.Debt > 0)
                {
                    long interest = c.Debt * Rules.LoanInterestPct / 100;
                    Spend(c, interest);
                    c.InterestPaid += interest;
                    AddLog(c.Index, LogKind.Money, new LocText("log.interest", c.Name, new Cash(interest)));
                }
                if (c.Insured)
                {
                    long premium = InsurancePremium(c);
                    Spend(c, premium);
                    c.PremiumsPaid += premium;
                }
            }
        }

        // ───────────────────────── сценарии ─────────────────────────

        void ApplyScenarioEffects()
        {
            ActiveEffect E(GlobalEffect t, int untilRound, string titleKey) =>
                new ActiveEffect { Type = t, UntilRound = Math.Min(Settings.Rounds, untilRound), Title = new LocText(titleKey) };
            switch (Settings.Scenario)
            {
                case Scenario.SuezCrisis:
                    Effects.Add(E(GlobalEffect.SuezBlocked, 8, "news.suez.title"));
                    Effects.Add(E(GlobalEffect.RedSeaRisk, 12, "news.redsea.title"));
                    break;
                case Scenario.PanamaDrought:
                    Effects.Add(E(GlobalEffect.PanamaDrought, Settings.Rounds, "news.panama.title"));
                    break;
                case Scenario.ContainerBoom:
                    var fx = E(GlobalEffect.CargoBoom, 10, "news.boomContainer.title");
                    fx.Cargo = CargoType.Container;
                    Effects.Add(fx);
                    break;
            }
        }

        // ───────────────────────── «Партия дня» ─────────────────────────

        /// <summary>Номер дня для «Партии дня»: одинаковый у всех игроков в этот календарный день.</summary>
        public static int DailyKey(DateTime day) => day.Year * 10000 + day.Month * 100 + day.Day;

        /// <summary>Настройки «Партии дня»: «Соло» на 40 раундов со всеми модулями и сценарием, который зависит от дня.</summary>
        public static GameSettings DailySettings(DateTime day, string playerName)
        {
            int key = DailyKey(day);
            var scenarios = (Scenario[])Enum.GetValues(typeof(Scenario));
            var s = new GameSettings
            {
                Mode = VictoryMode.Solo, Rounds = 40, Seed = key * 7919 + 17, Daily = true,
                Events = true, Deadlines = true, Broker = true, Fees = true, Finance = true,
                Specialization = false, PassPorts = false, AiLevel = 1,
                Scenario = scenarios[key % scenarios.Length],
            };
            s.Players.Add(new PlayerSetup { Name = playerName, IsAI = false });
            return s;
        }
    }
}
