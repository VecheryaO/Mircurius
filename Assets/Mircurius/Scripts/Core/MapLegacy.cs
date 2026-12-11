using System;

namespace Mircurius.Core
{
    /// <summary>
    /// Прежние карты — только чтобы перенести суда и опасности из старых сохранений.
    /// v3–v5 — карта до 1.3.4 (в 1.3.4 убраны короткие петли у Кейптауна, Момбасы, Фримантла, Джакарты, Мумбаи,
    /// в Корейском проливе и у Крита); v6–v7 — карта 1.3.4–1.3.5 (в 1.3.6 убраны узкие «шпильки» у Кейптауна,
    /// Гонконга, Джакарты, Адена и Гибралтара); v8 — карта 1.3.6 (в 1.3.7 Кейптаун и Джакарта стоят прямо на линиях,
    /// добавлены Лондон, Дублин и точка «Кельтское море»); v9 — карта 1.3.7 (в 1.4.0 шаг карты — равное число
    /// морских миль, ориентиры внутри линий стали точками изгиба, добавлены крупнейшие и исторические порты).
    /// Старые карты строятся прежним способом (шаг 7,5°, каждый ориентир — узел). Порт или ориентир переносится
    /// по ключу, если он есть на новой карте, иначе (и промежуточный узел) — в ближайшую морскую точку.
    /// </summary>
    public static class MapLegacy
    {
        static MapGraph _v5, _v7, _v8, _v9;

        /// <summary>Портов на картах до 1.3.7 (новые порты дописываются в конец списка).</summary>
        public const int OldPorts = 37;
        /// <summary>Портов на карте 1.3.7.</summary>
        public const int PortsV9 = 39;
        /// <summary>Ориентиров на картах до 1.3.7 и в 1.3.7.</summary>
        const int OldWaypoints = 160, WaypointsCountV9 = 161;

        public static MapGraph V5 => _v5 ??= MapGraph.Legacy(WaypointsV5(), RoutesV5, OldPorts);
        public static MapGraph V7 => _v7 ??= MapGraph.Legacy(WaypointsV7(), RoutesV7, OldPorts);
        public static MapGraph V8 => _v8 ??= MapGraph.Legacy(WaypointsV8(), RoutesV8, OldPorts);
        public static MapGraph V9 => _v9 ??= MapGraph.Legacy(OldWaypointList(WaypointsCountV9), RoutesV9, PortsV9);

        static WaypointDef[] OldWaypointList(int count = OldWaypoints)
        {
            var w = new WaypointDef[count];
            Array.Copy(WorldData.Waypoints, w, count);
            return w;
        }

        /// <summary>Узел карты 1.3.7 (сохранения v9) → узел текущей карты.</summary>
        public static int RemapV9(MapGraph map, int oldNode) => Remap(V9, map, oldNode);

        static WaypointDef[] WaypointsV7()
        {
            var w = OldWaypointList();
            for (int i = 0; i < w.Length; i++)
            {
                if (w[i].Id == "CAPE") w[i] = new WaypointDef("CAPE", w[i].Name, 19.00f, -35.50f);
                if (w[i].Id == "SUND") w[i] = new WaypointDef("SUND", w[i].Name, 106.00f, -6.20f);
            }
            return w;
        }

        static WaypointDef[] WaypointsV8()
        {
            var w = OldWaypointList();
            for (int i = 0; i < w.Length; i++)
                if (w[i].Id == "SUND") w[i] = new WaypointDef("SUND", w[i].Name, 106.00f, -6.20f);
            return w;
        }

        /// <summary>Узел карты 1.3.6 (сохранения v8) → узел текущей карты.</summary>
        public static int RemapV8(MapGraph map, int oldNode) => Remap(V8, map, oldNode);

        /// <summary>Узел карты 1.3.4–1.3.5 (сохранения v6–v7) → узел текущей карты.</summary>
        public static int RemapV7(MapGraph map, int oldNode) => Remap(V7, map, oldNode);

        static WaypointDef[] WaypointsV5()
        {
            var w = OldWaypointList();
            for (int i = 0; i < w.Length; i++)
            {
                if (w[i].Id == "ECS2") w[i] = new WaypointDef("ECS2", w[i].Name, 125.00f, 31.00f);
                if (w[i].Id == "SOMA") w[i] = new WaypointDef("SOMA", w[i].Name, 48.00f, -1.00f);
                if (w[i].Id == "CAPE") w[i] = new WaypointDef("CAPE", w[i].Name, 19.00f, -35.50f);
                if (w[i].Id == "SUND") w[i] = new WaypointDef("SUND", w[i].Name, 106.00f, -6.20f);
            }
            return w;
        }

        /// <summary>Узел старой карты → узел новой: порты и ориентиры те же, промежуточный — ближайший морской.</summary>
        public static int RemapV5(MapGraph map, int oldNode) => Remap(V5, map, oldNode);

        static int Remap(MapGraph old, MapGraph map, int oldNode)
        {
            if (oldNode < 0 || oldNode >= old.Nodes.Count) return -1;
            var n = old.Nodes[oldNode];
            if (oldNode < old.FixedNodes && map.ByKey.TryGetValue(n.Key, out int id)) return id;
            return map.NearestSeaNode(n.Lon, n.Lat);
        }

        static readonly RouteDef[] RoutesV5 =
        {
            new RouteDef(null, "SIN", "SCS", "SCS2", "HKG", "GDNG", "TWS", "ECS", "SHA"),
            new RouteDef(null, "SHA", "ECS2", "KYU", "KII", "YOKA", "YOK"),
            new RouteDef(null, "ECS2", "KOR", "PUS"),
            new RouteDef(null, "KOR", "KYU"),
            new RouteDef(null, "PUS", "SOJ", "SOJ2", "VVO"),
            new RouteDef(null, "HKG", "LUZ", "WPAC", "WPC2", "HAW"),
            new RouteDef(null, "YOKA", "JPE", "NPC1", "NPC2", "NPC3", "NPC4", "YVRA", "YVR"),
            new RouteDef(null, "NPC4", "CALN", "LAXA", "LAX"),
            new RouteDef(null, "JPE", "WPAC"),
            new RouteDef(null, "SIN", "MAL", "MALN", "BENG", "LKA", "CMB"),
            new RouteDef(null, "LKA", "COM", "ARB2", "BOM"),
            new RouteDef(null, "COM", "ARB", "ADEN", "BAB", "RED1", "RED2", "RED3", "GSUZ", "SUEZ"),
            new RouteDef(null, "RED2", "JED"),
            new RouteDef("suez", "SUEZ", "PSD"),
            new RouteDef(null, "BOM", "ARB"),
            new RouteDef(null, "ARB", "OMAN", "HRM", "PGLF", "DXB"),
            new RouteDef(null, "ADEN", "HORN", "SOMA", "MOZ1", "MOZ2", "NATL", "DUR"),
            new RouteDef(null, "DUR", "SIO1", "SIO2", "SIO3", "GAB", "TAS", "TASS", "SYD"),
            new RouteDef(null, "SIO2", "SUM"),
            new RouteDef(null, "SIO3", "WAUS", "SUM", "SUND", "KARI", "SIN"),
            new RouteDef(null, "KARI", "JAVA", "LOMB", "TIMR", "ARAF", "TORR", "CORL", "CORL2", "SYDN", "SYD"),
            new RouteDef(null, "DUR", "AGUL", "CAPE", "NAMB", "ANGL", "GUIN", "LOS"),
            new RouteDef(null, "GUIN", "WAFR", "CVRD", "CANR", "MORC", "GIBW", "TNG"),
            new RouteDef(null, "CAPE", "SROQ"),
            new RouteDef(null, "TNG", "ALBO", "MEDW", "SARD", "SICL", "MEDC", "CRET", "SARO", "PIR"),
            new RouteDef(null, "MEDC", "MEDE", "PSD"),
            new RouteDef(null, "CRET", "AEGS", "AEGN", "DARD", "MARM", "IST"),
            new RouteDef(null, "AEGS", "MEDE"),
            new RouteDef(null, "IST", "BOSP", "BLK1", "BLK2", "NVS"),
            new RouteDef(null, "GIBW", "CSV", "PORT", "FIN", "BISC", "USHT", "CHAN", "DOVR", "RTM"),
            new RouteDef(null, "RTM", "NSEA", "GBGT", "HAM"),
            new RouteDef(null, "NSEA", "NSEN", "SKAG", "SKGN", "KATT", "ORES", "BAL1", "BAL2", "GOF", "GOF2", "LED"),
            new RouteDef(null, "NSEN", "NORW", "NORW2", "LOFO", "NCAP", "KOLA", "MMK"),
            new RouteDef(null, "USHT", "ATL1", "ATL2", "ATL3", "NYA", "NYC"),
            new RouteDef(null, "GIBW", "AZOR", "BERM", "NYA"),
            new RouteDef(null, "BERM", "SARG", "MONA", "CARB", "ONX"),
            new RouteDef(null, "MONA", "ANTL", "GUYA", "SROQ", "BAHI", "ABRO", "CFRI", "SSZ"),
            new RouteDef(null, "SROQ", "MATL", "CVRD"),
            new RouteDef(null, "SSZ", "PLAT", "PATG", "HORC", "CHL1", "CHL2", "PERU", "ECUA", "BALA", "BALB"),
            new RouteDef("panama", "ONX", "BALB"),
            new RouteDef(null, "BALA", "CRIC", "EPAC", "MEXP", "BAJA", "LAXA"),
            new RouteDef(null, "LAXA", "CPAC", "HAW"),
            new RouteDef(null, "HAW", "EQP", "SPAC", "SPAC2", "SYDN"),
            new RouteDef(null, "HOU", "GOMX", "FLST", "BAHM", "BERM"),
            new RouteDef(null, "GOMX", "YUC", "CARB"),
            new RouteDef(null, "PLAT", "BUE"),
            new RouteDef(null, "CHL2", "VAP"),
            new RouteDef(null, "PERU", "CLL"),
            new RouteDef(null, "CVRD", "DKR"),
            new RouteDef(null, "CAPE", "CPT", "NAMB"),
            new RouteDef(null, "SOMA", "MBA", "MOZ1"),
            new RouteDef(null, "WAUS", "FRE", "SIO3"),
            new RouteDef(null, "KARI", "JKT", "JAVA"),
            new RouteDef(null, "SCS2", "MNL"),
            new RouteDef("nsr", "KOLA", "BRNT", "KGAT", "KARA", "VILK", "LAPT", "SANN", "ESIB", "CHUK", "CHK2", "BERG", "BERS", "NPC2"),
        };

        /// <summary>Линии карты 1.3.4–1.3.5.</summary>
        static readonly RouteDef[] RoutesV7 =
        {
            new RouteDef(null, "SIN", "SCS", "SCS2", "HKG", "GDNG", "TWS", "ECS", "SHA"),
            new RouteDef(null, "SHA", "ECS2", "KYU", "KII", "YOKA", "YOK"),
            new RouteDef(null, "ECS2", "KOR", "PUS"),
            new RouteDef(null, "PUS", "SOJ", "SOJ2", "VVO"),
            new RouteDef(null, "HKG", "LUZ", "WPAC", "WPC2", "HAW"),
            new RouteDef(null, "YOKA", "JPE", "NPC1", "NPC2", "NPC3", "NPC4", "YVRA", "YVR"),
            new RouteDef(null, "NPC4", "CALN", "LAXA", "LAX"),
            new RouteDef(null, "JPE", "WPAC"),
            new RouteDef(null, "SIN", "MAL", "MALN", "BENG", "LKA", "CMB"),
            new RouteDef(null, "LKA", "COM", "ARB2", "BOM"),
            new RouteDef(null, "ARB2", "ARB", "ADEN", "BAB", "RED1", "RED2", "RED3", "GSUZ", "SUEZ"),
            new RouteDef(null, "RED2", "JED"),
            new RouteDef("suez", "SUEZ", "PSD"),
            new RouteDef(null, "ARB", "OMAN", "HRM", "PGLF", "DXB"),
            new RouteDef(null, "ADEN", "HORN", "SOMA", "MOZ1", "MOZ2", "NATL", "DUR"),
            new RouteDef(null, "DUR", "SIO1", "SIO2", "SIO3", "GAB", "TAS", "TASS", "SYD"),
            new RouteDef(null, "SIO2", "SUM"),
            new RouteDef(null, "SIO3", "WAUS", "SUM", "SUND", "KARI", "SIN"),
            new RouteDef(null, "KARI", "JAVA", "LOMB", "TIMR", "ARAF", "TORR", "CORL", "CORL2", "SYDN", "SYD"),
            new RouteDef(null, "DUR", "AGUL", "CAPE", "NAMB", "ANGL", "GUIN", "LOS"),
            new RouteDef(null, "GUIN", "WAFR", "CVRD", "CANR", "MORC", "GIBW", "TNG"),
            new RouteDef(null, "CAPE", "SROQ"),
            new RouteDef(null, "TNG", "ALBO", "MEDW", "SARD", "SICL", "MEDC", "CRET", "SARO", "PIR"),
            new RouteDef(null, "CRET", "MEDE", "PSD"),
            new RouteDef(null, "CRET", "AEGS", "AEGN", "DARD", "MARM", "IST"),
            new RouteDef(null, "IST", "BOSP", "BLK1", "BLK2", "NVS"),
            new RouteDef(null, "GIBW", "CSV", "PORT", "FIN", "BISC", "USHT", "CHAN", "DOVR", "RTM"),
            new RouteDef(null, "RTM", "NSEA", "GBGT", "HAM"),
            new RouteDef(null, "NSEA", "NSEN", "SKAG", "SKGN", "KATT", "ORES", "BAL1", "BAL2", "GOF", "GOF2", "LED"),
            new RouteDef(null, "NSEN", "NORW", "NORW2", "LOFO", "NCAP", "KOLA", "MMK"),
            new RouteDef(null, "USHT", "ATL1", "ATL2", "ATL3", "NYA", "NYC"),
            new RouteDef(null, "GIBW", "AZOR", "BERM", "NYA"),
            new RouteDef(null, "BERM", "SARG", "MONA", "CARB", "ONX"),
            new RouteDef(null, "MONA", "ANTL", "GUYA", "SROQ", "BAHI", "ABRO", "CFRI", "SSZ"),
            new RouteDef(null, "SROQ", "MATL", "CVRD"),
            new RouteDef(null, "SSZ", "PLAT", "PATG", "HORC", "CHL1", "CHL2", "PERU", "ECUA", "BALA", "BALB"),
            new RouteDef("panama", "ONX", "BALB"),
            new RouteDef(null, "BALA", "CRIC", "EPAC", "MEXP", "BAJA", "LAXA"),
            new RouteDef(null, "LAXA", "CPAC", "HAW"),
            new RouteDef(null, "HAW", "EQP", "SPAC", "SPAC2", "SYDN"),
            new RouteDef(null, "HOU", "GOMX", "FLST", "BAHM", "BERM"),
            new RouteDef(null, "GOMX", "YUC", "CARB"),
            new RouteDef(null, "PLAT", "BUE"),
            new RouteDef(null, "CHL2", "VAP"),
            new RouteDef(null, "PERU", "CLL"),
            new RouteDef(null, "CVRD", "DKR"),
            new RouteDef(null, "CAPE", "CPT"),
            new RouteDef(null, "SOMA", "MBA"),
            new RouteDef(null, "SIO3", "FRE"),
            new RouteDef(null, "KARI", "JKT"),
            new RouteDef(null, "SCS2", "MNL"),
            new RouteDef("nsr", "KOLA", "BRNT", "KGAT", "KARA", "VILK", "LAPT", "SANN", "ESIB", "CHUK", "CHK2", "BERG", "BERS", "NPC2"),
        };

        /// <summary>Линии карты 1.3.6.</summary>
        static readonly RouteDef[] RoutesV8 =
        {
            new RouteDef(null, "SIN", "SCS", "SCS2", "HKG", "GDNG", "TWS", "ECS", "SHA"),
            new RouteDef(null, "SHA", "ECS2", "KYU", "KII", "YOKA", "YOK"),
            new RouteDef(null, "ECS2", "KOR", "PUS"),
            new RouteDef(null, "PUS", "SOJ", "SOJ2", "VVO"),
            new RouteDef(null, "GDNG", "LUZ", "WPAC", "WPC2", "HAW"),
            new RouteDef(null, "YOKA", "JPE", "NPC1", "NPC2", "NPC3", "NPC4", "YVRA", "YVR"),
            new RouteDef(null, "NPC4", "CALN", "LAXA", "LAX"),
            new RouteDef(null, "JPE", "WPAC"),
            new RouteDef(null, "SIN", "MAL", "MALN", "BENG", "LKA", "CMB"),
            new RouteDef(null, "LKA", "COM", "ARB2", "BOM"),
            new RouteDef(null, "ARB2", "ARB", "HORN", "ADEN", "BAB", "RED1", "RED2", "RED3", "GSUZ", "SUEZ"),
            new RouteDef(null, "RED2", "JED"),
            new RouteDef("suez", "SUEZ", "PSD"),
            new RouteDef(null, "ARB", "OMAN", "HRM", "PGLF", "DXB"),
            new RouteDef(null, "HORN", "SOMA", "MOZ1", "MOZ2", "NATL", "DUR"),
            new RouteDef(null, "DUR", "SIO1", "SIO2", "SIO3", "GAB", "TAS", "TASS", "SYD"),
            new RouteDef(null, "SIO2", "SUM"),
            new RouteDef(null, "SIO3", "WAUS", "SUM", "SUND", "KARI", "SIN"),
            new RouteDef(null, "KARI", "JAVA", "LOMB", "TIMR", "ARAF", "TORR", "CORL", "CORL2", "SYDN", "SYD"),
            new RouteDef(null, "DUR", "AGUL", "CAPE", "NAMB", "ANGL", "GUIN", "LOS"),
            new RouteDef(null, "GUIN", "WAFR", "CVRD", "CANR", "MORC", "GIBW", "TNG"),
            new RouteDef(null, "NAMB", "SROQ"),
            new RouteDef(null, "TNG", "ALBO", "MEDW", "SARD", "SICL", "MEDC", "CRET", "SARO", "PIR"),
            new RouteDef(null, "CRET", "MEDE", "PSD"),
            new RouteDef(null, "CRET", "AEGS", "AEGN", "DARD", "MARM", "IST"),
            new RouteDef(null, "IST", "BOSP", "BLK1", "BLK2", "NVS"),
            new RouteDef(null, "GIBW", "CSV", "PORT", "FIN", "BISC", "USHT", "CHAN", "DOVR", "RTM"),
            new RouteDef(null, "RTM", "NSEA", "GBGT", "HAM"),
            new RouteDef(null, "NSEA", "NSEN", "SKAG", "SKGN", "KATT", "ORES", "BAL1", "BAL2", "GOF", "GOF2", "LED"),
            new RouteDef(null, "NSEN", "NORW", "NORW2", "LOFO", "NCAP", "KOLA", "MMK"),
            new RouteDef(null, "USHT", "ATL1", "ATL2", "ATL3", "NYA", "NYC"),
            new RouteDef(null, "CSV", "AZOR", "BERM", "NYA"),
            new RouteDef(null, "BERM", "SARG", "MONA", "CARB", "ONX"),
            new RouteDef(null, "MONA", "ANTL", "GUYA", "SROQ", "BAHI", "ABRO", "CFRI", "SSZ"),
            new RouteDef(null, "SROQ", "MATL", "CVRD"),
            new RouteDef(null, "SSZ", "PLAT", "PATG", "HORC", "CHL1", "CHL2", "PERU", "ECUA", "BALA", "BALB"),
            new RouteDef("panama", "ONX", "BALB"),
            new RouteDef(null, "BALA", "CRIC", "EPAC", "MEXP", "BAJA", "LAXA"),
            new RouteDef(null, "LAXA", "CPAC", "HAW"),
            new RouteDef(null, "HAW", "EQP", "SPAC", "SPAC2", "SYDN"),
            new RouteDef(null, "HOU", "GOMX", "FLST", "BAHM", "BERM"),
            new RouteDef(null, "GOMX", "YUC", "CARB"),
            new RouteDef(null, "PLAT", "BUE"),
            new RouteDef(null, "CHL2", "VAP"),
            new RouteDef(null, "PERU", "CLL"),
            new RouteDef(null, "CVRD", "DKR"),
            new RouteDef(null, "CAPE", "CPT"),
            new RouteDef(null, "SOMA", "MBA"),
            new RouteDef(null, "SIO3", "FRE"),
            new RouteDef(null, "JAVA", "JKT"),
            new RouteDef(null, "SCS2", "MNL"),
            new RouteDef("nsr", "KOLA", "BRNT", "KGAT", "KARA", "VILK", "LAPT", "SANN", "ESIB", "CHUK", "CHK2", "BERG", "BERS", "NPC2"),
        };
    
        /// <summary>Линии карты 1.3.7 (сохранения v9) — 39 портов, 161 ориентир.</summary>
        static readonly RouteDef[] RoutesV9 =
        {
            new RouteDef(null, "SIN", "SCS", "SCS2", "HKG", "GDNG", "TWS", "ECS", "SHA"),
            new RouteDef(null, "SHA", "ECS2", "KYU", "KII", "YOKA", "YOK"),
            new RouteDef(null, "ECS2", "KOR", "PUS"),
            new RouteDef(null, "PUS", "SOJ", "SOJ2", "VVO"),
            new RouteDef(null, "GDNG", "LUZ", "WPAC", "WPC2", "HAW"),
            new RouteDef(null, "YOKA", "JPE", "NPC1", "NPC2", "NPC3", "NPC4", "YVRA", "YVR"),
            new RouteDef(null, "NPC4", "CALN", "LAXA", "LAX"),
            new RouteDef(null, "JPE", "WPAC"),
            new RouteDef(null, "SIN", "MAL", "MALN", "BENG", "LKA", "CMB"),
            new RouteDef(null, "LKA", "COM", "ARB2", "BOM"),
            new RouteDef(null, "ARB2", "ARB", "HORN", "ADEN", "BAB", "RED1", "RED2", "RED3", "GSUZ", "SUEZ"),
            new RouteDef(null, "RED2", "JED"),
            new RouteDef("suez", "SUEZ", "PSD"),
            new RouteDef(null, "ARB", "OMAN", "HRM", "PGLF", "DXB"),
            new RouteDef(null, "HORN", "SOMA", "MOZ1", "MOZ2", "NATL", "DUR"),
            new RouteDef(null, "DUR", "SIO1", "SIO2", "SIO3", "GAB", "TAS", "TASS", "SYD"),
            new RouteDef(null, "SIO2", "SUM"),
            new RouteDef(null, "SIO3", "WAUS", "SUM", "SUND", "JKT", "KARI", "SIN"),
            new RouteDef(null, "KARI", "JAVA", "LOMB", "TIMR", "ARAF", "TORR", "CORL", "CORL2", "SYDN", "SYD"),
            new RouteDef(null, "DUR", "AGUL", "CAPE", "CPT", "NAMB", "ANGL", "GUIN", "LOS"),
            new RouteDef(null, "GUIN", "WAFR", "CVRD", "CANR", "MORC", "GIBW", "TNG"),
            new RouteDef(null, "NAMB", "SROQ"),
            new RouteDef(null, "TNG", "ALBO", "MEDW", "SARD", "SICL", "MEDC", "CRET", "SARO", "PIR"),
            new RouteDef(null, "CRET", "MEDE", "PSD"),
            new RouteDef(null, "CRET", "AEGS", "AEGN", "DARD", "MARM", "IST"),
            new RouteDef(null, "IST", "BOSP", "BLK1", "BLK2", "NVS"),
            new RouteDef(null, "GIBW", "CSV", "PORT", "FIN", "BISC", "USHT", "CHAN", "DOVR", "LON", "RTM"),
            new RouteDef(null, "USHT", "CELT", "DUB"),
            new RouteDef(null, "RTM", "NSEA", "GBGT", "HAM"),
            new RouteDef(null, "NSEA", "NSEN", "SKAG", "SKGN", "KATT", "ORES", "BAL1", "BAL2", "GOF", "GOF2", "LED"),
            new RouteDef(null, "NSEN", "NORW", "NORW2", "LOFO", "NCAP", "KOLA", "MMK"),
            new RouteDef(null, "USHT", "ATL1", "ATL2", "ATL3", "NYA", "NYC"),
            new RouteDef(null, "CSV", "AZOR", "BERM", "NYA"),
            new RouteDef(null, "BERM", "SARG", "MONA", "CARB", "ONX"),
            new RouteDef(null, "MONA", "ANTL", "GUYA", "SROQ", "BAHI", "ABRO", "CFRI", "SSZ"),
            new RouteDef(null, "SROQ", "MATL", "CVRD"),
            new RouteDef(null, "SSZ", "PLAT", "PATG", "HORC", "CHL1", "CHL2", "PERU", "ECUA", "BALA", "BALB"),
            new RouteDef("panama", "ONX", "BALB"),
            new RouteDef(null, "BALA", "CRIC", "EPAC", "MEXP", "BAJA", "LAXA"),
            new RouteDef(null, "LAXA", "CPAC", "HAW"),
            new RouteDef(null, "HAW", "EQP", "SPAC", "SPAC2", "SYDN"),
            new RouteDef(null, "HOU", "GOMX", "FLST", "BAHM", "BERM"),
            new RouteDef(null, "GOMX", "YUC", "CARB"),
            new RouteDef(null, "PLAT", "BUE"),
            new RouteDef(null, "CHL2", "VAP"),
            new RouteDef(null, "PERU", "CLL"),
            new RouteDef(null, "CVRD", "DKR"),
            new RouteDef(null, "SOMA", "MBA"),
            new RouteDef(null, "SIO3", "FRE"),
            new RouteDef(null, "SCS2", "MNL"),
            new RouteDef("nsr", "KOLA", "BRNT", "KGAT", "KARA", "VILK", "LAPT", "SANN", "ESIB", "CHUK", "CHK2", "BERG", "BERS", "NPC2"),
        };
}
}
