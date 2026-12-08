using UnityEngine;

namespace Mircurius.View
{
    /// <summary>Стиль карты: выбирается в «Настройках».</summary>
    public enum MapTheme { Night = 0, Antique = 1, Nautical = 2, Watercolor = 3 }

    /// <summary>
    /// Цвета и материалы карты для одного стиля. «Ночная» — экран штурманской карты (арт-библия),
    /// «Старинная» — пергамент, сепия и роза ветров, «Морская» — светлая лоцманская карта,
    /// «Акварельная» — размытые голубые и оливковые заливки на акварельной бумаге.
    /// Цвета вершин для светлых стилей переводятся в линейное пространство, чтобы на экране они совпадали с заданными.
    /// </summary>
    public sealed class MapLook
    {
        public const int Count = 4;

        public MapTheme Theme;
        /// <summary>Светлая карта: без свечения, тёмные подписи портов.</summary>
        public bool Light;
        public Color Background, OceanTop, Ocean;
        public Color Grid, GridMajor, Edge;
        public Color Route, Nsr, Canal;
        public Color Coast;
        public Color NodeFill, NodeRing, EventFill, EventRing, StraitOuter, StraitInner;
        public Color PortHalo, PortOuterRing, PortFill, PortRing, PortDot;
        /// <summary>Подписи портов поверх карты (обычные и «горячие» — куда идут грузы).</summary>
        public Color Label = new Color(1f, 0.89f, 0.7f), LabelHot = Palette.Accent;
        /// <summary>Яркость «светящихся» слоёв (порты, ходы, маршруты грузов).</summary>
        public float Glow = 2.4f;

        // Бумага и суша (только светлые стили).
        public string Paper;
        public float PaperTiles = 8f, PaperAmount = 1f;
        public Color LandTint = Color.white, Ink = Color.black, Shallow = Color.clear;
        public float ShallowWidth = 0.2f, ReliefAmount = 0.9f;
        public Vector2 Ripples;
        /// <summary>Румбы — тонкие линии во все стороны от розы ветров (портоланы).</summary>
        public Color Rhumb = Color.clear;
        public Decor[] Decorations = new Decor[0];

        public struct Decor
        {
            public string Texture;
            public float Lon, Lat, Size, Angle, Alpha;
            public bool Rose;
            public Decor(string texture, float lon, float lat, float size, float angle = 0f, float alpha = 1f, bool rose = false)
            { Texture = texture; Lon = lon; Lat = lat; Size = size; Angle = angle; Alpha = alpha; Rose = rose; }
        }

        public static MapLook Current => For(ViewPrefs.MapStyle);

        static MapLook _night, _antique, _nautical, _watercolor;

        public static MapLook For(MapTheme theme) => theme switch
        {
            MapTheme.Antique => _antique ??= Antique(),
            MapTheme.Nautical => _nautical ??= Nautical(),
            MapTheme.Watercolor => _watercolor ??= Watercolor(),
            _ => _night ??= Night()
        };

        static Color Lin(int rgb, float a = 1f) { var c = Palette.Hex(rgb).linear; c.a = a; return c; }

        static MapLook Night() => new MapLook
        {
            Theme = MapTheme.Night,
            Background = Palette.OceanDeep,
            OceanTop = Palette.OceanDeep, Ocean = Palette.Ocean,
            Grid = Palette.Grid, GridMajor = Palette.Grid, Edge = Palette.WithA(Palette.Route, 0.35f),
            Route = Palette.WithA(Palette.Route, 0.55f), Nsr = Palette.WithA(Palette.Nsr, 0.55f), Canal = Palette.Accent,
            Coast = Palette.Coast,
            NodeFill = Palette.OceanDeep, NodeRing = Palette.Route,
            EventFill = Palette.WithA(Palette.Danger, 0.9f), EventRing = Palette.Text,
            StraitOuter = Palette.Route, StraitInner = Palette.OceanDeep,
            PortHalo = Palette.OceanDeep, PortOuterRing = Palette.WithA(Palette.Accent, 0.5f),
            PortFill = Palette.Panel, PortRing = Palette.Accent, PortDot = Palette.Accent,
            Glow = 2.4f,
        };

        static MapLook Antique() => new MapLook
        {
            Theme = MapTheme.Antique,
            Light = true,
            Background = Palette.Hex(0xB9A57E),
            // Море — та же бумага с лёгкой зеленовато-серой отмывкой, к полюсам темнее.
            OceanTop = Lin(0xD3D2BC), Ocean = Lin(0xEEF1E6),
            Grid = Lin(0x5A4030, 0.10f), GridMajor = Lin(0x5A4030, 0.2f), Edge = Lin(0x4A3424, 0.6f),
            Route = Lin(0x9A3B2B, 0.6f), Nsr = Lin(0x3E6E8E, 0.75f), Canal = Lin(0xB07A1E),
            Coast = Lin(0x4A3424),
            NodeFill = Lin(0xF3E6C8), NodeRing = Lin(0x5A4030),
            EventFill = Lin(0xA8382F, 0.95f), EventRing = Lin(0x3B2A1A),
            StraitOuter = Lin(0x5A4030), StraitInner = Lin(0xF3E6C8),
            PortHalo = Lin(0xF6ECD4, 0.9f), PortOuterRing = Lin(0x9A3B2B, 0.5f),
            PortFill = Lin(0xF6ECD4), PortRing = Lin(0x9A3B2B), PortDot = Lin(0x9A3B2B),
            Glow = 1f,
            Label = Palette.Hex(0x3B2A1A), LabelHot = Palette.Hex(0x8A2E1F),
            Paper = "Art/Map/AntiquePaper", PaperTiles = 8f, PaperAmount = 1f,
            LandTint = Palette.Hex(0xF2E6CA), Ink = Palette.Hex(0x4A3424),
            Shallow = new Color(0.55f, 0.66f, 0.6f, 0.22f), ShallowWidth = 0.16f,
            Ripples = new Vector2(0.55f, 22f), ReliefAmount = 0.7f,
            Rhumb = Lin(0x6B4A33, 0.24f),
            Decorations = new[]
            {
                new Decor("Art/Map/AntiqueRose", -32f, -38f, 26f, 0f, 0.95f, true),
                new Decor("Art/Map/AntiqueRose", -135f, -22f, 22f, 0f, 0.9f, true),
                new Decor("Art/Map/SeaSerpent", 95f, -45f, 24f, 0f, 0.85f),
                new Decor("Art/Map/Galleon", -166f, -32f, 18f, 0f, 0.85f),
                new Decor("Art/Map/Whale", -35f, 55f, 13f, 0f, 0.85f),
                new Decor("Art/Map/Kraken", 160f, 6f, 20f, 0f, 0.8f),   // южнее транстихоокеанского маршрута
                new Decor("Art/Map/WindHead", -105f, -50f, 15f, 0f, 0.8f),
                new Decor("Art/Map/Caravel", 62f, -22f, 15f, 0f, 0.85f),
            },
        };

        static MapLook Nautical() => new MapLook
        {
            Theme = MapTheme.Nautical,
            Light = true,
            Background = Palette.Hex(0xDCE8EE),
            // Глубокая вода почти белая, мелководье у берега — голубое, как на лоцманских картах.
            OceanTop = Lin(0xE4EEF2), Ocean = Lin(0xFAFCFC),
            Grid = Lin(0x1F3B57, 0.12f), GridMajor = Lin(0x1F3B57, 0.25f), Edge = Lin(0x1F3B57, 0.6f),
            Route = Lin(0xB0307A, 0.6f), Nsr = Lin(0x2C7FB8, 0.8f), Canal = Lin(0xB0307A),
            Coast = Lin(0x23313D),
            NodeFill = Lin(0xFFFFFF), NodeRing = Lin(0x1F3B57),
            EventFill = Lin(0xD14B4B, 0.95f), EventRing = Lin(0x1F3B57),
            StraitOuter = Lin(0x1F3B57), StraitInner = Lin(0xFFFFFF),
            PortHalo = Lin(0xFFFFFF, 0.9f), PortOuterRing = Lin(0xB0307A, 0.5f),
            PortFill = Lin(0xFFFFFF), PortRing = Lin(0xB0307A), PortDot = Lin(0xB0307A),
            Glow = 1f,
            Label = Palette.Hex(0x1F3B57), LabelHot = Palette.Hex(0xB0307A),
            Paper = "Art/Map/ChartPaper", PaperTiles = 8f, PaperAmount = 0.85f,
            LandTint = Palette.Hex(0xF2DFA6), Ink = Palette.Hex(0x23313D),
            Shallow = new Color(0.62f, 0.80f, 0.92f, 0.85f), ShallowWidth = 0.32f,
            Ripples = new Vector2(0.35f, 6f), ReliefAmount = 0.55f,
            Rhumb = Lin(0xB0307A, 0.14f),
            Decorations = new[]
            {
                new Decor("Art/Map/ChartRose", -32f, -38f, 24f, 0f, 0.9f, true),
                new Decor("Art/Map/ChartRose", -135f, -22f, 20f, 0f, 0.85f, true),
            },
        };

        static MapLook Watercolor() => new MapLook
        {
            Theme = MapTheme.Watercolor,
            Light = true,
            Background = Palette.Hex(0xE6EEF0),
            // Море — голубая акварельная заливка: пятна бумаги дают неровный «размыв», к полюсам гуще.
            OceanTop = Lin(0xA7C8D6), Ocean = Lin(0xCFE5EC),
            Grid = Lin(0x2F5D73, 0.08f), GridMajor = Lin(0x2F5D73, 0.16f), Edge = Lin(0x2F5D73, 0.5f),
            Route = Lin(0x34506B, 0.55f), Nsr = Lin(0x6A4C93, 0.75f), Canal = Lin(0xD9822B),
            Coast = Lin(0x3D5A6C),
            NodeFill = Lin(0xFFFDF7), NodeRing = Lin(0x34506B),
            EventFill = Lin(0xD9534F, 0.95f), EventRing = Lin(0x34506B),
            StraitOuter = Lin(0x34506B), StraitInner = Lin(0xFFFDF7),
            PortHalo = Lin(0xFFFDF7, 0.9f), PortOuterRing = Lin(0xD9822B, 0.5f),
            PortFill = Lin(0xFFFDF7), PortRing = Lin(0xC2571A), PortDot = Lin(0xC2571A),
            Glow = 1f,
            Label = Palette.Hex(0x22384A), LabelHot = Palette.Hex(0xB4471B),
            Paper = "Art/Map/WatercolorPaper", PaperTiles = 6f, PaperAmount = 1f,
            LandTint = Palette.Hex(0xDCE3BC), Ink = Palette.Hex(0x4F6F80),
            Shallow = new Color(0.62f, 0.82f, 0.86f, 0.5f), ShallowWidth = 0.3f,
            Ripples = Vector2.zero, ReliefAmount = 0.8f,
            Rhumb = Lin(0x34506B, 0.1f),
            Decorations = new[]
            {
                new Decor("Art/Map/WatercolorRose", -32f, -38f, 22f, 0f, 0.9f, true),
                new Decor("Art/Map/WatercolorWhale", -150f, -36f, 18f, 0f, 0.85f),
                new Decor("Art/Map/WatercolorSchooner", 68f, -24f, 15f, 0f, 0.85f),
            },
        };
    }
}
