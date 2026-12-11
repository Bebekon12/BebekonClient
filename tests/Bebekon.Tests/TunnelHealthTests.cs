using System.Net;
using Bebekon.Core;
using Xunit;

namespace Bebekon.Tests;

public class TunnelHealthTests
{
    private sealed class Handler(Func<string, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            send(request.RequestUri!.Host, ct);
    }

    [Fact]
    public async Task SlowFirstEndpointDoesNotBlockWorkingTunnelAndLosersAreCancelled()
    {
        var cancelled = false;
        using var client = new HttpClient(new Handler(async (host, ct) =>
        {
            if (host == "www.gstatic.com")
            {
                try { await Task.Delay(Timeout.Infinite, ct); }
                finally { cancelled = true; }
            }
            return new(HttpStatusCode.NoContent);
        }));
        await TunnelHealth.VerifyAsync(client, default, 10).WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(cancelled);
    }

    [Theory]
    [InlineData("203.0.113.12", true)]
    [InlineData("2001:db8::8", true)]
    [InlineData("<html>sign in</html>", false)]
    public async Task Blocked204ChecksRequireAValidAddressResponse(string body, bool valid)
    {
        using var client = new HttpClient(new Handler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) })));
        var check = TunnelHealth.VerifyAsync(client, default, 0);
        if (valid) await check;
        else await Assert.ThrowsAsync<HttpRequestException>(() => check);
    }

    [Fact]
    public async Task CancellationIsNotAHealthFailure()
    {
        using var client = new HttpClient(new Handler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new(HttpStatusCode.NoContent);
        }));
        using var stop = new CancellationTokenSource(30);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TunnelHealth.VerifyAsync(client, stop.Token));
    }
}
