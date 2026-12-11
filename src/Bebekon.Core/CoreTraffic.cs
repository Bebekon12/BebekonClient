using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bebekon.Core;

public sealed record TrafficSnapshot(double UploadBytesPerSecond, double DownloadBytesPerSecond,
    long UploadBytes, long DownloadBytes, DateTimeOffset SampledAt, string? ActiveOutbound = null);

/// <summary>Service-private loopback statistics. The control secret never crosses IPC.</summary>
public sealed class CoreTraffic : IDisposable
{
    private readonly CancellationTokenSource stop = new();
    private readonly HttpClient http = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(2), MaxResponseContentBufferSize = 16 * 1024 * 1024 };
    private readonly int port = LatencyService.FreePort();
    private readonly string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private TrafficSnapshot? snapshot;
    /// <summary>Recently carried domains, kept only in memory for the life of this core.</summary>
    public RecentDestinationLog Recent { get; } = new();
    private Task? loop;
    private bool trackAuto;
    private VpnFallback.Group[] fallbackGroups = [];
    private HttpClient? fallbackController;
    public bool HasHealthyFallback => !stop.IsCancellationRequested && fallbackGroups.Any(group => group.Healthy);
    public TrafficSnapshot? Snapshot => !stop.IsCancellationRequested && Volatile.Read(ref snapshot) is { } current && DateTimeOffset.UtcNow - current.SampledAt < TimeSpan.FromSeconds(4) ? current : null;

    public string AddToConfig(string config)
    {
        var document = JsonNode.Parse(config)!;
        fallbackGroups = VpnFallback.ReadGroups(document.AsObject());
        trackAuto = document["outbounds"] is JsonArray outbounds &&
            outbounds.Any(node => (string?)node?["tag"] == "vpn" && (string?)node?["type"] == "urltest");
        document["experimental"] ??= new JsonObject();
        document["experimental"]!["clash_api"] = new JsonObject {
            ["external_controller"] = "127.0.0.1:" + port, ["secret"] = secret,
            ["access_control_allow_origin"] = new JsonArray("http://localhost"),
            ["access_control_allow_private_network"] = false
        };
        return document.ToJsonString(Json.Options);
    }
    public void Start()
    {
        if (loop is not null) throw new InvalidOperationException("Traffic sampling already started.");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        loop = ReadAsync();
        if (fallbackGroups.Length > 0)
        {
            fallbackController = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
            {
                Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = 64 * 1024
            };
            fallbackController.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secret);
            _ = new VpnFallback(fallbackController, new($"http://127.0.0.1:{port}/"), fallbackGroups).RunAsync(stop.Token);
        }
    }
    private async Task ReadAsync()
    {
        long lastUp = 0, lastDown = 0; var clock = Stopwatch.StartNew(); var lastTime = clock.Elapsed.TotalSeconds;
        string? active = null; var tick = 0;
        var connections = new Uri($"http://127.0.0.1:{port}/connections");
        var groupUri = new Uri($"http://127.0.0.1:{port}/proxies/vpn");
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var response = await http.GetAsync(connections, stop.Token);
                response.EnsureSuccessStatusCode();
                // HttpClient already buffered and bounded the response. Parse its UTF-8 bytes
                // directly instead of materializing a new UTF-16 connection list each second.
                await using var body = await response.Content.ReadAsStreamAsync(stop.Token);
                using var data = await JsonDocument.ParseAsync(body, cancellationToken: stop.Token);
                if (!TryReadTotals(data.RootElement, out var up, out var down)) throw new JsonException("Invalid traffic totals.");
                Recent.Observe(data.RootElement, DateTimeOffset.UtcNow);
                if (trackAuto && tick++ % 5 == 0)
                {
                    try
                    {
                        using var group = await http.GetAsync(groupUri, stop.Token);
                        if (group.IsSuccessStatusCode)
                        {
                            using var g = JsonDocument.Parse(await group.Content.ReadAsStringAsync(stop.Token));
                            active = g.RootElement.TryGetProperty("now", out var now) && now.ValueKind == JsonValueKind.String &&
                                now.GetString() is { Length: <= 12 } tag && tag.StartsWith("auto-", StringComparison.Ordinal) ? tag : null;
                        }
                    }
                    catch (Exception e) when (e is HttpRequestException or JsonException or IOException or OperationCanceledException or InvalidOperationException)
                    { /* Outbound metadata is optional. Still publish this sample. */ }
                }
                var time = clock.Elapsed.TotalSeconds; var elapsed = time - lastTime;
                Volatile.Write(ref snapshot, new TrafficSnapshot(
                    elapsed > 0 ? Math.Max(0, up - lastUp) / elapsed : 0,
                    elapsed > 0 ? Math.Max(0, down - lastDown) / elapsed : 0,
                    up, down, DateTimeOffset.UtcNow, active));
                lastUp = up; lastDown = down; lastTime = time;
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or IOException or InvalidOperationException or ObjectDisposedException) { }
            try { await Task.Delay(1000, stop.Token); } catch (OperationCanceledException) { break; }
        }
    }
    internal static bool TryReadTotals(JsonElement root, out long upload, out long download)
    {
        upload = download = 0;
        return root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("uploadTotal", out var up) && up.ValueKind == JsonValueKind.Number &&
            root.TryGetProperty("downloadTotal", out var down) && down.ValueKind == JsonValueKind.Number &&
            up.TryGetInt64(out upload) && upload >= 0 && down.TryGetInt64(out download) && download >= 0;
    }
    public void Dispose() { stop.Cancel(); http.Dispose(); fallbackController?.Dispose(); Volatile.Write(ref snapshot, null); }
}
