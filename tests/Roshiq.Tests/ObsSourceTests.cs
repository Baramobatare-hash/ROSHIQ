using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using Roshiq.Core.Settings;
using Roshiq.Core.Streaming;
using Xunit;

namespace Roshiq.Tests;

/// <summary>0.36: режим для стримеров — страница оверлея для OBS.</summary>
public class ObsSourceTests
{
    private static string Get(string path, string host = "127.0.0.1:53743") => $"GET {path} HTTP/1.1\r\nHost: {host}\r\nUser-Agent: obs\r\n\r\n";

    [Fact]
    public void Route_ServesPageAndState_OnlyForLocalHost()
    {
        var page = ObsSource.Route(Get("/"), 53743, "{\"a\":1}");
        Assert.Equal(200, page.Status);
        Assert.StartsWith("text/html", page.ContentType);
        Assert.Contains("/state", page.Body);

        var withQuery = ObsSource.Route(Get("/?panel=0&scale=1.3"), 53743, "{}");
        Assert.Equal(200, withQuery.Status);

        var state = ObsSource.Route(Get("/state", "localhost:53743"), 53743, "{\"a\":1}");
        Assert.Equal(200, state.Status);
        Assert.Equal("{\"a\":1}", state.Body);

        Assert.Equal(403, ObsSource.Route(Get("/state", "evil.example:53743"), 53743, "{}").Status);
        Assert.Equal(403, ObsSource.Route(Get("/state", "127.0.0.1:1"), 53743, "{}").Status);
        Assert.Equal(404, ObsSource.Route(Get("/secret"), 53743, "{}").Status);
        Assert.Equal(405, ObsSource.Route("POST /state HTTP/1.1\r\nHost: 127.0.0.1:53743\r\n\r\n", 53743, "{}").Status);
        Assert.Equal(404, ObsSource.Route("", 53743, "{}").Status);
    }

    [Fact]
    public void Serialize_IsCamelCase_AndSkipsEmptyToast()
    {
        var json = ObsSource.Serialize(new ObsState
        {
            Visible = true, Title = "BKB", GoldProgress = 0.5,
            Timers = new[] { new ObsTimer("Рошан", "7:10", Urgent: true) },
        });
        Assert.Contains("\"visible\":true", json);
        Assert.Contains("\"goldProgress\":0.5", json);
        Assert.Contains("\"name\":\"Рошан\"", json);
        Assert.DoesNotContain("\"toast\"", json);

        var withToast = ObsSource.Serialize(ObsState.Empty with { Toast = new ObsToast(3, "ROSHIQ", "Нет ТП", true, 123) });
        Assert.Contains("\"toast\":{\"id\":3", withToast);
    }

    [Fact]
    public async Task Server_AnswersOnLoopback()
    {
        int port;
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        using var obs = new ObsSource(port);
        Assert.True(obs.Start());
        obs.Publish(new ObsState { Visible = true, Title = "Сапоги" });
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var body = await http.GetStringAsync($"http://127.0.0.1:{port}/state");
        Assert.Contains("\"title\":\"Сапоги\"", body);
        var page = await http.GetStringAsync($"http://127.0.0.1:{port}/");
        Assert.Contains("<html", page);
        obs.Stop();
        Assert.False(obs.IsRunning);
    }

    [Fact]
    public void StreamerSettings_DefaultsAndPortClash()
    {
        var s = new AppSettings().Normalize();
        Assert.False(s.Streamer.ObsSource);
        Assert.False(s.Streamer.HideIdentity);
        Assert.False(s.Streamer.ShowOverlayInCapture);
        Assert.Equal(StreamerSettings.DefaultObsPort, s.Streamer.ObsPort);

        var clash = new StreamerSettings { ObsPort = 53742 };
        clash.Normalize(53742);
        Assert.NotEqual(53742, clash.ObsPort);
        var bad = new StreamerSettings { ObsPort = 80 };
        bad.Normalize(53742);
        Assert.Equal(StreamerSettings.DefaultObsPort, bad.ObsPort);
    }
}
