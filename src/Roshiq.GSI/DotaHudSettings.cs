using System.Text.RegularExpressions;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Layout;

namespace Roshiq.GSI;

/// <summary>
/// 0.36: настройки интерфейса Dota 2 из её собственных файлов (только чтение):
/// Steam\userdata\&lt;id&gt;\570\remote\cfg\user_convars.vcfg (и старые места того же файла).
/// Нужны, чтобы оверлей сам не перекрывал миникарту, если она у игрока справа или увеличена.
/// </summary>
public static class DotaHudSettings
{
    public const string FlipVar = "dota_hud_flip";
    public const string LargeMinimapVar = "dota_hud_extra_large_minimap";

    /// <summary>Где внутри userdata\&lt;id&gt;\570 Dota хранит свои настройки (новые версии — первыми).</summary>
    public static readonly string[] RelativeFiles =
    {
        Path.Combine("remote", "cfg", "user_convars.vcfg"),
        Path.Combine("remote", "user_convars.vcfg"),
        Path.Combine("local", "cfg", "user_convars_0_slot0.vcfg"),
    };

    /// <summary>
    /// Разобрать текст файла настроек. Формат KeyValues: <c>"dota_hud_flip"  "1"</c>; отсутствующий параметр —
    /// значение по умолчанию (0). null — в файле нет ни одного известного параметра интерфейса и вообще нет настроек.
    /// </summary>
    public static HudLayout? Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        bool? flip = Flag(text, FlipVar), large = Flag(text, LargeMinimapVar);
        if (flip == null && large == null && !text.Contains("dota_", StringComparison.OrdinalIgnoreCase)) return null;
        return new HudLayout(flip == true, large == true);
    }

    private static bool? Flag(string text, string name)
    {
        var m = Regex.Match(text, "\"?" + Regex.Escape(name) + "\"?\\s+\"?([-0-9.]+)\"?", RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        return double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
            ? v != 0 : null;
    }

    /// <summary>
    /// Интерфейс Dota для аккаунта <paramref name="accountId"/> (32-битный Steam ID), а если он неизвестен — по самому
    /// свежему файлу настроек среди аккаунтов этого ПК. null — Steam или настройки Dota не найдены.
    /// </summary>
    public static HudLayout? Read(long? accountId, string? steamRoot = null)
    {
        try
        {
            var steam = steamRoot ?? SteamLocator.FindSteamRoot();
            var userdata = steam == null ? null : Path.Combine(steam, "userdata");
            if (userdata == null || !Directory.Exists(userdata)) return null;
            var users = accountId is long id && Directory.Exists(Path.Combine(userdata, id.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                ? new[] { Path.Combine(userdata, id.ToString(System.Globalization.CultureInfo.InvariantCulture)) }
                : Directory.GetDirectories(userdata);
            var file = users
                .SelectMany(u => RelativeFiles.Select(rel => new FileInfo(Path.Combine(u, "570", rel))))
                .Where(f => f.Exists)
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();
            return file == null ? null : Parse(File.ReadAllText(file.FullName));
        }
        catch (Exception ex)
        {
            Log.Warn("Dota: не удалось прочитать настройки интерфейса: " + ex.Message);
            return null;
        }
    }
}
