using Mircurius.Core;
using UnityEngine;

namespace Mircurius.UI
{
    /// <summary>Загрузка таблиц локализации из Resources/Localization и выбор языка.</summary>
    public static class LocBootstrap
    {
        const string PrefKey = "mircurius.lang";
        static bool _loaded;

        public static void Init()
        {
            if (!_loaded)
            {
                foreach (var ta in Resources.LoadAll<TextAsset>("Localization"))
                    Loc.LoadTable(ta.name, ta.text);
                Loc.MissingKey = key => Debug.LogWarning($"[Mircurius] No '{Loc.Current}' translation for key '{key}'");
                _loaded = true;
            }
            string saved = PlayerPrefs.GetString(PrefKey, "");
            string code = !string.IsNullOrEmpty(saved) && Loc.HasTable(saved) ? saved : SystemCode();
            if (!Loc.HasTable(code)) code = "en";
            Loc.SetLanguage(code);
        }

        public static void SetLanguage(string code)
        {
            if (!Loc.HasTable(code)) return;
            Loc.SetLanguage(code);
            PlayerPrefs.SetString(PrefKey, code);
            PlayerPrefs.Save();
        }

        /// <summary>
        /// Язык устройства. На Android сначала смотрим локаль Java: Unity не знает малайский, филиппинский и бенгальский
        /// (для них systemLanguage = Unknown), а китайский там различается по региону и письменности.
        /// </summary>
        static string SystemCode()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var localeClass = new AndroidJavaClass("java.util.Locale");
                using var locale = localeClass.CallStatic<AndroidJavaObject>("getDefault");
                string fromLocale = FromLocale(locale.Call<string>("getLanguage"), locale.Call<string>("getScript"), locale.Call<string>("getCountry"));
                if (fromLocale != null && Loc.HasTable(fromLocale)) return fromLocale;
            }
            catch (System.Exception e) { Debug.LogWarning("[Mircurius] Cannot read Android locale: " + e.Message); }
#endif
            return FromSystem(Application.systemLanguage);
        }

        /// <summary>Код языка ISO 639 (как в java.util.Locale) → код таблицы; null — язык не поддерживается.</summary>
        public static string FromLocale(string language, string script, string country)
        {
            switch ((language ?? "").ToLowerInvariant())
            {
                case "ru": case "be": return "ru";
                case "en": return "en";
                case "de": return "de";
                case "fr": return "fr";
                case "es": return "es";
                case "pt": return "pt";
                case "it": return "it";
                case "pl": return "pl";
                case "tr": return "tr";
                case "ja": return "ja";
                case "ko": return "ko";
                case "zh":
                    if (script == "Hant") return "zh-Hant";
                    if (script == "Hans") return "zh-Hans";
                    return country == "TW" || country == "HK" || country == "MO" ? "zh-Hant" : "zh-Hans";
                case "ar": return "ar";
                case "hi": return "hi";
                case "id": case "in": return "id";   // старые версии Java отдают «in»
                case "ms": return "ms";
                case "fil": case "tl": return "fil";
                case "vi": return "vi";
                case "th": return "th";
                case "nl": return "nl";
                case "sv": return "sv";
                case "da": return "da";
                case "fi": return "fi";
                case "cs": return "cs";
                case "hu": return "hu";
                case "ro": return "ro";
                case "el": return "el";
                case "he": case "iw": return "he";   // и «iw» — по той же причине
                case "bn": return "bn";
                default: return null;
            }
        }

        /// <summary>Язык системы → код таблицы. Неподдерживаемые языки получают английский.</summary>
        public static string FromSystem(SystemLanguage lang) => lang switch
        {
            SystemLanguage.Russian => "ru",
            SystemLanguage.Belarusian => "ru",
            SystemLanguage.English => "en",
            SystemLanguage.German => "de",
            SystemLanguage.French => "fr",
            SystemLanguage.Spanish => "es",
            SystemLanguage.Portuguese => "pt",
            SystemLanguage.Italian => "it",
            SystemLanguage.Polish => "pl",
            SystemLanguage.Turkish => "tr",
            SystemLanguage.Japanese => "ja",
            SystemLanguage.Korean => "ko",
            SystemLanguage.Chinese => "zh-Hans",
            SystemLanguage.ChineseSimplified => "zh-Hans",
            SystemLanguage.ChineseTraditional => "zh-Hant",
            SystemLanguage.Arabic => "ar",
            SystemLanguage.Hindi => "hi",
            SystemLanguage.Indonesian => "id",
            SystemLanguage.Vietnamese => "vi",
            SystemLanguage.Thai => "th",
            SystemLanguage.Dutch => "nl",
            SystemLanguage.Swedish => "sv",
            SystemLanguage.Danish => "da",
            SystemLanguage.Finnish => "fi",
            SystemLanguage.Czech => "cs",
            SystemLanguage.Hungarian => "hu",
            SystemLanguage.Romanian => "ro",
            SystemLanguage.Greek => "el",
            SystemLanguage.Hebrew => "he",
            _ => "en"
        };
    }
}
