using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Localization;
using Roshiq.Core.Models;
using Roshiq.Overlay;
using Roshiq.Recommendations;

namespace Roshiq.App.Views;

/// <summary>История: разбор матча через OpenDota и закономерности по всем играм.</summary>
public partial class HistoryView
{
    private bool _reviewBusy;

    // ------------------------------------------------------------------ разбор одного матча

    private void ShowOdReview(MatchRecord m)
    {
        var L = Loc.Instance;
        OdReviewPanel.Children.Clear();
        // 0.21.1: сравнение с игроками на герое по записи матча (без Steam и без разбора OpenDota);
        // если разбор OpenDota есть и в нём своё сравнение — показывается оно, а это не дублируем
        var odReview = m.MatchId != null && m.MatchId.All(char.IsDigit) ? App.Host.Reviews.Get(m.MatchId) : null;
        if (odReview == null || odReview.Benchmarks.Count == 0) _ = ShowHeroComparisonAsync(m);
        if (m.MatchId == null || !m.MatchId.All(char.IsDigit)) return;

        OdReviewPanel.Children.Add(new TextBlock
        {
            Style = (Style)FindResource("Eyebrow"),
            Text = L.Get("review_title"),
            Margin = new Thickness(0, 4, 0, 6)
        });
        var review = App.Host.Reviews.Get(m.MatchId);
        if (review == null)
        {
            OdReviewPanel.Children.Add(Ui.Text(App.Host.SteamAccount == null ? L.Get("review_need_steam") : L.Get("review_none"), "MutedText"));
            if (App.Host.SteamAccount != null) OdReviewPanel.Children.Add(ReviewButton(m, L.Get("review_run")));
            return;
        }

        // 0.25.0: сводка матча — все десять игроков, как на STRATZ
        if (review.Players.Count >= 2)
            OdReviewPanel.Children.Add(Scoreboard(review, L));
        else
            OdReviewPanel.Children.Add(Ui.Text(L.Get("score_old"), "MutedText", 0));

        // главные выводы
        foreach (var ins in review.Top)
            OdReviewPanel.Children.Add(InsightLine(ins, L));
        if (review.Insights.Count == 0)
            OdReviewPanel.Children.Add(Ui.Text(L.Get(review.Parsed ? "review_no_insights" : "review_not_parsed"), "MutedText"));

        // 0.26.0: ИИ объясняет ошибки словами (модель в облаке, на компьютер ничего не ставится)
        OdReviewPanel.Children.Add(AiCard(review, L));

        // сравнение с игроками на герое
        if (review.Benchmarks.Count > 0)
        {
            var benchTitle = new StackPanel { Orientation = Orientation.Horizontal };
            benchTitle.Children.Add(SubTitle(L.Get("review_bench")));
            benchTitle.Children.Add(new HelpTip { Text = L.Get("help_bench"), Margin = new Thickness(6, 8, 0, 0) });
            OdReviewPanel.Children.Add(benchTitle);
            int bars = 0;
            OdReviewPanel.Children.Add(BenchmarkLegend(L));
            foreach (var b in review.Benchmarks.OrderBy(b => b.Pct))
                OdReviewPanel.Children.Add(BenchmarkBar(b, L, bars++));
        }

        // линия
        if (review.LastHits10 != null || review.LaneEfficiency != null)
        {
            OdReviewPanel.Children.Add(SubTitle(L.Get("review_lane")));
            var parts = new List<string>();
            if (review.LastHits10 is int lh) parts.Add(L.Format("review_lane_lh", lh, review.Denies10 ?? 0));
            if (review.LastHits10Target is int t) parts.Add(L.Format("review_lane_target", t));
            if (review.LaneEfficiency is double eff) parts.Add(L.Format("review_lane_eff", eff.ToString("0")));
            OdReviewPanel.Children.Add(Ui.Text(string.Join(" · ", parts)));
        }

        // тайминги предметов
        if (review.Items.Count > 0)
        {
            OdReviewPanel.Children.Add(SubTitle(L.Get("review_items")));
            int i = 1;
            foreach (var it in review.Items)
            {
                var name = App.Host.Database.FindItem(it.ItemKey)?.Name ?? it.ItemKey;
                string detail = it.Norm is int n
                    ? L.Format("review_item_norm", GameTimers.Clock(n)) + " · " + Delta(it.Yours - n)
                    : L.Get("review_item_no_norm");
                OdReviewPanel.Children.Add(Ui.Numbered(i++, name, detail, GameTimers.Clock(it.Yours), Ui.ItemIcon(it.ItemKey)));
            }
        }

        // кто убивал
        if (review.Killers.Count > 0)
        {
            OdReviewPanel.Children.Add(SubTitle(L.Get("review_killers")));
            var wrap = new WrapPanel();
            foreach (var k in review.Killers.Take(5))
            {
                var hero = App.Host.Database.FindHero(k.HeroId);
                var stack = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 6) };
                if (hero != null) stack.Children.Add(Ui.Portrait(hero, 44));
                stack.Children.Add(new TextBlock
                {
                    Text = (hero?.Name ?? "?") + " ×" + k.Count, Style = (Style)FindResource("Value"),
                    VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0)
                });
                wrap.Children.Add(stack);
            }
            OdReviewPanel.Children.Add(wrap);
        }

        // 0.22.0: ход матча — перевес по золоту и опыту + эпизоды по записи
        if (review.GoldAdv.Count > 2)
        {
            var title = new StackPanel { Orientation = Orientation.Horizontal };
            title.Children.Add(SubTitle(L.Get("review_timeline")));
            title.Children.Add(new HelpTip { Text = L.Get("review_timeline_help"), Margin = new Thickness(6, 8, 0, 0) });
            OdReviewPanel.Children.Add(title);
            OdReviewPanel.Children.Add(AdvantageChart(review, L));
            // сначала ключевые эпизоды (до 12), остальное — по кнопке: стена из 40 строк не читается
            var key = MatchTimeline.Key(review.Timeline);
            var list = new StackPanel();
            foreach (var e in key) list.Children.Add(TimelineLine(e, L));
            OdReviewPanel.Children.Add(list);
            if (review.Timeline.Count > key.Count)
            {
                var more = new Button
                {
                    Content = L.Format("review_timeline_all", review.Timeline.Count), Style = (Style)FindResource("GhostButton"),
                    HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0)
                };
                more.Click += (_, _) =>
                {
                    list.Children.Clear();
                    foreach (var e in review.Timeline) list.Children.Add(TimelineLine(e, L));
                    more.Visibility = Visibility.Collapsed;
                };
                OdReviewPanel.Children.Add(more);
            }
            if (review.Timeline.Count == 0)
                OdReviewPanel.Children.Add(Ui.Text(L.Get("review_timeline_empty"), "MutedText"));
        }
        else if (review.Parsed)
            OdReviewPanel.Children.Add(Ui.Text(L.Get("review_timeline_old"), "MutedText", 6));

        // варды
        if (review.Observers.Count > 0)
        {
            OdReviewPanel.Children.Add(SubTitle(L.Get("review_wards")));
            var points = review.Observers.Select(w => new MiniMap.Point2(w.X, w.Y,
                w.Dewarded ? Ui.Res("Red") : w.Lifetime is int life && life < 200 ? Ui.Res("Warning") : Ui.Res("Accent"),
                GameTimers.Clock(w.Placed) + (w.Lifetime is int l ? " · " + GameTimers.Clock(l) : "") + (w.Dewarded ? " · " + L.Get("review_dewarded") : "")));
            OdReviewPanel.Children.Add(MiniMap.Create(points, 220));
            int dewarded = review.Observers.Count(w => w.Dewarded);
            OdReviewPanel.Children.Add(Ui.Text(L.Format("review_wards_line", review.Observers.Count, review.Sentries, dewarded,
                review.ObserverAvgLife is double avg ? GameTimers.Clock((int)avg) : "—"), "MutedText", 6));
        }

        OdReviewPanel.Children.Add(ReviewButton(m, L.Get("review_refresh")));
    }

    /// <summary>
    /// График перевеса вашей команды: золото — заливка (выше нуля — цвет акцента, ниже — красный), опыт — тонкая линия.
    /// Отметки снизу — ваши смерти (красные — без размена).
    /// </summary>
    internal static FrameworkElement AdvantageChart(MatchReview r, Loc L)
    {
        const double W = 560, H = 140, padL = 44, padB = 18, padT = 8;
        double plotW = W - padL - 6, plotH = H - padB - padT;
        var gold = r.GoldAdv;
        var xp = r.XpAdv;
        int n = gold.Count;
        double max = Math.Max(1000, Math.Max(gold.Select(Math.Abs).DefaultIfEmpty(0).Max(), xp.Select(Math.Abs).DefaultIfEmpty(0).Max()));
        max = Math.Ceiling(max / 5000.0) * 5000;
        double X(double minute) => padL + plotW * minute / Math.Max(1, n - 1);
        double Y(double v) => padT + plotH / 2 - v / max * (plotH / 2);
        var canvas = new Canvas { Width = W, Height = H };

        Polygon Area(Func<int, double> clamp, Brush brush)
        {
            var poly = new Polygon { Fill = brush, Opacity = 0.35 };
            poly.Points.Add(new Point(X(0), Y(0)));
            for (int i = 0; i < n; i++) poly.Points.Add(new Point(X(i), Y(clamp(gold[i]))));
            poly.Points.Add(new Point(X(n - 1), Y(0)));
            return poly;
        }
        canvas.Children.Add(Area(v => Math.Max(0, v), Ui.Res("Accent")));
        canvas.Children.Add(Area(v => Math.Min(0, v), Ui.Res("Red")));
        var goldLine = new Polyline { Stroke = Ui.Res("Text"), StrokeThickness = 1.6 };
        for (int i = 0; i < n; i++) goldLine.Points.Add(new Point(X(i), Y(gold[i])));
        canvas.Children.Add(goldLine);
        if (xp.Count == n)
        {
            var xpLine = new Polyline { Stroke = Ui.Res("Muted"), StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 3, 2 } };
            for (int i = 0; i < n; i++) xpLine.Points.Add(new Point(X(i), Y(xp[i])));
            canvas.Children.Add(xpLine);
        }
        // ось нуля и подписи
        canvas.Children.Add(new Line { X1 = padL, X2 = W - 6, Y1 = Y(0), Y2 = Y(0), Stroke = Ui.Res("Line"), StrokeThickness = 1 });
        void AddLabel(string text, double x, double y, bool right = false)
        {
            var tb = new TextBlock { Text = text, FontSize = 10.5, Foreground = Ui.Res("Muted") };
            tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(tb, right ? x - tb.DesiredSize.Width : x);
            Canvas.SetTop(tb, y - tb.DesiredSize.Height / 2);
            canvas.Children.Add(tb);
        }
        string K(double v) => (v > 0 ? "+" : v < 0 ? "−" : "") + (Math.Abs(v) / 1000).ToString("0.#", CultureInfo.InvariantCulture) + "k";
        AddLabel(K(max), padL - 6, Y(max), right: true);
        AddLabel("0", padL - 6, Y(0), right: true);
        AddLabel(K(-max), padL - 6, Y(-max), right: true);
        for (int m = 0; m < n; m += 10)
            AddLabel(m + ":00", X(m) - 10, H - padB / 2);
        // смерти
        foreach (var e in r.Timeline.Where(e => e.Kind == "death"))
        {
            double x = X(e.Time / 60.0);
            canvas.Children.Add(new Line
            {
                X1 = x, X2 = x, Y1 = H - padB - 8, Y2 = H - padB,
                Stroke = e.Severity < 0 ? Ui.Res("Red") : Ui.Res("Muted"), StrokeThickness = 2
            });
        }
        // 0.23.1: график открывается слева направо — как будто матч проигрывается заново
        Motion.Wipe(canvas, W, H, 100, 1200);
        var legend = new TextBlock { Text = L.Get("review_chart_legend"), Style = (Style)Application.Current.FindResource("MutedText"), FontSize = 11.5, Margin = new Thickness(0, 2, 0, 8), TextWrapping = TextWrapping.Wrap };
        var box = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = W };
        box.Children.Add(new Viewbox { Child = canvas, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly });
        box.Children.Add(legend);
        return box;
    }

    /// <summary>Строка хода матча: «13:40 · Смерть от Lion — без размена».</summary>
    private static FrameworkElement TimelineLine(TimelineEvent e, Loc L)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var time = new TextBlock
        {
            Text = GameTimers.Clock(e.Time), Width = 48, FontFamily = (FontFamily)Application.Current.FindResource("MonoFont"),
            Foreground = e.Severity < 0 ? Ui.Res("Red") : e.Severity > 0 ? Ui.Res("Accent") : Ui.Res("Muted"), FontSize = 12.5
        };
        DockPanel.SetDock(time, Dock.Left);
        row.Children.Add(time);
        row.Children.Add(new TextBlock { Text = e.Text(L.Language), Foreground = Ui.Res("Text"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap });
        return row;
    }

    private FrameworkElement ReviewButton(MatchRecord m, string text)
    {
        var status = new TextBlock { Style = (Style)FindResource("MutedText"), Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
        var button = new Button
        {
            Content = text.ToUpperInvariant(), Style = (Style)FindResource("GhostButton"),
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0), IsEnabled = !_reviewBusy
        };
        button.Click += async (_, _) =>
        {
            _reviewBusy = true;
            button.IsEnabled = false;
            status.Text = Loc.T("review_loading");
            try
            {
                var (review, message) = await App.Host.ReviewMatchAsync(m.MatchId!, m.Position, requestParse: true);
                if (review != null && _selected?.Id == m.Id) { ShowMatch(m); return; }
                status.Text = message ?? "";
            }
            finally
            {
                _reviewBusy = false;
                button.IsEnabled = true;
            }
        };
        var panel = new StackPanel();
        panel.Children.Add(button);
        panel.Children.Add(status);
        return panel;
    }

    private static AiExplainClient? _ai;

    /// <summary>0.26.0: «Где была ошибка — объяснение ИИ»: кнопка, ответ нейросети и пометка, что она может ошибаться.</summary>
    private FrameworkElement AiCard(MatchReview review, Loc L)
    {
        var panel = new StackPanel();
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(SubTitle(L.Get("ai_title")));
        title.Children.Add(new HelpTip { Text = L.Get("ai_help"), Margin = new Thickness(6, 8, 0, 0) });
        panel.Children.Add(title);
        var body = new StackPanel();
        panel.Children.Add(body);

        void ShowText(string text)
        {
            body.Children.Clear();
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim().Replace("**", "");
                if (line.Length == 0) continue;
                bool bullet = line.StartsWith("- ") || line.StartsWith("• ") || line.StartsWith("* ");
                if (bullet) line = "•  " + line[2..].Trim();
                else line = line.TrimStart('#', ' ');
                var tb = Ui.Text(line, "Value", 3);
                tb.FontWeight = FontWeights.Normal;
                tb.Foreground = Ui.Res("Text");
                if (bullet) tb.Margin = new Thickness(8, 3, 0, 0);
                body.Children.Add(tb);
            }
            body.Children.Add(Ui.Text(L.Get("ai_note"), "MutedText", 8));
        }

        var status = new TextBlock { Style = (Style)FindResource("MutedText"), Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
        bool hasText = !string.IsNullOrWhiteSpace(review.AiText) && review.AiLang == L.Language;
        if (hasText) ShowText(review.AiText!);
        else body.Children.Add(Ui.Text(L.Get("ai_intro"), "MutedText"));

        // 0.33.2: «Разобрать заново» — ответ ИИ больше не застывает навсегда: новый разбор с учётом свежей истории
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        var button = new Button
        {
            Content = L.Get(hasText ? "ai_rerun" : "ai_run").ToUpperInvariant(), Style = (Style)FindResource("GhostButton"),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        actions.Children.Add(button);
        if (hasText) actions.Children.Add(new HelpTip { Text = L.Get("ai_rerun_help"), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        button.Click += async (_, _) =>
        {
            if (!App.Host.Settings.Current.Data.AllowOnlineStats)
            {
                status.Text = L.Get("ai_need_network");
                return;
            }
            bool fresh = !string.IsNullOrWhiteSpace(review.AiText) && review.AiLang == L.Language;
            button.IsEnabled = false;
            try
            {
                _ai ??= new AiExplainClient(Services.AppUpdater.CurrentVersion.ToString(3));
                var facts = MatchAiFacts.Build(review,
                    id => App.Host.Database.FindHero(id)?.Name ?? "?",
                    key => App.Host.Database.FindItem(key)?.Name ?? key);
                // 0.26.1: урезанная копия матча — из неё сервер считает линию, соперников, время мёртвым и т. п.
                System.Text.Json.Nodes.JsonObject? od = null;
                int? slot = null;
                if (App.Host.SteamAccount is long account && long.TryParse(review.MatchId, NumberStyles.None, CultureInfo.InvariantCulture, out var mid))
                {
                    try
                    {
                        using var client = new Roshiq.Data.OpenDotaClient(App.Host.Settings.Current.Data.OpenDotaApiKey);
                        (od, slot) = await client.GetMatchSliceAsync(mid, account, CancellationToken.None);
                    }
                    catch (Exception ex) { Log.Warn("ИИ-объяснение: матч из OpenDota не получен: " + ex.Message); }
                }
                // 0.33.2: прошлые матчи, сыгранные без ROSHIQ, дополняются подробной записью OpenDota (линия, роль)
                var history = await EnrichPastMatchesAsync(review, status, L);
                status.Text = L.Get("ai_wait");
                // 0.33.0: история игрока — обычные цифры, повторяющиеся ошибки, цель и прошлые задания ИИ (без личных данных)
                IReadOnlyDictionary<string, object?>? coach = null;
                try
                {
                    var goal = App.Host.Goals.Active;
                    string? goalItem = goal?.ItemKey is string gk ? App.Host.Database.FindItem(gk)?.Name ?? gk : null;
                    var reviews = App.Host.Reviews;
                    coach = await Task.Run(() => CoachContext.Build(review, history, reviews.Get, goal, _ => goalItem ?? "?"));
                    if (coach != null)
                        Log.Info($"ИИ-тренер: выжимка истории {CoachContext.ToJson(coach).Length} символов, разделы: {string.Join(", ", coach.Keys)}");
                    else Log.Info("ИИ-тренер: истории для сравнения нет");
                }
                catch (Exception ex) { Log.Warn("ИИ-объяснение: история игрока не собрана: " + ex.Message); }
                var (text, error) = await _ai.ExplainAsync(review, facts, L.Language, CancellationToken.None, od, slot, coach, fresh);
                if (text != null)
                {
                    review.AiText = text;
                    review.AiLang = L.Language;
                    ShowText(text);
                    button.Content = L.Get("ai_rerun").ToUpperInvariant();
                    status.Text = "";
                    App.Host.Reviews.Save(review);
                    Log.Info($"ИИ-объяснение матча {review.MatchId}: {(fresh ? "разобран заново" : "получено")}, {text.Length} символов");
                }
                else status.Text = error ?? "";
            }
            catch (Exception ex)
            {
                Log.Warn("ИИ-объяснение: " + ex.Message);
                status.Text = L.Get("ai_err");
            }
            button.IsEnabled = true;
        };
        panel.Children.Add(actions);
        panel.Children.Add(status);
        return panel;
    }

    /// <summary>
    /// 0.33.2: дополнить до <see cref="MatchEnrichment.MaxPerRun"/> прошлых матчей без записи ROSHIQ подробными данными
    /// OpenDota и вернуть обновлённую историю. Ошибки сети не мешают разбору — тогда сравнение идёт по тому, что есть.
    /// </summary>
    private async Task<IReadOnlyList<MatchRecord>> EnrichPastMatchesAsync(MatchReview review, TextBlock status, Loc L)
    {
        var history = _all;
        if (App.Host.SteamAccount is not long account) return history;
        var todo = MatchEnrichment.Pick(review, history, DateTime.UtcNow);
        if (todo.Count == 0) return history;
        status.Text = L.Format("ai_history", todo.Count);
        var updated = new List<MatchRecord>();
        int parsed = 0, requested = 0;
        try
        {
            using var client = new Roshiq.Data.OpenDotaClient(App.Host.Settings.Current.Data.OpenDotaApiKey);
            foreach (var m in todo)
            {
                if (!long.TryParse(m.MatchId, NumberStyles.None, CultureInfo.InvariantCulture, out var id)) continue;
                try
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                    var d = await client.GetMatchAsync(id, account, App.Host.HeroNpcName, cts.Token);
                    if (d == null) continue;
                    var rec = MatchEnrichment.Apply(m, d, DateTime.UtcNow);
                    if (rec.DetailParsed) parsed++;
                    else if (rec.DetailAttempts < MatchEnrichment.MaxAttempts && await client.RequestParseAsync(id, cts.Token))
                        requested++;   // к следующему разбору запись, скорее всего, уже будет готова
                    updated.Add(rec);
                }
                catch (Exception ex) { Log.Warn($"ИИ-тренер: матч {m.MatchId} из OpenDota не получен: {ex.Message}"); }
            }
        }
        catch (Exception ex) { Log.Warn("ИИ-тренер: OpenDota недоступен: " + ex.Message); }
        if (updated.Count == 0) return history;
        int saved = App.Host.History.SaveMany(updated, notify: false);
        Log.Info($"ИИ-тренер: прошлых матчей дополнено {saved} (подробная запись есть у {parsed} из {todo.Count}, попросили OpenDota разобрать ещё {requested})");
        var byId = updated.ToDictionary(r => r.Id);
        var merged = history.Select(m => byId.TryGetValue(m.Id, out var r) ? r : m).ToList();
        if (ReferenceEquals(_all, history)) _all = merged;   // без перестройки экрана, но и без повторной загрузки тех же матчей
        return merged;
    }

    private async Task ShowHeroComparisonAsync(MatchRecord m)
    {
        var (rows, score) = await App.Host.CompareMatchAsync(m);
        if (rows.Count == 0 || !ReferenceEquals(_selected, m)) return;
        var L = Loc.Instance;
        var panel = new StackPanel();
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(SubTitle(L.Get("review_bench")));
        title.Children.Add(new HelpTip { Text = L.Get("bench_note"), Margin = new Thickness(6, 8, 0, 0) });
        panel.Children.Add(title);
        if (score is int s) panel.Children.Add(ScoreLine(s, L));
        int n = 0;
        panel.Children.Add(BenchmarkLegend(L));
        foreach (var b in HeroComparison.ToBenchmarks(rows).OrderBy(b => b.Pct)) panel.Children.Add(BenchmarkBar(b, L, n++));
        OdReviewPanel.Children.Insert(0, panel);
    }

    /// <summary>Оценка матча крупной цифрой: «64 из 100 · средний матч» и как она считается.</summary>
    internal static FrameworkElement ScoreLine(int score, Loc L)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        var value = new TextBlock { Text = score.ToString(CultureInfo.InvariantCulture), Style = (Style)Application.Current.FindResource("BigValue"), FontSize = 30, VerticalAlignment = VerticalAlignment.Bottom };
        row.Children.Add(value);
        Motion.CountUp(value, score, "0", "", 800);
        row.Children.Add(new TextBlock { Text = L.Get("score_of100"), Style = (Style)Application.Current.FindResource("MutedText"), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(4, 0, 12, 5) });
        row.Children.Add(new TextBlock { Text = L.Get(HeroComparison.ScoreVerdictKey(score)), Style = (Style)Application.Current.FindResource("MutedText"), Foreground = Ui.Res("Text"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 5) });
        row.Children.Add(new HelpTip { Text = L.Get("score_help"), Margin = new Thickness(6, 0, 0, 7), VerticalAlignment = VerticalAlignment.Bottom });
        return row;
    }

    private TextBlock SubTitle(string text) => new()
    {
        Text = text, Style = (Style)FindResource("MutedText"), FontWeight = FontWeights.SemiBold,
        Foreground = Ui.Res("Text"), Margin = new Thickness(0, 12, 0, 4)
    };

    private static FrameworkElement InsightLine(Insight ins, Loc L)
    {
        var dock = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        var icon = new Icon
        {
            Glyph = Ui.Glyph(ins.Severity < 0 ? "I.Alert" : "I.Spark"), Size = 15,
            Brush = Ui.Res(ins.Severity <= -2 ? "Red" : ins.Severity < 0 ? "Warning" : "Accent"),
            Margin = new Thickness(0, 2, 10, 0), VerticalAlignment = VerticalAlignment.Top
        };
        DockPanel.SetDock(icon, Dock.Left);
        dock.Children.Add(icon);
        dock.Children.Add(new TextBlock { Text = ins.Text(L.Language), TextWrapping = TextWrapping.Wrap, Foreground = Ui.Res("Text") });
        return dock;
    }

    /// <summary>
    /// 0.33.3: полоса «от среднего игрока»: центр шкалы — средний игрок на этом герое (50%), влево — хуже, вправо — лучше,
    /// длина — насколько. Справа отклонение от среднего (+47 / −27), точный процент и значение — во всплывающей подсказке.
    /// </summary>
    /// <param name="index">Порядковый номер полоски: полоски вырастают по очереди (0.23.1).</param>
    internal static FrameworkElement BenchmarkBar(Roshiq.Data.Benchmark b, Loc L, int index = 0)
    {
        var (ru, en) = MatchReviewBuilder.BenchmarkNames[b.Key];
        int pct = (int)Math.Round(b.Pct * 100);
        int delta = pct - 50;
        var brush = Ui.Res(b.Pct < 0.3 ? "Red" : b.Pct < 0.5 ? "Warning" : "Accent");
        var grid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(155) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        grid.Children.Add(new TextBlock
        {
            Text = L.Language == Roshiq.Core.Models.Language.English ? en : ru, Foreground = Ui.Res("Muted"),
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
        });

        var track = new Grid { Height = 10, VerticalAlignment = VerticalAlignment.Center };
        track.Children.Add(new Border { CornerRadius = new CornerRadius(5), Background = Ui.Res("Panel3") });
        var fill = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = brush, HorizontalAlignment = HorizontalAlignment.Left };
        track.Children.Add(fill);
        // средний игрок — тонкая риска по центру, чуть выше и ниже полосы
        var center = new Border { Width = 1, Margin = new Thickness(0, -3, 0, -3), Background = Ui.Res("Muted"), Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Left };
        track.Children.Add(center);
        track.SizeChanged += (_, e) =>
        {
            double half = e.NewSize.Width / 2, w = Math.Max(3, half * Math.Abs(delta) / 50.0);
            center.Margin = new Thickness(half, -3, 0, -3);
            fill.Width = w;
            fill.Margin = new Thickness(delta >= 0 ? half : half - w, 0, 0, 0);
        };
        Motion.Grow(fill, 150 + index * 90, 750);
        if (delta < 0) fill.RenderTransformOrigin = new Point(1, 0.5);   // отрицательные растут от центра влево
        Grid.SetColumn(track, 1);
        grid.Children.Add(track);

        var label = new TextBlock
        {
            Text = delta > 0 ? "+" + delta.ToString(CultureInfo.InvariantCulture) : delta < 0 ? "\u2212" + (-delta).ToString(CultureInfo.InvariantCulture) : "0",
            Foreground = brush, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(label, 2);
        grid.Children.Add(label);
        grid.ToolTip = L.Format("review_bench_pct", pct).Replace("\n", " ") + " · "
                       + b.Raw.ToString(b.Raw >= 100 ? "0" : "0.##", CultureInfo.InvariantCulture);
        return grid;
    }

    /// <summary>0.33.3: подпись над полосами: «хуже ← средний игрок → лучше».</summary>
    internal static FrameworkElement BenchmarkLegend(Loc L)
    {
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(155) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        TextBlock T(string key, HorizontalAlignment a) => new()
        {
            Text = L.Get(key), Foreground = Ui.Res("Muted"), FontSize = 11, HorizontalAlignment = a
        };
        var scale = new Grid();
        scale.Children.Add(T("bench_worse", HorizontalAlignment.Left));
        scale.Children.Add(T("bench_avg", HorizontalAlignment.Center));
        scale.Children.Add(T("bench_better", HorizontalAlignment.Right));
        Grid.SetColumn(scale, 1);
        grid.Children.Add(scale);
        return grid;
    }

    // ------------------------------------------------------------------ закономерности, матчапы, карта смертей

    private void ShowPatterns(IReadOnlyList<MatchRecord> all)
    {
        var L = Loc.Instance;
        PatternsPanel.Children.Clear();
        var insights = Patterns.Insights(all);
        foreach (var ins in insights.Take(4)) PatternsPanel.Children.Add(InsightLine(ins, L));
        if (insights.Count == 0)
            PatternsPanel.Children.Add(Ui.Text(L.Get(all.Count(m => m.Result != MatchResult.Unknown) < 10 ? "pattern_need_more" : "pattern_none"), "MutedText"));
        PatternsPanel.Children.Add(SubTitle(L.Get("pattern_by_duration")));
        foreach (var b in Patterns.ByDuration(all).Where(b => b.Games > 0))
            PatternsPanel.Children.Add(Ui.Row(L.Language == Roshiq.Core.Models.Language.English ? b.En : b.Ru, L.Format("pattern_games", b.Games), b.WinRate.ToString("P0"),
                b.WinRate >= 0.5 ? "Accent" : "Warning"));

        MatchupsPanel.Children.Clear();
        if (App.Host.SteamAccount == null)
            MatchupsPanel.Children.Add(Ui.Text(L.Get("review_need_steam"), "MutedText"));
        else
        {
            var worst = App.Host.PlayerHeroes.WorstMatchups();
            if (worst.Count == 0) MatchupsPanel.Children.Add(Ui.Text(L.Get(App.Host.PlayerHeroes.Count == 0 ? "matchups_no_data" : "matchups_none"), "MutedText"));
            foreach (var w in worst)
            {
                var hero = App.Host.Database.FindHero(w.HeroId);
                var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                if (hero != null)
                {
                    var pic = Ui.Portrait(hero, 44);
                    pic.Margin = new Thickness(0, 0, 10, 0);
                    DockPanel.SetDock(pic, Dock.Left);
                    row.Children.Add(pic);
                }
                var badge = new TextBlock { Text = w.AgainstWinRate.ToString("P0"), Foreground = Ui.Res("Red"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(badge, Dock.Right);
                row.Children.Add(badge);
                row.Children.Add(new TextBlock
                {
                    Text = (hero?.Name ?? "?") + " · " + L.Format("pattern_games", w.AgainstGames), Foreground = Ui.Res("Text"),
                    VerticalAlignment = VerticalAlignment.Center
                });
                MatchupsPanel.Children.Add(row);
            }
        }

        _deathMapSource = all;
        ShowDeathMap();
    }

    // ------------------------------------------------------------------ карта смертей

    private IReadOnlyList<MatchRecord> _deathMapSource = Array.Empty<MatchRecord>();
    private int _deathPhase;          // 0 — все, 1 — до 10:00, 2 — 10–30, 3 — после 30
    private bool _deathMapDimmed;
    private int _deathHero;           // 0 — все герои

    private static bool InPhase(int clock, int phase) => phase switch
    {
        1 => GamePhases.Of(clock) == GamePhase.Lane,
        2 => GamePhases.Of(clock) == GamePhase.Mid,
        3 => GamePhases.Of(clock) == GamePhase.Late,
        _ => true
    };

    private void ShowDeathMap()
    {
        var L = Loc.Instance;
        DeathMapPanel.Children.Clear();
        DeathMapFilters.Children.Clear();
        var gsi = _deathMapSource.Where(m => m.FromGsi).Take(50).ToList();
        var all = gsi.SelectMany(m => m.DeathEvents.Where(d => d.X != null && d.Y != null).Select(d => (m, d))).ToList();
        if (all.Count == 0)
        {
            DeathMapPanel.Children.Add(Ui.Text(L.Get("deathmap_none"), "MutedText"));
            return;
        }

        // фильтры: фаза игры и герой
        string[] phases = { "deathmap_all", "deathmap_early", "deathmap_mid", "deathmap_late" };
        for (int i = 0; i < phases.Length; i++)
        {
            int phase = i;
            var rb = new RadioButton
            {
                Content = L.Get(phases[i]), Style = (Style)FindResource("Segment"), GroupName = "DeathPhase",
                IsChecked = _deathPhase == i, Margin = new Thickness(0, 0, 6, 6)
            };
            rb.Checked += (_, _) => { if (_deathPhase != phase) { _deathPhase = phase; ShowDeathMap(); } };
            DeathMapFilters.Children.Add(rb);
        }
        var heroBox = new ComboBox { Width = 190, Margin = new Thickness(12, 0, 0, 6), ToolTip = L.Get("cmp_hero") };
        Ui.HeroTemplate(heroBox);
        heroBox.Items.Add(new Choice<int>(0, L.Get("cmp_all_heroes")));
        foreach (var g in all.GroupBy(x => x.m.HeroId).OrderByDescending(g => g.Count()))
            if (App.Host.Database.FindHero(g.Key) is { } h)
                heroBox.Items.Add(new Choice<int>(g.Key, $"{h.DisplayName(L.Language)} ({g.Count()})") { Icon = Roshiq.App.Services.HeroArt.Portrait(h.Key) });
        heroBox.SelectedItem = heroBox.Items.OfType<Choice<int>>().FirstOrDefault(c => c.Value == _deathHero) ?? heroBox.Items[0];
        heroBox.SelectionChanged += (_, _) =>
        {
            if (Ui.TryValue<int>(heroBox, out var id) && id != _deathHero) { _deathHero = id; ShowDeathMap(); }
        };
        DeathMapFilters.Children.Add(heroBox);
        var dim = new CheckBox
        {
            Content = L.Get("deathmap_dim_background"), IsChecked = _deathMapDimmed,
            Margin = new Thickness(12, 3, 0, 6), VerticalAlignment = VerticalAlignment.Center
        };
        dim.Checked += (_, _) => { _deathMapDimmed = true; ShowDeathMap(); };
        dim.Unchecked += (_, _) => { _deathMapDimmed = false; ShowDeathMap(); };
        DeathMapFilters.Children.Add(dim);

        var deaths = all.Where(x => InPhase(x.d.Clock, _deathPhase) && (_deathHero == 0 || x.m.HeroId == _deathHero)).ToList();
        var points = deaths.Select(x =>
        {
            var (px, py) = MiniMap.FromWorld(x.d.X!.Value, x.d.Y!.Value);
            var tip = $"{GameTimers.Clock(x.d.Clock)} · {App.Host.Database.FindHero(x.m.HeroId)?.Name ?? "?"} · {x.m.StartedUtc.ToLocalTime():dd.MM}"
                      + (x.d.GoldAtRisk > 0 ? " · " + L.Format("bd_gold", x.d.GoldAtRisk) : "")
                      + (!x.d.HadTeleport ? " · " + L.Get("deathmap_no_tp") : "");
            return new MiniMap.Point2(px, py, MiniMap.DeathPhaseBrush(GamePhases.Of(x.d.Clock)), tip);
        }).ToList();

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(MiniMap.Create(points, 340, heat: true, labels: true, distinctMarkers: true, dimBackground: _deathMapDimmed));

        var side = new StackPanel { Margin = new Thickness(24, 0, 0, 0) };
        Grid.SetColumn(side, 1);
        grid.Children.Add(side);
        var sum = MapZones.Summarize(deaths.Select(x => (x.m, x.d)));
        side.Children.Add(new TextBlock
        {
            Text = L.Format("deathmap_line", sum.Total, sum.Matches), FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"),
            Margin = new Thickness(0, 0, 0, 8)
        });
        if (sum.Total == 0) side.Children.Add(Ui.Text(L.Get("deathmap_filter_none"), "MutedText"));
        else
        {
            // по зонам: полоса доли и число
            foreach (var z in sum.Zones)
            {
                var (ru, en) = MapZones.Name(z.Zone);
                var head = new DockPanel();
                var count = new TextBlock { Text = $"{z.Count} · {(int)Math.Round(z.Share * 100)}%", Foreground = Ui.Res("Muted") };
                DockPanel.SetDock(count, Dock.Right);
                head.Children.Add(count);
                head.Children.Add(new TextBlock { Text = L.Language == Roshiq.Core.Models.Language.English ? en : ru, Foreground = Ui.Res("Text") });
                var bar = new Grid { Height = 6, Margin = new Thickness(0, 3, 0, 8) };
                bar.Children.Add(new Border { Background = Ui.Res("Panel3"), CornerRadius = new CornerRadius(3) });
                var fill = new Border
                {
                    Background = Ui.Res(z.Zone is MapZone.EnemyJungle or MapZone.EnemyBase ? "Red" : z.Zone == MapZone.River ? "Purple" : "Accent"),
                    CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0
                };
                bar.Children.Add(fill);
                var share = z.Share;
                bar.SizeChanged += (_, e) => fill.Width = e.NewSize.Width * share;
                side.Children.Add(head);
                side.Children.Add(bar);
            }
            // фазы и обстоятельства
            var chips = new WrapPanel { Margin = new Thickness(0, 4, 0, 8) };
            if (_deathPhase == 0)
            {
                chips.Children.Add(Ui.Chip(L.Format("deathmap_early_n", sum.Early), "WarningSoft", "Warning"));
                chips.Children.Add(Ui.Chip(L.Format("deathmap_mid_n", sum.Mid)));
                chips.Children.Add(Ui.Chip(L.Format("deathmap_late_n", sum.Late)));
            }
            chips.Children.Add(Ui.Chip(L.Format("deathmap_no_tp_n", sum.WithoutTeleport, (int)Math.Round(100.0 * sum.WithoutTeleport / sum.Total))));
            if (sum.AvgGoldAtRisk > 0) chips.Children.Add(Ui.Chip(L.Format("deathmap_gold_avg", sum.AvgGoldAtRisk)));
            side.Children.Add(chips);
            // главный вывод — только факт: где чаще всего, если это заметная доля
            if (sum.Zones.FirstOrDefault() is { } top && sum.Total >= 5 && top.Share >= 0.3)
            {
                var (ru, en) = MapZones.Name(top.Zone);
                side.Children.Add(new Border
                {
                    Style = (Style)FindResource("Callout"), BorderBrush = Ui.Res("Warning"),
                    Child = new TextBlock
                    {
                        Text = L.Format("deathmap_top", L.Language == Roshiq.Core.Models.Language.English ? en : ru, (int)Math.Round(top.Share * 100)),
                        TextWrapping = TextWrapping.Wrap, Foreground = Ui.Res("Text")
                    }
                });
            }
            // легенда
            var legend = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            void Leg(Brush brush, string text)
            {
                var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 4) };
                sp.Children.Add(new Ellipse { Width = 10, Height = 10, Fill = brush, Stroke = Brushes.White, StrokeThickness = 1, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
                sp.Children.Add(new TextBlock { Text = text, Foreground = Ui.Res("Muted"), FontSize = 12 });
                legend.Children.Add(sp);
            }
            Leg(MiniMap.DeathPhaseBrush(GamePhase.Lane), L.Get("deathmap_early"));
            Leg(MiniMap.DeathPhaseBrush(GamePhase.Mid), L.Get("deathmap_mid"));
            Leg(MiniMap.DeathPhaseBrush(GamePhase.Late), L.Get("deathmap_late"));
            side.Children.Add(legend);
            side.Children.Add(Ui.Text(L.Get(MiniMap.HasArt ? "deathmap_legend_art" : "deathmap_legend"), "MutedText", 4));
        }
        DeathMapPanel.Children.Add(grid);
    }
}
