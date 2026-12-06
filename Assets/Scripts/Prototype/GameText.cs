using System;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

namespace Dandelion
{
    public static class GameText
    {
        internal const string LocalePreference = "Dandelion.Locale";
        private static readonly LocalizedStringTable TextTable = new("Dandelion");
        private static StringTable current;

        public static event Action Changed;
        public static bool Ready => Application.isPlaying && current != null;
        public static string LanguageCode => Ready ? current.LocaleIdentifier.Code : null;
        public static string Ui(string english) => Get(english, english);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            TextTable.TableChanged -= LoadTable;
            current = null;
            Changed = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialise() => TextTable.TableChanged += LoadTable;

        private static void LoadTable(StringTable table)
        {
            current = table;
            Changed?.Invoke();
        }

        public static string Get(string key, string fallback, params object[] arguments)
        {
            StringTableEntry entry = !Ready || string.IsNullOrEmpty(key) ? null : current.GetEntry(key);
            if (entry != null && !string.IsNullOrEmpty(entry.Value))
                return entry.GetLocalizedString(arguments);
            return arguments.Length == 0 ? fallback : string.Format(fallback, arguments);
        }
        public static void ToggleLanguage()
        {
            if (!Ready)
                return;
            Locale locale = LocalizationSettings.AvailableLocales.GetLocale(current.LocaleIdentifier.Code == "zh-Hant" ? "en" : "zh-Hant");
            if (locale == null)
                return;
            LocalizationSettings.SelectedLocale = locale;
            PlayerPrefs.SetString(LocalePreference, locale.Identifier.Code);
            PlayerPrefs.Save();
        }

    }

    [Serializable]
    internal sealed class SavedLocaleSelector : IStartupLocaleSelector
    {
        // 啟動時只讀取玩家偏好。只有 GameText.ToggleLanguage 會儲存手動選擇。
        public Locale GetStartupLocale(ILocalesProvider availableLocales)
        {
            string code = PlayerPrefs.GetString(GameText.LocalePreference);
            return string.IsNullOrEmpty(code) ? null : availableLocales.GetLocale(code);
        }
    }
}
