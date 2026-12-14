using System.Net;
using System.Net.Http;
using Roshiq.Core.Net;
using Xunit;

namespace Roshiq.Tests;

public class ServerApiTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> f) : HttpMessageHandler
    {
        public List<string> Urls { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Urls.Add(request.RequestUri!.ToString());
            return Task.FromResult(f(request));
        }
    }

    [Fact]
    public async Task FallsBackToCloudflareWhenOwnServerIsDown()
    {
        var h = new FakeHandler(r => r.RequestUri!.Host == "api.roshiq.ru"
            ? throw new HttpRequestException("no route")
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"ok\":true}") });
        using var http = new HttpClient(h);
        var (res, url) = await ServerApi.SendAsync(http, u => new HttpRequestMessage(HttpMethod.Get, u), "/contest");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.StartsWith(ServerApi.Fallback, url);

        // сразу после сбоя основной адрес пропускается
        var (res2, url2) = await ServerApi.SendAsync(http, u => new HttpRequestMessage(HttpMethod.Get, u), "/ping");
        Assert.StartsWith(ServerApi.Fallback, url2);
        Assert.Equal(ServerApi.Fallback + "/ping", h.Urls[^1]);
        Assert.DoesNotContain(ServerApi.Primary + "/ping", h.Urls);
    }

    [Fact]
    public async Task RoshiqJsonErrorIsNotTreatedAsServerDown()
    {
        var h = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent("{\"error\":\"x\"}", System.Text.Encoding.UTF8, "application/json") });
        using var http = new HttpClient(h);
        var (res, _) = await ServerApi.SendAsync(http, u => new HttpRequestMessage(HttpMethod.Post, u), "/explain");
        Assert.Equal(HttpStatusCode.BadGateway, res.StatusCode);
        Assert.Single(h.Urls);
    }

    [Fact]
    public async Task DoesNotRetryClientErrors()
    {
        var h = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));
        using var http = new HttpClient(h);
        var (res, _) = await ServerApi.SendAsync(http, u => new HttpRequestMessage(HttpMethod.Post, u), "/explain");
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        Assert.Single(h.Urls);
    }
}
