using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Layout;
using Roshiq.Core.Localization;
using Roshiq.Core.Models;
using Roshiq.GSI;
using Roshiq.Overlay;

namespace Roshiq.App.Views;

public partial class OverlaySettingsView : UserControl, IRefreshable
{
    private bool _ready;

    public OverlaySettingsView()
    {
        InitializeComponent();
        Loc.Instance.PropertyChanged += (_, _) => UpdateButtons();
        App.Host.Settings.Changed += (_, _) => { if (IsLoaded) Dispatcher.InvokeAsync(DrawPreview); };
    }

    public void Refresh()
    {
        _ready = false;
        var o = App.Host.Settings.Current.Overlay;
        ModeMinimal.IsChecked = o.Mode == OverlayMode.Minimal;
        ModeExpanded.IsChecked = o.Mode == OverlayMode.Expanded;
        ModeHidden.IsChecked = o.Mode == OverlayMode.Hidden;
        XSlider.Value = o.Panel.X;
        YSlider.Value = o.Panel.Y;
        WSlider.Value = o.Panel.W;
        HSlider.Value = o.Panel.H;
        ScaleSlider.Value = o.Scale;
        OpacitySlider.Value = o.Opacity;
        BuildProfiles();
        HideUnfocused.IsChecked = o.HideWhenGameNotFocused;
        SnapBox.IsChecked = o.SnapToEdges;
        HudBox.IsChecked = o.FollowDotaHud;
        AutoScaleBox.IsChecked = o.AutoScale;
        UpdateLayoutsText();
        ProcessName.Text = o.TargetProcess;
        UpdateTexts();
        UpdateButtons();
        DrawPreview();
        RefreshStreamer();
        _ready = true;
    }

    // ------------------------------------------------------------------ режим для стримеров (0.36)

    private void RefreshStreamer()
    {
        var st = App.Host.Settings.Current.Streamer;
        ObsBox.IsChecked = st.ObsSource;
        CaptureBox.IsChecked = st.ShowOverlayInCapture;
        IdentityBox.IsChecked = st.HideIdentity;
        var url = App.Host.Overlay.ObsUrl;
        ObsPanel.Visibility = st.ObsSource && url != null ? Visibility.Visible : Visibility.Collapsed;
        ObsUrlBox.Text = url ?? "";
        ObsText.Text = !st.ObsSource ? Loc.T("st_obs_off")
            : url != null ? Loc.T("st_obs_how")
            : Loc.Instance.Format("st_obs_failed", st.ObsPort, App.Host.Overlay.ObsError ?? "?");
    }

    private void Streamer_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        bool obs = ObsBox.IsChecked == true, capture = CaptureBox.IsChecked == true, identity = IdentityBox.IsChecked == true;
        App.Host.Settings.Update(s =>
        {
            s.Streamer.ObsSource = obs;
            s.Streamer.ShowOverlayInCapture = capture;
            s.Streamer.HideIdentity = identity;
        });
        App.Host.Overlay.ApplyStreamer();
        _ready = false;
        RefreshStreamer();
        _ready = true;
    }

    private void ObsCopy_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(ObsUrlBox.Text)) return;
        try { Clipboard.SetText(ObsUrlBox.Text); ObsText.Text = Loc.T("st_obs_copied"); }
        catch (Exception ex) { Log.Warn("OBS: не удалось скопировать адрес: " + ex.Message); }
    }

    private void UpdateTexts()
    {
        XText.Text = XSlider.Value.ToString("P0");
        YText.Text = YSlider.Value.ToString("P0");
        WText.Text = WSlider.Value.ToString("P0");
        HText.Text = HSlider.Value.ToString("P0");
        ScaleText.Text = ScaleSlider.Value.ToString("P0");
        OpacityText.Text = OpacitySlider.Value.ToString("P0");
        UpdateAutoScaleText();
    }

    /// <summary>«Сейчас: игра 3440×1440 → текст и значки ×135%».</summary>
    private void UpdateAutoScaleText()
    {
        var ov = App.Host.Overlay;
        var o = App.Host.Settings.Current.Overlay;
        var g = ov.Game;
        AutoScaleText.Text = !g.Found || g.ClientArea.IsEmpty
            ? Loc.T("ov_autoscale_nogame")
            : Loc.Instance.Format("ov_autoscale_now", g.ClientArea.Width, g.ClientArea.Height,
                (o.AutoScale ? ov.AutoScale : 1.0).ToString("P0"), ov.EffectiveScale.ToString("P0"));
    }

    private void AutoScale_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        App.Host.Settings.Update(s => s.Overlay.AutoScale = AutoScaleBox.IsChecked == true);
        App.Host.Overlay.Update();
        UpdateAutoScaleText();
    }

    private void UpdateButtons()
    {
        var ov = App.Host.Overlay;
        EditButton.Content = Loc.T(ov.EditMode ? "ov_edit_finish" : "ov_edit_start");
        TestButton.Content = Loc.T(ov.TestMode ? "dash_test_overlay_off" : "dash_test_overlay");
    }

    /// <summary>Схема экрана: зоны интерфейса Dota, которые оверлей не перекрывает, и текущее положение панели.</summary>
    private void DrawPreview()
    {
        Preview.Children.Clear();
        const double w = 320, h = 180;
        void AddZone(RelRect r, Brush fill, Brush? stroke, string? label)
        {
            var rect = new Rectangle { Width = r.W * w, Height = r.H * h, Fill = fill, Stroke = stroke, StrokeThickness = stroke == null ? 0 : 1.5, RadiusX = 3, RadiusY = 3 };
            Canvas.SetLeft(rect, r.X * w);
            Canvas.SetTop(rect, r.Y * h);
            Preview.Children.Add(rect);
            if (label == null) return;
            var tb = new TextBlock { Text = label, FontSize = 9.5, Foreground = Ui.Res(stroke == null ? "Faint" : "Accent"), FontFamily = (FontFamily)FindResource("DisplayFont") };
            Canvas.SetLeft(tb, r.X * w + 4);
            Canvas.SetTop(tb, r.Y * h + 2);
            Preview.Children.Add(tb);
        }
        AddZone(SafeZone.Minimap, Ui.Res("Panel3"), null, Loc.T("ov_zone_map"));
        AddZone(SafeZone.TopBar, Ui.Res("Panel3"), null, Loc.T("ov_zone_topbar"));
        AddZone(SafeZone.BottomHud, Ui.Res("Panel3"), null, Loc.T("ov_zone_hud"));
        var o = App.Host.Settings.Current.Overlay;
        if (!o.CardNearWidget) AddZone(SafeZone.ToastArea, Ui.Res("Panel2"), Ui.Res("LineStrong"), null);
        if (o.Mode == OverlayMode.Hidden) return;
        var panel = SafeZone.Clamp(o.Panel);
        // 0.24: компактный виджет ≈ 210 точек на 1080p
        if (o.Mode == OverlayMode.Minimal) panel = panel with { H = 210.0 / 1080 };
        panel = panel with { W = Math.Min(1 - panel.X, panel.W * o.Scale), H = Math.Min(1 - panel.Y, panel.H * o.Scale) };
        if (o.CardNearWidget)
        {
            var host = new PixelRect(0, 0, (int)w, (int)h);
            var card = CardPlacement.Place(panel.ToPixels(host), host, (int)(h * 0.1), 3);
            AddZone(RelRect.FromPixels(card, host), Ui.Res("Panel2"), Ui.Res("LineStrong"), null);
        }
        AddZone(panel, Ui.Res("AccentSoft"), Ui.Res("Accent"), "ROSHIQ");
    }

    private void Mode_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        var mode = ModeExpanded.IsChecked == true ? OverlayMode.Expanded : ModeHidden.IsChecked == true ? OverlayMode.Hidden : OverlayMode.Minimal;
        App.Host.Settings.Update(s => s.Overlay.Mode = mode);
    }

    private void Geometry_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        UpdateTexts();
        var rect = SafeZone.Clamp(new RelRect(XSlider.Value, YSlider.Value, WSlider.Value, HSlider.Value));
        App.Host.Settings.Update(s =>
        {
            s.Overlay.Panel = rect;
            if (App.Host.Overlay.CurrentLayoutKey is string key) s.Overlay.Layouts[key] = rect;
            s.Overlay.Opacity = OpacitySlider.Value;
            s.Overlay.Scale = Math.Round(ScaleSlider.Value, 2);
        });
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        var ov = App.Host.Overlay;
        ov.SetEditMode(!ov.EditMode);
        UpdateButtons();
        if (!ov.EditMode) Refresh(); // показать сохранённое положение
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        App.Host.Settings.Update(s =>
        {
            s.Overlay.Panel = new RelRect(0.78, 0.22, 0.19, 0.30);
            s.Overlay.Scale = 1.0;
        });
        Refresh();
    }

    private void Snap_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        bool on = SnapBox.IsChecked == true;
        App.Host.Settings.Update(s => s.Overlay.SnapToEdges = on);
    }

    private void Hud_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        bool on = HudBox.IsChecked == true;
        App.Host.Settings.Update(s => s.Overlay.FollowDotaHud = on);
        // применить сразу, не дожидаясь проверки раз в 30 секунд
        App.Host.Overlay.ApplyHud(on ? DotaHudSettings.Read(App.Host.SteamAccount) ?? HudLayout.Default : HudLayout.Default);
        Refresh();
    }

    private void ResetLayouts_Click(object sender, RoutedEventArgs e)
    {
        App.Host.Overlay.ResetLayouts();
        UpdateLayoutsText();
    }

    /// <summary>Для каких разрешений окна игры запомнено положение панели.</summary>
    private void UpdateLayoutsText()
    {
        var L = Loc.Instance;
        var o = App.Host.Settings.Current.Overlay;
        var current = App.Host.Overlay.CurrentLayoutKey;
        var keys = o.Layouts.Keys.OrderBy(k => k).Select(k => LayoutMemory.Pretty(k) + (k == current ? " ✓" : "")).ToList();
        LayoutsText.Text = keys.Count == 0 ? L.Get("ov_layouts_none") : L.Format("ov_layouts", string.Join(", ", keys));
        ResetLayoutsButton.Visibility = o.Layouts.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>0.24: калибровка экрана — то же, что шаг мастера настройки, в отдельном окне.</summary>
    private void Calibrate_Click(object sender, RoutedEventArgs e)
    {
        var w = new Window
        {
            Title = Loc.T("ov_calibrate"), Owner = Window.GetWindow(this), WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize,
            Background = Ui.Res("Bg"), Foreground = Ui.Res("Text"), FontFamily = new FontFamily("Segoe UI"), FontSize = 13,
            Content = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 760,
                Content = new Border { Padding = new Thickness(24, 20, 24, 20), Child = new ScreenCalibrator() }
            }
        };
        if (Application.Current.TryFindResource("AppIcon") is ImageSource icon) w.Icon = icon;
        w.ShowDialog();
        Refresh();
    }

    private void Test_Click(object sender, RoutedEventArgs e)
    {
        App.Host.Overlay.TestMode = !App.Host.Overlay.TestMode;
        UpdateButtons();
    }

    private void OpenKeys_Click(object sender, RoutedEventArgs e) => SettingsHostView.Instance?.SelectTab("keys");

    /// <summary>Кнопки профилей: выбор применяет режим, положение, масштаб и прозрачность.</summary>
    private void BuildProfiles()
    {
        var s = App.Host.Settings.Current;
        ProfilePanel.Children.Clear();
        foreach (var profile in s.OverlayProfiles)
        {
            var rb = new RadioButton
            {
                Style = (Style)FindResource("Segment"),
                GroupName = "OverlayProfile",
                Content = profile.Name,
                Tag = profile.Id,
                Margin = new Thickness(0, 0, 8, 8),
                IsChecked = profile.Id == s.ActiveOverlayProfile
            };
            rb.Checked += (_, _) =>
            {
                if (!_ready) return;
                var id = profile.Id;
                App.Host.Settings.Update(x =>
                {
                    var p = x.OverlayProfiles.FirstOrDefault(pp => pp.Id == id);
                    if (p == null) return;
                    p.ApplyTo(x.Overlay);
                    x.ActiveOverlayProfile = id;
                });
                var applied = Loc.Instance.Format("prof_applied", profile.Name);
                Dispatcher.InvokeAsync(() => { Refresh(); ProfileStatus.Text = applied; });
            };
            ProfilePanel.Children.Add(rb);
        }
    }

    private void SaveProfile_Click(object sender, RoutedEventArgs e)
    {
        var s = App.Host.Settings.Current;
        var id = s.ActiveOverlayProfile ?? s.OverlayProfiles.FirstOrDefault()?.Id;
        if (id == null) return;
        string name = "";
        App.Host.Settings.Update(x =>
        {
            var p = x.OverlayProfiles.FirstOrDefault(pp => pp.Id == id);
            if (p == null) return;
            p.CopyFrom(x.Overlay);
            x.ActiveOverlayProfile = id;
            name = p.Name;
        });
        ProfileStatus.Text = Loc.Instance.Format("prof_saved", name);
    }

    private void Behavior_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        App.Host.Settings.Update(s =>
        {
            s.Overlay.HideWhenGameNotFocused = HideUnfocused.IsChecked == true;
            if (!string.IsNullOrWhiteSpace(ProcessName.Text)) s.Overlay.TargetProcess = ProcessName.Text.Trim();
        });
    }
}
