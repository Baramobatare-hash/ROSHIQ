using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Roshiq.App;

/// <summary>
/// 0.33.3: спокойный анимированный фон главного окна в цвете темы — тонкая неподвижная сетка и плывущие вверх
/// частицы. Лежит под всеми карточками и мышь не перехватывает. Чтобы не отнимать кадры у Dota, анимация стоит,
/// когда окно свёрнуто или неактивно, идёт матч или в настройках включено «Меньше анимации»; сетка тогда остаётся
/// неподвижной. До 60 кадров в секунду; положение частиц считается от времени, поэтому движение плавное при любой
/// частоте монитора. Сетка — одна плитка (DrawingBrush), а не сотня линий на кадр.
/// </summary>
public sealed class AmbientBackdrop : FrameworkElement
{
    /// <summary>Режим: site (как на сайте: искры с ореолом у краёв), both (сетка и частицы), particles, grid, off.</summary>
    public string Mode { get => _mode; set { _mode = value; Restart(); } }
    /// <summary>Сейчас нельзя анимировать (матч, неактивное окно и т. п.) — проверяется раз в секунду и перед кадром.</summary>
    public Func<bool>? Paused { get; set; }
    /// <summary>0.44.1: новогодний режим — вместо искр сверху падает снег (тот же переключатель «Анимация фона»).</summary>
    public bool Festive { get => _festive; set { _festive = value; InvalidateVisual(); } }
    private bool _festive;
    private const int SnowCount = 70;
    private readonly Flake[] _snow = new Flake[SnowCount];
    private double _clock;
    private struct Flake { public double X, Phase, Speed, Size, Sway, Alpha; }

    private const double Cell = 28, FrameSec = 1 / 62.0;
    private const int ParticleCount = 26;
    private string _mode = "site";
    private readonly Random _rnd = new(7);
    private readonly Particle[] _particles = new Particle[ParticleCount];
    private readonly DispatcherTimer _watch;
    private bool _running;
    private TimeSpan _last = TimeSpan.Zero;
    private Color _accent = Color.FromRgb(0xA7, 0x8B, 0xFA);
    private Color _soft = Color.FromRgb(0xE6, 0xE6, 0xEA);
    private Brush? _gridBrush;

    private struct Particle { public double X, Speed, Size, Life, Age; public bool Alt; }

    // 0.46: искры «как на сайте» (docs/site/embers.js): у краёв окна гуще, летят вверх по той же траектории, мерцают
    private const int EmberCount = 64;
    private readonly Ember[] _embers = new Ember[EmberCount];
    private struct Ember { public double X, Y, Size, Power, Period, Phase, Drift; public int Tint; }
    private Brush[] _emberCore = Array.Empty<Brush>(), _emberHalo = Array.Empty<Brush>();
    private Brush? _breathA, _breathB;   // два больших пятна света, которые медленно плывут и меняют яркость (glowDrift)
    // ключевые кадры floatUp из ambient.css: доля пути → сдвиг по Y, доля дрейфа, прозрачность, поворот
    private static readonly (double t, double y, double dx, double op, double rot)[] Keys =
    {
        (0.00, 80, 0.00, 0.00, 16), (0.20, 35, 0.25, 1.00, 35), (0.52, -30, 0.80, 0.55, -6), (0.74, -80, 0.62, 1.00, 16), (1.00, -145, 1.00, 0.00, 42),
    };

    public AmbientBackdrop()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = false;   // иначе частицы прыгают по целым пикселям
        for (int i = 0; i < ParticleCount; i++) Spawn(ref _particles[i], true);
        for (int i = 0; i < EmberCount; i++)
        {
            double x = i % 3 == 0 ? _rnd.NextDouble() : i % 2 == 1 ? _rnd.NextDouble() * 0.17 : 1 - _rnd.NextDouble() * 0.17;
            _embers[i] = new Ember
            {
                X = x, Y = _rnd.NextDouble() * 1.12, Size = 1.4 + _rnd.NextDouble() * 2.2,
                Power = (0.4 + _rnd.NextDouble() * 0.55) * (x > 0.17 && x < 0.83 ? 0.55 : 1),
                Period = 6 + _rnd.NextDouble() * 8, Phase = _rnd.NextDouble() * 16, Drift = _rnd.NextDouble() * 82 - 32,
                Tint = i % 5 == 0 ? 1 : i % 7 == 0 ? 2 : 0,
            };
        }
        for (int i = 0; i < SnowCount; i++)
            _snow[i] = new Flake
            {
                X = _rnd.NextDouble(), Phase = _rnd.NextDouble(), Speed = 18 + _rnd.NextDouble() * 30, Size = 1.2 + _rnd.NextDouble() * 2.2,
                Sway = _rnd.NextDouble() * Math.PI * 2, Alpha = 0.35 + _rnd.NextDouble() * 0.45
            };
        _watch = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _watch.Tick += (_, _) => Restart();
        Loaded += (_, _) => { UpdateColors(); _watch.Start(); Restart(); };
        Unloaded += (_, _) => { _watch.Stop(); Stop(); };
        ThemeManager.Applied += (_, _) => Dispatcher.InvokeAsync(() => { UpdateColors(); InvalidateVisual(); });
    }

    private bool Grid => _mode is "both" or "grid";
    private bool Dots => _mode is "both" or "particles" or "site";
    private bool Site => _mode == "site";
    /// <summary>Двигаются только частицы: сетка неподвижна и перерисовывать её каждый кадр незачем.</summary>
    private bool Animated => Dots && Motion.Enabled && Paused?.Invoke() != true;

    private void UpdateColors()
    {
        _accent = (Application.Current.Resources["Accent"] as SolidColorBrush)?.Color ?? _accent;
        _soft = (Application.Current.Resources["Text"] as SolidColorBrush)?.Color ?? _soft;   // часть частиц — светлые, цвета темы
        // кисти искр: цвет темы, каждая 5-я — тёплая, каждая 7-я — голубая (как на сайте); один раз на тему, не на кадр
        var tints = new[] { _accent, Color.FromRgb(0xFF, 0xE8, 0xAB), Color.FromRgb(0x88, 0xC8, 0xDF) };
        _breathA = Soft(Color.FromArgb(0x1F, _accent.R, _accent.G, _accent.B));
        _breathB = Soft(Color.FromArgb(0x26, 0x50, 0x87, 0xAF));
        _emberCore = tints.Select(c => { var b = new SolidColorBrush(c); b.Freeze(); return (Brush)b; }).ToArray();
        _emberHalo = tints.Select(c =>
        {
            var b = new RadialGradientBrush(Color.FromArgb(0x70, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B)); b.Freeze(); return (Brush)b;
        }).ToArray();
        var line = (Application.Current.Resources["Line"] as SolidColorBrush)?.Color ?? Color.FromRgb(0x22, 0x22, 0x28);
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x55, line.R, line.G, line.B)), 1);
        // одна клетка сетки: линии по левому и верхнему краю, дальше плитка повторяется
        var tile = new GeometryDrawing(null, pen, new GeometryGroup
        {
            Children = { new LineGeometry(new Point(0.5, 0), new Point(0.5, Cell)), new LineGeometry(new Point(0, 0.5), new Point(Cell, 0.5)) }
        });
        var brush = new DrawingBrush(tile)
        {
            TileMode = TileMode.Tile, Stretch = Stretch.None, ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, Cell, Cell), Viewbox = new Rect(0, 0, Cell, Cell), ViewboxUnits = BrushMappingMode.Absolute
        };
        brush.Freeze();
        _gridBrush = brush;
    }

    /// <summary>Включить или остановить анимацию по текущему состоянию.</summary>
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
        if (dt < FrameSec) return;                // не чаще ~60 кадров в секунду (на мониторах 144–180 Гц)
        _last = now;
        if (!Animated) { Stop(); InvalidateVisual(); return; }
        dt = Math.Min(dt, 0.1);
        _clock += dt;
        if (Dots)
            for (int i = 0; i < ParticleCount; i++)
            {
                ref var p = ref _particles[i];
                p.Age += dt;
                if (p.Age >= p.Life) Spawn(ref p, false);
            }
        InvalidateVisual();
    }

    private static Brush Soft(Color c)
    {
        var b = new RadialGradientBrush(new GradientStopCollection { new(c, 0), new(Color.FromArgb((byte)(c.A / 2), c.R, c.G, c.B), 0.45), new(Color.FromArgb(0, c.R, c.G, c.B), 0.69) });
        b.Freeze(); return b;
    }

    /// <summary>Фаза «дыхания»: 0…1…0 за 26 с (13 с туда, 13 обратно), плавно.</summary>
    private double Phase(double offset)
    {
        double u = ((_clock + offset) / 13.0) % 2.0; if (u > 1) u = 2 - u;
        return 0.5 - 0.5 * Math.Cos(u * Math.PI);
    }

    private static void Breath(DrawingContext dc, Brush b, double cx, double top, double rx, double ry, double k)
    {
        double cy = top + ry + 2 * ry * (0.14 - 0.38 * k);
        dc.PushOpacity(0.35 + 0.65 * k);
        dc.DrawEllipse(b, null, new Point(cx, cy), rx, ry);
        dc.Pop();
    }

    private void DrawEmber(DrawingContext dc, in Ember e, double w, double h)
    {
        double u = ((_clock + e.Phase) / e.Period) % 1.0;
        int k = 0;
        while (k < Keys.Length - 2 && u > Keys[k + 1].t) k++;
        var (t0, y0, d0, o0, r0) = Keys[k];
        var (t1, y1, d1, o1, r1) = Keys[k + 1];
        double f = (u - t0) / (t1 - t0);
        double op = (o0 + (o1 - o0) * f) * e.Power;
        if (op < 0.02) return;
        double x = e.X * w + (d0 + (d1 - d0) * f) * e.Drift;
        double y = e.Y * h + (y0 + (y1 - y0) * f);
        if (y < -20 || y > h + 20) return;
        double rot = r0 + (r1 - r0) * f;
        dc.PushOpacity(op);
        dc.DrawEllipse(_emberHalo[e.Tint], null, new Point(x, y), e.Size * 4.5, e.Size * 4.5);   // ореол, как box-shadow 0 0 12px
        dc.PushTransform(new RotateTransform(rot, x, y));
        dc.DrawEllipse(_emberCore[e.Tint], null, new Point(x, y), e.Size * 0.5, e.Size * 0.82);  // сама искра: вытянутая, 1 : 1.65
        dc.Pop();
        dc.Pop();
    }

    private void Spawn(ref Particle p, bool anyAge)
    {
        p.X = _rnd.NextDouble();
        p.Life = 10 + _rnd.NextDouble() * 8;
        p.Age = anyAge ? _rnd.NextDouble() * p.Life : 0;
        p.Speed = 14 + _rnd.NextDouble() * 12;    // пикселей в секунду: медленно и спокойно
        p.Size = 1.2 + _rnd.NextDouble() * 1.2;
        p.Alt = _rnd.NextDouble() < 0.3;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 10 || h < 10 || _mode == "off") return;

        if (Grid && _gridBrush != null) dc.DrawRectangle(_gridBrush, null, new Rect(0, 0, w, h));

        if (Site && _breathA != null && _breathB != null)
        {
            // как на сайте: пятно 57 %×75 % слева (left −30 %, top 27 %) и справа (left 72 %, top 0, со сдвигом фазы −9 с);
            // за 13 с туда-обратно: прозрачность 0,35 → 1, сдвиг по высоте от +14 % до −24 % своей высоты
            Breath(dc, _breathA, w * (-0.30 + 0.285), h * 0.27, w * 0.285, h * 0.375, Phase(0));
            Breath(dc, _breathB, w * (0.72 + 0.285), 0, w * 0.285, h * 0.375, Phase(9));
        }

        // 0.44.1: снег — падает сверху вниз и чуть покачивается; без анимации снежинки просто висят на месте
        if (Dots && _festive)
        {
            for (int i = 0; i < SnowCount; i++)
            {
                var f = _snow[i];
                double y = (f.Phase * (h + 20) + f.Speed * _clock) % (h + 20) - 10;
                double x = f.X * w + Math.Sin(_clock * 0.7 + f.Sway) * 10;
                var brush = new SolidColorBrush(Color.FromArgb((byte)(f.Alpha * 0xC0), 0xF4, 0xF8, 0xFF));
                dc.DrawEllipse(brush, null, new Point(x, y), f.Size, f.Size);
            }
            return;
        }

        if (Site && _emberCore.Length == 3)
        {
            for (int i = 0; i < EmberCount; i++) DrawEmber(dc, _embers[i], w, h);
            return;
        }

        if (Dots && _running)
        {
            for (int i = 0; i < ParticleCount; i++)
            {
                var p = _particles[i];
                double t = p.Age / p.Life;
                double alpha = t < 0.15 ? t / 0.15 : t > 0.85 ? (1 - t) / 0.15 : 1;
                double y = h - p.Speed * p.Age;
                if (y < -4) continue;
                var c = p.Alt ? _soft : _accent;
                var brush = new SolidColorBrush(Color.FromArgb((byte)(alpha * (p.Alt ? 0x40 : 0x70)), c.R, c.G, c.B));
                dc.DrawEllipse(brush, null, new Point(p.X * w, y), p.Size, p.Size);
            }
        }
    }
}
