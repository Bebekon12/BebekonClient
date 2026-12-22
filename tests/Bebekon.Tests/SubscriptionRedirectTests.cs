using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Bebekon.Core;
using Xunit;

namespace Bebekon.Tests;

public class SubscriptionRedirectTests
{
    [Theory]
    [InlineData(301)]
    [InlineData(302)]
    [InlineData(303)]
    [InlineData(307)]
    [InlineData(308)]
    public async Task TrailingSlashLoadsSubscriptionAndPreservesRequestHeaders(int code)
    {
        using var provider = new TcpListener(IPAddress.Loopback, 0);
        provider.Start();
        var origin = $"http://127.0.0.1:{((IPEndPoint)provider.LocalEndpoint).Port}";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var ct = timeout.Token;
        var serve = Task.Run(async () =>
        {
            for (var hop = 0; hop < 2; hop++)
            {
                using var client = await provider.AcceptTcpClientAsync(ct);
                await using var stream = client.GetStream();
                using var reader = new StreamReader(stream, leaveOpen: true);
                var canonical = code == 301 ? "/sub/node/" : "/sub/node/?format=links";
                var path = hop == 0 ? "/sub/node" : canonical;
                Assert.Equal($"GET {path} HTTP/1.1", await reader.ReadLineAsync(ct));
                var headers = new List<string>();
                while (await reader.ReadLineAsync(ct) is { Length: > 0 } line) headers.Add(line);
                foreach (var prefix in new[] { "User-Agent: clash.meta", "x-hwid:", "x-device-os:", "x-ver-os:", "Accept:", "Authorization: Basic " })
                    Assert.True(headers.Any(h => h.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)), $"Expected header {prefix}");
                var body = Encoding.UTF8.GetBytes(hop == 0 ? "<html>Moved</html>" : $"vless://{CoreTests.Id}@example.org:443?security=none&type=tcp#Demo");
                var destination = code == 301 ? origin + canonical : canonical;
                var status = hop == 0 ? $"{code} Redirect\r\nLocation: {destination}\r\nprofile-title: ignored" : "200 OK\r\nprofile-title: Final";
                if (code == 301 && hop == 1)
                {
                    using var buffer = new MemoryStream();
                    using (var compression = new GZipStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
                        compression.Write(Encoding.ASCII.GetBytes(Convert.ToBase64String(body)));
                    body = buffer.ToArray();
                    status += "\r\nContent-Type: text/plain\r\nContent-Encoding: gzip";
                }
                var header = $"HTTP/1.1 {status}\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(header), ct);
                await stream.WriteAsync(body, ct);
            }
        }, ct);
        var result = await SubscriptionLoader.LoadWithInfoAsync(origin.Replace("://", "://test:fixture@") + "/sub/node", ct);
        await serve;
        Assert.True(Assert.Single(result.Servers).Supported);
        Assert.Equal("Final", result.Info.Title);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://provider.example/sub/test")]
    [InlineData("https://provider.example:444/sub/test")]
    [InlineData("//other.example/sub/test")]
    [InlineData("https://provider.example.other.example/sub/test")]
    [InlineData("https://user@provider.example/sub/test")]
    [InlineData("https://provider.example@other.example/sub/test")]
    [InlineData("https://127.0.0.1/sub/test")]
    [InlineData("file:///sub/test")]
    [InlineData("/bad\\route")]
    public void InvalidOrDifferentOriginIsRefusedWithoutUrlInError(string? destination)
    {
        var error = Assert.Throws<UserError>(() => SubscriptionLoader.RedirectTarget(new Uri("https://provider.example/sub/private-link"), destination));
        Assert.DoesNotContain("private-link", error.Message);
        Assert.DoesNotContain(".example", error.Message);
    }

    [Theory]
    [InlineData("node/")]
    [InlineData("/sub/node/")]
    [InlineData("https://PROVIDER.example:443/sub/node/")]
    public void SameOriginCanCanonicalizeTheSubscriptionPath(string destination)
    {
        var result = SubscriptionLoader.RedirectTarget(new Uri("https://provider.example/sub/node"), destination);
        Assert.Equal("https://provider.example/sub/node/", result.AbsoluteUri);
    }

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 6)]
    public async Task RepeatedAndEndlessLocationsStopBeforeAnotherRequest(bool cycle, int count)
    {
        using var provider = new TcpListener(IPAddress.Loopback, 0);
        provider.Start();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var ct = timeout.Token;
        var serve = Task.Run(async () =>
        {
            for (var i = 0; i < count; i++)
            {
                using var client = await provider.AcceptTcpClientAsync(ct);
                await using var stream = client.GetStream();
                using var reader = new StreamReader(stream, leaveOpen: true);
                while (await reader.ReadLineAsync(ct) is { Length: > 0 }) { }
                var next = cycle ? (i + 1) % 2 : i + 1;
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 301 Moved\r\nLocation: /sub/{next}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"), ct);
            }
        }, ct);
        var error = await Assert.ThrowsAsync<UserError>(() => SubscriptionLoader.LoadAsync($"http://127.0.0.1:{((IPEndPoint)provider.LocalEndpoint).Port}/sub/0", ct));
        await serve;
        Assert.Contains(cycle ? "по кругу" : "Слишком много", error.Message);
    }
}
