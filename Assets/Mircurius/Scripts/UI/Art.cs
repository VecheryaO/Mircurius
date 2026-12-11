using System.Collections.Generic;
using Mircurius.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mircurius.UI
{
    /// <summary>
    /// Иллюстрации (Resources/Art): события, новости, порты, классы судов, фон меню.
    /// Если картинки нет, элемент просто не показывается — игра работает и без арта.
    /// </summary>
    public static class Art
    {
        static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();

        static Texture2D Load(string path)
        {
            if (Cache.TryGetValue(path, out var t)) return t;
            t = Resources.Load<Texture2D>(path);
            Cache[path] = t;
            return t;
        }

        public static Texture2D Event(string id) => Load("Art/Events/" + EventArt(id));

        /// <summary>События 1.3.5 берут готовые картинки: поломка — двигатель, лёд — лёд, охрана — флот.</summary>
        static string EventArt(string id) => id switch
        {
            "breakdown" => "engine",
            "iceSafe" => "ice",
            "guarded" => "navy",
            _ => id
        };
        public static Texture2D Port(int port) => Load("Art/Ports/" + WorldData.Ports[port].Id);
        /// <summary>Класс судна; у моделей с уровнями — картинка уровня (Gas1…Gas4), без неё — общая.</summary>
        public static Texture2D Ship(ShipClass c, int level = 1) =>
            CargoInfo.HasLevels(c) ? Load("Art/Ships/" + c + Mathf.Clamp(level, 1, CargoInfo.MaxLevel)) ?? Load("Art/Ships/" + c) : Load("Art/Ships/" + c);
        public static Texture2D Ship(Ship s) => Ship(s.Class, s.Level);
        public static Texture2D MenuBackground() => Load("Art/Menu/background");
        public static Texture2D Cargo(CargoType t) => Load("Art/Cargo/" + t);

        /// <summary>Картинка по ключу текста события/новости: ev.storm.title → Events/storm, news.panama → News/panama.</summary>
        public static Texture2D ForKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            var parts = key.Split('.');
            if (parts.Length >= 2 && parts[0] == "ev") return Event(parts[1]);
            if (parts.Length >= 2 && parts[0] == "news") return Load("Art/News/" + NewsArt(parts[1]));
            if (parts.Length >= 2 && parts[0] == "scen") return Load("Art/News/" + ScenarioArt(parts[1]));
            return null;
        }

        static string NewsArt(string id)
        {
            switch (id)
            {
                case "cyber": return "cyberNews";
                case "nsrOpen": case "nsrClosed": case "nsrClosing": return "nsr";
                default: return id;
            }
        }

        static string ScenarioArt(string id)
        {
            switch (id)
            {
                case nameof(Scenario.SuezCrisis): return "suez";
                case nameof(Scenario.PanamaDrought): return "panama";
                case nameof(Scenario.ArcticSummer): return "nsr";
                case nameof(Scenario.ContainerBoom): return "boomContainer";
                default: return "calm";
            }
        }

        /// <summary>Элемент-картинка (масштаб «заполнить с обрезкой»); null — картинки нет.</summary>
        public static VisualElement Image(Texture2D tex, params string[] cls)
        {
            if (tex == null) return null;
            var e = new VisualElement();
            e.AddToClassList("art");
            foreach (var c in cls) e.AddToClassList(c);
            e.style.backgroundImage = new StyleBackground(tex);
            e.pickingMode = PickingMode.Ignore;
            return e;
        }
    }
}
