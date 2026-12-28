using System;
using System.Globalization;

namespace GeminiDesktopPet
{
    /// <summary>
    /// Lightweight zero-dependency i18n helper supporting English ("en"),
    /// Simplified Chinese ("zh"), and automatic Windows UI culture detection ("auto").
    /// </summary>
    public static class PetI18n
    {
        private static string _resolvedLang = DetectSystemLanguage();

        public static string ResolvedLanguage
        {
            get { return _resolvedLang; }
        }

        public static bool IsZh
        {
            get { return string.Equals(_resolvedLang, "zh", StringComparison.OrdinalIgnoreCase); }
        }

        public static string DetectSystemLanguage()
        {
            try
            {
                string name = CultureInfo.CurrentUICulture != null ? CultureInfo.CurrentUICulture.Name : "";
                if (!string.IsNullOrEmpty(name) && name.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                {
                    return "zh";
                }
            }
            catch
            {
            }
            return "en";
        }

        public static string NormalizeSetting(string setting)
        {
            if (string.Equals(setting, "en", StringComparison.OrdinalIgnoreCase)) return "en";
            if (string.Equals(setting, "zh", StringComparison.OrdinalIgnoreCase)) return "zh";
            return "auto";
        }

        public static void SetLanguage(string setting)
        {
            string norm = NormalizeSetting(setting);
            if (norm == "en") _resolvedLang = "en";
            else if (norm == "zh") _resolvedLang = "zh";
            else _resolvedLang = DetectSystemLanguage();
        }

        public static string T(string en, string zh)
        {
            return IsZh ? zh : en;
        }

        public static string Tf(string enFmt, string zhFmt, params object[] args)
        {
            return string.Format(IsZh ? zhFmt : enFmt, args);
        }
    }
}
