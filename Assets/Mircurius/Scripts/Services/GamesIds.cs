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
        public const string ProjectId = "0";
        public static bool Configured => ProjectId != "0";

        public static readonly Dictionary<string, string> Achievements = new Dictionary<string, string>
        {
            // { Core.Achievements.FirstDelivery, "CgkI..." },
        };

        public static readonly Dictionary<string, string> Leaderboards = new Dictionary<string, string>
        {
            // { Core.Achievements.BoardSolo, "CgkI..." },
        };
    }
}
