using System;
using System.Linq;

namespace Mircurius.Core
{
    /// <summary>Цель задания кампании.</summary>
    public enum GoalKind { Worth, Cargo, Deliveries, Terminals, Lead, Hot }

    /// <summary>
    /// Задание кампании: условия партии и цель. Звёзды — за то, как быстро выполнено:
    /// ★ — к последнему раунду, ★★ — к раунду Star2, ★★★ — к раунду Star3.
    /// </summary>
    public sealed class Mission
    {
        public string Id;
        public bool Free;                 // доступно без полной версии
        public GoalKind Goal;
        public CargoType Cargo;           // для GoalKind.Cargo
        public long Target;
        public int Rounds, Star2, Star3;
        public Scenario Scenario = Scenario.None;
        public int Rivals, AiLevel = 1;
        public bool Spec;
        public ShipClass StartClass = ShipClass.Universal;

        public GameSettings Build(string playerName, int seed, int index)
        {
            var s = new GameSettings
            {
                Mode = VictoryMode.Capital, Rounds = Rounds, Scenario = Scenario, AiLevel = AiLevel,
                Specialization = Spec, Seed = seed, Mission = index,
                Wear = false,   // звёзды заданий подобраны без износа
            };
            s.Players.Add(new PlayerSetup { Name = playerName, IsAI = false, StartClass = StartClass });
            var classes = new[] { ShipClass.Container, ShipClass.Tanker, ShipClass.Bulker, ShipClass.RoRo };
            for (int i = 1; i <= Rivals; i++)
                s.Players.Add(new PlayerSetup { Name = Loc.T("co." + i), IsAI = true, StartClass = classes[i % classes.Length] });
            return s;
        }
    }

    public static class Campaign
    {
        // Раунды звёзд подобраны симуляцией (dotnet run … -- missions): ★★★ — уровень сильного ИИ,
        // ★★ — обычного.
        public static readonly Mission[] Missions =
        {
            new Mission { Id = "first",   Free = true, Goal = GoalKind.Worth, Target = 2_500_000, Rounds = 22, Star2 = 16, Star3 = 12 },
            new Mission { Id = "reefer",  Free = true, Goal = GoalKind.Cargo, Cargo = CargoType.Reefer, Target = 3, Rounds = 26, Star2 = 20, Star3 = 16, Rivals = 1, AiLevel = 0 },
            new Mission { Id = "oil",     Goal = GoalKind.Cargo, Cargo = CargoType.Oil, Target = 4, Rounds = 24, Star2 = 20, Star3 = 17, Rivals = 2, Spec = true, StartClass = ShipClass.Tanker },
            new Mission { Id = "berths",  Goal = GoalKind.Terminals, Target = 3, Rounds = 24, Star2 = 16, Star3 = 13, Rivals = 2 },
            new Mission { Id = "arctic",  Goal = GoalKind.Worth, Target = 3_500_000, Rounds = 24, Star2 = 20, Star3 = 17, Rivals = 1, Scenario = Scenario.ArcticSummer },
            new Mission { Id = "hot",     Goal = GoalKind.Hot, Target = 2, Rounds = 28, Star2 = 22, Star3 = 16, Rivals = 2, AiLevel = 1 },
            new Mission { Id = "suez",    Goal = GoalKind.Lead, Target = 1_000_000, Rounds = 30, Star2 = 22, Star3 = 17, Rivals = 2, Scenario = Scenario.SuezCrisis },
            new Mission { Id = "panama",  Goal = GoalKind.Deliveries, Target = 6, Rounds = 24, Star2 = 21, Star3 = 18, Rivals = 2, Scenario = Scenario.PanamaDrought },
            new Mission { Id = "magnate", Goal = GoalKind.Worth, Target = 7_000_000, Rounds = 40, Star2 = 35, Star3 = 31, Rivals = 3, AiLevel = 2 },
        };

        public static int MaxStars => Missions.Length * 3;

        public static Mission Of(Game g)
        {
            int i = g.Settings.Mission;
            return i >= 0 && i < Missions.Length ? Missions[i] : null;
        }

        /// <summary>Сколько звёзд за выполнение в раунде doneRound (0 — не выполнено).</summary>
        public static int Stars(Mission m, int doneRound) =>
            doneRound <= 0 ? 0 : doneRound <= m.Star3 ? 3 : doneRound <= m.Star2 ? 2 : 1;

        /// <summary>Текущее значение цели для компании.</summary>
        public static long Progress(Game g, Company c)
        {
            var m = Of(g);
            if (m == null) return 0;
            switch (m.Goal)
            {
                case GoalKind.Worth: return c.NetWorth;
                case GoalKind.Cargo: return c.DeliveredCargo[(int)m.Cargo];
                case GoalKind.Deliveries: return c.Delivered + c.DeliveredLate;
                case GoalKind.Terminals: return g.TerminalCount(c);
                case GoalKind.Hot: return c.HotTaken;
                case GoalKind.Lead:
                    {
                        var rivals = g.Companies.Where(x => x != c).ToList();
                        return rivals.Count == 0 ? c.NetWorth : c.NetWorth - rivals.Max(x => x.NetWorth);
                    }
            }
            return 0;
        }

        /// <summary>Описание цели: «Доставьте 5 грузов (рефрижераторы) за 20 раундов».</summary>
        public static LocText GoalText(Mission m)
        {
            switch (m.Goal)
            {
                case GoalKind.Worth: return new LocText("goal.Worth", new Cash(m.Target), m.Rounds);
                case GoalKind.Cargo: return new LocText("goal.Cargo", (int)m.Target, Game.CargoL(m.Cargo), m.Rounds);
                case GoalKind.Deliveries: return new LocText("goal.Deliveries", (int)m.Target, m.Rounds);
                case GoalKind.Terminals: return new LocText("goal.Terminals", (int)m.Target, m.Rounds);
                case GoalKind.Hot: return new LocText("goal.Hot", (int)m.Target, m.Rounds);
                default: return new LocText("goal.Lead", new Cash(m.Target), m.Rounds);
            }
        }

        /// <summary>Прогресс для панели: «3/5» или «2,1 млн/3,0 млн».</summary>
        public static string ProgressText(Game g, Company c)
        {
            var m = Of(g);
            if (m == null) return "";
            long v = Progress(g, c);
            bool money = m.Goal == GoalKind.Worth || m.Goal == GoalKind.Lead;
            return money ? Money.Fmt(v) + " / " + Money.Fmt(m.Target) : Math.Max(0, v) + " / " + m.Target;
        }
    }

    /// <summary>
    /// Ранг капитана растёт от партии к партии: опыт за доставки, победы, выгодные фрахты, терминалы и звёзды кампании.
    /// </summary>
    public static class Captain
    {
        public static readonly int[] Thresholds = { 0, 150, 400, 800, 1400, 2200, 3300, 4800, 7000, 10000 };
        public static int RankCount => Thresholds.Length;

        public static int Rank(int xp)
        {
            int r = 0;
            while (r + 1 < Thresholds.Length && xp >= Thresholds[r + 1]) r++;
            return r;
        }

        /// <summary>Опыт до следующего ранга (−1 — высший ранг).</summary>
        public static int NextAt(int rank) => rank + 1 < Thresholds.Length ? Thresholds[rank + 1] : -1;

        /// <summary>Опыт за законченную партию (лучшая из компаний-людей). stars — звёзды задания кампании.</summary>
        public static int GameXp(Game g, int stars)
        {
            var humans = g.Companies.Where(c => !c.IsAI).ToList();
            if (humans.Count == 0) return 0;
            var best = humans.OrderByDescending(c => c.NetWorth).First();
            int xp = 20 + 8 * (best.Delivered + best.DeliveredLate) + 15 * best.HotTaken + 20 * g.TerminalCount(best);
            bool rivals = g.Companies.Any(c => c.IsAI);
            if (rivals && g.Settings.Mission < 0 && !g.Winner().IsAI) xp += 60 + 20 * g.Companies.Count(c => c.IsAI) + 20 * g.Settings.AiLevel;
            if (g.Settings.Mode == VictoryMode.Solo && g.SoloRound > 0) xp += 100;
            xp += 60 * stars;
            return Math.Min(xp, 900);
        }
    }
}
