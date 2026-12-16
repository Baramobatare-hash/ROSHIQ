using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Roshiq.App.Services;
using Roshiq.Core.Localization;
using Roshiq.Core.Settings;

namespace Roshiq.App.Views;

/// <summary>0.45: Настройки → Клипы. Запись последних секунд игры по горячей клавише.</summary>
public partial class ClipsView : UserControl, IRefreshable
{
    private bool _loading;

    public ClipsView()
    {
        InitializeComponent();
        foreach (var len in ClipSettings.Lengths)
        {
            var rb = new RadioButton
            {
                Style = (Style)FindResource("Segment"),
                GroupName = "ClipLen",
                Content = Loc.Instance.Format("clip_sec", len),
                Tag = len,
            };
            rb.Checked += Options_Changed;
            LengthPanel.Children.Add(rb);
        }
        Loaded += (_, _) => App.Host.Clips.StateChanged += OnStateChanged;
        Unloaded += (_, _) => App.Host.Clips.StateChanged -= OnStateChanged;
    }

    private void OnStateChanged(object? sender, EventArgs e) => Dispatcher.InvokeAsync(RefreshStatus);

    public void Refresh()
    {
        _loading = true;
        try
        {
            var c = App.Host.Settings.Current.Clips;
            EnabledBox.IsChecked = c.Enabled;
            foreach (RadioButton rb in LengthPanel.Children) rb.IsChecked = (int)rb.Tag == c.LengthSec;
            (c.Quality switch { 0 => Q0, 2 => Q2, _ => Q1 }).IsChecked = true;
            (c.Fps == 30 ? Fps30 : Fps60).IsChecked = true;
            AudioBox.IsChecked = c.Audio;
            FolderBox.Text = App.Host.Clips.Folder;
            var hk = App.Host.Settings.Current.Overlay.ClipHotkey;
            HotkeyText.Text = Loc.Instance.Format("clip_hotkey", hk);
        }
        finally { _loading = false; }
        RefreshStatus();
    }

    private void RefreshStatus()
    {
        var L = Loc.Instance;
        var svc = App.Host.Clips;
        var c = App.Host.Settings.Current.Clips;
        string text = svc.State switch
        {
            ClipState.Off => c.Enabled ? L.Get("clip_st_starting") : L.Get("clip_st_off"),
            ClipState.NeedFfmpeg => L.Get("clip_st_need_ffmpeg"),
            ClipState.Installing => svc.InstallProgress >= 0
                ? L.Format("clip_st_installing", (int)Math.Round(svc.InstallProgress * 100))
                : L.Get("clip_st_installing_unknown"),
            ClipState.WaitingForGame => L.Format("clip_st_waiting", App.Host.Settings.Current.Overlay.ClipHotkey),
            ClipState.Checking => L.Get("clip_st_checking"),
            ClipState.Recording => L.Format("clip_st_recording", App.Host.Settings.Current.Overlay.ClipHotkey, c.LengthSec,
                EncoderName(svc.ActiveEncoder), svc.AudioActive ? L.Get("clip_st_with_audio") : L.Get("clip_st_no_audio")),
            ClipState.Error => L.Get(svc.ErrorKey ?? "clip_err_ffmpeg"),
            _ => ""
        };
        StatusText.Text = text;
        StatusText.Foreground = (System.Windows.Media.Brush)FindResource(svc.State == ClipState.Error ? "Red" : svc.State == ClipState.Recording ? "Accent" : "Text");
        bool needInstall = c.Enabled && !FfmpegTool.Installed;
        InstallPanel.Visibility = needInstall || svc.State == ClipState.Installing ? Visibility.Visible : Visibility.Collapsed;
        InstallButton.IsEnabled = svc.State != ClipState.Installing;
        CancelInstallButton.Visibility = svc.State == ClipState.Installing ? Visibility.Visible : Visibility.Collapsed;
        InstallBar.Visibility = svc.State == ClipState.Installing ? Visibility.Visible : Visibility.Collapsed;
        InstallBar.IsIndeterminate = svc.InstallProgress < 0;
        if (svc.InstallProgress >= 0) InstallBar.Value = svc.InstallProgress;
        RecheckButton.Visibility = c.Enabled && FfmpegTool.Installed ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string EncoderName(string? enc) => enc switch
    {
        "h264_nvenc" => "NVIDIA NVENC",
        "h264_amf" => "AMD AMF",
        "h264_qsv" => "Intel Quick Sync",
        "h264_mf" => "Windows Media Foundation",
        _ => "—"
    };

    private void Enabled_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool on = EnabledBox.IsChecked == true;
        App.Host.Settings.Update(s => s.Clips.Enabled = on);
        App.Host.Clips.Poke();
        RefreshStatus();
    }

    private void Options_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || !IsInitialized) return;
        int len = LengthPanel.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as int? ?? 30;
        int q = Q0.IsChecked == true ? 0 : Q2.IsChecked == true ? 2 : 1;
        int fps = Fps30.IsChecked == true ? 30 : 60;
        bool audio = AudioBox.IsChecked == true;
        App.Host.Settings.Update(s =>
        {
            s.Clips.LengthSec = len;
            s.Clips.Quality = q;
            s.Clips.Fps = fps;
            s.Clips.Audio = audio;
        });
        App.Host.Clips.Poke();
        RefreshStatus();
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        await App.Host.Clips.InstallFfmpegAsync();
        RefreshStatus();
    }

    private void CancelInstall_Click(object sender, RoutedEventArgs e) => App.Host.Clips.CancelInstall();

    private void Recheck_Click(object sender, RoutedEventArgs e)
    {
        App.Host.Clips.Recheck();
        RefreshStatus();
    }

    private void OpenKeys_Click(object sender, RoutedEventArgs e) => SettingsHostView.Instance?.SelectTab("keys");

    private void PickFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog();
        if (Directory.Exists(App.Host.Clips.Folder)) dlg.InitialDirectory = App.Host.Clips.Folder;
        var owner = Window.GetWindow(this);
        if ((owner != null ? dlg.ShowDialog(owner) : dlg.ShowDialog()) != true) return;
        var folder = dlg.FolderName;
        App.Host.Settings.Update(s => s.Clips.Folder = string.Equals(folder, ClipService.DefaultFolder, StringComparison.OrdinalIgnoreCase) ? null : folder);
        FolderBox.Text = App.Host.Clips.Folder;
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(App.Host.Clips.Folder);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + App.Host.Clips.Folder + "\"") { UseShellExecute = true });
        }
        catch { }
    }
}
