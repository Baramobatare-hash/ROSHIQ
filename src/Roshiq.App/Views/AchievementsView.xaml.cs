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


    public void Refresh()
    {
        var L = Loc.Instance;
        _shownRevision = App.Host.History.Revision;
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
