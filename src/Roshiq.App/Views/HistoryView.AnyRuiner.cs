using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Localization;
using Roshiq.Data;
using Roshiq.Recommendations;

namespace Roshiq.App.Views;

/// <summary>
/// 0.40: «Кто руинер в любом матче» — по ID или ссылке на чужой матч (друга, турнирный) показываем руинера
/// каждой из двух команд по той же логике, что и на карточке «Поделиться». Привязка Steam не нужна.
/// </summary>
public partial class HistoryView
{
    private string _anyRuinerText = "";

    private void AnyRuinerBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; AnyRuiner_Click(sender, e); }
    }

    private async void AnyRuiner_Click(object sender, RoutedEventArgs e)
    {
        var L = Loc.Instance;
        if (MatchIds.Parse(AnyRuinerBox.Text) is not long id) { AnyRuinerStatus.Text = L.Get("byid_invalid"); return; }
        AnyRuinerButton.IsEnabled = false;
        AnyRuinerStatus.Text = L.Get("anyruin_loading");
        AnyRuinerResult.Children.Clear();
        try
        {
            var (match, message) = await App.Host.GetAnyMatchAsync(id);
            if (match == null) { AnyRuinerStatus.Text = message ?? L.Get("anyruin_not_found"); return; }
            ShowAnyRuiner(match, id);
        }
        catch (Exception ex)
        {
            Log.Warn("Руинер чужого матча: " + ex.Message);
            AnyRuinerStatus.Text = L.Get("anyruin_not_found");
        }
        finally { AnyRuinerButton.IsEnabled = true; }
    }

    private void ShowAnyRuiner(PublicMatch match, long id)
    {
        var L = Loc.Instance;
        string idText = id.ToString(CultureInfo.InvariantCulture);
        string clock = GameTimers.Clock(match.Duration);
        AnyRuinerResult.Children.Clear();
        AnyRuinerResult.Children.Add(new TextBlock
        {
            Text = L.Format("anyruin_header", idText, clock), FontWeight = FontWeights.SemiBold,
            Foreground = Ui.Res("Text"), Margin = new Thickness(0, 4, 0, 8)
        });
        if (match.Duration < RuinerPick.MinDurationSec)
        {
            AnyRuinerStatus.Text = L.Get("anyruin_short");
            return;
        }
        var rows = match.Players.Select(RuinerPick.Row).ToList();
        var text = new StringBuilder(L.Format("anyruin_text_title", idText, clock)).AppendLine();
        foreach (bool radiant in new[] { true, false })
        {
            string side = L.Get(radiant ? "anyruin_radiant" : "anyruin_dire");
            string? result = match.RadiantWin is bool rw ? L.Get(rw == radiant ? "anyruin_win" : "anyruin_loss") : null;
            var pick = RuinerPick.Pick(rows, match.Duration, radiant);
            AnyRuinerResult.Children.Add(TeamRuinerRow(side, result, radiant, pick, L));
            text.Append(side).Append(result != null ? $" ({result})" : "").Append(": ");
            if (pick == null) text.AppendLine(L.Get("anyruin_text_none"));
            else
            {
                var (name, hero) = RuinerNames(pick.Ally, L);
                text.Append(name).Append(" — ").Append(hero).Append(", ").Append($"{pick.Ally.Kills}/{pick.Ally.Deaths}/{pick.Ally.Assists}");
                var reasons = pick.Reasons.Select(r => ShareCard.ReasonText(r, L)).Where(t => t.Length > 0).ToList();
                if (reasons.Count > 0) text.Append(" — ").Append(string.Join(", ", reasons));
                text.AppendLine();
            }
        }
        text.Append(L.Get("anyruin_text_footer"));
        _anyRuinerText = text.ToString();

        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var copy = new Button { Style = (Style)FindResource("GhostButton"), Content = L.Get("anyruin_copy"), Margin = new Thickness(0, 0, 8, 0) };
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(_anyRuinerText); AnyRuinerStatus.Text = L.Get("anyruin_copied"); }
            catch (Exception ex) { Log.Warn("Руинер чужого матча: буфер обмена занят: " + ex.Message); }
        };
        var open = new Button { Style = (Style)FindResource("GhostButton"), Content = L.Get("anyruin_opendota") };
        open.Click += (_, _) => Services.AppUpdater.OpenPage("https://www.opendota.com/matches/" + idText);
        buttons.Children.Add(copy);
        buttons.Children.Add(open);
        AnyRuinerResult.Children.Add(buttons);
        AnyRuinerStatus.Text = match.Parsed ? "" : L.Get("anyruin_unparsed");
    }

    private static (string Name, string Hero) RuinerNames(ScoreRow p, Loc L)
    {
        var hero = App.Host.Database.FindHero(p.HeroId);
        string name = p.IsYou ? L.Get("share_ruiner_you")
            : App.Host.HideIdentity || string.IsNullOrWhiteSpace(p.Name) ? L.Get("share_ruiner_anon") : p.Name!.Trim();
        if (name.Length > 28) name = name[..27] + "…";
        return (name, hero?.DisplayName(L.Language) ?? "?");
    }

    /// <summary>Одна команда: «Силы Света · победа» и под ней руинер (портрет, ник, герой, У/С/П, причины) или «руинера нет».</summary>
    private FrameworkElement TeamRuinerRow(string side, string? result, bool radiant, RuinerResult? pick, Loc L)
    {
        var box = new Border
        {
            Background = Ui.Res("Panel2"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 8)
        };
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = (side + (result != null ? " · " + result : "")).ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.Bold,
            Foreground = radiant ? RadiantBrush : DireBrush, Margin = new Thickness(0, 0, 0, 6)
        });
        if (pick == null)
        {
            stack.Children.Add(new TextBlock { Text = L.Get("anyruin_nobody"), Foreground = Ui.Res("Success"), FontWeight = FontWeights.SemiBold });
        }
        else
        {
            var (name, heroName) = RuinerNames(pick.Ally, L);
            var row = new DockPanel();
            var hero = App.Host.Database.FindHero(pick.Ally.HeroId);
            if (hero != null && Services.HeroArt.Portrait(hero.Key) is ImageSource img)
            {
                var pic = new Border
                {
                    Width = 64, Height = 36, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 10, 0),
                    Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill }, VerticalAlignment = VerticalAlignment.Top
                };
                DockPanel.SetDock(pic, Dock.Left);
                row.Children.Add(pic);
            }
            var kda = new TextBlock
            {
                Text = $"{pick.Ally.Kills} / {pick.Ally.Deaths} / {pick.Ally.Assists}", FontFamily = (FontFamily)FindResource("MonoFont"),
                FontWeight = FontWeights.Bold, Foreground = Ui.Res("Red"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10, 2, 0, 0)
            };
            DockPanel.SetDock(kda, Dock.Right);
            row.Children.Add(kda);
            var info = new StackPanel();
            var title = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
            title.Inlines.Add(new System.Windows.Documents.Run(L.Get("share_ruiner_title").ToUpperInvariant() + "  ") { Foreground = Ui.Res("Red"), FontSize = 11, FontWeight = FontWeights.Bold });
            title.Inlines.Add(new System.Windows.Documents.Run(name) { Foreground = Ui.Res("Text"), FontWeight = FontWeights.Bold, FontSize = 15 });
            title.Inlines.Add(new System.Windows.Documents.Run(" · " + heroName) { Foreground = Ui.Res("Muted") });
            info.Children.Add(title);
            var reasons = pick.Reasons.Select(r => ShareCard.ReasonText(r, L)).Where(t => t.Length > 0).ToList();
            if (reasons.Count > 0)
                info.Children.Add(new TextBlock { Text = string.Join("  ·  ", reasons), Foreground = Ui.Res("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            row.Children.Add(info);
            stack.Children.Add(row);
        }
        box.Child = stack;
        return box;
    }
}
