using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Localization;
using Roshiq.Recommendations;

namespace Roshiq.App.Views;

/// <summary>0.38: ачивки — уровень ROSHIQ, рамка карточки «Поделиться» и все ачивки с прогрессом.</summary>
public partial class AchievementsView : UserControl, IRefreshable
{
    public static readonly Color BronzeColor = Color.FromRgb(0xC8, 0x84, 0x4E);
    public static readonly Color SilverColor = Color.FromRgb(0xC9, 0xD1, 0xD9);
    public static readonly Color GoldColor = Color.FromRgb(0xFF, 0xC8, 0x57);

    public static Color TierColor(AchievementTier t) => t switch
    {
        AchievementTier.Gold => GoldColor,
        AchievementTier.Silver => SilverColor,
        _ => BronzeColor
    };

    public AchievementsView()
    {
        InitializeComponent();
        Loc.Instance.PropertyChanged += (_, _) => { if (IsLoaded) Refresh(); };
        // пересчитывать только когда в истории что-то изменилось (StateChanged приходит часто)
        App.Host.StateChanged += (_, _) => Dispatcher.InvokeAsync(() =>
        {
            if (IsVisible && App.Host.History.Revision != _shownRevision) Refresh();
        });
    }

    private int _shownRevision = -1;

    // ---------------------------------------------------------------- 0.44: итоги года

    private System.Windows.Media.Imaging.BitmapSource? _yearCard;
    private int _yearShown;

    private async void YearBuild_Click(object sender, RoutedEventArgs e)
    {
        var L = Loc.Instance;
        var host = App.Host;
        if (!host.Settings.Current.Data.AllowOnlineStats) { YearStatus.Text = L.Get("steam_need_network"); return; }
        if (host.SteamAccount is not long acc) { YearStatus.Text = L.Get("contest_need_steam"); return; }
        int year = YearCard.CurrentYear;
        YearButton.IsEnabled = false;
        YearStatus.Text = L.Get("yr_loading");
        try
        {
            var (stats, error) = await YearCard.LoadAsync(acc, year);
            if (stats == null) { YearStatus.Text = error ?? L.Format("yr_few", year); return; }
            _yearCard = YearCard.Render(stats);
            _yearShown = year;
            YearImage.Source = _yearCard;
            YearImage.Visibility = Visibility.Visible;
            YearActions.Visibility = Visibility.Visible;
            YearButton.Content = L.Get("yr_rebuild");
            YearStatus.Text = L.Format("yr_done", stats.Matches, stats.Parsed);
        }
        catch (Exception ex)
        {
            Log.Error("Итоги года: карточка не собрана", ex);
            YearStatus.Text = L.Format("yr_error", ex.Message);
        }
        finally { YearButton.IsEnabled = true; }
    }

    private void YearCopy_Click(object sender, RoutedEventArgs e)
    {
        if (_yearCard == null) return;
        YearStatus.Text = Loc.T(ShareCard.Copy(_yearCard) ? "yr_copied" : "yr_copy_fail");
    }

    private void YearSave_Click(object sender, RoutedEventArgs e)
    {
        if (_yearCard == null) return;
        try
        {
            var path = YearCard.Save(_yearCard, _yearShown);
            YearStatus.Text = Loc.Instance.Format("yr_saved", path);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true });
        }
        catch (Exception ex) { YearStatus.Text = Loc.Instance.Format("yr_error", ex.Message); }
    }

    private void YearTelegram_Click(object sender, RoutedEventArgs e)
    {
        if (_yearCard == null) return;
        bool copied = ShareCard.Copy(_yearCard);
        if (!copied)
        {
            try { YearCard.Save(_yearCard, _yearShown); } catch (Exception ex) { Log.Warn("Итоги года: не сохранены: " + ex.Message); }
        }
        bool opened = YearCard.OpenTelegram(_yearShown);
        YearStatus.Text = Loc.T(!opened ? "share_tg_fail" : copied ? "share_tg_done" : "share_tg_done_file");
    }

    // ---------------------------------------------------------------- 0.43: конкурс

    private DateTime _countLoadedUtc = DateTime.MinValue;

    /// <summary>0.44: счётчик участников конкурса с сервера — не чаще раза в 5 минут (и сразу после проверки).</summary>
    private async Task LoadContestCountAsync(bool force = false)
    {
        if (!App.Host.Settings.Current.Data.AllowOnlineStats) return;
        if (!force && DateTime.UtcNow - _countLoadedUtc < TimeSpan.FromMinutes(5)) return;
        _countLoadedUtc = DateTime.UtcNow;
        var s = await Services.ContestClient.GetSummaryAsync();
        if (s is not { } c) return;
        var L = Loc.Instance;
        ContestCount.Text = c.Checked == 0 && c.Participants == 0 ? L.Get("contest_count_none")
            : L.Format("contest_count", c.Participants, c.Completed, Math.Max(c.Checked, c.Participants));
        ContestCount.Visibility = Visibility.Visible;
    }

    private void ContestRules_Click(object sender, RoutedEventArgs e) => Services.AppUpdater.OpenPage(Services.ContestClient.RulesUrl);

    private async void ContestCheck_Click(object sender, RoutedEventArgs e)
    {
        var L = Loc.Instance;
        var host = App.Host;
        if (!host.Settings.Current.Data.AllowOnlineStats) { ContestStatusText.Text = L.Get("steam_need_network"); return; }
        if (host.SteamAccount is not long acc) { ContestStatusText.Text = L.Get("contest_need_steam"); return; }
        var contact = ContestContact.Text.Trim();
        host.Settings.Update(s => s.Data.ContestContact = contact);
        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= Services.ContestClient.EndUnix)
        {
            ContestStatusText.Text = L.Get("contest_ended");
            return;
        }
        ContestButton.IsEnabled = false;
        ContestStatusText.Text = L.Get("contest_checking");
        try
        {
            var (st, error, starts) = await Services.ContestClient.CheckAsync(acc, contact, Services.AppUpdater.CurrentVersion.ToString(3));
            ContestItems.Children.Clear();
            if (st == null)
            {
                ContestStatusText.Text = starts is DateTime s0 ? L.Format("contest_not_started", s0.AddHours(3).ToString("d MMMM yyyy, HH:mm", Culture(L)) + " MSK")
                    : L.Format("contest_error", error ?? L.Get("ai_err_net"));
                return;
            }
            var lines = new List<string> { L.Format("contest_result", st.Done, st.Total, st.Matches) };
            if (st.Completed) lines.Add(L.Format("contest_completed", st.EndUtc.AddHours(3).ToString("d MMMM", Culture(L))));
            else if (st.Registered) lines.Add(L.Get("contest_registered"));
            else lines.Add(L.Get("contest_need_contact"));
            if (st.Matches == 0) lines.Add(L.Get("contest_no_matches"));
            if (st.Unparsed > 0) lines.Add(L.Format("contest_unparsed", st.Unparsed));
            if (st.Pending > 0) lines.Add(L.Get("contest_pending"));
            ContestStatusText.Text = string.Join("\n", lines);
            _ = LoadContestCountAsync(force: true);
            foreach (var it in st.Items)
            {
                var chip = new Border
                {
                    CornerRadius = new CornerRadius(14), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 8, 8),
                    BorderThickness = new Thickness(1),
                    BorderBrush = it.Done ? (Brush)FindResource("Success") : (Brush)FindResource("Line"),
                    Background = (Brush)FindResource("Panel2"),
                    Child = new TextBlock
                    {
                        Text = (it.Done ? "✓ " : "") + L.Get("ach_" + it.Id + "_name") + (it.Target > 1 && !it.Done ? $"  {it.Progress}/{it.Target}" : ""),
                        Foreground = it.Done ? (Brush)FindResource("Success") : (Brush)FindResource("Muted"), FontWeight = FontWeights.SemiBold,
                        ToolTip = L.Get("ach_" + it.Id + "_desc")
                    }
                };
                ContestItems.Children.Add(chip);
            }
        }
        finally { ContestButton.IsEnabled = true; }
    }

    private static CultureInfo Culture(Loc L) => CultureInfo.GetCultureInfo(L.Language == Roshiq.Core.Models.Language.English ? "en-US" : "ru-RU");


    public void Refresh()
    {
        var L = Loc.Instance;
        _shownRevision = App.Host.History.Revision;
        YearTitle.Text = L.Format("yr_title", YearCard.CurrentYear).ToUpperInvariant();
        YearText.Text = L.Get("yr_text");
        YearButton.Content = L.Get(_yearCard == null ? "yr_build" : "yr_rebuild");
        _ = LoadContestCountAsync();
        if (!ContestContact.IsKeyboardFocusWithin && string.IsNullOrEmpty(ContestContact.Text))
            ContestContact.Text = App.Host.Settings.Current.Data.ContestContact ?? "";
        AchievementSummary s;
        try { s = App.Host.EvaluateAchievements(); }
        catch (Exception ex)
        {
            Log.Error("Ачивки: не удалось посчитать", ex);
            return;
        }

        LevelText.Text = L.Format("ach_level", s.Level);
        PointsText.Text = L.Format("ach_points", s.Points, s.Unlocked, s.All.Count, Achievements.PointsPerLevel - s.PointsInLevel);
        LevelBar.Value = s.PointsInLevel / (double)Achievements.PointsPerLevel;

        if (s.Frame is AchievementTier f)
        {
            FrameSwatch.BorderBrush = new SolidColorBrush(TierColor(f));
            FrameText.Text = L.Get("ach_tier_" + f.ToString().ToLowerInvariant());
            FrameText.Foreground = new SolidColorBrush(TierColor(f));
        }
        else
        {
            FrameSwatch.BorderBrush = (Brush)FindResource("Line");
            FrameText.Text = L.Get("ach_frame_none");
            FrameText.Foreground = (Brush)FindResource("Muted");
        }
        int next = s.Level < 2 ? 2 : s.Level < 5 ? 5 : s.Level < 9 ? 9 : 0;
        FrameHint.Text = next > 0 ? L.Format("ach_frame_next", next) : L.Get("ach_frame_max");

        Tiles.Children.Clear();
        // сначала полученные (новые выше), потом остальные по близости к цели; секретные неполученные — в конце
        foreach (var a in s.All.OrderByDescending(a => a.Unlocked).ThenByDescending(a => a.UnlockedUtc)
                     .ThenBy(a => a.Def.Secret).ThenByDescending(a => a.Progress / (double)a.Target))
            Tiles.Children.Add(Tile(a, L));
    }

    private Border Tile(AchievementState a, Loc L)
    {
        bool hidden = a.Def.Secret && !a.Unlocked;
        var color = TierColor(a.Def.Tier);
        var panel = new StackPanel();

        var head = new DockPanel();
        var pts = new TextBlock
        {
            Text = "+" + a.Def.Points, FontWeight = FontWeights.Bold, FontSize = 12,
            Foreground = a.Unlocked ? new SolidColorBrush(color) : (Brush)FindResource("Faint"), VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(pts, Dock.Right);
        head.Children.Add(pts);
        head.Children.Add(new TextBlock
        {
            Text = hidden ? L.Get("ach_secret_name") : L.Get("ach_" + a.Def.Id + "_name"),
            FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = a.Unlocked ? (Brush)FindResource("Text") : (Brush)FindResource("Muted")
        });
        panel.Children.Add(head);

        panel.Children.Add(new TextBlock
        {
            Text = hidden ? L.Get("ach_secret_desc") : L.Get("ach_" + a.Def.Id + "_desc"),
            Style = (Style)FindResource("MutedText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8), MinHeight = 34
        });

        if (a.Unlocked)
        {
            string date = a.UnlockedUtc is DateTime d ? d.ToLocalTime().ToString("d MMMM yyyy", CultureInfo.GetCultureInfo(L.Language == Roshiq.Core.Models.Language.English ? "en-US" : "ru-RU")) : "";
            panel.Children.Add(new TextBlock
            {
                Text = L.Format("ach_unlocked", L.Get("ach_tier_" + a.Def.Tier.ToString().ToLowerInvariant()), date),
                FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(color)
            });
        }
        else if (!hidden && a.Target > 1)
        {
            panel.Children.Add(new ProgressBar { Height = 4, Maximum = a.Target, Value = a.Progress, Margin = new Thickness(0, 0, 0, 4) });
            panel.Children.Add(new TextBlock
            {
                Text = L.Format("ach_progress", a.Progress, a.Target), FontSize = 12, Foreground = (Brush)FindResource("Faint")
            });
        }
        else
        {
            panel.Children.Add(new TextBlock { Text = L.Get("ach_locked"), FontSize = 12, Foreground = (Brush)FindResource("Faint") });
        }

        return new Border
        {
            Style = (Style)FindResource("InnerCard"), Width = 280, Margin = new Thickness(0, 0, 12, 12), Padding = new Thickness(14, 12, 14, 12),
            BorderBrush = a.Unlocked ? new SolidColorBrush(color) : (Brush)FindResource("Line"),
            BorderThickness = new Thickness(a.Unlocked ? 2 : 1), Opacity = a.Unlocked ? 1 : 0.85, Child = panel
        };
    }
}
