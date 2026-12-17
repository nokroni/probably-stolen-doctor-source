using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProbablyStolenDoctor
{
    /// <summary>Resolve Doctor's text through the game's selected locale.</summary>
    public static class Texts
    {
        private const string ModId = "probably_stolen_doctor";
        private static int checkedFrame = -1;
        private static string hostLocale = "en";
        private static bool koreanOverride;
        private static Dictionary<string, Dictionary<string, string>> tables;
        private static Dictionary<string, Dictionary<string, string>> keyed;
        private static Dictionary<string,string> originalKorean, activeKorean;
        private static Dictionary<string,Dictionary<string,string>> originalAliases;
        private static readonly string[] Supported = { "en", "zh", "ja", "ko" };
        private static HashSet<(string English, string Saved)> previousItemDefaults;
        private static int tableCheckFrame = -1;

        public static bool Chinese => Locale == "zh";
        public static bool Japanese => Locale == "ja";
        public static bool Korean => Locale == "ko";
        internal static bool NativeKorean => hostLocale == "ko";
        public static bool EastAsian => Chinese || Japanese || Korean;

        public static string Locale
        {
            get
            {
                int frame = Time.frameCount;
                if (frame != checkedFrame)
                {
                    string locale = LocHelper.GetCurrentLocaleCode();
                    hostLocale = NormalizeLocale(locale);
                    checkedFrame = frame;
                    CheckNativeTables();
                    AliasKoreanRegion(locale);
                }
                return koreanOverride ? "ko" : hostLocale;
            }
        }

        private static string NormalizeLocale(string locale)
        {
            if (locale?.StartsWith("zh", StringComparison.OrdinalIgnoreCase) == true) return "zh";
            if (locale?.StartsWith("ja", StringComparison.OrdinalIgnoreCase) == true) return "ja";
            if (locale?.StartsWith("ko", StringComparison.OrdinalIgnoreCase) == true) return "ko";
            return "en";
        }

        // PaperUI and the native item factories index the literal Unity locale code.
        private static void AliasKoreanRegion(string code)
        {
            if (keyed == null || NormalizeLocale(code) != "ko" || keyed.Comparer.Equals(code,"ko")) return;
            if (keyed.TryGetValue(code,out var current) && current == activeKorean) return;
            originalAliases ??= new Dictionary<string,Dictionary<string,string>>(keyed.Comparer);
            originalAliases[code] = current;
            keyed[code] = activeKorean;
        }

        // Paper headings and controls may have identical English words in different contexts.
        internal static string Key(string key,string fallback)
        {
            if (String.IsNullOrEmpty(key)) return fallback;
            CheckNativeTables();
            if (keyed == null) return fallback;
            if (keyed.TryGetValue(Locale,out var local) && local.TryGetValue(key,out var value) &&
                !String.IsNullOrWhiteSpace(value)) return value;
            return keyed["en"].TryGetValue(key,out value) ? value : fallback;
        }

        public static string T(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            CheckNativeTables();
            return Lookup(Locale,text) ?? Lookup("en",text) ?? text;
        }

        private static string Lookup(string locale,string text) =>
            tables != null && tables.TryGetValue(locale,out var table) && table.TryGetValue(text,out string value) ? value : null;

        internal static string ItemDefault(string saved,string definition)
        {
            if (string.IsNullOrEmpty(saved) || string.IsNullOrEmpty(definition)) return saved;
            CheckNativeTables();
            if (tables == null) return saved;
            string english = Lookup("en",definition) ?? definition;
            if (saved != definition && saved != english && saved != Lookup("zh",definition) &&
                saved != Lookup("ja",definition) && saved != Lookup("ko",definition) &&
                !previousItemDefaults.Contains((english,saved))) return saved;
            return Lookup(Locale,definition) ?? english;
        }

        private static void CheckNativeTables()
        {
            if (tables == null && tableCheckFrame != Time.frameCount)
            {
                tableCheckFrame = Time.frameCount;
                BindNativeTables();
            }
        }

        internal static void Invalidate()
        {
            // During a mod reload only undo the table we installed. The loader may
            // already have replaced it with a fresh CSV or removed it altogether.
            if (keyed != null && originalAliases != null)
                foreach (var pair in originalAliases)
                {
                    if (!keyed.TryGetValue(pair.Key,out var alias) || alias != activeKorean) continue;
                    if (pair.Value == null) keyed.Remove(pair.Key);
                    else keyed[pair.Key] = pair.Value;
                }
            originalAliases = null;
            if (keyed != null && keyed.TryGetValue("ko",out var current) && current == activeKorean)
            {
                if (originalKorean == null) keyed.Remove("ko");
                else keyed["ko"] = originalKorean;
            }
            originalKorean = activeKorean = null;
            koreanOverride = false;
            tables = keyed = null;
            previousItemDefaults = null;
            tableCheckFrame = checkedFrame = -1;
        }

        // A broken translation must not break String.Format during care. Match the exact
        // multiset of fields (including precision), but accept a different word order.
        private static bool CompatibleFields(string source,string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return false;
            if (source.IndexOf('{') < 0) return value.IndexOf('{') < 0 && value.IndexOf('}') < 0;
            var fields = new List<string>();
            for (int pass = 0; pass < 2; pass++)
            {
                string line = pass == 0 ? source : value;
                for (int i = 0; i < line.Length; i++)
                {
                    if (line[i] == '}') return false;
                    if (line[i] != '{') continue;
                    int end = line.IndexOf('}',i+1);
                    if (end < 0) return false;
                    string field = line.Substring(i,end-i+1);
                    if (pass == 0) fields.Add(field);
                    else if (!fields.Remove(field)) return false;
                    i = end;
                }
            }
            return fields.Count == 0;
        }

        private static void BindNativeTables()
        {
            foreach (LoadedMod mod in ModLoader.Mods)
            {
                if (mod.Manifest == null || mod.Manifest.ID != ModId || mod.Localization == null) continue;
                if (!mod.Localization.TryGetValue("en", out var english) || english.Count == 0) return;
                var catalogs = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
                // The native loader exposes Localization/ko.override.csv by its filename stem.
                // Merge only known keys and leave the player's file and all save data intact.
                mod.Localization.TryGetValue("ko",out var korean);
                mod.Localization.TryGetValue("ko.override",out var overlay);
                // Official builds can expose a shorter language list than the
                // available font set. This opt-in affects Doctor alone, never
                // the game's locale, its Item table, or any other mod.
                koreanOverride = overlay != null && overlay.TryGetValue("doctor_language",out var mode)
                    && String.Equals(mode?.Trim(),"ko",StringComparison.OrdinalIgnoreCase);
                var merged = new Dictionary<string,string>(StringComparer.Ordinal);
                var previousItems = new HashSet<(string,string)>();
                var replacements = new Dictionary<string,string>(StringComparer.Ordinal);
                foreach (var entry in english)
                {
                    if (overlay != null && overlay.TryGetValue(entry.Key,out string changed) &&
                        CompatibleFields(entry.Value,changed))
                    {
                        merged[entry.Key] = changed;
                        // Some captions (e.g. Bedside monitor) have two historical keys.
                        // An untouched alias must not mask an explicit replacement.
                        if (!entry.Key.StartsWith("paper_",StringComparison.Ordinal))
                            replacements[entry.Value] = changed;
                        if (korean != null && korean.TryGetValue(entry.Key,out var before) &&
                            before != changed && CompatibleFields(entry.Value,before))
                            previousItems.Add((entry.Value,before));
                    }
                    else if (korean != null && korean.TryGetValue(entry.Key,out string original) &&
                        CompatibleFields(entry.Value,original)) merged[entry.Key] = original;
                    else merged[entry.Key] = entry.Value;
                }
                originalKorean = korean;
                activeKorean = merged;
                mod.Localization["ko"] = merged;
                keyed = mod.Localization;
                AliasKoreanRegion(LocHelper.GetCurrentLocaleCode());
                foreach (string locale in Supported)
                {
                    if (!mod.Localization.TryGetValue(locale,out var localized)) continue;
                    var values = new Dictionary<string, string>(StringComparer.Ordinal);
                    if (locale != "en")
                        foreach (var entry in english)
                            if (!entry.Key.StartsWith("paper_",StringComparison.Ordinal) &&
                                localized.TryGetValue(entry.Key,out string translation)) values[entry.Value] = translation;
                    foreach (var entry in ScriptAliases.LegacyByKey)
                        if (localized.TryGetValue(entry.Key,out string line)) values[entry.Value] = line;
                    if (locale == "ko")
                        foreach (var pair in replacements) values[pair.Key] = pair.Value;
                    catalogs.Add(locale,values);
                }
                // An item keeps the text it was created with. Recognize each earlier default of its entry.
                foreach (var defaults in new[] { DoctorItemDefinitions.PreviousChineseByKey, DoctorItemDefinitions.RevisedChineseByKey })
                    foreach (var entry in defaults)
                        if (english.TryGetValue(entry.Key,out string nameOrDescription))
                            previousItems.Add((nameOrDescription,entry.Value));
                previousItemDefaults = previousItems;
                tables = catalogs;
                return;
            }
        }
    }
}
