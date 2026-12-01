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
            string code = !string.IsNullOrEmpty(saved) && Loc.HasTable(saved) ? saved : FromSystem(Application.systemLanguage);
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
            _ => "en"
        };
    }
}
