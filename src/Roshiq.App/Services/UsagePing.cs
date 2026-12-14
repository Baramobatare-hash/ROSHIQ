using System.Net.Http;
using System.Text;
using System.Text.Json;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Net;
using Roshiq.Core.Settings;

namespace Roshiq.App.Services;

/// <summary>
/// 0.42: анонимный счётчик пользователей. Раз в сутки — случайный номер установки (не связан со Steam и ником),
/// версия программы и язык. Только если разрешена сеть и не выключена галочка «Анонимная статистика».
/// Сервер хранит не сам номер, а его хеш, и отдаёт автору только количества (за день, неделю, месяц, всего).
/// </summary>
public static class UsagePing
{
    public const string Endpoint = ServerApi.Primary + "/ping";
    private static int _running;

    public static async Task SendAsync(SettingsService settings, string version, string lang)
    {
        var d = settings.Current.Data;
        if (!d.AllowOnlineStats || !d.UsageStats) return;
        if (d.UsagePingUtc is DateTime last && last.Date == DateTime.UtcNow.Date) return;
        if (Interlocked.Exchange(ref _running, 1) == 1) return;
        try
        {
            var id = d.InstallId;
            if (string.IsNullOrWhiteSpace(id) || id.Length != 32)
            {
                id = Guid.NewGuid().ToString("N");
                settings.Update(s => s.Data.InstallId = id);
            }
            var body = JsonSerializer.Serialize(new { id, v = version, lang });
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var (res, url) = await ServerApi.SendAsync(http, u =>
            {
                var req = new HttpRequestMessage(HttpMethod.Post, u) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
                req.Headers.Add("X-Roshiq-Client", "desktop/" + version);
                return req;
            }, "/ping").ConfigureAwait(false);
            using var resGuard = res;
            NetworkLog.Record("POST", url, ((int)res.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture) + " (анонимная статистика)");
            if (res.IsSuccessStatusCode) settings.Update(s => s.Data.UsagePingUtc = DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            NetworkLog.Record("POST", Endpoint, "ошибка: " + ex.Message);
        }
        finally { Interlocked.Exchange(ref _running, 0); }
    }
}
