using System.Diagnostics;
using System.Windows.Threading;
using Roshiq.Core.Diagnostics;

namespace Roshiq.App.Services;

/// <summary>
/// Сторож интерфейса: раз в секунду из фонового потока проверяет, отвечает ли поток окна.
/// Если интерфейс не отвечает дольше <see cref="FreezeSec"/> секунд, в журнал сразу пишется «не отвечает»,
/// а после «оттаивания» — сколько длилось зависание. Так жалобу «программа зависла» можно сопоставить со временем
/// и действиями в журнале, даже если программу потом сняли через диспетчер задач. Сам ничего не чинит.
/// Время меряется монотонным таймером; сон и гибернация ПК зависанием не считаются.
/// </summary>
public sealed class UiWatchdog : IDisposable
{
    public const double FreezeSec = 4;

    private readonly Dispatcher _dispatcher;
    private readonly System.Threading.Timer _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly object _sync = new();
    private long _lastPongMs;
    private long _lastTickMs;
    private int _pingPending;
    private long? _frozenSinceMs;

    public UiWatchdog(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _timer = new System.Threading.Timer(_ => Tick(), null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(1));
    }

    private void Tick()
    {
        if (!Monitor.TryEnter(_sync)) return;   // прошлый такт ещё идёт — не накладываемся
        try
        {
            if (_dispatcher.HasShutdownStarted) return;
            long now = _clock.ElapsedMilliseconds;
            // первый такт или такт самого сторожа опоздал (сон ПК, сильная нагрузка системы) — это не зависание интерфейса
            if (_lastTickMs == 0 || now - _lastTickMs > 3000)
            {
                Interlocked.Exchange(ref _lastPongMs, now);
                _frozenSinceMs = null;
            }
            _lastTickMs = now;

            long silentMs = now - Interlocked.Read(ref _lastPongMs);
            if (silentMs >= FreezeSec * 1000 && _frozenSinceMs == null)
            {
                _frozenSinceMs = Interlocked.Read(ref _lastPongMs);
                Log.Warn($"Интерфейс не отвечает уже {silentMs / 1000.0:0.#} с");
            }
            else if (silentMs < FreezeSec * 1000 && _frozenSinceMs is long since)
            {
                Log.Warn($"Интерфейс снова отвечает — зависание длилось {(Interlocked.Read(ref _lastPongMs) - since) / 1000.0:0.#} с");
                _frozenSinceMs = null;
            }

            if (Interlocked.Exchange(ref _pingPending, 1) == 0)
                _dispatcher.BeginInvoke(DispatcherPriority.Normal, () =>
                {
                    Interlocked.Exchange(ref _lastPongMs, _clock.ElapsedMilliseconds);
                    Interlocked.Exchange(ref _pingPending, 0);
                });
        }
        catch { /* сторож не должен сам ронять программу */ }
        finally { Monitor.Exit(_sync); }
    }

    public void Dispose() => _timer.Dispose();
}
