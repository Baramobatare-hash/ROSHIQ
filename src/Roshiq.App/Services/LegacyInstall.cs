using Microsoft.Win32;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Updates;

namespace Roshiq.App.Services;

/// <summary>
/// Уборка после переезда со старого установщика (Inno Setup, до 0.34) на Velopack.
/// Обычно это делает сам переходный установщик Roshiq-Setup-*.exe; здесь — запасной путь, если тогда что-то
/// не удалилось (файл был занят и т.п.). Срабатывает только в копии, установленной через Velopack:
/// удаляет старую папку программы (если в ней есть деинсталлятор Inno Setup и это не текущая папка),
/// запись «Установка и удаление программ» и старую папку ярлыков в меню «Пуск».
/// Настройки и история (%AppData%\Roshiq) не затрагиваются.
/// </summary>
public static class LegacyInstall
{
    /// <summary>AppId из installer\Roshiq.iss (Inno Setup дописывает «_is1»).</summary>
    public const string InnoUninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{7B1C2E64-5F0A-4C61-9D3E-0D0A7A5E2B11}_is1";

    /// <summary>Уборка в фоне, чуть позже запуска: старая копия могла ещё не успеть закрыться.</summary>
    public static void CleanupLater()
    {
        if (!VelopackUpdater.IsInstalled) return;
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(15));
            Cleanup();
        });
    }

    public static void Cleanup()
    {
        try
        {
            string? dir;
            using (var key = Registry.CurrentUser.OpenSubKey(InnoUninstallKey))
            {
                if (key == null) return;
                dir = key.GetValue("InstallLocation") as string ?? key.GetValue("Inno Setup: App Path") as string;
            }

            if (IsSafeLegacyDir(dir, AppContext.BaseDirectory))
            {
                try
                {
                    Directory.Delete(dir!, recursive: true);
                    Log.Info("Переезд на новый установщик: удалена старая папка программы " + dir);
                }
                catch (Exception ex)
                {
                    // занята (например, открыта в Проводнике) — попробуем при следующем запуске, запись пока оставляем
                    Log.Warn("Переезд на новый установщик: старая папка пока не удаляется: " + ex.Message);
                    return;
                }
            }

            var group = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "ROSHIQ");
            try { if (Directory.Exists(group)) Directory.Delete(group, recursive: true); } catch { }

            Registry.CurrentUser.DeleteSubKeyTree(InnoUninstallKey, throwOnMissingSubKey: false);
            Log.Info("Переезд на новый установщик: старая запись в «Установке и удалении программ» убрана");
        }
        catch (Exception ex)
        {
            Log.Warn("Переезд на новый установщик: уборка не удалась: " + ex.Message);
        }
    }

    /// <summary>
    /// Можно ли удалять папку: она существует, в ней лежит деинсталлятор Inno Setup, и это не папка, из которой
    /// запущена текущая программа (и не её родитель).
    /// </summary>
    public static bool IsSafeLegacyDir(string? dir, string currentBaseDir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return false;
        try
        {
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
            var current = Path.TrimEndingDirectorySeparator(Path.GetFullPath(currentBaseDir));
            if (current.Equals(full, StringComparison.OrdinalIgnoreCase)) return false;
            if (current.StartsWith(full + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return false;
            return Directory.Exists(full) && InstallerLaunch.IsInstalledCopy(full);
        }
        catch { return false; }
    }
}
