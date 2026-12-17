using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Roshiq.App;

/// <summary>Новогодний сезон: когда показывать гирлянду и снег, если человек не выбрал сам.</summary>
public static class FestiveSeason
{
    /// <summary>С 1 декабря по 14 января включительно.</summary>
    public static bool InSeason(DateTime now) => now.Month == 12 || (now.Month == 1 && now.Day <= 14);

    /// <summary>0.46: только по выбору человека (галочка в настройках); само по сезону больше не включается —
    /// по умолчанию на фоне искры «как на сайте».</summary>
    public static bool IsOn(bool? setting, DateTime now) => setting == true;
}

/// <summary>
/// 0.44.1: новогодняя гирлянда по верхнему краю главного окна — провод провисает между крючками, на нём разноцветные
/// лампочки, которые мягко мерцают. Мышь не перехватывает. Мерцание стоит вместе с фоном (окно неактивно, идёт матч,
/// «Меньше анимации») — тогда лампочки просто горят. ~20 кадров в секунду: глазу хватает, видеокарте не заметно.
/// </summary>
public sealed class FestiveGarland : FrameworkElement
{
    /// <summary>Сейчас нельзя анимировать (то же условие, что у фона).</summary>
    public Func<bool>? Paused { get; set; }

    private static readonly Color[] Bulbs =
    {
        Color.FromRgb(0xFF, 0x54, 0x54), Color.FromRgb(0xFF, 0xCD, 0x60), Color.FromRgb(0x6E, 0xE0, 0x8C),
        Color.FromRgb(0x78, 0xAA, 0xFF), Color.FromRgb(0xFF, 0x8A, 0x3D)
    };
    private const double Span = 150, Sag = 9, Top = 2, Step = 30;
    private readonly DispatcherTimer _watch;
    private bool _running;
    private TimeSpan _last = TimeSpan.Zero;
    private double _t;
    private readonly Pen _wire;

    public FestiveGarland()
    {
        IsHitTestVisible = false;
        _wire = new Pen(new SolidColorBrush(Color.FromRgb(0x2A, 0x34, 0x2E)), 2);
        _wire.Freeze();
        _watch = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _watch.Tick += (_, _) => Restart();
        Loaded += (_, _) => { _watch.Start(); Restart(); };
        Unloaded += (_, _) => { _watch.Stop(); Stop(); };
        IsVisibleChanged += (_, _) => Restart();
    }

    private bool Animated => IsVisible && Motion.Enabled && Paused?.Invoke() != true;

    private void Restart()
    {
        if (!IsLoaded) return;
        if (Animated) { if (!_running) { _running = true; _last = TimeSpan.Zero; CompositionTarget.Rendering += OnFrame; } }
        else Stop();
        InvalidateVisual();
    }

    private void Stop()
    {
        if (!_running) return;
        _running = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (_last == TimeSpan.Zero) { _last = now; return; }
        double dt = (now - _last).TotalSeconds;
        if (dt < 0.05) return;
        _last = now;
        if (!Animated) { Stop(); InvalidateVisual(); return; }
        _t += Math.Min(dt, 0.2);
        InvalidateVisual();
    }

    /// <summary>Провод: дуги между крючками (парабола провисания).</summary>
    private static double WireY(double x) => Top + Sag * (1 - Math.Pow(2 * ((x % Span) / Span) - 1, 2));

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        if (w < 20) return;
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(0, WireY(0)), false, false);
            for (double x = 4; x <= w; x += 4) ctx.LineTo(new Point(x, WireY(x)), true, true);
        }
        geo.Freeze();
        dc.DrawGeometry(null, _wire, geo);

        int i = 0;
        for (double x = Step / 2; x < w; x += Step, i++)
        {
            var c = Bulbs[i % Bulbs.Length];
            double y = WireY(x);
            // мерцание: у каждой лампочки своя фаза; без анимации — ровный свет
            double k = _running ? 0.7 + 0.3 * Math.Sin(_t * 2.2 + i * 1.7) : 0.9;
            var glow = new RadialGradientBrush(Color.FromArgb((byte)(0x80 * k), c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B));
            dc.DrawEllipse(glow, null, new Point(x, y + 10), 15, 15);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x4A, 0x50, 0x4A)), null, new Rect(x - 2.5, y, 5, 4));
            var bulb = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.35, 0.3),
                GradientStops =
                {
                    new GradientStop(Color.FromRgb((byte)Math.Min(255, c.R + 80), (byte)Math.Min(255, c.G + 80), (byte)Math.Min(255, c.B + 80)), 0),
                    new GradientStop(Color.FromArgb((byte)(255 * (0.75 + 0.25 * k)), c.R, c.G, c.B), 0.6),
                    new GradientStop(Color.FromRgb((byte)(c.R * 0.7), (byte)(c.G * 0.7), (byte)(c.B * 0.7)), 1)
                }
            };
            dc.DrawEllipse(bulb, null, new Point(x, y + 10), 4.5, 6);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0xC8, 255, 255, 255)), null, new Point(x - 1.6, y + 8), 1.2, 1.8);
        }
    }
}
