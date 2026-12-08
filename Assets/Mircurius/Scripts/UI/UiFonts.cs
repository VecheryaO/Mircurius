using System;
using System.Collections.Generic;
using System.Linq;
using Mircurius.Core;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Mircurius.UI
{
    /// <summary>
    /// Шрифты и направление письма. Чтобы не возить в APK десятки мегабайт, иероглифы, арабицу, иврит,
    /// деванагари, бенгальское и тайское письмо берём из системных шрифтов устройства (в Android это семейство Noto,
    /// на ПК — шрифты Windows), а не из ресурсов игры. Advanced Text Generator нужен для письма справа налево
    /// (арабский, иврит) и для сложных письменностей (лигатуры деванагари и бенгальского, знаки тайского).
    /// </summary>
    public static class UiFonts
    {
        // Кандидаты — имена системных шрифтов (Android и Windows). Сравнение без пробелов и регистра, по началу имени.
        static readonly string[] Latin = { "Roboto", "Noto Sans", "Segoe UI", "Arial", "Helvetica", "Droid Sans" };
        static readonly string[] Arabic = { "Noto Naskh Arabic UI", "Noto Naskh Arabic", "Noto Sans Arabic UI", "Noto Sans Arabic", "Segoe UI", "Tahoma", "Arial" };
        static readonly string[] Devanagari = { "Noto Sans Devanagari UI", "Noto Sans Devanagari", "Nirmala UI", "Mangal" };
        static readonly string[] Bengali = { "Noto Sans Bengali UI", "Noto Sans Bengali", "Nirmala UI", "Vrinda" };
        static readonly string[] Thai = { "Noto Sans Thai UI", "Noto Sans Thai", "Leelawadee UI", "Leelawadee", "Tahoma" };
        static readonly string[] Hebrew = { "Noto Sans Hebrew", "Segoe UI", "Arial", "Tahoma" };
        static readonly Dictionary<string, string[]> Cjk = new Dictionary<string, string[]>
        {
            { "ja", new[] { "Noto Sans CJK JP", "Noto Sans JP", "Yu Gothic UI", "Yu Gothic", "Meiryo", "MS Gothic" } },
            { "ko", new[] { "Noto Sans CJK KR", "Noto Sans KR", "Malgun Gothic", "Gulim" } },
            { "zh-Hans", new[] { "Noto Sans CJK SC", "Noto Sans SC", "Microsoft YaHei UI", "Microsoft YaHei", "SimSun" } },
            { "zh-Hant", new[] { "Noto Sans CJK TC", "Noto Sans TC", "Microsoft JhengHei UI", "Microsoft JhengHei", "MingLiU" } },
        };
        static readonly string[] CjkGeneric = { "Noto Sans CJK", "Droid Sans Fallback", "Noto Sans SC", "Noto Sans JP" };

        static string[] _installed;
        static readonly Dictionary<string, FontAsset> Cache = new Dictionary<string, FontAsset>();
        static FontAsset _primary;
        static string _chainFor;

        /// <summary>Без перезагрузки домена статика переживает выход из Play Mode, а созданные шрифты — нет.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            _installed = null;
            Cache.Clear();
            _primary = null;
            _chainFor = null;
        }

        public static void Apply(VisualElement root)
        {
            root.style.unityTextGenerator = TextGeneratorType.Advanced;
            var primary = Primary();
            if (primary != null) root.style.unityFontDefinition = FontDefinition.FromSDFFont(primary);
        }

        public static void SetDirection(VisualElement root, bool rtl)
        {
            root.languageDirection = rtl ? LanguageDirection.RTL : LanguageDirection.LTR;
            if (_primary != null && _chainFor != Loc.Current) BuildFallbacks();
        }

        static string Norm(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

        /// <summary>Первый установленный шрифт из списка кандидатов (обычное начертание, не Bold/Italic).</summary>
        static FontAsset Find(IEnumerable<string> candidates)
        {
            if (_installed == null)
            {
                try { _installed = Font.GetOSInstalledFontNames() ?? Array.Empty<string>(); }
                catch (Exception e) { Debug.LogWarning("[Mircurius] Cannot list OS fonts: " + e.Message); _installed = Array.Empty<string>(); }
            }
            foreach (var cand in candidates)
            {
                string c = Norm(cand);
                string match = _installed.Where(n => Norm(n) == c).FirstOrDefault()
                    ?? _installed.Where(n => Norm(n).StartsWith(c) && !IsStyled(n)).OrderBy(n => n.Length).FirstOrDefault();
                if (match == null) continue;
                var fa = Load(match);
                if (fa != null) return fa;
            }
            return null;
        }

        static bool IsStyled(string n)
        {
            var l = n.ToLowerInvariant();
            return l.Contains("bold") || l.Contains("italic") || l.Contains("light") || l.Contains("black") || l.Contains("thin")
                || l.Contains("medium") || l.Contains("semibold") || l.Contains("mono") || l.Contains("emoji") || l.Contains("symbol");
        }

        static FontAsset Load(string osName)
        {
            if (Cache.TryGetValue(osName, out var fa) && (fa != null || ReferenceEquals(fa, null))) return fa;
            try
            {
                var font = Font.CreateDynamicFontFromOSFont(osName, 32);
                fa = font != null ? FontAsset.CreateFontAsset(font) : null;
                if (fa != null) { fa.name = osName; fa.isMultiAtlasTexturesEnabled = true; }
            }
            catch (Exception e) { Debug.LogWarning($"[Mircurius] Font '{osName}' failed: {e.Message}"); fa = null; }
            Cache[osName] = fa;
            return fa;
        }

        static FontAsset Primary()
        {
            if (_primary != null) return _primary;
            _primary = Find(Latin);
            if (_primary == null) { Debug.LogWarning("[Mircurius] No OS Latin font found — using the theme font, other scripts may be missing"); return null; }
            BuildFallbacks();
            return _primary;
        }

        /// <summary>Цепочка запасных шрифтов: письменность текущего языка — первой (важно для вариантов иероглифов).</summary>
        static void BuildFallbacks()
        {
            _chainFor = Loc.Current;
            var list = new List<FontAsset>();
            void Add(FontAsset f) { if (f != null && f != _primary && !list.Contains(f)) list.Add(f); }

            if (Cjk.TryGetValue(Loc.Current, out var own)) Add(Find(own));
            // Письменность текущего языка — раньше остальных (на ПК один шрифт может закрывать несколько письменностей).
            var scripts = new List<string[]> { Arabic, Devanagari, Bengali, Thai, Hebrew };
            var ownScript = Loc.Current switch { "ar" => Arabic, "hi" => Devanagari, "bn" => Bengali, "th" => Thai, "he" => Hebrew, _ => null };
            if (ownScript != null) { scripts.Remove(ownScript); scripts.Insert(0, ownScript); }
            foreach (var s in scripts) Add(Find(s));
            // Остальные CJK нужны хотя бы для названий языков в списке выбора.
            foreach (var code in new[] { "zh-Hans", "ja", "ko", "zh-Hant" }) Add(Find(Cjk[code]));
            Add(Find(CjkGeneric));
            _primary.fallbackFontAssetTable = list;
            Debug.Log($"[Mircurius] Fonts: primary={_primary.name}, fallbacks=[{string.Join(", ", list.Select(f => f.name))}]");
        }

        /// <summary>Список системных шрифтов (для диагностики на устройстве).</summary>
        public static string Describe() => string.Join(", ", _installed ?? Array.Empty<string>());
    }
}
