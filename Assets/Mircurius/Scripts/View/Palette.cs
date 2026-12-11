using UnityEngine;

namespace Mircurius.View
{
    /// <summary>
    /// Арт-библия «Mircurius»: экран штурманской карты 2026 года. Тёмный океан, приглушённые материки,
    /// светящиеся маршруты; всё, что приносит деньги, светится янтарём. Единственный источник цветов.
    /// </summary>
    public static class Palette
    {
        public static readonly Color Ocean = Hex(0x0E2A3B);
        public static readonly Color OceanDeep = Hex(0x081A26);
        public static readonly Color Land = Hex(0x2F4A44);
        public static readonly Color Coast = Hex(0x5C7F76);
        public static readonly Color Route = Hex(0x3FA7C9);
        public static readonly Color Panel = Hex(0x13202B);
        public static readonly Color Text = Hex(0xE6EEF2);
        public static readonly Color Accent = Hex(0xFFB547);
        public static readonly Color Danger = Hex(0xE5484D);
        public static readonly Color Grid = WithA(Hex(0x3FA7C9), 0.07f);
        public static readonly Color Nsr = Hex(0x9ED8F0);

        public static readonly Color[] Companies =
        {
            // Оранжевый убран — путался с янтарным цветом денег. Номер компании дублирует цвет (дальтонизм).
            Hex(0x4FD1C5), Hex(0xF687B3), Hex(0x9F7AEA), Hex(0xE2E8F0), Hex(0x68D391), Hex(0x63B3ED)
        };

        /// <summary>Цвет типа груза: рамка карточки, слот трюма, значок на карте.</summary>
        public static Color Cargo(Core.CargoType t) => t switch
        {
            Core.CargoType.Container => Hex(0x4C9BE8),
            Core.CargoType.Oil => Hex(0xD0884A),
            Core.CargoType.Bulk => Hex(0xE3C25A),
            Core.CargoType.RoRo => Hex(0xB48CF0),
            Core.CargoType.Reefer => Hex(0x7FE3EE),
            Core.CargoType.Gas => Hex(0x8FD694),
            Core.CargoType.Passengers => Hex(0xF2A6C8),
            _ => Text
        };

        /// <summary>Цвет опасности на карте: шторм — фиолетовый, лёд — голубой, пираты — красный.</summary>
        public static Color Hazard(Core.HazardKind k) => k switch
        {
            Core.HazardKind.Storm => Hex(0xA78BFA),
            Core.HazardKind.Ice => Hex(0xBDEBFF),
            _ => Hex(0xFF5A5F)
        };

        /// <summary>Цвет тактической карты.</summary>
        public static Color Tactic(Core.Tactic t) => t switch
        {
            Core.Tactic.Boost => Hex(0xFFB547),
            Core.Tactic.Pilot => Hex(0x63B3ED),
            Core.Tactic.Rush => Hex(0xF687B3),
            _ => Hex(0x68D391)
        };

        public static Color Company(int i) => Companies[((i % Companies.Length) + Companies.Length) % Companies.Length];

        public static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);

        public static Color WithA(Color c, float a) { c.a = a; return c; }

        public static string Html(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);
    }
}
