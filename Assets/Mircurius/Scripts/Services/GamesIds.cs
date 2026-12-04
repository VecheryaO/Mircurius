using System.Collections.Generic;

namespace Mircurius.Services
{
    /// <summary>
    /// Идентификаторы Play Games Services из Play Console («Достижения» и «Рейтинги»: столбец ID, вида CgkI…).
    /// Пока проект Play Games не настроен (Configured == false), игра обходится без него: достижения хранятся
    /// на устройстве и видны в меню. Номер проекта — в Plugins/Android/MircuriusGames.androidlib/res/values/games-ids.xml.
    /// </summary>
    public static class GamesIds
    {
        /// <summary>Номер проекта Play Games (тот же, что в games-ids.xml); "0" — не настроено.</summary>
        public const string ProjectId = "397759850105";
        public static bool Configured => ProjectId != "0";

        public static readonly Dictionary<string, string> Achievements = new Dictionary<string, string>
        {
            { Core.Achievements.FirstDelivery, "CgkI-czW4skLEAIQDw" },
            { Core.Achievements.Deliveries10, "CgkI-czW4skLEAIQCw" },
            { Core.Achievements.Punctual, "CgkI-czW4skLEAIQBw" },
            { Core.Achievements.BigDelivery, "CgkI-czW4skLEAIQDQ" },
            { Core.Achievements.ThreeShips, "CgkI-czW4skLEAIQCA" },
            { Core.Achievements.FullUpgrade, "CgkI-czW4skLEAIQAg" },
            { Core.Achievements.Canals, "CgkI-czW4skLEAIQAA" },
            { Core.Achievements.Nsr, "CgkI-czW4skLEAIQBA" },
            { Core.Achievements.WorldTour, "CgkI-czW4skLEAIQAw" },
            { Core.Achievements.Tycoon, "CgkI-czW4skLEAIQEA" },
            { Core.Achievements.WinGame, "CgkI-czW4skLEAIQAQ" },
            { Core.Achievements.WinRecord, "CgkI-czW4skLEAIQBg" },
            { Core.Achievements.WinStrong, "CgkI-czW4skLEAIQDA" },
            { Core.Achievements.SoloDone, "CgkI-czW4skLEAIQCg" },
            { Core.Achievements.SoloFast, "CgkI-czW4skLEAIQBQ" },
            { Core.Achievements.DailyDone, "CgkI-czW4skLEAIQDg" },
            { Core.Achievements.AllScenarios, "CgkI-czW4skLEAIQCQ" },
        };

        public static readonly Dictionary<string, string> Leaderboards = new Dictionary<string, string>
        {
            { Core.Achievements.BoardSolo, "CgkI-czW4skLEAIQEQ" },
            { Core.Achievements.BoardDaily, "CgkI-czW4skLEAIQEg" },
            { Core.Achievements.BoardWorth, "CgkI-czW4skLEAIQEw" },
        };
    }
}
