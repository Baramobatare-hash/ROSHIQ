using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using Roshiq.Core.Diagnostics;

namespace Roshiq.App.Services;

/// <summary>
/// 0.45: ffmpeg для клипов. В релизах он встроен в программу (папка ffmpeg рядом с Roshiq.exe) — игрокам ничего не нужно докачивать.
/// Загрузка ниже — запасной путь для сборок без него: официальная сборка с gyan.dev с проверкой SHA-256 архива.
/// </summary>
public static class FfmpegTool
{
    /// <summary>ffmpeg 9.1 essentials (gyan.dev, 20.11.2026). Тот же архив лежит по всем адресам ниже.</summary>
    public const string Version = "9.1";
    private const string ZipSha256 = "b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd";
    private static readonly string[] Sources =
    {
        "https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.1-essentials_build.zip",
        "https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip",
        "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip",
    };

    /// <summary>ffmpeg, встроенный в программу (лежит рядом с Roshiq.exe, кладёт build.ps1). Обычный путь в релизах.</summary>
    public static string BundledPath => Path.Combine(AppContext.BaseDirectory, "ffmpeg", "ffmpeg.exe");
    /// <summary>Запасной путь для сборок без встроенного ffmpeg: %LocalAppData%\Roshiq\tools (не роуминг — файл большой).</summary>
    public static string ToolsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roshiq", "tools");
    private static string DownloadedPath => Path.Combine(ToolsDir, "ffmpeg.exe");
    public static string ExePath => File.Exists(BundledPath) ? BundledPath : DownloadedPath;
    public static bool Installed => File.Exists(BundledPath) || File.Exists(DownloadedPath);

    /// <summary>Скачать, проверить и распаковать. progress — доля 0..1 (или -1, если размер неизвестен).</summary>
    public static async Task InstallAsync(IProgress<double>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(ToolsDir);
        var zip = Path.Combine(ToolsDir, "ffmpeg-download.zip");
        Exception? last = null;
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ROSHIQ-clips/1.0");
        foreach (var url in Sources)
        {
            try
            {
                Log.Info("Клипы: скачиваю ffmpeg " + url);
                await DownloadAsync(http, url, zip, progress, ct);
                var hash = await HashAsync(zip, ct);
                if (!string.Equals(hash, ZipSha256, StringComparison.OrdinalIgnoreCase))
                {
                    Log.Warn($"Клипы: SHA-256 архива ffmpeg не совпал ({hash}) — пробую другой адрес");
                    last = new InvalidDataException("checksum");
                    continue;
                }
                Extract(zip);
                Log.Info("Клипы: ffmpeg установлен");
                return;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                last = ex;
                Log.Warn("Клипы: не удалось скачать ffmpeg с " + url + ": " + ex.Message);
            }
            finally
            {
                try { File.Delete(zip); } catch { }
            }
        }
        throw last ?? new IOException("download");
    }

    private static async Task DownloadAsync(HttpClient http, string url, string file, IProgress<double>? progress, CancellationToken ct)
    {
        using var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        var total = resp.Content.Headers.ContentLength ?? -1;
        await using var src = await resp.Content.ReadAsStreamAsync(ct);
        await using var dst = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
        var buf = new byte[1 << 16];
        long done = 0;
        int n;
        while ((n = await src.ReadAsync(buf, ct)) > 0)
        {
            await dst.WriteAsync(buf.AsMemory(0, n), ct);
            done += n;
            progress?.Report(total > 0 ? (double)done / total : -1);
        }
    }

    private static async Task<string> HashAsync(string file, CancellationToken ct)
    {
        await using var fs = File.OpenRead(file);
        return Convert.ToHexString(await SHA256.HashDataAsync(fs, ct));
    }

    private static void Extract(string zip)
    {
        using var archive = ZipFile.OpenRead(zip);
        var entry = archive.Entries.FirstOrDefault(e => e.FullName.EndsWith("/bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException("ffmpeg.exe not found in archive");
        var tmp = DownloadedPath + ".tmp";
        entry.ExtractToFile(tmp, overwrite: true);
        File.Move(tmp, DownloadedPath, overwrite: true);
    }

    public static void Uninstall()
    {
        try { if (File.Exists(DownloadedPath)) File.Delete(DownloadedPath); } catch (Exception ex) { Log.Warn("Клипы: не удалось удалить ffmpeg: " + ex.Message); }
    }

    /// <summary>Запуск ffmpeg без окна; возвращает код выхода и хвост stderr.</summary>
    public static async Task<(int Code, string Err)> RunAsync(string args, TimeSpan timeout, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(ExePath, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
            StandardErrorEncoding = Encoding.UTF8,
        };
        using var p = Process.Start(psi) ?? throw new IOException("ffmpeg did not start");
        var err = new StringBuilder();
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (err) { if (err.Length < 8000) err.AppendLine(e.Data); } };
        p.OutputDataReceived += (_, _) => { };
        p.BeginErrorReadLine();
        p.BeginOutputReadLine();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException)
        {
            try { p.Kill(true); } catch { }
            return (-1, "timeout");
        }
        lock (err) return (p.ExitCode, err.ToString());
    }
}
