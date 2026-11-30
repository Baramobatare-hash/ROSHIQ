using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Localization;
using Roshiq.Core.Models;
using Roshiq.Recommendations;

namespace Roshiq.App.Views;

/// <summary>01 / Обзор: состояние игры, последний герой, быстрый доступ, показатели.</summary>
public partial class DashboardView : UserControl, IRefreshable
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };

    public DashboardView()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Refresh();
        Loaded += (_, _) => { _timer.Start(); Refresh(); };
        Unloaded += (_, _) => _timer.Stop();
        App.Host.StateChanged += (_, _) => { if (IsLoaded) Refresh(); };
        Loc.Instance.PropertyChanged += (_, _) => { if (IsLoaded) Refresh(); };
    }

    // --- адаптив нижнего ряда (по образцу HistoryView.ApplyMatchesLayout): в узком окне ячейки встают сеткой 2×2
    private const double CompactWidth = 1000; // ширина раздела ≈ окно 1100 px минус поля и прокрутка
    private bool? _compact;

    private void Dashboard_SizeChanged(object s, SizeChangedEventArgs e) => ApplyCellsLayout(e.NewSize.Width < CompactWidth);

    private void ApplyCellsLayout(bool compact)
    {
        _compact = compact;
        var cells = new[] { ConnectionCard, HeroCell, GoalCard, ProfileCard }.Where(c => c.Visibility != Visibility.Collapsed).ToList();
        bool two = compact && cells.Count == 4;
        CellsGrid.Rows = two ? 2 : 1;
        CellsGrid.Columns = two ? 2 : 0;
        int last = cells.Count - 1;
        for (int i = 0; i < cells.Count; i++)
        {
            if (two)
            {
                int col = i % 2, row = i / 2;
                cells[i].Padding = col == 0 ? new Thickness(0, 18, 20, 18) : new Thickness(20, 18, 0, 18);
                cells[i].BorderThickness = new Thickness(0, 0, col == 0 ? 1 : 0, row == 0 ? 1 : 0);
            }
            else
            {
                cells[i].Padding = new Thickness(i == 0 ? 0 : 20, 18, i == last ? 0 : 20, 22);
                cells[i].BorderThickness = new Thickness(0, 0, i == last ? 0 : 1, 0);
            }
        }
        FeedColumn.Width = new GridLength(compact ? 320 : 380);
        Headline.FontSize = compact ? 28 : 34;
        Headline.LineHeight = compact ? 32 : 38;
    }

    private string? _lastHeadline;
    private string? _lastFocusMode;

    /// <summary>Две-три строки о главном в текущей ситуации.</summary>
    private void ShowFocus(Roshiq.GSI.GameStateSnapshot? gsi)
    {
        var h = App.Host;
        var L = Loc.Instance;
        FocusPanel.Children.Clear();
        void Line(string label, string text, string brush = "Accent")
        {
            var row = Ui.Row(text, "", label, brush);
            row.Margin = new Thickness(0, 2, 0, 4);
            FocusPanel.Children.Add(row);
        }

        string mode;
        if (gsi != null && gsi.IsInProgress)
        {
            mode = "match";
            var timers = h.TimersLineText;
            if (timers.Length > 0) Line(L.Get("focus_timers"), timers);
            var next = h.CurrentBuild?.NextItem(h.CoveredItems, gsi.ClockTime);
            if (next != null)
                Line(L.Get("focus_next"), next.Item.DisplayName(L.Language) + (h.GoldLine(next.Item.Key) is string g ? " · " + g : ""));
            if (h.Goals.Active is { } goal) Line(L.Get("focus_goal"), h.GoalText(goal));
        }
        else if (gsi != null && gsi.IsHeroSelection || h.CurrentBriefing != null && gsi != null && gsi.GameState == "DOTA_GAMERULES_STATE_PRE_GAME")
        {
            mode = "draft";
            foreach (var (title, text) in h.BriefingRows(3)) Line(title, text, "Purple");
            if (h.Goals.Active is { } goal) Line(L.Get("focus_goal"), h.GoalText(goal));
        }
        else
        {
            mode = "idle";
            var last = h.History.Latest();   // одна запись, а не вся история на каждое обновление
            if (last != null)
            {
                var hero = h.Database.FindHero(last.HeroId)?.DisplayName(L.Language) ?? "?";
                var result = L.Get(last.Result switch { MatchResult.Win => "hist_win", MatchResult.Loss => "hist_loss", _ => "hist_unknown" });
                Line(L.Get("focus_last"), $"{hero} · {result} · K/D/A {last.Kills}/{last.Deaths}/{last.Assists}",
                    last.Result == MatchResult.Loss ? "Red" : "Accent");
                if (DeathAnalysis.Analyze(last) is { WithLotsOfGold: > 0 } d)
                    Line(L.Get("focus_lesson"), L.Format("focus_lesson_gold", d.WithLotsOfGold, DeathAnalysis.LotsOfGold), "Warning");
            }
        }
        // анимация только при смене ситуации, а не при каждом обновлении раз в 2 секунды
        if (mode != _lastFocusMode)
        {
            _lastFocusMode = mode;
            if (FocusPanel.Children.Count > 0) Motion.Enter(FocusPanel, 0, 6);
        }
    }

    private bool _noticeDiagnostics;

    private void NoticeOpen_Click(object sender, RoutedEventArgs e)
    {
        if (_noticeDiagnostics) DiagnosticsWindow.Open();
        else MainWindow.Navigate("settings");
    }

    private void GoalOpen_Click(object sender, RoutedEventArgs e) => MainWindow.Navigate("history");

    private void NoticeDismiss_Click(object sender, RoutedEventArgs e)
    {
        App.Host.AcknowledgePatch();
        Refresh();
    }

    /// <summary>Привязан Steam — в раздел «Профиль»; нет — в настройки, где его привязывают.</summary>
    private void ProfileOpen_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current.MainWindow is MainWindow w) w.Select(ProfileSummary.Linked ? "history" : "settings");
    }

    private void ProfileCard_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ChangedButton == System.Windows.Input.MouseButton.Left && e.OriginalSource is not Button) ProfileOpen_Click(sender, e);
    }

    public void Refresh()
    {
        var h = App.Host;
        var L = Loc.Instance;
        var s = h.Settings.Current;
        var game = h.Overlay.Game;
        var gsi = h.LastGsi;
        bool gsiFresh = gsi != null && DateTime.UtcNow - gsi.ReceivedUtc < TimeSpan.FromSeconds(40);

        var connection = h.ConnectionState;
        var connectionKey = "conn_" + connection.ToString().ToLowerInvariant();
        ConnectionTitle.Text = L.Get(connectionKey + "_title");
        // связь есть, а подсказок нет — называем причину: меню, драфт, пауза, скрытая панель
        var silence = h.TipSilence;
        ConnectionDetail.Text = connection == ConnectionState.Connected
            ? L.Get("conn_silence_" + silence.ToString().ToLowerInvariant()) + SavedForRecapNote(s, silence, L)
            : L.Get(connectionKey + "_detail");
        ConnectionAction.Visibility = connection is ConnectionState.Connected or ConnectionState.Offline
            ? Visibility.Collapsed : Visibility.Visible;
        ConnectionMark.Background = Ui.Res(connection switch
        {
            ConnectionState.Connected => "Success",
            ConnectionState.Offline => "Faint",
            ConnectionState.Waiting => "Warning",
            _ => "Red"
        });

        ProfileSummary.Refresh();
        ProfileButton.Content = L.Get(ProfileSummary.Linked ? "dash_profile_open" : "dash_steam_link_btn");
        RefreshTipFeed(h, L);
        _updatingPosition = true;
        if (QuickPosition.Tag as string != L.Language.ToString())
        {
            QuickPosition.ItemsSource = Ui.Positions().ToList();
            QuickPosition.Tag = L.Language.ToString();
        }
        Ui.SelectValue(QuickPosition, App.Host.CurrentPosition);
        _updatingPosition = false;

        // --- уведомления о патче и обновлении
        var notices = new List<string>();
        _noticeDiagnostics = h.SafeMode;
        if (h.SafeMode) notices.Add(L.Get("dash_notice_safe"));
        if (h.NewPatchNotice is string patch) notices.Add(L.Format("dash_notice_patch", patch));
        if (h.AvailableUpdate is { } upd) notices.Add(L.Format("dash_notice_update", upd.Tag));
        NoticeCard.Visibility = notices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        NoticeText.Text = string.Join("\n", notices);
        NoticeDismiss.Visibility = h.NewPatchNotice != null ? Visibility.Visible : Visibility.Collapsed;

        // --- цель на игру
        var goal = h.Goals.Active;
        GoalCard.Visibility = goal != null ? Visibility.Visible : Visibility.Collapsed;
        ApplyCellsLayout(_compact ?? ActualWidth < CompactWidth);
        if (goal != null)
        {
            GoalLine.Text = h.GoalText(goal);
            GoalSub.Text = L.Format("goal_progress", goal.Achieved, GoalEngine.AchieveToClose, goal.Results.Count, GoalEngine.MaxAttempts);
        }

        // --- главный заголовок: что происходит прямо сейчас
        HeroEyebrow.Inlines.Clear();
        HeroEyebrow.Inlines.Add(new System.Windows.Documents.Run(L.Get("dash_now")));
        if (gsiFresh && gsi!.IsHeroSelection)
        {
            Headline.Text = L.Get("dash_head_draft");
            HeadlineSub.Text = L.Get(s.UsageContext == UsageContext.Training ? "dash_head_draft_sub_training" : "dash_head_draft_sub");
        }
        else if (gsiFresh && gsi!.IsInProgress)
        {
            Headline.Text = L.Get("dash_head_live");
            HeadlineSub.Text = L.Get("dash_head_live_sub");
        }
        else if (game.Found)
        {
            Headline.Text = L.Get("dash_head_ready");
            HeadlineSub.Text = L.Get(h.Gsi?.LastPacketUtc == null ? "dash_head_ready_nogsi" : "dash_head_ready_sub");
        }
        else
        {
            Headline.Text = L.Get("dash_head_idle");
            HeadlineSub.Text = L.Get("dash_head_idle_sub");
        }

        // --- заголовок мягко меняется, когда меняется ситуация
        if (Headline.Text != _lastHeadline)
        {
            if (_lastHeadline != null) Motion.Enter(Headline, 0, 10);
            _lastHeadline = Headline.Text;
        }
        ShowFocus(gsiFresh ? gsi : null);

        // --- портрет текущего героя
        var heroKey = h.CurrentHero?.Key;
        if ((HeroPortraitHost.Content as FrameworkElement)?.Tag as string != heroKey)
        {
            if (h.CurrentHero != null)
            {
                var pic = Ui.Portrait(h.CurrentHero, 88);
                pic.Tag = heroKey;
                HeroPortraitHost.Content = pic;
                Motion.Enter(pic, 0, 8);
            }
            else HeroPortraitHost.Content = null;
        }

        // --- последний герой
        if (h.CurrentHero == null)
        {
            HeroName.Text = "—";
            HeroMeta.Text = L.Get("dash_no_hero");
            NextItem.Text = "—";
            NextItemWhy.Text = "";
            Ui.SetItemImage(NextItemIcon, null);
            SkipItemButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            HeroName.Text = h.CurrentHero.DisplayName(L.Language);
            HeroMeta.Text = gsi?.HeroLevel is int lvl ? L.Format("dash_level", lvl) : "";
            var next = h.CurrentBuild?.NextItem(h.CoveredItems, gsi?.ClockTime);
            NextItem.Text = next?.Item.DisplayName(L.Language) ?? L.Get("ov_build_done");
            Ui.SetItemImage(NextItemIcon, next?.Item.Key);
            NextItemWhy.Text = next?.Explain(L.Language) ?? "";
            SkipItemButton.Visibility = next != null ? Visibility.Visible : Visibility.Collapsed;
            var o = App.Host.Settings.Current.Overlay;
            SkipItemButton.ToolTip = L.Format("dash_skip_item_tip", o.SkipItemHotkey, o.UndoSkipHotkey);
        }
        TestModeButton.Content = L.Get(h.Overlay.TestMode ? "dash_test_overlay_off" : "dash_test_overlay");

        // --- плитки
        GameValue.Text = Ui.Up(L.Get(!game.Found ? "tile_off" : game.Minimized ? "tile_minimized" : "tile_on"));
        GameValue.Foreground = Ui.Res(!game.Found ? "Muted" : game.Minimized ? "Warning" : "Accent");
        GameStatus.Text = !game.Found
            ? L.Get("dash_game_not_found")
            : game.Minimized ? L.Get("dash_game_minimized")
            : L.Format("dash_game_found", game.ClientArea.Width, game.ClientArea.Height);

        string gsiKey;
        if (h.Gsi == null) { gsiKey = "tile_off"; GsiStatus.Text = L.Get("dash_gsi_disabled"); }
        else if (!h.Gsi.IsRunning) { gsiKey = "tile_error"; GsiStatus.Text = L.Format("dash_gsi_error", h.Gsi.LastError ?? "?"); }
        else if (h.Gsi.LastPacketUtc == null) { gsiKey = "tile_waiting"; GsiStatus.Text = L.Format("dash_gsi_waiting", h.Gsi.Port); }
        else
        {
            gsiKey = gsiFresh ? "tile_on" : "tile_waiting";
            GsiStatus.Text = L.Format("dash_gsi_ok", h.Gsi.PacketsReceived, h.Gsi.LastPacketUtc.Value.ToLocalTime().ToString("HH:mm:ss"), gsi?.GameState ?? "—");
        }
        GsiValue.Text = Ui.Up(L.Get(gsiKey));
        GsiValue.Foreground = Ui.Res(gsiKey == "tile_on" ? "Accent" : gsiKey == "tile_error" ? "Red" : "Muted");

        OverlayValue.Text = L.Get(h.Overlay.IsVisible ? "tile_visible" : "tile_hidden");
        ToggleOverlayText.Text = L.Get(h.Overlay.IsVisible ? "dash_overlay_hide" : "dash_overlay_show");
        OverlayValue.Foreground = Ui.Res(h.Overlay.IsVisible ? "Accent" : "Muted");
        OverlayStatus.Text = L.Get(h.Overlay.StatusKey) + " · " + L.Get("ovmode_" + s.Overlay.Mode.ToString().ToLowerInvariant())
                             + (h.Overlay.ToggleHotkeyOk ? "" : " · " + L.Format("dash_hotkey_busy", s.Overlay.ToggleHotkey));

        bool training = s.UsageContext == UsageContext.Training;
        ModeValue.Text = L.Get(training ? "ctx_training_short" : "ctx_reference_short");
        ModeValue.Foreground = Ui.Res(training ? "Warning" : "Accent");
        ContextHint.Text = L.Get(training ? "ctx_training_hint" : "ctx_reference_hint");

        // --- состояние: ошибка GSI важнее, затем "игра не запущена"
        if (h.Gsi != null && !h.Gsi.IsRunning)
        {
            StateHost.Content = Ui.State(UiState.Error, L.Get("state_gsi_error_title"), L.Format("dash_gsi_error", h.Gsi.LastError ?? "?"));
            StateCard.Visibility = Visibility.Visible;
        }
        else
        {
            StateCard.Visibility = Visibility.Collapsed;
        }

        // «Что делать?» — только когда что-то действительно не так (а не просто «Dota не запущена»)
        bool problem = (h.Gsi != null && !h.Gsi.IsRunning) || h.Gsi == null
                       || h.GsiWatch.Current != Roshiq.Core.Diagnostics.GsiProblem.None
                       || (game.Found && h.Gsi?.LastPacketUtc == null);
        FixButton.Visibility = problem ? Visibility.Visible : Visibility.Collapsed;

        ShowRecent(L);
    }

    private string? _recentKey;

    /// <summary>Последние матчи: полоса побед и поражений, винрейт, KDA и главный урок прошлой игры.</summary>
    private void ShowRecent(Loc L)
    {
        // историю перечитываем, только если она изменилась (в том числе исправлен итог старого матча),
        // сменился язык или наступил новый день (недельная статистика); иначе — ни одного разбора JSON
        var key = App.Host.History.Revision + "|" + L.Language + "|" + DateTime.Now.Date.ToString("yyyyMMdd");
        if (key == _recentKey) return;
        _recentKey = key;
        var all = App.Host.History.All();
        var known = all.Where(m => m.Result != MatchResult.Unknown).Take(20).ToList();
        ShowWeek(L, all);
        RecentCard.Visibility = all.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (all.Count == 0) return;

        RecentStrip.Children.Clear();
        foreach (var m in all.Take(10).Reverse())
        {
            var hero = App.Host.Database.FindHero(m.HeroId) ?? App.Host.Database.FindHero(m.HeroKey);
            bool win = m.Result == MatchResult.Win, loss = m.Result == MatchResult.Loss;
            var cell = new Border
            {
                Width = 52, Height = 30, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 6, 6), ClipToBounds = true,
                BorderThickness = new Thickness(0, 0, 0, 3),
                BorderBrush = Ui.Res(win ? "Success" : loss ? "Red" : "Faint"),
                Background = Roshiq.App.Services.HeroArt.Portrait(hero?.Key) is { } img
                    ? new System.Windows.Media.ImageBrush(img) { Stretch = System.Windows.Media.Stretch.UniformToFill }
                    : Ui.Res("Panel3"),
                ToolTip = $"{hero?.DisplayName(L.Language) ?? "?"} · {L.Get(win ? "hist_win" : loss ? "hist_loss" : "hist_unknown")} · {m.Kills}/{m.Deaths}/{m.Assists}"
            };
            RecentStrip.Children.Add(cell);
        }
        if (known.Count > 0)
        {
            int wins = known.Count(m => m.Result == MatchResult.Win);
            double kda = known.Average(m => (m.Kills + m.Assists) / Math.Max(1.0, m.Deaths));
            RecentSummary.Text = L.Format("dash_recent_line", wins * 100 / known.Count, known.Count, kda.ToString("0.0"));
            int streak = 0; var first = known[0].Result;
            foreach (var m in known) { if (m.Result != first) break; streak++; }
            RecentSub.Text = streak >= 2 ? L.Format(first == MatchResult.Win ? "dash_streak_win" : "dash_streak_loss", streak) : "";
        }
        else { RecentSummary.Text = L.Get("dash_recent_noresults"); RecentSub.Text = ""; }

        // главный урок — по последнему записанному матчу (итог матча считается без интернета)
        var last = all.FirstOrDefault(PostMatch.Worth);
        if (last != null && PostMatch.Build(last, all, k => App.Host.Database.FindItem(k)?.Name) is { } sum && (sum.MainMistake ?? sum.Good.FirstOrDefault()) is { } lesson)
        {
            var hero = App.Host.Database.FindHero(last.HeroId);
            LessonText.Text = lesson.Text(L.Language);
            LessonSub.Text = (hero?.DisplayName(L.Language) ?? "?") + " · " + last.StartedUtc.ToLocalTime().ToString("dd.MM HH:mm")
                             + (sum.MainMistake != null ? " · " + L.Get("dash_lesson_fix") : " · " + L.Get("dash_lesson_good"));
        }
        else
        {
            LessonText.Text = L.Get("dash_lesson_none");
            LessonSub.Text = "";
        }
    }

    /// <summary>Неделя: игры, винрейт и KDA, сравнение с прошлой неделей, серия, лучший/худший герой и главная повторяющаяся ошибка.</summary>
    private void ShowWeek(Loc L, IReadOnlyList<MatchRecord> all)
    {
        WeekCard.Visibility = all.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (all.Count == 0) return;
        var w = PlayerReport.Week(all, DateTime.UtcNow);
        WeekChips.Children.Clear();
        if (w.Games == 0)
        {
            WeekLine.Text = L.Get("week_none");
            WeekSub.Text = "";
        }
        else
        {
            WeekLine.Text = L.Format("week_line", w.Games, (int)Math.Round(w.WinRate!.Value * 100), w.Kda.ToString("0.0"));
            var sub = new List<string> { L.Format("week_kda", w.AvgKills.ToString("0.#"), w.AvgDeaths.ToString("0.#"), w.AvgAssists.ToString("0.#")) };
            if (w.PrevWinRate is double prev)
            {
                int delta = (int)Math.Round((w.WinRate!.Value - prev) * 100);
                sub.Add(L.Format("week_vs_prev", (delta >= 0 ? "+" : "") + delta + "%"));
            }
            WeekSub.Text = string.Join(" · ", sub);
            string HeroName(int id) => App.Host.Database.FindHero(id)?.DisplayName(L.Language) ?? "?";
            if (w.Best is { } best) WeekChips.Children.Add(Ui.Chip(L.Format("week_best", HeroName(best.HeroId), best.Wins, best.Games), "AccentSoft", "Accent"));
            if (w.Worst is { } worst) WeekChips.Children.Add(Ui.Chip(L.Format("week_worst", HeroName(worst.HeroId), worst.Wins, worst.Games)));
        }
        if (w.Streak >= 3) WeekChips.Children.Add(Ui.Chip(L.Format("week_streak_win", w.Streak), "AccentSoft", "Accent"));
        else if (w.Streak <= -3) WeekChips.Children.Add(Ui.Chip(L.Format("week_streak_loss", -w.Streak), "WarningSoft", "Warning"));

        var top = PlayerReport.Recurring(all).FirstOrDefault();
        if (top != null)
        {
            WeekMistake.Text = top.Text(L.Language);
            WeekMistakeSub.Text = L.Format("rec_line", top.Count, top.Of, (int)Math.Round(top.Rate * 100)) + " · "
                                  + L.Get(top.Trend < 0 ? "rec_better" : top.Trend > 0 ? "rec_worse" : "rec_same");
        }
        else
        {
            WeekMistake.Text = L.Get("week_mistake_none");
            WeekMistakeSub.Text = "";
        }
    }

    private void GoStats_Click(object sender, RoutedEventArgs e) => MainWindow.Navigate("history/progress");

    private bool _updatingPosition;
    private void QuickPosition_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingPosition || !Ui.TryValue<Position>(QuickPosition, out var position)) return;
        App.Host.SelectPosition(position);
        App.Host.RecomputeBuild();
        Refresh();
    }
    private void SkipItem_Click(object sender, RoutedEventArgs e)
    {
        App.Host.SkipNextItem();
        Refresh();
    }

    private void ChooseHero_Click(object sender, RoutedEventArgs e)
    {
        new HeroPicker(Loc.T("quick_hero"), new HashSet<int>(), false, hero =>
        {
            if (hero != null) { App.Host.SelectHero(hero); Refresh(); }
        }) { Owner = Window.GetWindow(this) }.Show();
    }

    private void GoHistory_Click(object sender, RoutedEventArgs e) => MainWindow.Navigate("history");

    private void Fix_Click(object sender, RoutedEventArgs e) => DiagnosticsWindow.Open();

    /// <summary>Сколько последних подсказок показывает лента на «Обзоре».</summary>
    public const int FeedRows = 6;
    private int _feedRevision = -1;
    private Language _feedLanguage;

    /// <summary>Лента подсказок матча: время, текст и что стало с подсказкой. Перерисовывается только когда лента изменилась.</summary>
    private void RefreshTipFeed(AppHost h, Loc L)
    {
        var feed = h.Feed;
        if (feed.Revision == _feedRevision && L.Language == _feedLanguage) return;
        _feedRevision = feed.Revision;
        _feedLanguage = L.Language;
        TipFeedPanel.Children.Clear();
        var rows = feed.Recent(FeedRows);
        TipFeedEmpty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        TipFeedCounts.Text = rows.Count == 0 ? "" : L.Format("feed_counts", feed.ShownCount, feed.SavedCount);
        foreach (var e in rows)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var clock = new TextBlock { Text = GameTimers.Clock(e.Clock), Style = (Style)FindResource("Num"), Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Top };
            // до двух строк: совет читается целиком, а не «Нет свитка телепорта — купит…»
            var text = new TextBlock
            {
                Text = e.Text, Style = (Style)FindResource("Value"), TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.WordEllipsis,
                LineHeight = 19, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, MaxHeight = 38,
                VerticalAlignment = VerticalAlignment.Top, ToolTip = e.Text, Margin = new Thickness(0, 0, 10, 0)
            };
            bool strong = e.Status is TipFeedStatus.Helped or TipFeedStatus.Missed;
            var badge = new Border
            {
                Background = Ui.Res(e.Status switch { TipFeedStatus.Helped => "Accent", TipFeedStatus.Missed => "Warning", _ => "Panel3" }),
                Padding = new Thickness(8, 2, 8, 3), VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock
                {
                    Text = L.Get("feed_" + e.Status.ToString().ToLowerInvariant()), FontFamily = (System.Windows.Media.FontFamily)FindResource("DisplayFont"),
                    FontSize = 11.5, FontWeight = FontWeights.ExtraBold, Foreground = Ui.Res(strong ? "OnAccent" : "Text")
                }
            };
            Grid.SetColumn(text, 1); Grid.SetColumn(badge, 2);
            row.Children.Add(clock); row.Children.Add(text); row.Children.Add(badge);
            TipFeedPanel.Children.Add(new Border
            {
                BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 8, 0, 8), Child = row
            });
        }
    }

    /// <summary>В матче: напомнить, что часть советов по настройке уходит в разбор, а не на экран.</summary>
    private static string SavedForRecapNote(Roshiq.Core.Settings.AppSettings s, TipSilence silence, Loc L)
    {
        if (silence != TipSilence.None) return "";
        var d = s.AdviceDelivery;
        int saved = (d.StrategyDuringMatch ? 0 : 1) + (d.PaceDuringMatch ? 0 : 1) + (d.ItemsDuringMatch ? 0 : 1);
        return saved == 0 ? "" : " " + L.Get("conn_silence_saved");
    }

    private void GoDraft_Click(object sender, RoutedEventArgs e) => MainWindow.Navigate("draft");

    private void GoBuild_Click(object sender, RoutedEventArgs e) => MainWindow.Navigate("build");

    private void ToggleOverlay_Click(object sender, RoutedEventArgs e)
    {
        App.Host.Overlay.ToggleHidden();
        Refresh();
    }

    private void TestMode_Click(object sender, RoutedEventArgs e)
    {
        App.Host.Overlay.TestMode = !App.Host.Overlay.TestMode;
        Refresh();
    }
}
