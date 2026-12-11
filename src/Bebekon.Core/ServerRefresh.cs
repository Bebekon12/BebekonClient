using System.Text.Json;

namespace Bebekon.Core;

public static class ServerRefresh
{
    public static string ConnectionKey(Server s) => Key(s, s.Host);

    /// <summary>
    /// Identity of a running connection apart from its dial address. Some providers hand out a
    /// different front domain for the same node on every subscription download; a working tunnel
    /// keeps its address and the rotated one is used by the next connection.
    /// </summary>
    public static string SessionKey(Server s) => Key(s, "");

    private static string Key(Server s, string host) => JsonSerializer.Serialize(new {
        s.TrustTunnel,
        s.Type, s.Password, s.Cipher, s.AlterId, s.GlobalPadding, s.AuthenticatedLength, s.Plugin, s.PluginOptions, s.Obfs, s.ObfsPassword, s.UpMbps, s.DownMbps, s.ServerPorts, s.HopIntervalSeconds, s.TlsInsecure, s.CertificatePin, s.VerifyCertificateName, s.XhttpMode, s.XhttpExtra,
        Host = host, s.Port, s.Uuid, s.Security, s.Sni, s.PublicKey, s.ShortId, s.Fingerprint,
        s.Alpn, s.Flow, s.PacketEncoding, s.UdpEnabled, s.Transport, s.ServiceName, s.Path, s.TransportHost, s.UnsupportedReason
    });

    public static List<Server> Merge(string subscriptionId, IEnumerable<Server> previous,
        IEnumerable<Server> incoming, string? selectedId)
    {
        var prior = previous.Where(s => s.SubscriptionId == subscriptionId).ToArray();
        var result = incoming.ToList();
        var matches = new Server?[result.Count];
        var available = new HashSet<Server>(prior);
        var keys = new Dictionary<Server, string>();
        string Identity(Server server)
        {
            if (!keys.TryGetValue(server, out var key)) keys[server] = key = ConnectionKey(server);
            return key;
        }

        // Reserve exact matches across the whole download before considering weaker matches.
        // A newly inserted node with a recycled display name must not steal a pinned node's ID.
        void Match<TKey>(Func<Server, TKey> oldKey, Func<Server, TKey> newKey,
            IEqualityComparer<TKey>? comparer = null) where TKey : notnull
        {
            if (available.Count == 0) return;
            var index = new Dictionary<TKey, Queue<Server>>(comparer);
            foreach (var old in prior)
            {
                if (!available.Contains(old)) continue;
                var key = oldKey(old);
                if (!index.TryGetValue(key, out var queue)) index[key] = queue = new();
                queue.Enqueue(old);
            }
            for (var i = 0; i < result.Count; i++)
            {
                if (matches[i] is not null || !index.TryGetValue(newKey(result[i]), out var queue) ||
                    !queue.TryDequeue(out var old)) continue;
                matches[i] = old;
                available.Remove(old);
            }
        }
        Match(s => s.Id, s => s.Id);
        Match(s => s.Id, s => subscriptionId + ":" + s.Id);
        (string, string) Named(Server s) => (s.Name.ToUpperInvariant(), Identity(s));
        Match(Named, Named);
        Match(Identity, Identity);
        Match(s => s.Name, s => s.Name, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < result.Count; i++)
        {
            var node = result[i];
            var old = matches[i];
            node.SubscriptionId = subscriptionId;
            if (old is not null)
            {
                node.Id = old.Id; node.Favorite = old.Favorite;
                if (old.Type == "trusttunnel" && node.Type == "trusttunnel" && old.PreferredTrustTunnelTransport is "auto" or "http2" or "http3")
                { node.Transport = old.PreferredTrustTunnelTransport; node.PreferredTrustTunnelTransport = old.PreferredTrustTunnelTransport; keys.Remove(node); }
                if (Identity(old) == Identity(node))
                {
                    if (old.LatencyMs is not null) { node.Latency = old.Latency; node.MeasuredMode = old.MeasuredMode; node.LatencyMs = old.LatencyMs; }
                    node.DetectedCountry = old.DetectedCountry;
                }
            }
            else node.Id = subscriptionId + ":" + node.Id;
        }
        // Never silently choose a different server when the provider removes the selection.
        if (available.FirstOrDefault(s => s.Id == selectedId) is { } selected) result.Add(selected);
        return result;
    }
}
