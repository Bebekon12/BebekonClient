using System.Net;

namespace Bebekon.Core;

/// <summary>All requests use the caller's authenticated VPN probe client. No system proxy fallback.</summary>
public static class TunnelHealth
{
    public static async Task VerifyAsync(HttpClient http, CancellationToken ct, int staggerMs = 1200)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(12));
        async Task<bool> Probe(string url, int delay, bool checkAddress = false)
        {
            try
            {
                if (delay > 0) await Task.Delay(delay, budget.Token).ConfigureAwait(false);
                using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, budget.Token).ConfigureAwait(false);
                if (!checkAddress) return response.StatusCode == HttpStatusCode.NoContent;
                if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentLength > 128) return false;
                await response.Content.LoadIntoBufferAsync(128, budget.Token).ConfigureAwait(false);
                return IPAddress.TryParse((await response.Content.ReadAsStringAsync(budget.Token).ConfigureAwait(false)).Trim(), out _);
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException) { return false; }
        }

        // Most connections need just one request. A stalled endpoint can't consume the
        // entire deadline. The third endpoint is also used to display the VPN address.
        var probes = new List<Task<bool>>
        {
            Probe("https://www.gstatic.com/generate_204", 0),
            Probe("https://cp.cloudflare.com/generate_204", staggerMs),
            Probe("https://api.ipify.org", staggerMs * 2, checkAddress: true)
        };
        while (probes.Count > 0)
        {
            var completed = await Task.WhenAny(probes).ConfigureAwait(false);
            probes.Remove(completed);
            ct.ThrowIfCancellationRequested();
            if (!await completed.ConfigureAwait(false)) continue;
            budget.Cancel();
            await Task.WhenAll(probes).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            return;
        }
        throw new HttpRequestException("No valid response through the VPN probe.");
    }
}
