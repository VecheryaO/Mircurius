using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Mircurius.Core
{
    /// <summary>
    /// Локализация: таблицы «ключ → строка» по языкам. Формат файла — строки <c>key&lt;TAB&gt;value</c>,
    /// в значении <c>\n</c> означает перевод строки, строки с <c>#</c> в начале — комментарии.
    /// Чистый C#: загрузку файлов делает слой Unity (или тесты).
    /// </summary>
    public static class Loc
    {
        public sealed class Language
        {
            public readonly string Code, NativeName, Culture, PlayLocale;
            public readonly bool Rtl;
            public Language(string code, string nativeName, string culture, string playLocale, bool rtl = false)
            { Code = code; NativeName = nativeName; Culture = culture; PlayLocale = playLocale; Rtl = rtl; }
        }

        /// <summary>
        /// Поддерживаемые языки (украинского нет по решению владельца проекта).
        /// Основной язык — английский: он первый в списке и подставляется, когда язык не найден.
        /// </summary>
        public static readonly Language[] Languages =
        {
            new Language("en", "English", "en-US", "en-US"),
            new Language("ru", "Русский", "ru-RU", "ru-RU"),
            new Language("de", "Deutsch", "de-DE", "de-DE"),
            new Language("fr", "Français", "fr-FR", "fr-FR"),
            new Language("es", "Español", "es-ES", "es-ES"),
            new Language("pt", "Português (Brasil)", "pt-BR", "pt-BR"),
            new Language("it", "Italiano", "it-IT", "it-IT"),
            new Language("pl", "Polski", "pl-PL", "pl-PL"),
            new Language("tr", "Türkçe", "tr-TR", "tr-TR"),
            new Language("ja", "日本語", "ja-JP", "ja-JP"),
            new Language("ko", "한국어", "ko-KR", "ko-KR"),
            new Language("zh-Hans", "简体中文", "zh-CN", "zh-CN"),
            new Language("zh-Hant", "繁體中文", "zh-TW", "zh-TW"),
            new Language("ar", "العربية", "ar-EG", "ar", true),
            new Language("hi", "हिन्दी", "hi-IN", "hi-IN"),
            new Language("id", "Bahasa Indonesia", "id-ID", "id"),
            new Language("ms", "Bahasa Melayu", "ms-MY", "ms"),
            new Language("fil", "Filipino", "fil-PH", "fil"),
            new Language("vi", "Tiếng Việt", "vi-VN", "vi"),
            new Language("th", "ไทย", "th-TH", "th"),
            new Language("nl", "Nederlands", "nl-NL", "nl-NL"),
            new Language("sv", "Svenska", "sv-SE", "sv-SE"),
            new Language("da", "Dansk", "da-DK", "da-DK"),
            new Language("fi", "Suomi", "fi-FI", "fi-FI"),
            new Language("cs", "Čeština", "cs-CZ", "cs-CZ"),
            new Language("hu", "Magyar", "hu-HU", "hu-HU"),
            new Language("ro", "Română", "ro-RO", "ro"),
            new Language("el", "Ελληνικά", "el-GR", "el-GR"),
            new Language("he", "עברית", "he-IL", "iw-IL", true),
            new Language("bn", "বাংলা", "bn-BD", "bn-BD"),
        };

        static readonly Dictionary<string, Dictionary<string, string>> Tables = new Dictionary<string, Dictionary<string, string>>();

        public static string Current { get; private set; } = "en";
        public static Language CurrentLanguage => Find(Current) ?? Languages[0];
        public static CultureInfo Culture { get; private set; } = SafeCulture("en-US");
        public static bool Rtl => CurrentLanguage.Rtl;
        public static event Action Changed;

        /// <summary>Сообщать о ключах без перевода (для отладки).</summary>
        public static Action<string> MissingKey;

        public static Language Find(string code)
        {
            foreach (var l in Languages) if (l.Code == code) return l;
            return null;
        }

        public static void LoadTable(string code, string text)
        {
            var dict = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#') continue;
                int tab = line.IndexOf('\t');
                if (tab <= 0) continue;
                dict[line.Substring(0, tab).Trim()] = Unescape(line.Substring(tab + 1));
            }
            Tables[code] = dict;
        }

        public static bool HasTable(string code) => Tables.ContainsKey(code);
        public static IReadOnlyDictionary<string, string> Table(string code) => Tables.TryGetValue(code, out var t) ? t : null;

        public static void SetLanguage(string code)
        {
            var lang = Find(code) ?? Languages[0];
            Current = lang.Code;
            Culture = SafeCulture(lang.Culture);
            Changed?.Invoke();
        }

        /// <summary>Перевод по ключу: текущий язык → английский → русский → сам ключ.</summary>
        public static string T(string key)
        {
            if (TryGet(Current, key, out var s)) return s;
            MissingKey?.Invoke(key);
            if (TryGet("en", key, out s)) return s;
            if (TryGet("ru", key, out s)) return s;
            return key;
        }

        /// <summary>Есть ли ключ в таблице текущего языка (без запасных языков).</summary>
        public static bool Has(string key) => TryGet(Current, key, out _);

        public static string F(string key, params object[] args)
        {
            var fmt = T(key);
            if (Rtl && args != null && args.Length > 0)
            {
                // Арабский и иврит: каждую подстановку изолируем (FSI … PDI), чтобы числа, скобки и латиница
                // внутри не перемешивались с окружающим текстом справа налево.
                var iso = new object[args.Length];
                for (int i = 0; i < args.Length; i++) iso[i] = "⁨" + Convert.ToString(args[i], Culture) + "⁩";
                args = iso;
            }
            try { return string.Format(Culture, fmt, args); }
            catch (FormatException) { return fmt; }
        }

        static bool TryGet(string code, string key, out string s)
        {
            s = null;
            return Tables.TryGetValue(code, out var t) && t.TryGetValue(key, out s);
        }

        static string Unescape(string v)
        {
            if (v.IndexOf('\\') < 0) return v;
            var sb = new StringBuilder(v.Length);
            for (int i = 0; i < v.Length; i++)
            {
                if (v[i] == '\\' && i + 1 < v.Length)
                {
                    char n = v[i + 1];
                    if (n == 'n') { sb.Append('\n'); i++; continue; }
                    if (n == 't') { sb.Append('\t'); i++; continue; }
                    if (n == '\\') { sb.Append('\\'); i++; continue; }
                }
                sb.Append(v[i]);
            }
            return sb.ToString();
        }

        static CultureInfo SafeCulture(string name)
        {
            try { return CultureInfo.GetCultureInfo(name); }
            catch (CultureNotFoundException) { return CultureInfo.InvariantCulture; }
        }

        /// <summary>Дата хода по шаблону языка (ключ date.fmt), всегда в григорианском календаре.</summary>
        public static string Date(DateTime d)
        {
            var fmt = T("date.fmt");
            var dtf = (DateTimeFormatInfo)Culture.DateTimeFormat.Clone();
            if (!(dtf.Calendar is GregorianCalendar))
            {
                foreach (var cal in Culture.OptionalCalendars)
                    if (cal is GregorianCalendar) { try { dtf.Calendar = cal; } catch (ArgumentException) { } break; }
            }
            try { return d.ToString(fmt, dtf); }
            catch (FormatException) { return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
        }

        /// <summary>Число с разделителями текущей культуры.</summary>
        public static string Num(double v, string fmt = "0.##") => v.ToString(fmt, Culture);
    }

    /// <summary>
    /// Отложенный перевод: ключ + аргументы (сами могут быть LocText/Cash).
    /// Текст собирается в момент показа, поэтому журнал меняет язык вместе с интерфейсом.
    /// </summary>
    public sealed class LocText
    {
        public readonly string Key;
        public readonly object[] Args;
        readonly string _raw;
        readonly LocText[] _parts;

        public LocText(string key, params object[] args) { Key = key; Args = args; }
        LocText(string raw, LocText[] parts) { _raw = raw; _parts = parts; }

        /// <summary>Готовая строка без перевода (например, имя компании от игрока).</summary>
        public static LocText Raw(string s) => new LocText(s ?? "", null);
        public string RawText => _raw;
        public LocText[] Parts => _parts;
        public static LocText Concat(params LocText[] parts) => new LocText(null, parts);

        public override string ToString()
        {
            if (_parts != null)
            {
                var sb = new StringBuilder();
                foreach (var p in _parts) if (p != null) sb.Append(p);
                return sb.ToString();
            }
            if (_raw != null) return _raw;
            return Args == null || Args.Length == 0 ? Loc.T(Key) : Loc.F(Key, Args);
        }
    }

    /// <summary>Сумма денег, форматируется в момент показа на текущем языке.</summary>
    public readonly struct Cash
    {
        public readonly long Value;
        public Cash(long v) { Value = v; }
        public override string ToString() => Money.Fmt(Value);
    }
}
