using System.Globalization;
using StageShield.Models;

namespace StageShield.Services;

public static class L10n
{
    public static AppLanguage OverrideLanguage { get; set; } = AppLanguage.System;

    private static AppLanguage EffectiveLanguage
    {
        get
        {
            if (OverrideLanguage != AppLanguage.System) return OverrideLanguage;
            var ui = CultureInfo.CurrentUICulture.Name.ToLowerInvariant();
            if (ui.StartsWith("zh-tw") || ui.StartsWith("zh-hk") || ui.StartsWith("zh-mo") || ui.Contains("hant"))
                return AppLanguage.ZhHant;
            if (ui.StartsWith("zh"))
                return AppLanguage.ZhHans;
            return AppLanguage.English;
        }
    }

    public static string Tr(string zhHans, string zhHant, string en) => EffectiveLanguage switch
    {
        AppLanguage.ZhHans => zhHans,
        AppLanguage.ZhHant => zhHant,
        _ => en
    };
}
