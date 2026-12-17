using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Roshiq.App;

/// <summary>
/// 0.46: неподвижная часть фона «Как на сайте» (roshiq.ru): арт героев в шапке окна, который растворяется в цвет фона,
/// и мягкие пятна света по краям — те же пропорции и цвета, что в docs/site/ambient.css (.hero и .midfield).
/// Ничего не анимирует и перерисовывается только при изменении размера окна, темы или фона, поэтому кадров у Dota не отнимает.
/// Искры поверх рисует <see cref="AmbientBackdrop"/>.
/// </summary>
public sealed class SiteArt : FrameworkElement
{
    private static BitmapImage? _art;
    private Color _bg = Color.FromRgb(0x09, 0x0B, 0x0A);
    private Color _accent = Color.FromRgb(0xB5, 0xFF, 0x4D);

    public SiteArt()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) => { UpdateColors(); InvalidateVisual(); };
        ThemeManager.Applied += (_, _) => Dispatcher.InvokeAsync(() => { UpdateColors(); InvalidateVisual(); });
    }

    private static BitmapImage? Art
    {
        get
        {
            if (_art != null) return _art;
            try
            {
                var b = new BitmapImage();
                b.BeginInit();
                b.UriSource = new Uri("pack://application:,,,/Assets/Brand/heroes-art.jpg");
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.EndInit();
                b.Freeze();
                _art = b;
            }
            catch { }
            return _art;
        }
    }

    private void UpdateColors()
    {
        _bg = (Application.Current.Resources["Bg"] as SolidColorBrush)?.Color ?? _bg;
        _accent = (Application.Current.Resources["Accent"] as SolidColorBrush)?.Color ?? _accent;
    }

    private static Color A(Color c, double a) => Color.FromArgb((byte)Math.Clamp(a * 255, 0, 255), c.R, c.G, c.B);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 10 || h < 10) return;

        // ---- пятна света по краям (как .midfield на сайте)
        Glow(dc, 0.00 * w, 0.17 * h, 0.48 * w, 0.23 * h, A(_accent, 0.11));
        Glow(dc, 1.00 * w, 0.39 * h, 0.39 * w, 0.24 * h, Color.FromArgb(0x38, 0x26, 0x59, 0x79));
        Glow(dc, 0.03 * w, 0.68 * h, 0.47 * w, 0.26 * h, Color.FromArgb(0x36, 0x21, 0x49, 0x5C));
        Glow(dc, 1.00 * w, 0.82 * h, 0.50 * w, 0.26 * h, A(_accent, 0.10));

        // ---- арт героев в шапке (как .hero на сайте): обрезка «по ширине», фокус на 38 % высоты картинки
        var art = Art;
        if (art == null) return;
        double artH = Math.Clamp(h * 0.58, 300, 640);
        double iw = art.PixelWidth, ih = art.PixelHeight;
        double targetAspect = w / artH;
        double cropW = iw, cropH = iw / targetAspect;
        if (cropH > ih) { cropH = ih; cropW = ih * targetAspect; }
        double cropX = (iw - cropW) / 2, cropY = (ih - cropH) * 0.38;
        var brush = new ImageBrush(art)
        {
            Viewbox = new Rect(cropX / iw, cropY / ih, cropW / iw, cropH / ih),
            ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
            Stretch = Stretch.Fill,
            Opacity = 0.85,
        };
        brush.Freeze();
        var rect = new Rect(0, 0, w, artH);
        dc.DrawRectangle(brush, null, rect);

        // слева темнее (там текст), справа арт виден лучше — как linear-gradient(90deg, …ef 0%, …c9 38%, …46 90%)
        var side = new LinearGradientBrush(new GradientStopCollection
        {
            new(A(_bg, 0.94), 0.00), new(A(_bg, 0.79), 0.38), new(A(_bg, 0.30), 0.90), new(A(_bg, 0.30), 1.00),
        }, new Point(0, 0), new Point(1, 0));
        side.Freeze();
        dc.DrawRectangle(side, null, rect);

        // книзу арт растворяется в цвет фона — как linear-gradient(0deg, ink, transparent 52%)
        var fade = new LinearGradientBrush(new GradientStopCollection
        {
            new(A(_bg, 0.55), 0.00), new(A(_bg, 0.0), 0.22), new(A(_bg, 0.0), 0.48), new(A(_bg, 1.0), 1.00),
        }, new Point(0, 0), new Point(0, 1));
        fade.Freeze();
        dc.DrawRectangle(fade, null, new Rect(0, 0, w, artH + 1));
    }

    private static void Glow(DrawingContext dc, double cx, double cy, double rx, double ry, Color c)
    {
        var b = new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B));
        b.Freeze();
        dc.DrawEllipse(b, null, new Point(cx, cy), rx, ry);
    }
}
