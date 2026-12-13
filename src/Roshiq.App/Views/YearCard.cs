using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Localization;
using Roshiq.Data;

namespace Roshiq.App.Views;

/// <summary>
/// 0.44: новогодняя карточка «Итоги года» (1080×1350, рисуется в двойном разрешении): две гирлянды, снег и огоньки,
/// матчи / часы / победы, любимый герой, рекорды, рампаги из разобранных матчей, звание года, конкурс ачивок и QR на Telegram.
/// Своего ника и Steam ID на карточке нет — как и на карточке матча.
/// </summary>
public static class YearCard
{
    public const int Width = 1080;
    public const int Height = 1350;
    private const double Scale = 2.0;
    public const string ChannelLink = "https://t.me/ROSHIQHELP";
    /// <summary>Последний день конкурса ачивок (по местному времени): после него строки конкурса на карточке нет.</summary>
    private static readonly DateTime ContestEndLocal = new(2027, 1, 12);

    private static readonly Color Orange = Color.FromRgb(0xFF, 0x8A, 0x3D);
    private static readonly Color Gold = Color.FromRgb(0xFF, 0xCD, 0x60);
    private static readonly Color Green = Color.FromRgb(0x6E, 0xE0, 0x8C);
    private static readonly Color Text = Color.FromRgb(0xF8, 0xF2, 0xEA);
    private static readonly Color Muted = Color.FromRgb(0xBA, 0xAC, 0x9E);
    private static readonly Color Dark = Color.FromRgb(0x14, 0x0C, 0x06);
    private static readonly Color[] Bulbs =
    {
        Color.FromRgb(0xFF, 0x8A, 0x3D), Color.FromRgb(0xFF, 0xCD, 0x60), Color.FromRgb(0x6E, 0xE0, 0x8C),
        Color.FromRgb(0xFF, 0x54, 0x54), Color.FromRgb(0x78, 0xAA, 0xFF)
    };

    /// <summary>Год итогов: в январе — прошлый, иначе текущий.</summary>
    public static int CurrentYear => DateTime.Now.Month == 1 ? DateTime.Now.Year - 1 : DateTime.Now.Year;

    /// <summary>Загрузить матчи года из OpenDota и посчитать итоги. (итоги, null) или (null, понятная причина).</summary>
    public static async Task<(YearStats? Stats, string? Error)> LoadAsync(long account, int year)
    {
        var L = Loc.Instance;
        var d = App.Host.Settings.Current.Data;
        try
        {
            using var client = new OpenDotaClient(d.OpenDotaApiKey, new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(60) });
            var rows = await client.GetYearMatchesAsync(account, year, CancellationToken.None);
            var stats = YearRecap.Compute(rows, year, TimeZoneInfo.Local);
            Log.Info($"Итоги {year}: матчей {rows.Count}, за год {stats?.Matches ?? 0}, разобрано {stats?.Parsed ?? 0}");
            return stats == null ? (null, L.Format("yr_few", year)) : (stats, null);
        }
        catch (Exception ex)
        {
            Log.Warn("Итоги года: OpenDota не ответил: " + ex.Message);
            return (null, L.Get(HistoryFetch.MessageKey(HistoryFetch.Classify(ex))));
        }
    }

    /// <summary>Нарисовать карточку. Вызывать в UI-потоке.</summary>
    public static BitmapSource Render(YearStats s)
    {
        var L = Loc.Instance;
        var headline = Font("HeadlineFont");
        var body = Font("DisplayFont");

        var root = new Grid { Width = Width, Height = Height };
        root.Children.Add(Background());

        var layout = new Grid { Margin = new Thickness(64, 178, 64, 40) };
        foreach (var h in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            layout.RowDefinitions.Add(new RowDefinition { Height = h });
        root.Children.Add(layout);

        // ---- шапка: логотип и год
        var head = new DockPanel();
        var brand = new StackPanel { Orientation = Orientation.Horizontal };
        if (Mark() is ImageSource mark) brand.Children.Add(new Image { Source = mark, Width = 52, Height = 52, Margin = new Thickness(0, 0, 14, 0) });
        brand.Children.Add(new TextBlock { Text = "ROSHIQ", FontFamily = headline, FontSize = 36, FontWeight = FontWeights.Black, Foreground = new SolidColorBrush(Text), VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(brand, Dock.Left);
        head.Children.Add(brand);
        head.Children.Add(new TextBlock
        {
            Text = "Dota 2 · " + s.Year.ToString(CultureInfo.InvariantCulture), FontFamily = body, FontSize = 28, FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Muted), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center
        });
        Place(layout, head, 0);

        // ---- заголовок «ИТОГИ 2026» и звание года
        var title = new Grid { Margin = new Thickness(0, 22, 0, 0) };
        title.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        title.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var words = new StackPanel { Margin = new Thickness(-6, 0, 0, 0) };
        words.Children.Add(Big(L.Get("yr_card_title"), 150, new SolidColorBrush(Text), headline));
        var year = Big(s.Year.ToString(CultureInfo.InvariantCulture), 190, new LinearGradientBrush(Color.FromRgb(0xFF, 0xD6, 0x78), Color.FromRgb(0xFF, 0x70, 0x28), 90), headline);
        year.Margin = new Thickness(0, -14, 0, 0);
        year.Effect = new DropShadowEffect { Color = Color.FromRgb(0xFF, 0x78, 0x28), BlurRadius = 46, ShadowDepth = 0, Opacity = 0.75 };
        words.Children.Add(year);
        title.Children.Add(words);

        var badge = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(16, 0, 0, 34) };
        badge.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(40), Padding = new Thickness(34, 12, 34, 14), HorizontalAlignment = HorizontalAlignment.Center,
            Background = new LinearGradientBrush(Color.FromRgb(0xFF, 0xBE, 0x6E), Color.FromRgb(0xFF, 0x78, 0x2C), 90),
            Effect = new DropShadowEffect { Color = Orange, BlurRadius = 34, ShadowDepth = 0, Opacity = 0.7 },
            Child = new TextBlock
            {
                Text = L.Get("yr_title_" + s.Title).ToUpperInvariant(), FontFamily = headline, FontSize = 42, FontWeight = FontWeights.Black,
                Foreground = new SolidColorBrush(Dark), MaxWidth = 400, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center
            }
        });
        badge.Children.Add(new TextBlock
        {
            Text = L.Get("yr_title_" + s.Title + "_d"), FontFamily = body, FontSize = 22, Foreground = new SolidColorBrush(Muted),
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0), MaxWidth = 420, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center
        });
        Grid.SetColumn(badge, 1);
        title.Children.Add(badge);
        Place(layout, title, 1);

        // ---- три главные цифры
        var tiles = new UniformGrid3();
        tiles.Add(Tile(s.Matches.ToString("N0", Ru(L)), L.Get("yr_card_matches"), headline, body));
        tiles.Add(Tile(L.Format("yr_card_hours_v", Math.Round(s.Hours).ToString("N0", Ru(L))), L.Get("yr_card_hours"), headline, body));
        tiles.Add(Tile(Math.Round(s.WinRate * 100).ToString(CultureInfo.InvariantCulture) + "%", L.Get("yr_card_wins"), headline, body));
        tiles.Grid.Margin = new Thickness(0, 18, 0, 0);
        Place(layout, tiles.Grid, 2);

        // ---- любимый герой и рекорды
        var mid = new Grid { Margin = new Thickness(0, 24, 0, 0) };
        mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(406) });
        mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        mid.Children.Add(HeroPanel(s, L, headline, body));
        var facts = new StackPanel();
        foreach (var (label, value, hl) in Facts(s, L))
            facts.Children.Add(Fact(label, value, hl, headline, body));
        Grid.SetColumn(facts, 2);
        mid.Children.Add(facts);
        Place(layout, mid, 3);

        // ---- подвал: конкурс и QR на Telegram
        var foot = new DockPanel { VerticalAlignment = VerticalAlignment.Bottom };
        if (ShareCard.QrCode(ChannelLink, 120) is FrameworkElement qr)
        {
            qr.Effect = new DropShadowEffect { Color = Gold, BlurRadius = 26, ShadowDepth = 0, Opacity = 0.55 };
            qr.VerticalAlignment = VerticalAlignment.Bottom;
            qr.Margin = new Thickness(20, 0, 0, 0);
            DockPanel.SetDock(qr, Dock.Right);
            foot.Children.Add(qr);
        }
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        if (DateTime.Now < ContestEndLocal)
        {
            var c = Services.ContestClient.Last;
            left.Children.Add(new TextBlock
            {
                Text = c != null ? L.Format("yr_card_contest", c.Done, c.Total) : L.Get("yr_card_contest_open"),
                FontFamily = headline, FontSize = 34, FontWeight = FontWeights.Black, Foreground = new SolidColorBrush(Text)
            });
            if (c != null && c.Total > 0)
            {
                var bar = new Grid { Width = 560, Height = 18, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
                bar.Children.Add(new Border { CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(Color.FromRgb(0x3A, 0x2E, 0x28)) });
                bar.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(9), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(18, 560.0 * Math.Min(c.Done, c.Total) / c.Total),
                    Background = new LinearGradientBrush(Gold, Orange, 0)
                });
                left.Children.Add(bar);
            }
            else
                left.Children.Add(new TextBlock { Text = L.Get("yr_card_contest_sub"), FontFamily = body, FontSize = 24, Foreground = new SolidColorBrush(Gold), Margin = new Thickness(0, 6, 0, 0) });
        }
        left.Children.Add(new TextBlock { Text = L.Get("yr_card_foot"), FontFamily = body, FontSize = 24, Foreground = new SolidColorBrush(Muted), Margin = new Thickness(0, 14, 0, 0) });
        foot.Children.Add(left);
        Place(layout, foot, 5);

        root.Measure(new Size(Width, Height));
        root.Arrange(new Rect(0, 0, Width, Height));
        root.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)(Width * Scale), (int)(Height * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        bmp.Render(root);
        bmp.Freeze();
        return bmp;
    }

    /// <summary>Строки рекордов: до пяти, последняя — рампага или ультра-килл, если нашлись (подсвечена).</summary>
    internal static List<(string Label, string Value, bool Highlight)> Facts(YearStats s, Loc L)
    {
        string Hero(int id) => App.Host.Database.FindHero(id)?.DisplayName(L.Language) ?? "?";
        string N(int v) => v.ToString(CultureInfo.InvariantCulture);
        var list = new List<(string, string, bool)>();
        if (s.MaxKills is { } k) list.Add((L.Get("yr_f_kills"), N(k.Value) + " · " + Hero(k.HeroId), false));
        if (s.LongestGame is { } g) list.Add((L.Get("yr_f_long"), L.Format("yr_f_long_v", g.Value / 60), false));
        if (s.NightGames > 0) list.Add((L.Get("yr_f_night"), N(s.NightGames), false));
        if (s.WinStreak >= 3) list.Add((L.Get("yr_f_winstreak"), L.Format("yr_f_streak_v", s.WinStreak), false));
        if (s.Deathless > 0) list.Add((L.Get("yr_f_deathless"), N(s.Deathless), false));
        if (s.BestGpm is { } gpm) list.Add((L.Get("yr_f_gpm"), N(gpm.Value) + " · " + Hero(gpm.HeroId), false));
        if (s.BestHero is { } b) list.Add((L.Get("yr_f_best"), Math.Round(b.WinRate * 100) + "% · " + Hero(b.HeroId), false));
        if (s.LoseStreak >= 5) list.Add((L.Get("yr_f_losestreak"), L.Format("yr_f_streak_v", s.LoseStreak), false));
        list.Add((L.Get("yr_f_pool"), N(s.HeroPool), false));

        (string, string, bool)? multi = s.Rampages > 0
            ? (L.Get("yr_f_rampage"), L.Format("yr_f_times", s.Rampages) + (s.FirstRampage is { } r ? " · " + Hero(r.HeroId) : ""), true)
            : s.UltraKills > 0 ? (L.Get("yr_f_ultra"), L.Format("yr_f_times", s.UltraKills), true) : null;
        var result = list.Take(multi == null ? 5 : 4).ToList();
        if (multi is { } m) result.Add(m);
        return result;
    }

    // ------------------------------------------------------------------ фон: свечение, огоньки, снег, две гирлянды

    private static Canvas Background()
    {
        var c = new Canvas { Width = Width, Height = Height, ClipToBounds = true };
        c.Children.Add(new Rectangle { Width = Width, Height = Height, Fill = new LinearGradientBrush(Color.FromRgb(0x10, 0x0B, 0x0A), Color.FromRgb(0x08, 0x06, 0x06), 90) });
        Glow(c, 960, 190, 640, Color.FromArgb(0xB0, 0x87, 0x3A, 0x14));
        Glow(c, 90, 1300, 560, Color.FromArgb(0x90, 0x6E, 0x22, 0x16));
        Glow(c, 600, 760, 380, Color.FromArgb(0x50, 0x3C, 0x1E, 0x10));

        var rnd = new Random(9);
        for (int i = 0; i < 55; i++) // боке — гирлянда не в фокусе
        {
            var col = Bulbs[rnd.Next(Bulbs.Length)];
            double r = rnd.Next(10, 60);
            Glow(c, rnd.Next(0, Width), rnd.Next(0, Height), r, Color.FromArgb((byte)rnd.Next(30, 70), col.R, col.G, col.B), 0.55);
        }
        var snow = new Random(4);
        for (int i = 0; i < 140; i++)
        {
            double r = snow.Next(1, 4);
            var dot = new Ellipse { Width = r * 2, Height = r * 2, Fill = new SolidColorBrush(Color.FromArgb((byte)snow.Next(50, 170), 255, 255, 255)) };
            Canvas.SetLeft(dot, snow.Next(0, Width) - r);
            Canvas.SetTop(dot, snow.Next(0, Height) - r);
            c.Children.Add(dot);
        }
        Garland(c, t => new Point(-30 + t * (Width + 60), 22 + 100 * t + 18 * Math.Sin(t * Math.PI * 3)), 10, 0, 0.9);
        Garland(c, t => new Point(-30 + t * (Width + 60), 122 - 100 * t + 18 * Math.Sin(t * Math.PI * 3 + 1)), 10, 2, 0.9);
        foreach (var (x, y, size) in new[] { (548.0, 470.0, 18.0), (575.0, 610.0, 10.0), (40.0, 420.0, 12.0), (1010.0, 300.0, 9.0) })
            Sparkle(c, x, y, size);
        return c;
    }

    private static void Glow(Canvas c, double cx, double cy, double r, Color color, double solid = 0)
    {
        var brush = new RadialGradientBrush();
        brush.GradientStops.Add(new GradientStop(color, 0));
        brush.GradientStops.Add(new GradientStop(color, solid));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
        var e = new Ellipse { Width = r * 2, Height = r * 2, Fill = brush };
        Canvas.SetLeft(e, cx - r);
        Canvas.SetTop(e, cy - r);
        c.Children.Add(e);
    }

    private static void Garland(Canvas c, Func<double, Point> f, int count, int colorShift, double s)
    {
        var pts = new PointCollection();
        for (int i = 0; i <= 200; i++) pts.Add(f(i / 200.0));
        c.Children.Add(new Polyline { Points = pts, Stroke = new SolidColorBrush(Color.FromRgb(0x16, 0x1E, 0x1A)), StrokeThickness = 5 * s, StrokeLineJoin = PenLineJoin.Round });
        var shine = new PointCollection(pts.Select(p => new Point(p.X, p.Y - 2)));
        c.Children.Add(new Polyline { Points = shine, Stroke = new SolidColorBrush(Color.FromRgb(0x3C, 0x4A, 0x40)), StrokeThickness = 1.6 });
        for (int i = 0; i < count; i++)
        {
            var p = f((i + 0.5) / count);
            var col = Bulbs[(i + colorShift) % Bulbs.Length];
            Glow(c, p.X, p.Y + 34 * s, 62 * s, Color.FromArgb(0x90, col.R, col.G, col.B));
            var cap = new Rectangle { Width = 16 * s, Height = 16 * s, RadiusX = 3, RadiusY = 3, Fill = new SolidColorBrush(Color.FromRgb(0x46, 0x4A, 0x46)) };
            Canvas.SetLeft(cap, p.X - 8 * s);
            Canvas.SetTop(cap, p.Y - 4 * s);
            c.Children.Add(cap);
            var light = Color.FromRgb((byte)Math.Min(255, col.R + 90), (byte)Math.Min(255, col.G + 90), (byte)Math.Min(255, col.B + 90));
            var fill = new RadialGradientBrush { GradientOrigin = new Point(0.38, 0.32), Center = new Point(0.45, 0.42), RadiusX = 0.7, RadiusY = 0.7 };
            fill.GradientStops.Add(new GradientStop(light, 0));
            fill.GradientStops.Add(new GradientStop(col, 0.55));
            fill.GradientStops.Add(new GradientStop(Color.FromRgb((byte)(col.R * 0.75), (byte)(col.G * 0.75), (byte)(col.B * 0.75)), 1));
            var bulb = new Ellipse { Width = 32 * s, Height = 44 * s, Fill = fill };
            Canvas.SetLeft(bulb, p.X - 16 * s);
            Canvas.SetTop(bulb, p.Y + 8 * s);
            c.Children.Add(bulb);
            var hl = new Ellipse { Width = 7 * s, Height = 11 * s, Fill = new SolidColorBrush(Color.FromArgb(0xDC, 255, 255, 255)) };
            Canvas.SetLeft(hl, p.X - 8 * s);
            Canvas.SetTop(hl, p.Y + 14 * s);
            c.Children.Add(hl);
        }
    }

    private static void Sparkle(Canvas c, double x, double y, double s)
    {
        double k = s * 0.18;
        var geo = Geometry.Parse(string.Format(CultureInfo.InvariantCulture,
            "M {0},{1} L {2},{3} {4},{5} {2},{6} {0},{7} {8},{6} {9},{5} {8},{3} Z",
            x, y - s, x + k, y - k, x + s, y, y + k, y + s, x - k, x - s));
        c.Children.Add(new System.Windows.Shapes.Path { Data = geo, Fill = new SolidColorBrush(Color.FromArgb(0xE6, 0xFF, 0xEC, 0xBE)) });
    }

    // ------------------------------------------------------------------ элементы

    private static Border Glass(UIElement child, double radius = 28, Thickness? padding = null) => new()
    {
        CornerRadius = new CornerRadius(radius), Padding = padding ?? new Thickness(0), Child = child,
        Background = new LinearGradientBrush(Color.FromArgb(0x2C, 0xFF, 0xAA, 0x6E), Color.FromArgb(0xD2, 0x14, 0x10, 0x0E), 90),
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x34, 0xFF, 0xAA, 0x6E)), BorderThickness = new Thickness(2),
        Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 28, ShadowDepth = 10, Direction = 270, Opacity = 0.45 }
    };

    private static Border Tile(string value, string label, FontFamily headline, FontFamily body)
    {
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(new TextBlock { Text = value, FontFamily = headline, FontSize = 60, FontWeight = FontWeights.Black, Foreground = new SolidColorBrush(Text), HorizontalAlignment = HorizontalAlignment.Center });
        panel.Children.Add(new TextBlock { Text = label, FontFamily = body, FontSize = 26, FontWeight = FontWeights.Medium, Foreground = new SolidColorBrush(Muted), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) });
        var b = Glass(panel);
        b.Height = 150;
        return b;
    }

    private static Border HeroPanel(YearStats s, Loc L, FontFamily headline, FontFamily body)
    {
        var p = new StackPanel();
        p.Children.Add(new TextBlock { Text = L.Get("yr_card_fav"), FontFamily = body, FontSize = 26, FontWeight = FontWeights.Medium, Foreground = new SolidColorBrush(Muted), Margin = new Thickness(0, 0, 0, 14) });
        var hero = s.TopHero is { } t ? App.Host.Database.FindHero(t.HeroId) : null;
        var art = hero != null ? Services.HeroArt.Portrait(hero.Key) : null;
        p.Children.Add(new Border
        {
            Height = 196, CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(5), BorderBrush = new SolidColorBrush(Gold),
            Background = art != null ? new ImageBrush(art) { Stretch = Stretch.UniformToFill } : new SolidColorBrush(Color.FromRgb(0x2A, 0x22, 0x1E)),
            Effect = new DropShadowEffect { Color = Orange, BlurRadius = 34, ShadowDepth = 0, Opacity = 0.6 }
        });
        var name = new DockPanel { Margin = new Thickness(0, 16, 0, 0) };
        var games = new TextBlock
        {
            Text = L.Format("yr_card_games", s.TopHero?.Games ?? 0), FontFamily = body, FontSize = 26, FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Gold), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(12, 0, 0, 4)
        };
        DockPanel.SetDock(games, Dock.Right);
        name.Children.Add(games);
        name.Children.Add(new TextBlock
        {
            Text = hero?.DisplayName(L.Language) ?? "?", FontFamily = headline, FontSize = 38, FontWeight = FontWeights.Black,
            Foreground = new SolidColorBrush(Text), TextTrimming = TextTrimming.CharacterEllipsis
        });
        p.Children.Add(name);
        return Glass(p, 28, new Thickness(28, 26, 28, 24));
    }

    private static Border Fact(string label, string value, bool highlight, FontFamily headline, FontFamily body)
    {
        var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        var v = new TextBlock
        {
            Text = value, FontFamily = headline, FontSize = 27, FontWeight = FontWeights.Black, VerticalAlignment = VerticalAlignment.Center,
            Foreground = new SolidColorBrush(highlight ? Dark : Text), Margin = new Thickness(12, 0, 0, 0), MaxWidth = 260, TextTrimming = TextTrimming.CharacterEllipsis
        };
        DockPanel.SetDock(v, Dock.Right);
        row.Children.Add(v);
        row.Children.Add(new TextBlock
        {
            Text = label, FontFamily = highlight ? headline : body, FontSize = 25, FontWeight = highlight ? FontWeights.Black : FontWeights.Medium,
            Foreground = new SolidColorBrush(highlight ? Dark : Muted), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
        });
        Border b;
        if (highlight)
            b = new Border
            {
                CornerRadius = new CornerRadius(20), Child = row, Padding = new Thickness(26, 0, 24, 0),
                Background = new LinearGradientBrush(Color.FromRgb(0xA0, 0xFF, 0xBE), Green, 90),
                Effect = new DropShadowEffect { Color = Green, BlurRadius = 26, ShadowDepth = 0, Opacity = 0.6 }
            };
        else b = Glass(row, 20, new Thickness(26, 0, 24, 0));
        b.Height = 64;
        b.Margin = new Thickness(0, 0, 0, 10);
        return b;
    }

    private static TextBlock Big(string text, double size, Brush fill, FontFamily font) => new()
    {
        Text = text, FontFamily = font, FontSize = size, FontWeight = FontWeights.Black, Foreground = fill,
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight, LineHeight = size * 0.98
    };

    private static void Place(Grid g, UIElement e, int row)
    {
        Grid.SetRow(e, row);
        g.Children.Add(e);
    }

    /// <summary>Три одинаковые колонки с промежутком 20.</summary>
    private sealed class UniformGrid3
    {
        public Grid Grid { get; } = new();
        private int _n;
        public UniformGrid3()
        {
            for (int i = 0; i < 5; i++)
                Grid.ColumnDefinitions.Add(new ColumnDefinition { Width = i % 2 == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(20) });
        }
        public void Add(UIElement e)
        {
            Grid.SetColumn(e, _n * 2);
            Grid.Children.Add(e);
            _n++;
        }
    }

    // ------------------------------------------------------------------ отправка

    /// <summary>Сохранить PNG в «Изображения\ROSHIQ» и вернуть путь.</summary>
    public static string Save(BitmapSource bmp, int year)
    {
        var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "ROSHIQ");
        System.IO.Directory.CreateDirectory(dir);
        var path = System.IO.Path.Combine(dir, $"ROSHIQ {Loc.Instance.Format("yr_title", year)}.png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using (var fs = System.IO.File.Create(path)) encoder.Save(fs);
        return path;
    }

    /// <summary>Открыть «Поделиться» в Telegram (картинка заранее в буфере обмена).</summary>
    public static bool OpenTelegram(int year)
    {
        var text = Uri.EscapeDataString(Loc.Instance.Format("yr_tg_text", year));
        var url = Uri.EscapeDataString(ShareCard.SiteLink);
        foreach (var link in new[] { $"tg://msg_url?url={url}&text={text}", $"https://t.me/share/url?url={url}&text={text}" })
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link) { UseShellExecute = true });
                return true;
            }
            catch (Exception ex) { Log.Warn("Telegram не открылся (" + link.Split(':')[0] + "): " + ex.Message); }
        }
        return false;
    }

    private static CultureInfo Ru(Loc L) => CultureInfo.GetCultureInfo(L.Language == Roshiq.Core.Models.Language.English ? "en-US" : "ru-RU");

    private static FontFamily Font(string key) =>
        Application.Current?.TryFindResource(key) as FontFamily ?? new FontFamily("Segoe UI");

    private static ImageSource? Mark()
    {
        try
        {
            var img = new BitmapImage();
            img.BeginInit();
            img.UriSource = new Uri("pack://application:,,,/Roshiq;component/Assets/Brand/orange/mark.png", UriKind.Absolute);
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.EndInit();
            img.Freeze();
            return img;
        }
        catch (Exception ex)
        {
            Log.Warn("Итоги года: нет логотипа: " + ex.Message);
            return null;
        }
    }
}
