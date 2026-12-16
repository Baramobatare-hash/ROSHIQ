using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Settings;

namespace Roshiq.App.Services;

public sealed record ClipSaveResult(bool Ok, string? Path, int Seconds, string? ErrorKey);

public enum ClipState { Off, NeedFfmpeg, Installing, WaitingForGame, Checking, Recording, Error }

/// <summary>
/// 0.45: клипы по горячей клавише. Пока Dota 2 запущена и клипы включены, ffmpeg пишет экран и звук
/// двухсекундными кусками во временную папку и хранит только последние ~2 минуты (старые куски удаляются).
/// По клавише последние N секунд склеиваются в один .mp4 в папке клипов. Сами по себе клипы не сохраняются.
/// Запись идёт видеокартой (NVENC / AMF / Quick Sync), процессор почти не нагружается.
/// </summary>
public sealed class ClipService : IDisposable
{
    private const int SegmentSec = 2;
    private static readonly string[] EncoderOrder = { "h264_nvenc", "h264_amf", "h264_qsv", "h264_mf" };

    private readonly SettingsService _settings;
    private readonly Func<string?> _heroName;
    private readonly System.Threading.Timer _timer;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _saveLock = new();
    private Process? _ffmpeg;
    private LoopbackAudioPump? _audio;
    private string? _sessionDir;
    private string _runSignature = "";
    private int _failures;
    /// <summary>Запись со звуком падает — до выключения клипов или выхода из игры пишем без звука.</summary>
    private bool _audioBroken;
    private bool _lastRunHadAudio;
    private DateTime _retryAfter = DateTime.MinValue;
    private readonly StringBuilder _stderr = new();
    private CancellationTokenSource? _installCts;
    /// <summary>Защита от записи чужих окон: когда Dota была на экране (отметка раз в полсекунды, последние 3 минуты).</summary>
    private readonly System.Threading.Timer _focusTimer;
    private readonly Queue<(DateTime At, bool InGame)> _focus = new();
    private const int MinClipSec = 5;
    private bool _disposed;

    private readonly Action<Action> _ui;

    /// <param name="ui">Выполнить в потоке интерфейса: настройки меняем только там (на их изменение реагирует окно).</param>
    public ClipService(SettingsService settings, Func<string?> heroName, Action<Action> ui)
    {
        _settings = settings;
        _ui = ui;
        _heroName = heroName;
        CleanupBuffers(all: true);
        _timer = new System.Threading.Timer(_ => _ = TickAsync(), null, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3));
        _focusTimer = new System.Threading.Timer(_ => SampleFocus(), null, TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(500));
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

    /// <summary>На экране сама игра: окно Dota 2 активно, видно, не свёрнуто и закрывает весь основной монитор
    /// (записывается именно он). Пока Dota запускается, её окно уже активно, но на экране ещё рабочий стол — это не считается.</summary>
    private bool GameInFront()
    {
        try
        {
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return false;
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0) return false;
            using (var p = Process.GetProcessById((int)pid))
            {
                var name = _settings.Current.Overlay.TargetProcess;
                if (!string.Equals(p.ProcessName, string.IsNullOrWhiteSpace(name) ? "dota2" : name, StringComparison.OrdinalIgnoreCase)) return false;
            }
            var mon = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(mon, ref mi) || (mi.dwFlags & 1 /* MONITORINFOF_PRIMARY */) == 0) return false;
            if (!GetWindowRect(hwnd, out var w)) return false;
            var m = mi.rcMonitor;
            long ix = Math.Max(0, Math.Min(w.Right, m.Right) - Math.Max(w.Left, m.Left));
            long iy = Math.Max(0, Math.Min(w.Bottom, m.Bottom) - Math.Max(w.Top, m.Top));
            long area = (long)(m.Right - m.Left) * (m.Bottom - m.Top);
            return area > 0 && ix * iy >= area * 0.9;
        }
        catch { return false; }
    }

    private void SampleFocus()
    {
        if (_ffmpeg == null) { lock (_focus) _focus.Clear(); return; }
        bool inGame = GameInFront();
        var now = DateTime.UtcNow;
        lock (_focus)
        {
            _focus.Enqueue((now, inGame));
            while (_focus.Count > 0 && now - _focus.Peek().At > TimeSpan.FromMinutes(3)) _focus.Dequeue();
        }
    }

    /// <summary>Сколько последних секунд до момента pressed Dota непрерывно была на экране (не больше wanted).
    /// 0 — в момент нажатия игра не на экране.</summary>
    private double SecondsInGame(DateTime pressed, int wanted)
    {
        if (!GameInFront()) return 0;
        lock (_focus)
        {
            var from = pressed - TimeSpan.FromSeconds(wanted);
            DateTime? lastOut = null;
            foreach (var (at, inGame) in _focus)
                if (!inGame && at >= from && at <= pressed && (lastOut == null || at > lastOut)) lastOut = at;
            if (lastOut == null) return wanted;
            // отметки раз в полсекунды — отступаем ещё на секунду, чтобы в клип точно не попал кадр чужого окна
            return Math.Max(0, (pressed - lastOut.Value).TotalSeconds - 1.0);
        }
    }

    public ClipState State { get; private set; } = ClipState.Off;
    /// <summary>Ключ строки с подробностями ошибки (clip_err_*), если State == Error.</summary>
    public string? ErrorKey { get; private set; }
    /// <summary>Каким кодировщиком идёт запись сейчас.</summary>
    public string? ActiveEncoder { get; private set; }
    public bool AudioActive { get; private set; }
    /// <summary>Прогресс загрузки ffmpeg: 0..1, -1 — неизвестно.</summary>
    public double InstallProgress { get; private set; }

    public event EventHandler? StateChanged;
    public event EventHandler<ClipSaveResult>? Saved;

    public static string BufferRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roshiq", "clipbuffer");

    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "ROSHIQ");

    public string Folder => _settings.Current.Clips.Folder ?? DefaultFolder;

    private void SetState(ClipState s, string? error = null)
    {
        if (State == s && ErrorKey == error) return;
        State = s;
        ErrorKey = error;
        try { StateChanged?.Invoke(this, EventArgs.Empty); } catch { }
    }

    // ---------------------------------------------------------------- загрузка ffmpeg

    public async Task InstallFfmpegAsync()
    {
        if (State == ClipState.Installing) return;
        _installCts = new CancellationTokenSource();
        SetState(ClipState.Installing);
        try
        {
            var progress = new Progress<double>(p => { InstallProgress = p; try { StateChanged?.Invoke(this, EventArgs.Empty); } catch { } });
            await Task.Run(() => FfmpegTool.InstallAsync(progress, _installCts.Token));
            _failures = 0;
            SetState(ClipState.WaitingForGame);
            _ = TickAsync();
        }
        catch (OperationCanceledException)
        {
            SetState(ClipState.NeedFfmpeg);
        }
        catch (Exception ex)
        {
            Log.Warn("Клипы: ffmpeg не установлен: " + ex.Message);
            SetState(ClipState.Error, "clip_err_download");
        }
    }

    public void CancelInstall() => _installCts?.Cancel();

    // ---------------------------------------------------------------- жизненный цикл записи

    /// <summary>Каждые 3 секунды: нужно ли писать сейчас (клипы включены, ffmpeg есть, игра запущена).</summary>
    private async Task TickAsync()
    {
        if (_disposed || !await _gate.WaitAsync(0)) return;
        try
        {
            var c = _settings.Current.Clips;
            if (State == ClipState.Installing) return;
            if (!c.Enabled) { StopRecording(); _audioBroken = false; SetState(ClipState.Off); return; }
            if (!FfmpegTool.Installed) { StopRecording(); if (State != ClipState.Error) SetState(ClipState.NeedFfmpeg); return; }
            if (!GameRunning()) { StopRecording(); _failures = 0; _audioBroken = false; SetState(ClipState.WaitingForGame); return; }

            var sig = $"{c.Fps}|{c.Quality}|{c.Audio}|{c.Encoder}";
            if (_ffmpeg is { HasExited: false })
            {
                if (sig != _runSignature) { Log.Info("Клипы: настройки изменились — перезапуск записи"); StopRecording(); }
                else { CleanupSegments(); return; }
            }
            else if (_ffmpeg != null)
            {
                OnFfmpegDied();
            }
            if (DateTime.UtcNow < _retryAfter) return;

            if (c.Encoder == null || !EncoderOrder.Contains(c.Encoder))
            {
                SetState(ClipState.Checking);
                var enc = await DetectEncoderAsync();
                if (enc == null) { SetState(ClipState.Error, "clip_err_encoder"); _retryAfter = DateTime.UtcNow.AddMinutes(5); return; }
                UpdateSettings(s => s.Clips.Encoder = enc);
                c = _settings.Current.Clips;
                sig = $"{c.Fps}|{c.Quality}|{c.Audio}|{c.Encoder}";
            }
            await StartRecordingAsync(c, sig);
        }
        catch (Exception ex)
        {
            Log.Error("Клипы: ошибка управления записью", ex);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void UpdateSettings(Action<AppSettings> change)
    {
        try { _ui(() => _settings.Update(change)); }
        catch (Exception ex) { Log.Warn("Клипы: не удалось сохранить настройки: " + ex.Message); }
    }

    private bool GameRunning()
    {
        try
        {
            var name = _settings.Current.Overlay.TargetProcess;
            var ps = Process.GetProcessesByName(string.IsNullOrWhiteSpace(name) ? "dota2" : name);
            bool any = ps.Length > 0;
            foreach (var p in ps) p.Dispose();
            return any;
        }
        catch { return false; }
    }

    private void OnFfmpegDied()
    {
        if (State == ClipState.Recording) SetState(ClipState.Checking);
        string tail;
        lock (_stderr) tail = _stderr.ToString();
        Log.Warn($"Клипы: ffmpeg остановился (код {SafeExit(_ffmpeg)}). {Tail(tail, 600)}");
        StopRecording();
        _failures++;
        if (_lastRunHadAudio && !_audioBroken && _failures >= 2)
        {
            // сначала жертвуем звуком: картинка важнее
            _audioBroken = true;
            _failures = 0;
            _retryAfter = DateTime.UtcNow.AddSeconds(3);
            Log.Warn("Клипы: со звуком запись не идёт — пишу без звука");
            return;
        }
        if (_failures >= 2 && _settings.Current.Clips.Encoder is string bad)
        {
            // кодировщик перестал работать (новый драйвер, другая видеокарта) — проверим заново
            Log.Info("Клипы: кодировщик " + bad + " сбоит — выберу заново");
            UpdateSettings(s => s.Clips.Encoder = null);
        }
        _retryAfter = DateTime.UtcNow.AddSeconds(Math.Min(300, 10 * _failures * _failures));
        if (_failures >= 4) SetState(ClipState.Error, "clip_err_ffmpeg");
    }

    private static int SafeExit(Process? p) { try { return p?.ExitCode ?? 0; } catch { return 0; } }

    private static string Tail(string s, int n) => s.Length <= n ? s.Trim() : s[^n..].Trim();

    /// <summary>Какой кодировщик работает на этом компьютере: секунда пробной записи экрана каждым по очереди.</summary>
    private static async Task<string?> DetectEncoderAsync()
    {
        foreach (var enc in EncoderOrder)
        {
            var args = $"-hide_banner -loglevel error -nostdin -filter_complex \"{VideoFilter(enc, 30)}[v]\" -map \"[v]\" -t 1 {EncoderArgs(enc, 30, 6)} -f null -";
            var (code, err) = await FfmpegTool.RunAsync(args, TimeSpan.FromSeconds(25));
            Log.Info($"Клипы: проверка {enc}: {(code == 0 ? "работает" : "нет (" + Tail(err, 200) + ")")}");
            if (code == 0) return enc;
        }
        return null;
    }

    /// <summary>Захват экрана (Desktop Duplication). Кадры остаются в видеопамяти, кроме запасного варианта MediaFoundation.</summary>
    private static string VideoFilter(string enc, int fps) => enc switch
    {
        "h264_qsv" => $"ddagrab=framerate={fps},hwmap=derive_device=qsv,format=qsv",
        "h264_mf" => $"ddagrab=framerate={fps},hwdownload,format=bgra,scale=-2:'min(1080,ih)',format=nv12",
        _ => $"ddagrab=framerate={fps}",
    };

    private static string EncoderArgs(string enc, int fps, double mbps)
    {
        var b = mbps.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        var max = (mbps * 1.5).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        var gop = fps * SegmentSec;
        return enc switch
        {
            "h264_nvenc" => $"-c:v h264_nvenc -preset p4 -rc vbr -b:v {b}M -maxrate {max}M -bufsize {b}M -g {gop} -bf 0",
            "h264_amf" => $"-c:v h264_amf -usage transcoding -quality speed -rc vbr_peak -b:v {b}M -maxrate {max}M -g {gop} -bf 0",
            "h264_qsv" => $"-c:v h264_qsv -preset veryfast -b:v {b}M -maxrate {max}M -g {gop} -bf 0",
            _ => $"-c:v h264_mf -b:v {b}M -g {gop}",
        };
    }

    /// <summary>Битрейт под разрешение экрана: 1080p60 обычное качество ≈ 12 Мбит/с.</summary>
    private static double Bitrate(ClipSettings c, string enc)
    {
        double basis = c.Quality switch { 0 => 6, 2 => 20, _ => 12 };
        double pixels = enc == "h264_mf" ? 1920.0 * 1080 : Math.Max(1280.0 * 720, ScreenPixels());
        double scale = Math.Clamp(pixels / (1920.0 * 1080), 0.5, 2.5) * (c.Fps == 30 ? 0.65 : 1.0);
        return Math.Round(basis * scale, 1);
    }

    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    private static double ScreenPixels()
    {
        try { return (double)GetSystemMetrics(0) * GetSystemMetrics(1); } catch { return 1920.0 * 1080; }
    }

    private async Task StartRecordingAsync(ClipSettings c, string sig)
    {
        var enc = c.Encoder!;
        int fps = enc == "h264_mf" ? 30 : c.Fps;
        _sessionDir = Path.Combine(BufferRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(_sessionDir);

        _audio = c.Audio && !_audioBroken ? LoopbackAudioPump.TryCreate() : null;
        _lastRunHadAudio = _audio != null;
        var sb = new StringBuilder("-hide_banner -loglevel warning ");
        sb.Append($"-filter_complex \"{VideoFilter(enc, fps)}[v]\" ");
        if (_audio != null)
            sb.Append($"-f {_audio.SampleFormat} -ar {_audio.SampleRate} -ac {_audio.Channels} -i \"{_audio.PipePath}\" ");
        sb.Append("-map \"[v]\" ");
        if (_audio != null) sb.Append("-map 0:a -c:a aac -b:a 160k -ac 2 -ar 48000 ");
        sb.Append(EncoderArgs(enc, fps, Bitrate(c, enc))).Append(' ');
        sb.Append($"-f segment -segment_time {SegmentSec} -segment_format mpegts -reset_timestamps 0 \"{Path.Combine(_sessionDir, "s%06d.ts")}\"");

        var psi = new ProcessStartInfo(FfmpegTool.ExePath, sb.ToString())
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            StandardErrorEncoding = Encoding.UTF8,
        };
        lock (_stderr) _stderr.Clear();
        Log.Info($"Клипы: запись началась ({enc}, {fps} к/с, звук: {(_audio != null ? "да" : "нет")})");
        var p = Process.Start(psi);
        if (p == null) { _audio?.Dispose(); _audio = null; OnFfmpegDied(); return; }
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (_stderr) { _stderr.AppendLine(e.Data); if (_stderr.Length > 16000) _stderr.Remove(0, 8000); } };
        p.OutputDataReceived += (_, _) => { };
        p.BeginErrorReadLine();
        p.BeginOutputReadLine();
        try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
        _ffmpeg = p;
        _runSignature = sig;
        ActiveEncoder = enc;
        AudioActive = false;
        if (_audio != null)
        {
            try
            {
                await _audio.StartAsync(TimeSpan.FromSeconds(15));
                AudioActive = true;
            }
            catch (Exception ex)
            {
                Log.Warn("Клипы: ffmpeg не открыл канал звука: " + ex.Message);
            }
        }
        // «Идёт запись» показываем, только когда ffmpeg жив и уже пишет кусочки — иначе игрок увидит запись, которой нет
        for (int i = 0; i < 40; i++)
        {
            if (p.HasExited) return;   // следующий тик разберётся: OnFfmpegDied
            if (Directory.Exists(_sessionDir) && Directory.EnumerateFiles(_sessionDir, "s*.ts").Any()) break;
            await Task.Delay(250);
        }
        if (p.HasExited) return;
        SetState(ClipState.Recording);
    }

    private void StopRecording()
    {
        var p = _ffmpeg;
        _ffmpeg = null;
        if (p != null)
        {
            try
            {
                if (!p.HasExited)
                {
                    try { p.StandardInput.Write('q'); p.StandardInput.Flush(); } catch { }
                    if (!p.WaitForExit(3000)) p.Kill(true);
                }
            }
            catch { }
            p.Dispose();
            Log.Info("Клипы: запись остановлена");
        }
        _audio?.Dispose();
        _audio = null;
        ActiveEncoder = null;
        AudioActive = false;
        var dir = _sessionDir;
        _sessionDir = null;
        if (dir != null) lock (_saveLock) TryDeleteDir(dir);
    }

    // ---------------------------------------------------------------- кусочки записи

    private static IEnumerable<FileInfo> Segments(string dir) =>
        new DirectoryInfo(dir).EnumerateFiles("s*.ts").OrderBy(f => f.Name, StringComparer.Ordinal);

    /// <summary>Храним только то, что может понадобиться для самого длинного клипа, плюс запас.</summary>
    private void CleanupSegments()
    {
        var dir = _sessionDir;
        if (dir == null) return;
        lock (_saveLock)
        {
            try
            {
                var all = Segments(dir).ToList();
                int keep = ClipSettings.Lengths.Max() / SegmentSec + 3;
                foreach (var f in all.Take(Math.Max(0, all.Count - keep)))
                    try { f.Delete(); } catch { }
            }
            catch { }
        }
    }

    private void CleanupBuffers(bool all)
    {
        try
        {
            if (!Directory.Exists(BufferRoot)) return;
            foreach (var d in Directory.GetDirectories(BufferRoot))
                if (all || d != _sessionDir) TryDeleteDir(d);
        }
        catch { }
    }

    private static void TryDeleteDir(string dir)
    {
        try { Directory.Delete(dir, true); } catch { }
    }

    // ---------------------------------------------------------------- сохранение клипа

    /// <summary>Горячая клавиша: сохранить последние N секунд (в фоне, игра не подвисает).</summary>
    public void RequestSave() => _ = Task.Run(SaveAsync);

    private async Task SaveAsync()
    {
        var c = _settings.Current.Clips;
        if (!c.Enabled) return;
        var dir = _sessionDir;
        if (State != ClipState.Recording || dir == null || _ffmpeg is not { HasExited: false })
        {
            Saved?.Invoke(this, new ClipSaveResult(false, null, 0, State == ClipState.WaitingForGame ? "clip_err_no_game" : "clip_err_not_recording"));
            return;
        }
        // защита от записи чужих окон: сохраняем только то время, когда на экране была сама игра
        var pressed = DateTime.UtcNow;
        // запас в несколько секунд: быстрая обрезка без перекодирования начинает клип с опорного кадра — чуть раньше нужного
        const int margin = 4;
        double inGame = SecondsInGame(pressed, c.LengthSec + margin);
        bool clean = inGame >= c.LengthSec + margin;
        if (inGame < MinClipSec)
        {
            Log.Info($"Клипы: не сохраняю — Dota не на экране ({inGame:0.#} с в игре)");
            Saved?.Invoke(this, new ClipSaveResult(false, null, 0, inGame <= 0 ? "clip_err_not_in_game" : "clip_err_just_switched"));
            return;
        }
        int len = (int)Math.Floor(Math.Min(inGame, c.LengthSec));
        var encoder = ActiveEncoder;
        if (len < c.LengthSec) Log.Info($"Клипы: недавно было открыто другое окно — клип укорочен до {len} с");
        var id = Guid.NewGuid().ToString("N")[..8];
        string tmp = Path.Combine(dir, "clip-" + id + ".tmp.ts");
        string full = Path.Combine(dir, "clip-" + id + ".full.mp4");
        try
        {
            // ждём, пока ffmpeg допишет текущую секунду: нажатие обычно сразу после момента, который хочется сохранить
            await Task.Delay(1200);
            DateTime copiedAt;
            lock (_saveLock)
            {
                var segs = Segments(dir).ToList();
                if (segs.Count == 0) throw new IOException("no segments");
                int take = (int)Math.Ceiling(len / (double)SegmentSec) + 1;
                using var outFs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None);
                var chosen = segs.Skip(Math.Max(0, segs.Count - take)).ToList();
                foreach (var f in chosen)
                {
                    // последний кусок ещё пишется — берём только целые пакеты MPEG-TS (по 188 байт), без обрывка в конце
                    using var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    long bytes = f == chosen[^1] ? fs.Length / 188 * 188 : fs.Length;
                    CopyBytes(fs, outFs, bytes);
                }
                copiedAt = DateTime.UtcNow;
            }

            Directory.CreateDirectory(Folder);
            var file = UniqueName(Folder, ClipName());
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            // 1) склеенные куски → mp4 без перекодирования
            var (code, err) = await FfmpegTool.RunAsync(
                $"-hide_banner -loglevel error -nostdin -i \"{tmp}\" -map 0 -c copy -movflags +faststart -y \"{full}\"",
                TimeSpan.FromMinutes(2));
            if (code != 0 || !File.Exists(full)) throw new IOException(Tail(err, 300));
            // 2) точная длина есть только у mp4 (у MPEG-TS она оценочная) — по ней отрезаем лишнее начало
            double dur = await DurationAsync(full);
            bool trimmed = false, attempted = false;
            // после нажатия ffmpeg успел дописать ~1 с — она остаётся в конце, а отсчёт длины идёт от момента нажатия
            double tail = Math.Max(0, (copiedAt - pressed).TotalSeconds - 0.3);
            tail = Math.Min(tail, 1.5);
            if (dur > len + tail + 0.5)
            {
                var start = (dur - len - tail).ToString("0.###", inv);
                // всё время до клипа была игра — режем быстро, без перекодирования.
                // недавно было другое окно — перекодируем: так начало точное до кадра и чужое окно не попадёт в клип
                attempted = true;
                var codec = clean || encoder == null
                    ? "-c copy -avoid_negative_ts make_zero"
                    : EncoderArgs(encoder, c.Fps, Bitrate(c, encoder)) + " -c:a aac -b:a 160k";
                (code, err) = await FfmpegTool.RunAsync(
                    $"-hide_banner -loglevel error -nostdin -ss {start} -i \"{full}\" -map 0 {codec} -movflags +faststart -y \"{file}\"",
                    TimeSpan.FromMinutes(3));
                trimmed = code == 0 && File.Exists(file) && new FileInfo(file).Length > 1024;
                if (!trimmed) Log.Warn("Клипы: обрезка не удалась, сохраняю целиком: " + Tail(err, 300));
            }
            if (!trimmed)
            {
                if (!clean && attempted)
                {
                    try { File.Delete(file); } catch { }
                    throw new IOException("не удалось точно обрезать клип — не сохраняю, чтобы не попали чужие окна");
                }
                File.Move(full, file, overwrite: true);
            }
            Log.Info("Клипы: сохранён " + file);
            Saved?.Invoke(this, new ClipSaveResult(true, file, len, null));
        }
        catch (Exception ex)
        {
            Log.Warn("Клипы: не удалось сохранить клип: " + ex.Message);
            Saved?.Invoke(this, new ClipSaveResult(false, null, 0, "clip_err_save"));
        }
        finally
        {
            try { File.Delete(tmp); } catch { }
            try { File.Delete(full); } catch { }
        }
    }

    private static void CopyBytes(Stream src, Stream dst, long count)
    {
        var buf = new byte[1 << 16];
        while (count > 0)
        {
            int n = src.Read(buf, 0, (int)Math.Min(buf.Length, count));
            if (n <= 0) break;
            dst.Write(buf, 0, n);
            count -= n;
        }
    }

    /// <summary>Длительность файла из строки «Duration: 00:00:43.40» (ffmpeg без выходного файла печатает её и выходит с ошибкой — это нормально).</summary>
    private static async Task<double> DurationAsync(string file)
    {
        var (_, err) = await FfmpegTool.RunAsync($"-hide_banner -nostdin -i \"{file}\"", TimeSpan.FromSeconds(30));
        var m = System.Text.RegularExpressions.Regex.Match(err, @"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)");
        if (!m.Success) return 0;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return int.Parse(m.Groups[1].Value, inv) * 3600 + int.Parse(m.Groups[2].Value, inv) * 60 + double.Parse(m.Groups[3].Value, inv);
    }

    private string ClipName()
    {
        var hero = _heroName();
        var name = string.IsNullOrWhiteSpace(hero) ? "Dota 2" : hero;
        foreach (var ch in Path.GetInvalidFileNameChars()) name = name.Replace(ch, ' ');
        return $"{name.Trim()} {DateTime.Now:yyyy-MM-dd HH-mm-ss}";
    }

    private static string UniqueName(string folder, string baseName)
    {
        var path = Path.Combine(folder, baseName + ".mp4");
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{baseName} ({i}).mp4");
        return path;
    }

    /// <summary>Сразу применить новые настройки (включили/выключили, поменяли качество).</summary>
    public void Poke() => _ = TickAsync();

    /// <summary>Сбросить выбранный кодировщик: при следующей записи проверим заново.</summary>
    public void Recheck()
    {
        _failures = 0;
        _retryAfter = DateTime.MinValue;
        UpdateSettings(s => s.Clips.Encoder = null);
        if (State == ClipState.Error) SetState(ClipState.Off);
        Poke();
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
        _focusTimer.Dispose();
        _installCts?.Cancel();
        StopRecording();
        CleanupBuffers(all: true);
    }
}
