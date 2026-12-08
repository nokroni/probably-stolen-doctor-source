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
        private static Dictionary<string, Dictionary<string, string>> tables;
        private static HashSet<(string English, string Saved)> previousItemDefaults;
        private static int tableCheckFrame = -1;

        public static bool Chinese => Locale == "zh";
        public static bool Japanese => Locale == "ja";
        public static bool EastAsian => Chinese || Japanese;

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
                }
                return hostLocale;
            }
        }

        private static string NormalizeLocale(string locale)
        {
            if (locale?.StartsWith("zh", StringComparison.OrdinalIgnoreCase) == true) return "zh";
            if (locale?.StartsWith("ja", StringComparison.OrdinalIgnoreCase) == true) return "ja";
            return "en";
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
                saved != Lookup("ja",definition) && !previousItemDefaults.Contains((english,saved))) return saved;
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

        private static void BindNativeTables()
        {
            foreach (LoadedMod mod in ModLoader.Mods)
            {
                if (mod.Manifest == null || mod.Manifest.ID != ModId || mod.Localization == null) continue;
                if (!mod.Localization.TryGetValue("en", out var english) || english.Count == 0) return;
                var catalogs = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
                foreach (string locale in new[] { "en", "zh", "ja" })
                {
                    if (!mod.Localization.TryGetValue(locale,out var localized)) continue;
                    var values = new Dictionary<string, string>(StringComparer.Ordinal);
                    if (locale != "en")
                        foreach (var entry in english)
                            if (localized.TryGetValue(entry.Key,out string translation)) values[entry.Value] = translation;
                    foreach (var entry in ScriptAliases.LegacyByKey)
                        if (localized.TryGetValue(entry.Key,out string line)) values[entry.Value] = line;
                    catalogs.Add(locale,values);
                }
                // An item keeps the text it was created with. Recognize each earlier default of its entry.
                var previousItems = new HashSet<(string,string)>();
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
