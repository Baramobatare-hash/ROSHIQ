using System.Diagnostics;
using System.IO.Pipes;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Roshiq.Core.Diagnostics;

namespace Roshiq.App.Services;

/// <summary>
/// 0.45: звук игры для клипов. Забирает то, что играет в колонках или наушниках (WASAPI loopback),
/// и отдаёт ffmpeg через именованный канал ровным потоком по системным часам.
/// Когда звука нет, Windows ничего не присылает — тогда пишем тишину, чтобы звук не уезжал от картинки:
/// и картинка (ddagrab), и этот поток идут по одним часам (QueryPerformanceCounter).
/// </summary>
public sealed class LoopbackAudioPump : IDisposable
{
    private readonly NamedPipeServerStream _pipe;
    private WasapiLoopbackCapture? _capture;
    private readonly WaveFormat _format;
    private readonly Queue<byte[]> _queue = new();
    private int _queued;
    private readonly object _sync = new();
    private readonly CancellationTokenSource _cts = new();
    private Thread? _writer;

    public string PipePath { get; }
    /// <summary>Формат для ffmpeg: -f {SampleFormat} -ar {SampleRate} -ac {Channels}.</summary>
    public string SampleFormat { get; }
    public int SampleRate => _format.SampleRate;
    public int Channels => _format.Channels;

    private LoopbackAudioPump(WasapiLoopbackCapture capture, string sampleFormat)
    {
        _capture = capture;
        _format = capture.WaveFormat;
        SampleFormat = sampleFormat;
        var name = "roshiq-clip-audio-" + Guid.NewGuid().ToString("N")[..12];
        PipePath = @"\\.\pipe\" + name;
        _pipe = new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 1 << 20);
    }

    /// <summary>Подготовить захват. null — звук записать нельзя (нет устройства вывода или формат не подходит).</summary>
    public static LoopbackAudioPump? TryCreate()
    {
        try
        {
            var cap = new WasapiLoopbackCapture();
            var fmt = SampleFormatOf(cap.WaveFormat);
            if (fmt == null)
            {
                Log.Warn("Клипы: формат звука не поддерживается: " + cap.WaveFormat);
                cap.Dispose();
                return null;
            }
            return new LoopbackAudioPump(cap, fmt);
        }
        catch (Exception ex)
        {
            Log.Warn("Клипы: звук недоступен: " + ex.Message);
            return null;
        }
    }

    // KSDATAFORMAT_SUBTYPE_IEEE_FLOAT и KSDATAFORMAT_SUBTYPE_PCM
    private static readonly Guid IeeeFloatSubtype = new("00000003-0000-0010-8000-00aa00389b71");
    private static readonly Guid PcmSubtype = new("00000001-0000-0010-8000-00aa00389b71");

    private static string? SampleFormatOf(WaveFormat f)
    {
        bool isFloat = f.Encoding == WaveFormatEncoding.IeeeFloat
                       || (f is WaveFormatExtensible ext && ext.SubFormat == IeeeFloatSubtype);
        bool isPcm = f.Encoding == WaveFormatEncoding.Pcm
                     || (f is WaveFormatExtensible ext2 && ext2.SubFormat == PcmSubtype);
        if (isFloat && f.BitsPerSample == 32) return "f32le";
        if (isPcm) return f.BitsPerSample switch { 16 => "s16le", 24 => "s24le", 32 => "s32le", _ => null };
        return null;
    }

    /// <summary>Ждёт, когда ffmpeg откроет канал, и начинает отдавать звук. Вызывать после запуска ffmpeg.</summary>
    public async Task StartAsync(TimeSpan connectTimeout)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
        cts.CancelAfter(connectTimeout);
        await _pipe.WaitForConnectionAsync(cts.Token);
        var clock = Stopwatch.StartNew();
        _capture!.DataAvailable += OnData;
        _capture.RecordingStopped += (_, e) => { if (e.Exception != null) Log.Warn("Клипы: захват звука остановился: " + e.Exception.Message); };
        _capture.StartRecording();
        _writer = new Thread(() => WriteLoop(clock)) { IsBackground = true, Name = "ROSHIQ clip audio", Priority = ThreadPriority.AboveNormal };
        _writer.Start();
    }

    private void OnData(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0) return;
        var chunk = new byte[e.BytesRecorded];
        Buffer.BlockCopy(e.Buffer, 0, chunk, 0, e.BytesRecorded);
        lock (_sync)
        {
            _queue.Enqueue(chunk);
            _queued += chunk.Length;
        }
    }

    private void WriteLoop(Stopwatch clock)
    {
        int block = _format.BlockAlign;
        double bps = _format.AverageBytesPerSecond;
        long written = 0;
        var silence = new byte[block * 4800];
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                Thread.Sleep(10);
                long target = (long)(clock.Elapsed.TotalSeconds * bps) / block * block;
                // забираем всё накопленное; если Windows прислала заметно больше, чем прошло времени, лишнее отбрасываем
                List<byte[]> chunks;
                lock (_sync)
                {
                    chunks = _queue.ToList();
                    _queue.Clear();
                    _queued = 0;
                }
                long limit = target + (long)(0.3 * bps) / block * block;
                foreach (var c in chunks)
                {
                    int len = c.Length;
                    if (written + len > limit) len = (int)Math.Max(0, (limit - written) / block * block);
                    if (len <= 0) break;
                    _pipe.Write(c, 0, len);
                    written += len;
                }
                // тишина: звука не было дольше 60 мс — дописываем нули до текущего момента
                long behind = target - written;
                if (behind > (long)(0.06 * bps))
                {
                    behind = behind / block * block;
                    while (behind > 0)
                    {
                        int n = (int)Math.Min(behind, silence.Length);
                        _pipe.Write(silence, 0, n);
                        written += n;
                        behind -= n;
                    }
                }
                _pipe.Flush();
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // ffmpeg закрыл канал — запись остановлена
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _capture?.StopRecording(); } catch { }
        try { _writer?.Join(500); } catch { }
        try { _capture?.Dispose(); } catch { }
        _capture = null;
        try { _pipe.Dispose(); } catch { }
    }
}
