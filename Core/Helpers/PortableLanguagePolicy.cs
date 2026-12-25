using System.Globalization;

namespace neo_bpsys_wpf.Core.Helpers;

/// <summary>Single language policy for localized display and original catalogs. Match system-language variants by family.</summary>
public static class PortableLanguagePolicy
{
    public static string DisplayLanguage(CultureInfo culture)=>culture.TwoLetterISOLanguageName.ToLowerInvariant() switch
    {
        "zh"=>"zh-CN",
        "ja"=>"ja-JP",
        _=>"en-US"
    };
    public static string CharacterCatalogFile(CultureInfo culture)=>DisplayLanguage(culture) switch
    {
        "zh-CN"=>"CharacterList.json",
        "ja-JP"=>"CharacterList-ja-JP.json",
        _=>"CharacterList-en-US.json"
    };
    public static CultureInfo EffectiveCulture(CultureInfo culture)=>CultureInfo.GetCultureInfo(DisplayLanguage(culture));
    // Source WPF ProductTourFontResourceHelper used EssayText for English, POP1W5 otherwise.
    public static string ProductTourFontResourceKey(CultureInfo culture)=>DisplayLanguage(culture)=="en-US"?"EssayText":"POP1W5";
}
