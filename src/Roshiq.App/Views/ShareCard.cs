using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Localization;
using Roshiq.Core.Models;
using Roshiq.Recommendations;

namespace Roshiq.App.Views;

/// <summary>
/// 0.35: карточка матча, чтобы отправить друзьям в Discord или Telegram: герой, итог, цифры, оценка, главная ошибка
/// и цель на следующую игру. Своего ника, Steam ID и номера матча на карточке нет.
/// 0.36: если разбор OpenDota уже загружен — «руинер матча»: союзник, сыгравший хуже всех по цифрам (<see cref="RuinerPick"/>),
/// с его ником из OpenDota (кроме скрытых профилей и режима для стримеров).
/// Картинка 1200×630 (пропорции превью ссылок), рисуется в двойном разрешении для чёткости.
/// </summary>
public static class ShareCard
{
    public const int Width = 1200;
    public const int Height = 630;
    private const double Scale = 2.0;
    public const string SiteUrl = "baramobatare-hash.github.io/ROSHIQ";
    /// <summary>0.39: адрес в QR-коде и в ссылке для Telegram.</summary>
    public const string SiteLink = "https://baramobatare-hash.github.io/ROSHIQ/";

    private static readonly Color Bg = Color.FromRgb(0x16, 0x14, 0x12);
    private static readonly Color PanelBg = Color.FromRgb(0x22, 0x1F, 0x1C);
    private static readonly Color Line = Color.FromRgb(0x33, 0x2E, 0x29);
    private static readonly Color Accent = Color.FromRgb(0xFF, 0x8A, 0x3D);
    private static readonly Color Text = Color.FromRgb(0xF4, 0xEF, 0xE9);
    private static readonly Color Muted = Color.FromRgb(0xA0, 0x98, 0x8F);
    private static readonly Color Good = Color.FromRgb(0x6F, 0xCF, 0x8B);
    private static readonly Color Bad = Color.FromRgb(0xF0, 0x6A, 0x5A);

    /// <summary>Что попадёт на карточку. Тексты — уже на языке интерфейса.</summary>
    public sealed record Data(
        string HeroName,
        ImageSource? Portrait,
        string Subtitle,
        string Result,
        bool? Win,
        IReadOnlyList<(string Label, string Value)> Stats,
        int? Score,
        string? ScoreVerdict,
        string? Good,
        string? Mistake,
        string? Goal,
        RuinerLine? Ruiner = null,
        AchievementBadge? Achievement = null);

    /// <summary>0.38: уровень ROSHIQ, рамка карточки (по уровню) и ачивка, полученная в этом матче.</summary>
    public sealed record AchievementBadge(int Level, AchievementTier? Frame, string? NewName, AchievementTier? NewTier);

    /// <summary>Уровень и рамка по ачивкам; новая ачивка — если её получили именно в этом матче.</summary>
    public static AchievementBadge? AchievementFor(MatchRecord m)
    {
        try
        {
            var s = App.Host.EvaluateAchievements();
            string? name = null;
            AchievementTier? tier = null;
            if (m.MatchId != null && m.MatchId == App.Host.LastNewAchievementsMatchId
                && App.Host.LastNewAchievements.OrderByDescending(a => a.Points).FirstOrDefault() is { } fresh)
            {
                name = Loc.T("ach_" + fresh.Id + "_name");
                tier = fresh.Tier;
            }
            return new AchievementBadge(s.Level, s.Frame, name, tier);
        }
        catch (Exception ex)
        {
            Log.Warn("Карточка матча: ачивки не посчитаны: " + ex.Message);
            return null;
        }
    }

    /// <summary>0.36: строка «руинер матча» — ник (если открыт), герой, У/С/П и причины.</summary>
    public sealed record RuinerLine(string Name, string HeroName, ImageSource? Portrait, string Kda, IReadOnlyList<string> Reasons)
    {
        /// <summary>0.37: таблица матча есть, но явно провалившегося нет — на карточке «Руинера нет».</summary>
        public bool Nobody { get; init; }
    }

    /// <summary>
    /// 0.36.2: для руинера нужна таблица матча (все десять игроков) из OpenDota. Если её ещё нет — загрузить сейчас
    /// (без просьбы разобрать запись: таблица есть и у неразобранного матча). Возвращает null, если таблица есть,
    /// иначе — короткое объяснение для строки состояния.
    /// </summary>
    public static async Task<string?> EnsureTableAsync(MatchRecord m)
    {
        var L = Loc.Instance;
        if (m.MatchId == null || !m.MatchId.All(char.IsDigit)) return L.Get("share_ruiner_no_id");
        if (App.Host.Reviews.Get(m.MatchId) is { Players.Count: 10 }) return null;
        try
        {
            var task = App.Host.ReviewMatchAsync(m.MatchId, m.Position, requestParse: false);
            if (await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(20))) != task) return L.Get("share_ruiner_timeout");
            var (_, message) = await task;
            if (App.Host.Reviews.Get(m.MatchId) is { Players.Count: 10 }) return null;
            return L.Format("share_ruiner_no_table", message ?? "");
        }
        catch (Exception ex)
        {
            Log.Warn("Карточка матча: таблица матча не загружена: " + ex.Message);
            return L.Format("share_ruiner_no_table", ex.Message);
        }
    }

    /// <summary>Руинер матча по разбору OpenDota или null (нет таблицы матча или матч короче 10 минут).</summary>
    public static RuinerLine? RuinerFor(MatchRecord m)
    {
        try
        {
            if (m.MatchId == null || !m.MatchId.All(char.IsDigit)) return null;
            if (App.Host.Reviews.Get(m.MatchId) is not { Players.Count: 10 } review) return null;
            int duration = review.Duration > 0 ? review.Duration : m.DurationSec;
            if (duration < RuinerPick.MinDurationSec) return null;
            if (RuinerPick.Pick(review.Players, duration) is not { } pick)
                return new RuinerLine("", "", null, "", Array.Empty<string>()) { Nobody = true };
            var L = Loc.Instance;
            var hero = App.Host.Database.FindHero(pick.Ally.HeroId);
            string heroName = hero?.DisplayName(L.Language) ?? "?";
            string name = pick.Ally.IsYou ? L.Get("share_ruiner_you")
                : App.Host.HideIdentity || string.IsNullOrWhiteSpace(pick.Ally.Name) ? L.Get("share_ruiner_anon") : pick.Ally.Name!.Trim();
            if (name.Length > 24) name = name[..23] + "…";
            var reasons = pick.Reasons.Select(r => ReasonText(r, L)).Where(t => t.Length > 0).ToList();
            return new RuinerLine(name, heroName, hero != null ? Services.HeroArt.Portrait(hero.Key) : null,
                $"{pick.Ally.Kills} / {pick.Ally.Deaths} / {pick.Ally.Assists}", reasons);
        }
        catch (Exception ex)
        {
            Log.Warn("Карточка матча: руинер не определён: " + ex.Message);
            return null;
        }
    }

    /// <summary>Строка состояния после «Поделиться»: кто руинер или почему его нет на карточке.</summary>
    public static string RuinerStatus(Data d, string? note)
    {
        var L = Loc.Instance;
        if (d.Ruiner is { Nobody: true }) return L.Get("share_ruiner_nobody_status");
        if (d.Ruiner is { } r) return L.Format("share_ruiner_status", r.Name, r.HeroName);
        return note ?? L.Get("share_ruiner_short");
    }

    internal static string ReasonText(RuinerReason r, Loc L)
    {
        string K(double v) => v >= 1000 ? (v / 1000).ToString("0.#", CultureInfo.InvariantCulture) + "k" : Math.Round(v).ToString(CultureInfo.InvariantCulture);
        return r.Metric switch
        {
            "deaths" => L.Format("share_ruiner_deaths", (int)r.Value),
            "kda" => L.Format("share_ruiner_kda", r.Value.ToString("0.0", CultureInfo.InvariantCulture)),
            "kp" => L.Format("share_ruiner_kp", (int)Math.Round(r.Value * 100)),
            "damage" => L.Format("share_ruiner_damage", K(r.Value)),
            "gpm" => L.Format("share_ruiner_gpm", (int)r.Value),
            "xpm" => L.Format("share_ruiner_xpm", (int)r.Value),
            "lh" => L.Format("share_ruiner_lh", r.Value.ToString("0.0", CultureInfo.InvariantCulture)),
            "tower" => L.Format("share_ruiner_tower", K(r.Value)),
            "assists" => L.Format("share_ruiner_assists", (int)r.Value),
            "heal" => L.Format("share_ruiner_heal", K(r.Value)),
            "stuns" => L.Format("share_ruiner_stuns", r.Value.ToString("0", CultureInfo.InvariantCulture)),
            "wards" => L.Format("share_ruiner_wards", (int)r.Value),
            _ => ""
        };
    }

    /// <summary>Собрать данные карточки по матчу из истории.</summary>
    public static Data From(MatchRecord m, IReadOnlyList<MatchRecord> history)
    {
        var L = Loc.Instance;
        var hero = App.Host.Database.FindHero(m.HeroId) ?? App.Host.Database.FindHero(m.HeroKey);
        string heroName = hero?.DisplayName(L.Language) ?? m.HeroKey ?? "?";
        var parts = new List<string>();
        if (m.Position is Position p) parts.Add(L.PositionName(p));
        if (m.DurationSec > 0) parts.Add(L.Format("hist_duration", GameTimers.Clock(m.DurationSec)));
        parts.Add(m.StartedUtc.ToLocalTime().ToString("d MMMM yyyy", L.Language == Language.English ? CultureInfo.GetCultureInfo("en-GB") : CultureInfo.GetCultureInfo("ru-RU")));

        static string N(int v) => v > 0 ? v.ToString(CultureInfo.InvariantCulture) : "—";
        var stats = new List<(string, string)>
        {
            ("K / D / A", $"{m.Kills} / {m.Deaths} / {m.Assists}"),
            ("GPM", N(m.Gpm)),
            ("XPM", N(m.Xpm)),
            ("LH", N(m.LastHits))
        };

        string? good = null, mistake = null, goal = null;
        if (m.DurationSec >= PostMatch.MinDurationSec)
        {
            try
            {
                var summary = PostMatch.Build(m, history, k => App.Host.Database.FindItem(k)?.Name);
                good = summary.Good.FirstOrDefault()?.Text(L.Language);
                mistake = summary.MainMistake?.Text(L.Language);
                var next = PostMatch.NextGoal(summary);
                // общая заготовка «выберите одну цель» на карточке ничего не говорит — её не показываем
                if (!next.En.StartsWith("Choose one goal before the game", StringComparison.Ordinal)) goal = next.Text(L.Language);
            }
            catch (Exception ex) { Log.Warn("Карточка матча: выводы не собраны: " + ex.Message); }
        }
        // цель, которую ROSHIQ ведёт по этому матчу, — короче и с цифрой
        if (App.Host.Goals.Active is CoachGoal active && active.FromMatchId == (m.MatchId ?? m.Id)) goal = App.Host.GoalText(active);

        string result = L.Get(m.Result switch { MatchResult.Win => "hist_win", MatchResult.Loss => "hist_loss", _ => "hist_unknown" });
        bool? win = m.Result switch { MatchResult.Win => true, MatchResult.Loss => false, _ => null };
        string? verdict = m.Score is int s ? L.Get(HeroComparison.ScoreVerdictKey(s)) : null;
        return new Data(heroName, hero != null ? Services.HeroArt.Portrait(hero.Key) : null, string.Join(" · ", parts),
            result, win, stats, m.Score, verdict, good, mistake, goal, RuinerFor(m), AchievementFor(m));
    }

    /// <summary>Нарисовать карточку. Вызывать в UI-потоке.</summary>
    public static BitmapSource Render(Data d)
    {
        var L = Loc.Instance;
        var headline = Font("HeadlineFont");
        var body = Font("DisplayFont");

        var root = new Grid { Width = Width, Height = Height, Background = new SolidColorBrush(Bg) };
        // тонкая полоса акцента сверху и мягкое свечение слева — узнаваемый стиль ROSHIQ
        root.Children.Add(new Border
        {
            Background = new RadialGradientBrush(Color.FromArgb(0x38, Accent.R, Accent.G, Accent.B), Colors.Transparent)
            { Center = new Point(0.1, 0.2), GradientOrigin = new Point(0.1, 0.2), RadiusX = 0.7, RadiusY = 0.9 }
        });
        root.Children.Add(new Border { Height = 6, VerticalAlignment = VerticalAlignment.Top, Background = new SolidColorBrush(Accent) });
        // 0.38: рамка по уровню ROSHIQ — бронза, серебро, золото
        if (d.Achievement?.Frame is AchievementTier frame)
            root.Children.Add(new Border { BorderThickness = new Thickness(8), BorderBrush = new SolidColorBrush(AchievementsView.TierColor(frame)) });

        var layout = new Grid { Margin = new Thickness(56, 48, 56, 40) };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        bool withRuiner = d.Ruiner != null;
        root.Children.Add(layout);

        // ---- шапка: портрет, герой, итог, оценка
        var head = new DockPanel { LastChildFill = true };
        if (d.Portrait != null)
        {
            var portrait = new Border
            {
                Width = withRuiner ? 140 : 168, Height = withRuiner ? 140 : 168, CornerRadius = new CornerRadius(18), ClipToBounds = true, Margin = new Thickness(0, 0, 32, 0),
                BorderBrush = new SolidColorBrush(Line), BorderThickness = new Thickness(2),
                Background = new ImageBrush(d.Portrait) { Stretch = Stretch.UniformToFill }
            };
            DockPanel.SetDock(portrait, Dock.Left);
            head.Children.Add(portrait);
        }
        // 0.39: QR-код со ссылкой на сайт — в правом верхнем углу, высотой не больше портрета, чтобы не теснить остальное
        if (QrCode(SiteLink, withRuiner ? 112 : 128) is FrameworkElement qr)
        {
            qr.Margin = new Thickness(28, 0, 0, 0);
            qr.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(qr, Dock.Right);
            head.Children.Add(qr);
        }
        if (d.Score is int score)
        {
            var scoreBox = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 0, 0) };
            var number = new TextBlock { FontFamily = headline, FontSize = 96, FontWeight = FontWeights.Black, Foreground = new SolidColorBrush(Accent), HorizontalAlignment = HorizontalAlignment.Right };
            number.Inlines.Add(new System.Windows.Documents.Run(score.ToString(CultureInfo.InvariantCulture)));
            number.Inlines.Add(new System.Windows.Documents.Run(" / 100") { FontSize = 28, Foreground = new SolidColorBrush(Muted), FontWeight = FontWeights.SemiBold });
            scoreBox.Children.Add(number);
            if (d.ScoreVerdict != null)
                scoreBox.Children.Add(new TextBlock { Text = d.ScoreVerdict, FontFamily = body, FontSize = 22, Foreground = new SolidColorBrush(Text), HorizontalAlignment = HorizontalAlignment.Right });
            DockPanel.SetDock(scoreBox, Dock.Right);
            head.Children.Add(scoreBox);
        }
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock
        {
            Text = L.Get("share_card_eyebrow").ToUpperInvariant(), FontFamily = body, FontSize = 18, FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(Accent), Margin = new Thickness(0, 0, 0, 6)
        });
        titles.Children.Add(new TextBlock
        {
            Text = d.HeroName, FontFamily = headline, FontSize = 64, FontWeight = FontWeights.ExtraBold, Foreground = new SolidColorBrush(Text),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        var resultLine = new TextBlock { FontFamily = body, FontSize = 24, Margin = new Thickness(0, 6, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        resultLine.Inlines.Add(new System.Windows.Documents.Run(d.Result.ToUpperInvariant())
        {
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(d.Win == true ? Good : d.Win == false ? Bad : Muted)
        });
        if (d.Subtitle.Length > 0)
            resultLine.Inlines.Add(new System.Windows.Documents.Run("  ·  " + d.Subtitle) { Foreground = new SolidColorBrush(Muted) });
        titles.Children.Add(resultLine);
        head.Children.Add(titles);
        Grid.SetRow(head, 0);
        layout.Children.Add(head);

        // ---- середина: цифры и выводы
        var middle = new Grid { Margin = withRuiner ? new Thickness(0, 20, 0, 14) : new Thickness(0, 28, 0, 20) };
        middle.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
        middle.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        middle.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var stats = new StackPanel();
        foreach (var (label, value) in d.Stats)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var v = new TextBlock { Text = value, FontFamily = headline, FontSize = 30, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Text) };
            DockPanel.SetDock(v, Dock.Right);
            row.Children.Add(v);
            row.Children.Add(new TextBlock { Text = label, FontFamily = body, FontSize = 20, Foreground = new SolidColorBrush(Muted), VerticalAlignment = VerticalAlignment.Center });
            stats.Children.Add(row);
        }
        var statsBox = new Border { Background = new SolidColorBrush(PanelBg), CornerRadius = new CornerRadius(16), Padding = new Thickness(24, 20, 24, 10), Child = stats };
        Grid.SetColumn(statsBox, 0);
        middle.Children.Add(statsBox);

        var notes = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        int shown = 0;
        void Note(string? text, string titleKey, Color color)
        {
            if (string.IsNullOrWhiteSpace(text) || shown >= 2) return;
            shown++;
            var block = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
            block.Children.Add(new TextBlock
            {
                Text = L.Get(titleKey).ToUpperInvariant(), FontFamily = body, FontSize = 17, FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(color), Margin = new Thickness(0, 0, 0, 4)
            });
            block.Children.Add(new TextBlock
            {
                Text = text, FontFamily = body, FontSize = 23, Foreground = new SolidColorBrush(Text), TextWrapping = TextWrapping.Wrap,
                MaxHeight = withRuiner ? 62 : 92, TextTrimming = TextTrimming.WordEllipsis, LineHeight = 30
            });
            notes.Children.Add(new Border
            {
                BorderBrush = new SolidColorBrush(color), BorderThickness = new Thickness(4, 0, 0, 0), Padding = new Thickness(18, 2, 0, 2), Child = block
            });
        }
        // главное — одна ошибка и одна цель; если ошибок нет — что получилось хорошо
        Note(d.Mistake, "pm_fix", Bad);
        Note(d.Goal, "pm_next_goal", Accent);
        Note(d.Good, "pm_good", Good);
        if (shown == 0)
            notes.Children.Add(new TextBlock { Text = L.Get("share_card_clean"), FontFamily = body, FontSize = 24, Foreground = new SolidColorBrush(Muted), TextWrapping = TextWrapping.Wrap });
        Grid.SetColumn(notes, 2);
        middle.Children.Add(notes);
        Grid.SetRow(middle, 1);
        layout.Children.Add(middle);

        // ---- 0.36: руинер матча — союзник, сыгравший хуже всех по цифрам OpenDota
        if (d.Ruiner is { Nobody: true })
        {
            var fair = new TextBlock { FontFamily = body, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            fair.Inlines.Add(new System.Windows.Documents.Run(L.Get("share_ruiner_nobody").ToUpperInvariant() + "   ")
            { FontSize = 17, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Good) });
            fair.Inlines.Add(new System.Windows.Documents.Run(L.Get("share_ruiner_nobody_hint")) { FontSize = 22, Foreground = new SolidColorBrush(Muted) });
            var fairBox = new Border
            {
                Background = new SolidColorBrush(PanelBg), CornerRadius = new CornerRadius(14), Padding = new Thickness(18, 14, 22, 14),
                BorderBrush = new SolidColorBrush(Good), BorderThickness = new Thickness(4, 0, 0, 0), Margin = new Thickness(0, 0, 0, 16), Child = fair
            };
            Grid.SetRow(fairBox, 2);
            layout.Children.Add(fairBox);
        }
        else if (d.Ruiner is { } ru)
        {
            var strip = new DockPanel { LastChildFill = true };
            if (ru.Portrait != null)
            {
                var pic = new Border
                {
                    Width = 58, Height = 58, CornerRadius = new CornerRadius(10), ClipToBounds = true, Margin = new Thickness(0, 0, 18, 0),
                    Background = new ImageBrush(ru.Portrait) { Stretch = Stretch.UniformToFill }
                };
                DockPanel.SetDock(pic, Dock.Left);
                strip.Children.Add(pic);
            }
            var kda = new TextBlock
            {
                Text = ru.Kda, FontFamily = headline, FontSize = 30, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Bad),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 0, 0)
            };
            DockPanel.SetDock(kda, Dock.Right);
            strip.Children.Add(kda);
            var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var first = new TextBlock { FontFamily = body, TextTrimming = TextTrimming.CharacterEllipsis };
            first.Inlines.Add(new System.Windows.Documents.Run(L.Get("share_ruiner_title").ToUpperInvariant() + "   ")
            { FontSize = 17, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Bad) });
            first.Inlines.Add(new System.Windows.Documents.Run(ru.Name) { FontSize = 26, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Text) });
            first.Inlines.Add(new System.Windows.Documents.Run("  ·  " + ru.HeroName) { FontSize = 22, Foreground = new SolidColorBrush(Muted) });
            who.Children.Add(first);
            if (ru.Reasons.Count > 0)
                who.Children.Add(new TextBlock
                {
                    Text = string.Join("  ·  ", ru.Reasons), FontFamily = body, FontSize = 19, Foreground = new SolidColorBrush(Muted),
                    TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0)
                });
            strip.Children.Add(who);
            var ruBox = new Border
            {
                Background = new SolidColorBrush(PanelBg), CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 10, 22, 10),
                BorderBrush = new SolidColorBrush(Bad), BorderThickness = new Thickness(4, 0, 0, 0), Margin = new Thickness(0, 0, 0, 16), Child = strip
            };
            Grid.SetRow(ruBox, 2);
            layout.Children.Add(ruBox);
        }

        // ---- подвал: логотип и адрес
        var foot = new DockPanel();
        var brand = new StackPanel { Orientation = Orientation.Horizontal };
        if (Mark() is ImageSource mark) brand.Children.Add(new Image { Source = mark, Width = 34, Height = 34, Margin = new Thickness(0, 0, 12, 0) });
        brand.Children.Add(new TextBlock { Text = "ROSHIQ", FontFamily = headline, FontSize = 26, FontWeight = FontWeights.Black, Foreground = new SolidColorBrush(Text), VerticalAlignment = VerticalAlignment.Center });
        bool newAch = d.Achievement is { NewName: not null };
        if (!newAch) brand.Children.Add(new TextBlock
        {
            Text = "  ·  " + L.Get("share_card_tagline"), FontFamily = body, FontSize = 19, Foreground = new SolidColorBrush(Muted), VerticalAlignment = VerticalAlignment.Center
        });
        if (d.Achievement is { } ach)
            brand.Children.Add(new TextBlock
            {
                Text = "  ·  " + L.Format("ach_card_level", ach.Level), FontFamily = body, FontSize = 19, FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(ach.Frame is AchievementTier ft ? AchievementsView.TierColor(ft) : Muted), VerticalAlignment = VerticalAlignment.Center
            });
        DockPanel.SetDock(brand, Dock.Left);
        foot.Children.Add(brand);
        var url = new TextBlock
        {
            Text = SiteUrl, FontFamily = body, FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Accent),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(url, Dock.Right);
        foot.Children.Add(url);
        // 0.38: ачивка, полученная в этом матче — плашка между подписью и адресом (подпись «помощник для Dota 2» тогда скрыта)
        if (d.Achievement is { NewName: { } newName, NewTier: AchievementTier nt })
        {
            var badge = new Border
            {
                Background = new SolidColorBrush(PanelBg), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 6, 16, 6),
                BorderBrush = new SolidColorBrush(AchievementsView.TierColor(nt)), BorderThickness = new Thickness(2),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 20, 0),
                Child = new TextBlock
                {
                    Text = "★ " + L.Format("ach_card_new", newName), FontFamily = body, FontSize = 19, FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(AchievementsView.TierColor(nt)), TextTrimming = TextTrimming.CharacterEllipsis
                }
            };
            foot.Children.Add(badge);
        }
        Grid.SetRow(foot, 3);
        layout.Children.Add(foot);

        root.Measure(new Size(Width, Height));
        root.Arrange(new Rect(0, 0, Width, Height));
        root.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)(Width * Scale), (int)(Height * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        bmp.Render(root);
        bmp.Freeze();
        return bmp;
    }

    /// <summary>
    /// 0.39: QR-код ссылки — светлая плашка с тёмными модулями (сканируется телефоном с экрана или со стрима).
    /// null, если код не построился: карточка тогда просто без него.
    /// </summary>
    public static FrameworkElement? QrCode(string text, double size)
    {
        try
        {
            using var gen = new QRCoder.QRCodeGenerator();
            using var data = gen.CreateQrCode(text, QRCoder.QRCodeGenerator.ECCLevel.L);
            var m = data.ModuleMatrix;
            int n = m.Count;
            // QRCoder добавляет пустые поля; рамку рисуем сами, поэтому берём только сам код (по угловым квадратам)
            int min = n, max = -1;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    if (m[y][x]) { min = Math.Min(min, Math.Min(x, y)); max = Math.Max(max, Math.Max(x, y)); }
            if (max < min) return null;
            int count = max - min + 1;
            const int pad = 2; // поле в модулях вокруг кода
            double cell = size / (count + pad * 2);
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                for (int y = 0; y < count; y++)
                    for (int x = 0; x < count; x++)
                    {
                        if (!m[y + min][x + min]) continue;
                        double l = (x + pad) * cell, t = (y + pad) * cell;
                        ctx.BeginFigure(new Point(l, t), true, true);
                        ctx.LineTo(new Point(l + cell, t), false, false);
                        ctx.LineTo(new Point(l + cell, t + cell), false, false);
                        ctx.LineTo(new Point(l, t + cell), false, false);
                    }
            }
            geo.Freeze();
            var path = new System.Windows.Shapes.Path { Data = geo, Fill = new SolidColorBrush(Bg) };
            RenderOptions.SetEdgeMode(path, EdgeMode.Aliased);
            return new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Text),
                Child = new Canvas { Width = size, Height = size, Children = { path } }
            };
        }
        catch (Exception ex)
        {
            Log.Warn("Карточка матча: QR-код не построился: " + ex.Message);
            return null;
        }
    }

    /// <summary>
    /// 0.39: открыть «Поделиться» в Telegram — выбор чата, в поле ввода ссылка на ROSHIQ и короткий текст.
    /// Саму картинку Telegram так передать не даёт, поэтому она заранее лежит в буфере обмена: Ctrl+V в выбранном чате.
    /// Сначала приложение Telegram (tg://), если его нет — t.me в браузере.
    /// </summary>
    public static bool OpenTelegram(Data d)
    {
        var text = Uri.EscapeDataString(Loc.Instance.Format("share_tg_text", d.HeroName));
        var url = Uri.EscapeDataString(SiteLink);
        foreach (var link in new[] { $"tg://msg_url?url={url}&text={text}", $"https://t.me/share/url?url={url}&text={text}" })
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link) { UseShellExecute = true });
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("Telegram не открылся (" + link.Split(':')[0] + "): " + ex.Message);
            }
        }
        return false;
    }

    /// <summary>Сохранить PNG в «Изображения\ROSHIQ» и вернуть путь.</summary>
    public static string Save(BitmapSource bmp, MatchRecord m)
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "ROSHIQ");
        Directory.CreateDirectory(dir);
        var hero = (m.HeroKey ?? "match").Replace("npc_dota_hero_", "", StringComparison.OrdinalIgnoreCase);
        var name = $"ROSHIQ {hero} {m.StartedUtc.ToLocalTime():yyyy-MM-dd HH-mm}.png";
        foreach (var ch in Path.GetInvalidFileNameChars()) name = name.Replace(ch, '-');
        var path = Path.Combine(dir, name);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using (var fs = File.Create(path)) encoder.Save(fs);
        return path;
    }

    /// <summary>Скопировать картинку в буфер обмена (вставка Ctrl+V в Discord и Telegram). false — буфер занят другой программой.</summary>
    public static bool Copy(BitmapSource bmp)
    {
        for (int i = 0; i < 3; i++)
        {
            try { Clipboard.SetImage(bmp); return true; }
            catch (System.Runtime.InteropServices.COMException) { System.Threading.Thread.Sleep(80); }
        }
        return false;
    }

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
            Log.Warn("Карточка матча: нет логотипа: " + ex.Message);
            return null;
        }
    }
}
