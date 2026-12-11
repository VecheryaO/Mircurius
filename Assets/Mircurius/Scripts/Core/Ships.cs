using System;

namespace Mircurius.Core
{
    /// <summary>
    /// v1.3.5: умения классов судов, опыт экипажа, износ и ремонт. Все поправки к оплате, топливу, сборам
    /// и опасностям считаются здесь — их же видят оценка рейса, интерфейс и ИИ.
    /// </summary>
    public sealed partial class Game
    {
        // ───────────────────────── умения классов ─────────────────────────

        /// <summary>Умение класса действует только при специализации (без неё все суда — универсалы).</summary>
        public bool HasPerk(Ship s, ShipClass c) => s != null && Settings.Specialization && s.Class == c;

        /// <summary>Расход топлива судна в процентах (без новостей о ценах): СПГ-двигатель и балкер.</summary>
        public int ShipFuelPct(Ship s)
        {
            int pct = 100;
            if (s == null) return pct;
            if (s.Has(Upgrade.EcoEngine)) pct = pct * Rules.EcoFuelPct / 100;
            if (HasPerk(s, ShipClass.Bulker)) pct = pct * Rules.BulkerFuelPct / 100;
            if (HasPerk(s, ShipClass.Gas)) pct = pct * Rules.GasFuelPct / 100;
            return pct;
        }

        /// <summary>Прибавка к броску от двигателя.</summary>
        public static int SpeedBonus(Ship s) =>
            s != null && (s.Has(Upgrade.FastEngine) || (s.Leveled && s.Level >= 3)) ? Rules.FastEngineBonus : 0;

        // ───────────────────────── уровни моделей ─────────────────────────

        /// <summary>Цена судна при покупке: модели с уровнями дороже.</summary>
        public static long ShipPriceOf(ShipClass c) => CargoInfo.HasLevels(c) ? Rules.ModelPrice : Rules.ShipPrice;

        /// <summary>Цена перехода на следующий уровень (0 — уровень максимальный или у класса нет уровней).</summary>
        public static long LevelUpCost(Ship s) => s.Leveled && s.Level < CargoInfo.MaxLevel ? Rules.LevelUpPrice[s.Level + 1] : 0;

        /// <summary>Новый уровень — на верфи порта, только судно, которое сейчас ходит.</summary>
        public bool CanLevelUp(Ship ship, out string reason)
        {
            reason = null;
            var comp = Companies[ship.Owner];
            if (!ship.Leveled || ship.Level >= CargoInfo.MaxLevel) { reason = ""; return false; }
            if (comp != Active || ship != ActiveShip || IsOver) { reason = Loc.T("err.notYourTurn"); return false; }
            int port = Map.Nodes[ship.Node].Port;
            if (port < 0) { reason = Loc.T("err.upgradeInPort"); return false; }
            if (PortClosed(port)) { reason = Loc.T("err.portClosed"); return false; }
            long cost = LevelUpCost(ship);
            if (comp.Money < cost) { reason = Loc.F("err.needMoney", new Cash(cost)); return false; }
            return true;
        }

        public bool LevelUp(Ship ship)
        {
            if (!CanLevelUp(ship, out _)) return false;
            var comp = Companies[ship.Owner];
            long cost = LevelUpCost(ship);
            Spend(comp, cost);
            ship.Level++;
            ship.UpgradeSpent += cost;
            UpdateFleetValues();
            AddLog(comp.Index, LogKind.Money, new LocText("log.levelUp", comp.Name, ship.NameL, new LocText("level." + ship.Level), new Cash(cost)));
            return true;
        }

        /// <summary>Портовый сбор для судна: балкер платит половину.</summary>
        public long PortFeeFor(Ship s, int port)
        {
            long fee = WorldData.Ports[port].Fee;
            // Лайнер: туристы приносят городу деньги — портовый сбор не берётся.
            if (HasPerk(s, ShipClass.Cruise)) return 0;
            return HasPerk(s, ShipClass.Bulker) ? fee * Rules.BulkerFeePct / 100 : fee;
        }

        /// <summary>
        /// Поправка к оплате груза без учёта опоздания, в процентах: универсал при специализации, дальний рейс
        /// танкера, рефустановка, ветераны. Перемножается в целых — без float.
        /// </summary>
        public long PayPct(Ship s, Contract c)
        {
            long pct = 100;
            if (s == null) return pct;
            if (Settings.Specialization && s.Class == ShipClass.Universal) pct = pct * Rules.UniversalPayPct / 100;
            if (HasPerk(s, ShipClass.Tanker) && c.Miles >= Rules.TankerLongHaulNm) pct = pct * Rules.TankerLongPct / 100;
            if (c.Cargo == CargoType.Reefer && s.Has(Upgrade.ReeferPlant)) pct = pct * Rules.ReeferPlantPct / 100;
            if (s.CrewRank >= 2) pct = pct * Rules.CrewVeteranPct / 100;
            if (s.Leveled && s.Level >= 4) pct = pct * Rules.LevelFourPayPct / 100;
            return pct;
        }

        /// <summary>Звание экипажа (ключ локализации): crew.rank0 … crew.rank2.</summary>
        public static string CrewRankKey(int rank) => "crew.rank" + rank;

        /// <summary>Короткое описание умения класса (ключ локализации) — для подсказок.</summary>
        public static string PerkKey(ShipClass c) => "perk." + c;

        // ───────────────────────── опасности и защита ─────────────────────────

        /// <summary>Модернизация, от которой опасность не бьёт вовсе (или null).</summary>
        public static Upgrade? ImmunityTo(HazardKind k) =>
            k == HazardKind.Ice ? Upgrade.IceClass : k == HazardKind.Pirates ? Upgrade.Security : (Upgrade?)null;

        public bool HazardImmune(Ship s, HazardKind k) => s != null && ImmunityTo(k) is Upgrade u && s.Has(u);

        /// <summary>Шанс удара опасности по этому судну: защита — 0, опытный экипаж — на 15 п.п. меньше.</summary>
        public int HazardChanceFor(Ship s, HazardKind k)
        {
            if (HazardImmune(s, k)) return 0;
            int chance = HazardChance(k);
            if (s != null && s.CrewRank >= 1) chance -= Rules.CrewHazardCut;
            return Math.Max(0, chance);
        }

        /// <summary>Ожидаемый ущерб от удара опасности — для ИИ при выборе пути (в «шагах» пути).</summary>
        public float HazardRisk(Ship s, HazardKind k) => HazardChanceFor(s, k) / (float)HazardChance(k);

        // ───────────────────────── опыт экипажа ─────────────────────────

        /// <summary>Доставка в срок прибавляет экипажу опыт; новое звание — строка в отчёте и журнале.</summary>
        void GainXp(Ship ship, StepReport rep)
        {
            int before = ship.CrewRank;
            ship.Xp++;
            if (ship.CrewRank == before) return;
            var comp = Companies[ship.Owner];
            var rank = new LocText(CrewRankKey(ship.CrewRank));
            rep?.Add("rep.crewRank", ship.NameL, rank);
            AddLog(comp.Index, LogKind.Good, new LocText("log.crewRank", comp.Name, ship.NameL, rank));
        }

        // ───────────────────────── износ и ремонт ─────────────────────────

        void AddWear(Ship ship, int amount)
        {
            if (!Settings.Wear || amount <= 0) return;
            ship.Wear = Math.Min(Rules.WearMax, ship.Wear + amount);
        }

        /// <summary>Шанс поломки за переход, %: с износа 40 растёт до 23% у совсем изношенного судна.</summary>
        public int BreakdownChance(Ship ship) =>
            !Settings.Wear || ship.Wear < Rules.WearBreakFrom ? 0 : (ship.Wear - Rules.WearBreakFrom + 10) / 3;

        public long RepairCost(Ship ship) => (long)ship.Wear * Rules.RepairPerWear;

        /// <summary>Ремонт — на верфи порта, только судно, которое сейчас ходит.</summary>
        public bool CanRepair(Ship ship, out string reason)
        {
            reason = null;
            var comp = Companies[ship.Owner];
            if (!Settings.Wear || ship.Wear <= 0) { reason = ""; return false; }
            if (comp != Active || ship != ActiveShip || IsOver) { reason = Loc.T("err.notYourTurn"); return false; }
            int port = Map.Nodes[ship.Node].Port;
            if (port < 0) { reason = Loc.T("err.repairInPort"); return false; }
            if (PortClosed(port)) { reason = Loc.T("err.portClosed"); return false; }
            if (comp.Money < RepairCost(ship)) { reason = Loc.F("err.needMoney", new Cash(RepairCost(ship))); return false; }
            return true;
        }

        public bool Repair(Ship ship)
        {
            if (!CanRepair(ship, out _)) return false;
            var comp = Companies[ship.Owner];
            long cost = RepairCost(ship);
            Spend(comp, cost);
            ship.Wear = 0;
            AddLog(comp.Index, LogKind.Money, new LocText("log.repair", comp.Name, ship.NameL, new Cash(cost)));
            return true;
        }

        /// <summary>Поломка на переходе: ход потерян, буксир и запчасти. true — сломалось.</summary>
        bool CheckBreakdown(Ship ship, StepReport rep)
        {
            int chance = BreakdownChance(ship);
            if (chance <= 0 || Rng.Next(100) >= chance) return false;
            var title = new LocText("ev.breakdown.title");
            rep.EventTitle = title;
            rep.EventText = new LocText("ev.breakdown.text");
            rep.EventIsBad = true;
            ApplyEventEffects(ship, rep, title, true, 1, -Rules.BreakdownCost, 0);
            return true;
        }
    }
}
