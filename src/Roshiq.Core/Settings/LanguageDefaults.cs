using System.Globalization;
using Roshiq.Core.Models;

namespace Roshiq.Core.Settings;

/// <summary>
/// Язык интерфейса при первом запуске — по языку Windows: русский для русского и языков, где русский обычно
/// понимают (Украина, Беларусь, Казахстан, Средняя Азия, Кавказ), английский для всех остальных.
/// Потом язык меняется в мастере первого запуска и в настройках.
/// </summary>
public static class LanguageDefaults
{
    private static readonly HashSet<string> RussianSpeaking = new(StringComparer.OrdinalIgnoreCase)
    {
        "ru", "uk", "be", "kk", "ky", "tg", "uz", "tk", "hy", "az", "ka", "mn"
    };

    public static Language FromCulture(CultureInfo? culture)
    {
        var code = culture?.TwoLetterISOLanguageName;
        if (string.IsNullOrEmpty(code) || code == "iv") return Language.Russian; // неизвестная культура — как раньше
        return RussianSpeaking.Contains(code) ? Language.Russian : Language.English;
    }
}
