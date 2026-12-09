using System.Collections.Generic;
using System.Linq;

namespace Mircurius.Core
{
    /// <summary>
    /// Достижения и таблицы рекордов (v1.2). Условия проверяются по состоянию партии; где и как их хранить
    /// (на устройстве, в Play Games), решает слой Unity. Тексты — ach.&lt;id&gt;.title / ach.&lt;id&gt;.text.
    /// </summary>
    public static class Achievements
    {
        public const string FirstDelivery = "first_delivery", Deliveries10 = "deliveries_10", Punctual = "punctual",
            BigDelivery = "big_delivery", ThreeShips = "three_ships", FullUpgrade = "full_upgrade", Canals = "canals",
            Nsr = "nsr", WorldTour = "world_tour", Tycoon = "tycoon", WinGame = "win_game", WinRecord = "win_record",
            WinStrong = "win_strong", SoloDone = "solo_done", SoloFast = "solo_fast", DailyDone = "daily_done",
            AllScenarios = "all_scenarios";

        /// <summary>Порядок показа в списке.</summary>
        public static readonly string[] All =
        {
            FirstDelivery, Deliveries10, Punctual, BigDelivery, ThreeShips, FullUpgrade, Canals, Nsr, WorldTour, Tycoon,
            WinGame, WinRecord, WinStrong, SoloDone, SoloFast, DailyDone, AllScenarios,
        };

        public const int WorldTourPorts = 15;
        public const long BigDeliveryPay = 1_500_000, TycoonWorth = 10_000_000;
        public const int SoloFastRounds = 25;

        /// <summary>Таблицы рекордов: раунды до цели «Соло» и партии дня (меньше — лучше), стоимость компании (больше — лучше).</summary>
        public const string BoardSolo = "solo_rounds", BoardDaily = "daily_rounds", BoardWorth = "best_worth";
        public static readonly string[] Boards = { BoardSolo, BoardDaily, BoardWorth };

        /// <summary>Достижения, заработанные компанией к текущему моменту партии (вызывать после хода и в конце партии).</summary>
        public static List<string> Earned(Game g, Company c)
        {
            var r = new List<string>();
            int deliveries = c.Delivered + c.DeliveredLate;
            if (deliveries >= 1) r.Add(FirstDelivery);
            if (deliveries >= 10) r.Add(Deliveries10);
            if (g.Settings.Deadlines && c.Delivered >= 8 && c.DeliveredLate == 0) r.Add(Punctual);
            if (c.BestDelivery >= BigDeliveryPay) r.Add(BigDelivery);
            if (c.Ships.Count(s => !s.Sunk) >= 3) r.Add(ThreeShips);
            if (c.Ships.Any(s => s.Has(Upgrade.ExtraHold) && s.Has(Upgrade.FastEngine) && s.Has(Upgrade.EcoEngine))) r.Add(FullUpgrade);
            if (c.UsedSuez && c.UsedPanama) r.Add(Canals);
            if (c.UsedNsr) r.Add(Nsr);
            if (c.PortsVisited.Count >= WorldTourPorts) r.Add(WorldTour);
            if (c.EarnedWorth >= TycoonWorth) r.Add(Tycoon);

            if (!g.IsOver) return r;
            bool solo = g.Settings.Mode == VictoryMode.Solo;
            bool rivals = g.Companies.Any(o => o != c && o.IsAI);
            if (!solo && rivals && g.Winner() == c)
            {
                r.Add(WinGame);
                if (g.Settings.Mode == VictoryMode.Record) r.Add(WinRecord);
                if (g.Companies.Any(o => o != c && o.IsAI && o.AiLevel >= 2)) r.Add(WinStrong);
            }
            if (solo && g.SoloRound > 0)
            {
                r.Add(SoloDone);
                if (g.SoloRound <= SoloFastRounds) r.Add(SoloFast);
                if (g.Settings.Daily) r.Add(DailyDone);
            }
            return r;
        }

        /// <summary>
        /// Сценарий пройден: партия со сценарием окончена победой человека над ИИ или достижением цели «Соло».
        /// Набор пройденных сценариев копит слой Unity; все четыре → AllScenarios.
        /// </summary>
        public static bool ScenarioCompleted(Game g, Company c)
        {
            if (!g.IsOver || g.Settings.Scenario == Scenario.None || c.IsAI) return false;
            if (g.Settings.Mode == VictoryMode.Solo) return g.SoloRound > 0;
            return g.Companies.Any(o => o != c && o.IsAI) && g.Winner() == c;
        }

        /// <summary>Очки для таблиц рекордов по окончании партии (только существующие таблицы).</summary>
        public static Dictionary<string, long> Scores(Game g, Company c)
        {
            var r = new Dictionary<string, long>();
            if (!g.IsOver || c.IsAI) return r;
            if (g.Settings.Mode == VictoryMode.Solo && g.SoloRound > 0)
                r[g.Settings.Daily ? BoardDaily : BoardSolo] = g.SoloRound;
            if (g.Settings.Mode == VictoryMode.Capital && c.EarnedWorth > 0) r[BoardWorth] = c.EarnedWorth;
            return r;
        }
    }
}
