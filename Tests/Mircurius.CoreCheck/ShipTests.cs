using System;
using System.Linq;
using Mircurius.Core;

namespace Mircurius.CoreCheck
{
    /// <summary>v1.3.5: умения классов, новые модернизации, опыт экипажа, износ и ремонт.</summary>
    public static class ShipTests
    {
        static Game NewGame(Action<GameSettings> tweak = null, int players = 2, int seed = 5) => new Game(AiDriver.Settings(players, seed, tweak));

        [Test]
        public static void ClassPerks_WorkOnlyWithSpecialization()
        {
            var g = NewGame(s => { s.Specialization = true; s.Players[0].StartClass = ShipClass.Container; });
            var ship = g.ActiveShip;
            Check.Equal(ShipClass.Container, ship.Class, "стартовый класс");
            int min = int.MaxValue;
            for (int i = 0; i < 300; i++) min = Math.Min(min, g.RollDice());
            Check.Equal(Rules.ContainerMinRoll, min, "контейнеровоз: бросок не меньше " + Rules.ContainerMinRoll);

            // Без специализации класс ничего не даёт.
            var plain = NewGame();
            plain.ActiveShip.Class = ShipClass.Container;
            min = int.MaxValue;
            for (int i = 0; i < 300; i++) min = Math.Min(min, plain.RollDice());
            Check.Equal(3, min, "без специализации умений нет (два кубика: 1+1 — дубль, +2)");

            var tanker = new Ship { Class = ShipClass.Tanker };
            var far = new Contract { Pay = 100_000, Miles = Rules.TankerLongHaulNm, DeadlineTurns = 99, Cargo = CargoType.Oil };
            var near = new Contract { Pay = 100_000, Miles = Rules.TankerLongHaulNm - 1, DeadlineTurns = 99, Cargo = CargoType.Oil };
            Check.Equal(100_000L * Rules.TankerLongPct / 100, g.PayOnDelivery(tanker, far), "танкер: надбавка за дальний рейс");
            Check.Equal(100_000L, g.PayOnDelivery(tanker, near), "танкер: короткий рейс без надбавки");
            Check.Equal(100_000L, plain.PayOnDelivery(tanker, far), "танкер без специализации — без надбавки");

            var bulker = new Ship { Class = ShipClass.Bulker };
            Check.Equal(Rules.BulkerFuelPct, g.ShipFuelPct(bulker), "балкер: топливо");
            bulker.Upgrades = Upgrade.EcoEngine;
            Check.Equal(Rules.EcoFuelPct * Rules.BulkerFuelPct / 100, g.ShipFuelPct(bulker), "балкер с СПГ: скидки перемножаются");
            int port = 0;
            Check.Equal((long)WorldData.Ports[port].Fee * Rules.BulkerFeePct / 100, g.PortFeeFor(bulker, port), "балкер: половина портового сбора");
            Check.Equal((long)WorldData.Ports[port].Fee, g.PortFeeFor(tanker, port), "остальные платят полностью");
        }

        [Test]
        public static void NewUpgrades_ProtectAndPay()
        {
            var g = NewGame(s => s.Specialization = true);
            var ship = new Ship { Class = ShipClass.Container };
            Check.Equal(Game.HazardChance(HazardKind.Ice), g.HazardChanceFor(ship, HazardKind.Ice), "без защиты — обычный шанс");
            ship.Upgrades = Upgrade.IceClass | Upgrade.Security;
            Check.Equal(0, g.HazardChanceFor(ship, HazardKind.Ice), "ледовый класс: лёд не бьёт");
            Check.Equal(0, g.HazardChanceFor(ship, HazardKind.Pirates), "охрана: пираты не нападают");
            Check.Equal(Game.HazardChance(HazardKind.Storm), g.HazardChanceFor(ship, HazardKind.Storm), "от шторма они не защищают");

            var reefer = new Contract { Pay = 100_000, DeadlineTurns = 99, Cargo = CargoType.Reefer };
            Check.Equal(100_000L, g.PayOnDelivery(new Ship { Class = ShipClass.Container }, reefer), "без рефустановки");
            ship.Upgrades = Upgrade.ReeferPlant;
            Check.Equal(100_000L * Rules.ReeferPlantPct / 100, g.PayOnDelivery(ship, reefer), "рефустановка: рефгрузы дороже");

            // Рефустановка не ставится на судно, которое не берёт рефгрузы.
            var tg = NewGame(s => { s.Specialization = true; s.Players[0].StartClass = ShipClass.Tanker; });
            tg.Active.Money = 5_000_000;
            Check.True(!tg.CanUpgrade(tg.ActiveShip, Upgrade.ReeferPlant, out _), "танкеру рефустановка не нужна");
            Check.True(tg.BuyUpgrade(tg.ActiveShip, Upgrade.StrongHull), "усиленный корпус покупается");
            Check.Equal(5_000_000L - Rules.UpgradeHullPrice, tg.Active.Money, "списана цена корпуса");
            Check.True(Game.AllUpgrades.All(u => Game.UpgradePrice(u) > 0), "у всех модернизаций есть цена");
        }

        [Test]
        public static void Crew_GainsRanks_ThatCutHazardsAndRaisePay()
        {
            var g = NewGame();
            var ship = new Ship();
            var c = new Contract { Pay = 100_000, DeadlineTurns = 99 };
            Check.Equal(0, ship.CrewRank, "новый экипаж");
            ship.Xp = Rules.CrewSkilledXp;
            Check.Equal(1, ship.CrewRank, "опытный");
            Check.Equal(Game.HazardChance(HazardKind.Storm) - Rules.CrewHazardCut, g.HazardChanceFor(ship, HazardKind.Storm), "опытный реже попадает под удар");
            Check.Equal(100_000L, g.PayOnDelivery(ship, c), "опытному надбавки нет");
            ship.Xp = Rules.CrewVeteranXp;
            Check.Equal(2, ship.CrewRank, "ветераны");
            Check.Equal(100_000L * Rules.CrewVeteranPct / 100, g.PayOnDelivery(ship, c), "ветераны: надбавка к оплате");

            // В партиях ИИ экипажи набирают опыт за доставки в срок.
            var full = NewGame(s => s.Rounds = 40, players: 3, seed: 11);
            AiDriver.PlayToEnd(full);
            Check.True(full.Companies.SelectMany(x => x.Ships).Any(s => s.CrewRank >= 1), "кто-то дорос до опытного экипажа");
            Check.True(full.Log.Any(e => e.Text.ToString().Length > 0 && Key(e.Text) == "log.crewRank"), "новое звание попадает в журнал");
        }

        static string Key(LocText t) => t?.Key;

        static bool HasKey(LocText t, string key)
        {
            if (t == null) return false;
            if (t.Key == key) return true;
            if (t.Parts != null && t.Parts.Any(p => HasKey(p, key))) return true;
            return t.Args != null && t.Args.OfType<LocText>().Any(a => HasKey(a, key));
        }

        [Test]
        public static void Wear_GrowsWithMiles_BreaksShips_AndIsRepairedInPort()
        {
            var g = NewGame();
            var ship = g.ActiveShip;
            Check.Equal(0, ship.Wear, "новое судно");
            int roll = g.RollDice();
            var move = g.Destinations(ship, roll).First();
            g.ApplyMove(ship, move);
            Check.True(ship.Wear >= move.Path.Count - 1, $"износ растёт с пройденными узлами ({ship.Wear})");

            var off = NewGame(s => s.Wear = false);
            var s2 = off.ActiveShip;
            off.ApplyMove(s2, off.Destinations(s2, off.RollDice()).First());
            Check.Equal(0, s2.Wear, "без модуля износа нет");
            Check.Equal(0, off.BreakdownChance(new Ship { Wear = 100 }), "без модуля и поломок нет");

            Check.Equal(0, g.BreakdownChance(new Ship { Wear = Rules.WearBreakFrom - 1 }), "до порога не ломается");
            Check.True(g.BreakdownChance(new Ship { Wear = Rules.WearBreakFrom }) > 0, "с порога может сломаться");
            Check.True(g.BreakdownChance(new Ship { Wear = 100 }) > g.BreakdownChance(new Ship { Wear = 60 }), "чем больше износ, тем чаще");

            // Ремонт — в порту и за деньги.
            var r = NewGame();
            var rs = r.ActiveShip;
            r.Active.Money = 1_000_000;
            rs.Wear = 50;
            Check.True(r.CanRepair(rs, out _), "в порту можно чинить");
            Check.Equal(50L * Rules.RepairPerWear, r.RepairCost(rs), "цена ремонта");
            Check.True(r.Repair(rs), "отремонтировали");
            Check.Equal(0, rs.Wear, "износ сброшен");
            Check.Equal(1_000_000L - 50L * Rules.RepairPerWear, r.Active.Money, "деньги списаны");
            rs.Wear = 30;
            rs.Node = r.Map.Nodes.First(n => n.Port < 0).Id;
            Check.True(!r.CanRepair(rs, out _), "в море не чинят");
        }

        [Test]
        public static void Save_KeepsCrewWearAndModule()
        {
            var g = NewGame(s => s.Rounds = 30, players: 3, seed: 21);
            AiDriver.PlayUntilRound(g, 12);
            var ship = g.Companies[1].Ships[0];
            ship.Xp = 5; ship.Wear = 63;
            string s1 = g.Serialize();
            var g2 = Game.Deserialize(s1);
            Check.True(g2 != null, "читается");
            Check.Equal(s1, g2.Serialize(), "побайтно");
            Check.Equal(5, g2.Companies[1].Ships[0].Xp, "опыт");
            Check.Equal(63, g2.Companies[1].Ships[0].Wear, "износ");
            Check.True(g2.Settings.Wear, "модуль износа");
            var off = NewGame(s => s.Wear = false);
            Check.True(!Game.Deserialize(off.Serialize()).Settings.Wear, "выключенный модуль тоже сохраняется");
        }

        [Test]
        public static void AiGames_WithWear_RepairAndStaySolvent()
        {
            int repairs = 0, broken = 0;
            for (int seed = 0; seed < 8; seed++)
            {
                var g = NewGame(s => { s.Rounds = 40; s.Specialization = seed % 2 == 0; s.AiLevel = seed % 3; }, players: 4, seed: 300 + seed);
                AiDriver.PlayToEnd(g);
                repairs += g.Log.Count(e => Key(e.Text) == "log.repair");
                broken += g.Log.Count(e => HasKey(e.Text, "ev.breakdown.title"));
                foreach (var c in g.Companies)
                    Check.True(c.Ships.All(s => s.Wear >= 0 && s.Wear <= Rules.WearMax), "износ в пределах");
            }
            Check.True(repairs > 0, "ИИ чинит суда");
            Check.True(broken > 0, "изношенные суда иногда ломаются");
            Console.WriteLine($"        ремонтов: {repairs}, поломок: {broken} за 8 партий");
        }
    }
}
