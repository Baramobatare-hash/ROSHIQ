using Roshiq.Core.Diagnostics;
using Velopack;
using Velopack.Sources;

namespace Roshiq.App.Services;

/// <summary>
/// Обновление через Velopack. Работает, когда ROSHIQ установлен новым установщиком (или распакован из нового
/// переносного zip): тогда скачивается только изменённая часть (дельта-пакет), Velopack сам сверяет контрольные суммы
/// пакетов из releases.win.json релиза, ставит обновление после выхода из программы и запускает её снова.
/// Сборки из исходников и старые установки (Inno Setup) идут прежним путём — через Roshiq-Setup-*.exe.
/// </summary>
public static class VelopackUpdater
{
    public const string DefaultRepo = "Baramobatare-hash/ROSHIQ";

    private static readonly Lazy<bool> _installed = new(() =>
    {
        try { return NewManager(DefaultRepo).IsInstalled; }
        catch (Exception ex)
        {
            Log.Warn("Velopack: не удалось определить установку: " + ex.Message);
            return false;
        }
    });

    /// <summary>Программа установлена (или распакована) через Velopack и умеет обновляться сама.</summary>
    public static bool IsInstalled => _installed.Value;

    private static UpdateManager NewManager(string repo) =>
        new(new GithubSource("https://github.com/" + repo, null, false, null));

    /// <summary>
    /// 0.36.3: основной источник — файлы последнего релиза по прямым ссылкам github.com/{repo}/releases/latest/download/
    /// (releases.win.json и пакеты). В отличие от api.github.com у них нет лимита 60 запросов в час на IP —
    /// раньше при исчерпанном лимите (общий IP, VPN, частые проверки) обновление падало с ошибкой 403.
    /// </summary>
    private static UpdateManager NewWebManager(string repo) =>
        new(new SimpleWebSource("https://github.com/" + repo + "/releases/latest/download/"));

    /// <summary>
    /// Найти и скачать обновление. null — новее ничего нет (по данным Velopack).
    /// Возвращённое обновление ставится методом <see cref="PendingUpdate.ApplyAfterExit"/>.
    /// </summary>
    public static async Task<PendingUpdate?> DownloadAsync(string repo, IProgress<double>? progress, CancellationToken ct)
    {
        var url = "https://github.com/" + repo;
        UpdateManager mgr;
        UpdateInfo? info;
        try
        {
            mgr = NewWebManager(repo);
            info = await mgr.CheckForUpdatesAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // запасной путь — через API GitHub (как до 0.36.3)
            Log.Warn("Velopack: файлы релиза недоступны напрямую, пробую API GitHub: " + ex.Message);
            mgr = NewManager(repo);
            info = await mgr.CheckForUpdatesAsync();
        }
        NetworkLog.Record("GET", url + "/releases", info == null ? "Velopack: обновлений нет" : "Velopack: найдена " + info.TargetFullRelease.Version);
        if (info == null) return null;
        Log.Info("Обновление: Velopack скачивает " + info.TargetFullRelease.Version
                 + (info.DeltasToTarget is { Length: > 0 } d ? $" (дельта-пакетов: {d.Length})" : " (полный пакет)"));
        await mgr.DownloadUpdatesAsync(info, p => progress?.Report(Math.Clamp(p, 0, 100) / 100.0), ct);
        NetworkLog.Record("GET", url + "/releases/download", "Velopack: скачано " + info.TargetFullRelease.FileName);
        return new PendingUpdate(mgr, info);
    }

    public sealed class PendingUpdate
    {
        private readonly UpdateManager _mgr;
        private readonly UpdateInfo _info;

        internal PendingUpdate(UpdateManager mgr, UpdateInfo info)
        {
            _mgr = mgr;
            _info = info;
        }

        public string Version => _info.TargetFullRelease.Version.ToString();

        /// <summary>
        /// Запустить установку обновления, которая дождётся выхода ROSHIQ и запустит новую версию.
        /// После вызова программу нужно закрыть обычным образом (настройки и журнал сохраняются как при выходе).
        /// </summary>
        public void ApplyAfterExit()
        {
            Log.Info("Обновление: Velopack поставит " + Version + " после выхода и перезапустит ROSHIQ");
            _mgr.WaitExitThenApplyUpdates(_info.TargetFullRelease, silent: true, restart: true);
        }
    }
}
