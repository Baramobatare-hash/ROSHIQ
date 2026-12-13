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
    /// <summary>Режим: both (сетка и частицы), particles, grid, off.</summary>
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
    private string _mode = "both";
    private readonly Random _rnd = new(7);
    private readonly Particle[] _particles = new Particle[ParticleCount];
    private readonly DispatcherTimer _watch;
    private bool _running;
    private TimeSpan _last = TimeSpan.Zero;
    private Color _accent = Color.FromRgb(0xA7, 0x8B, 0xFA);
    private Color _soft = Color.FromRgb(0xE6, 0xE6, 0xEA);
    private Brush? _gridBrush;

    private struct Particle { public double X, Speed, Size, Life, Age; public bool Alt; }

    public AmbientBackdrop()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = false;   // иначе частицы прыгают по целым пикселям
        for (int i = 0; i < ParticleCount; i++) Spawn(ref _particles[i], true);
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
    private bool Dots => _mode is "both" or "particles";
    /// <summary>Двигаются только частицы: сетка неподвижна и перерисовывать её каждый кадр незачем.</summary>
    private bool Animated => Dots && Motion.Enabled && Paused?.Invoke() != true;

    private void UpdateColors()
    {
        _accent = (Application.Current.Resources["Accent"] as SolidColorBrush)?.Color ?? _accent;
        _soft = (Application.Current.Resources["Text"] as SolidColorBrush)?.Color ?? _soft;   // часть частиц — светлые, цвета темы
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
