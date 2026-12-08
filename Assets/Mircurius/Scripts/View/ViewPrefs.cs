using UnityEngine;

namespace Mircurius.View
{
    /// <summary>Как камера ведёт себя во время ходов (своих и соперников).</summary>
    public enum CameraFollow { Off = 0, Pan = 1, Zoom = 2 }

    /// <summary>
    /// Настройки вида: камера во время ходов, эффекты поверх карты и стиль карты.
    /// Хранятся в PlayerPrefs; по умолчанию камера не меняет масштаб, наложения выключены.
    /// </summary>
    public static class ViewPrefs
    {
        const string KCamera = "mircurius.cameraFollow", KPortBanner = "mircurius.fx.portBanner",
            KBigDice = "mircurius.fx.bigDice", KFlyFx = "mircurius.fx.fly", KReports = "mircurius.fx.reports",
            KRoundSummary = "mircurius.fx.roundSummary", KNews = "mircurius.fx.news", KMapStyle = "mircurius.mapStyle";

        static int Get(string key, int def) => PlayerPrefs.GetInt(key, def);
        static void Set(string key, int v) { PlayerPrefs.SetInt(key, v); PlayerPrefs.Save(); }

        public static CameraFollow Camera
        {
            get => (CameraFollow)Mathf.Clamp(Get(KCamera, (int)CameraFollow.Pan), 0, 2);
            set => Set(KCamera, (int)value);
        }

        /// <summary>Плашка «Заход в порт» с иллюстрацией.</summary>
        public static bool PortBanner { get => Get(KPortBanner, 0) == 1; set => Set(KPortBanner, value ? 1 : 0); }
        /// <summary>Большой кубик посреди карты (иначе бросок виден только в панели хода).</summary>
        public static bool BigDice { get => Get(KBigDice, 0) == 1; set => Set(KBigDice, value ? 1 : 0); }
        /// <summary>Летящие монеты, всплывающие грузы и «+N $» над портом.</summary>
        public static bool FlyFx { get => Get(KFlyFx, 0) == 1; set => Set(KFlyFx, value ? 1 : 0); }
        /// <summary>Карточки отчёта о ходе в ленте.</summary>
        public static bool ReportCards { get => Get(KReports, 0) == 1; set => Set(KReports, value ? 1 : 0); }
        /// <summary>Окно «Итоги раунда» с капиталом компаний после каждого раунда.</summary>
        public static bool RoundSummary { get => Get(KRoundSummary, 0) == 1; set => Set(KRoundSummary, value ? 1 : 0); }
        /// <summary>Окно «Новости» на смене раунда. Без него события видны плашками вверху и в судовом журнале.</summary>
        public static bool NewsWindow { get => Get(KNews, 0) == 1; set => Set(KNews, value ? 1 : 0); }

        public static MapTheme MapStyle
        {
            get => (MapTheme)Mathf.Clamp(Get(KMapStyle, 0), 0, MapLook.Count - 1);
            set => Set(KMapStyle, (int)value);
        }
    }
}
