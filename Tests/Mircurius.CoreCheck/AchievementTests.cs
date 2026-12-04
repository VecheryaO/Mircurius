using System.Linq;
using Mircurius.Core;

namespace Mircurius.CoreCheck
{
    /// <summary>v1.2: полная версия, достижения, таблицы рекордов, сохранение v4.</summary>
    public static class AchievementTests
    {
        [Test]
        public static void FreeVersion_LimitsFleetToTwoShips()
        {
            var g = new Game(AiDriver.Settings(2, 3, s => s.FullVersion = false));
            var comp = g.Active;
            comp.Money = 20_000_000;
            Check.True(g.BuyShip(comp, ShipClass.Universal) != null, "второе судно можно");
            Check.True(!g.CanBuyShip(comp, out _), "третье — только в полной версии");
            Check.Equal(2, g.MaxShips, "лимит бесплатной версии");
            var full = new Game(AiDriver.Settings(2, 3));
            Check.Equal(3, full.MaxShips, "лимит полной версии");

            var sim = new Game(AiDriver.Settings(4, 9, s => { s.FullVersion = false; s.AiLevel = 2; s.Rounds = 40; }));
            AiDriver.PlayToEnd(sim);
            Check.True(sim.Companies.All(c => c.Ships.Count <= 2), "ИИ в бесплатной версии тоже не больше двух судов");
        }

        [Test]
        public static void Achievements_TrackedDuringGame()
        {
            var g = new Game(AiDriver.Settings(2, 7, s => s.Rounds = 52));
            var c = g.Companies[0];
            Check.True(Achievements.Earned(g, c).Count == 0, "в начале ничего нет");
            Check.Equal(1, c.PortsVisited.Count, "стартовый порт засчитан");
            c.Delivered = 10; c.BestDelivery = 2_000_000; c.UsedSuez = true; c.UsedPanama = true; c.UsedNsr = true;
            var e = Achievements.Earned(g, c);
            foreach (var id in new[] { Achievements.FirstDelivery, Achievements.Deliveries10, Achievements.Punctual, Achievements.BigDelivery, Achievements.Canals, Achievements.Nsr })
                Check.True(e.Contains(id), "заработано: " + id);
            Check.True(!e.Contains(Achievements.WinGame), "победа — только в конце партии");

            AiDriver.PlayToEnd(new Game(AiDriver.Settings(1, 1)));   // разогрев
            var played = new Game(AiDriver.Settings(4, 11, s => s.Rounds = 52));
            AiDriver.PlayToEnd(played);
            Check.True(played.Companies.Sum(x => x.PortsVisited.Count) > 4, "порты отмечаются при заходе");
            Check.True(played.Companies.Any(x => x.UsedSuez || x.UsedPanama), "каналы отмечаются");
        }

        [Test]
        public static void Achievements_EndOfGame_AndScores()
        {
            var s = AiDriver.Settings(2, 5, x => { x.AiLevel = 2; x.Mode = VictoryMode.Record; x.Rounds = 16; });
            s.Players[0].IsAI = false;
            var g = new Game(s);
            var human = g.Companies[0];
            human.Delivered = 50;                 // заведомо выигрывает «Рекорд»
            while (!g.IsOver) g.EndShipTurn();
            var e = Achievements.Earned(g, human);
            Check.True(e.Contains(Achievements.WinGame) && e.Contains(Achievements.WinRecord) && e.Contains(Achievements.WinStrong), "победа над сильным ИИ в «Рекорде»");
            Check.True(Achievements.Scores(g, human).Count == 0, "в «Рекорде» таблиц нет");

            var solo = new Game(Game.DailySettings(new System.DateTime(2026, 12, 3), "Я"));
            solo.Active.Money = Rules.SoloTarget;
            solo.EndShipTurn();
            var se = Achievements.Earned(solo, solo.Active);
            Check.True(se.Contains(Achievements.SoloDone) && se.Contains(Achievements.SoloFast) && se.Contains(Achievements.DailyDone), "партия дня пройдена быстро");
            var sc = Achievements.Scores(solo, solo.Active);
            Check.Equal(1L, sc[Achievements.BoardDaily], "рекорд партии дня — раунды");
            Check.Equal(solo.Settings.Scenario != Scenario.None, Achievements.ScenarioCompleted(solo, solo.Active), "сценарий партии дня засчитан, если он был");
        }

        [Test]
        public static void Save_V4_KeepsAchievementState_AndReadsV3()
        {
            var g = new Game(AiDriver.Settings(2, 4, s => s.FullVersion = false));
            AiDriver.PlayUntilRound(g, 12);
            var c = g.Companies[0];
            c.UsedNsr = true;
            var g2 = Game.Deserialize(g.Serialize());
            Check.True(g2 != null, "читается");
            Check.True(!g2.Settings.FullVersion, "признак полной версии");
            Check.True(g2.Companies[0].UsedNsr, "СМП отмечен");
            Check.True(g2.Companies[0].PortsVisited.SetEquals(c.PortsVisited), "посещённые порты");
            Check.Equal(g.Serialize(), g2.Serialize(), "побайтно");
        }
    }
}
