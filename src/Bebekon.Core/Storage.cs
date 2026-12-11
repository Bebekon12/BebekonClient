using System.Security.Cryptography;
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Bebekon.Core;

public static class Paths
{
    public static string UserRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BebekonVPN");
    public static string Logs => Path.Combine(UserRoot, "logs");
}
#if WINDOWS
public sealed class StateStore(string? root = null)
{
    public string Root { get; } = root ?? Paths.UserRoot;
    public AppState Load()
    {
        var path = Path.Combine(Root, "state.dpapi"); if (!File.Exists(path)) return new();
        try
        {
            var data = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
            try { var state = JsonSerializer.Deserialize<AppState>(data, Json.Options) ?? throw new JsonException(); if (state.SchemaVersion != 1 || state.Profiles.Count == 0) throw new JsonException(); foreach (var p in state.Profiles) RuleValidation.Validate(p); return state; }
            finally { CryptographicOperations.ZeroMemory(data); }
        }
        catch (Exception e) when (e is CryptographicException or JsonException or UserError) { throw new UserError("Не удалось прочитать защищённые настройки. Сохраните state.dpapi перед восстановлением."); }
    }
    public void Save(AppState state)
    {
        Directory.CreateDirectory(Root);
        var data = JsonSerializer.SerializeToUtf8Bytes(state, Json.Options);
        try { var protectedData = ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser); var path = Path.Combine(Root, "state.dpapi"); File.WriteAllBytes(path + ".new", protectedData); File.Move(path + ".new", path, true); }
        finally { CryptographicOperations.ZeroMemory(data); }
    }
    private string PendingImport => Path.Combine(Root, "pending-import.dpapi");
    public void SavePendingImport(string link)
    {
        if (link.Length > 16_384 || !ImportLink.IsLink(link)) throw new UserError("Некорректная ссылка импорта.");
        Directory.CreateDirectory(Root);
        var bytes = Encoding.UTF8.GetBytes(link);
        var staged = PendingImport + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllBytes(staged, ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser));
            File.Move(staged, PendingImport, true);
        }
        finally { CryptographicOperations.ZeroMemory(bytes); File.Delete(staged); }
    }

    public string? TakePendingImport()
    {
        if (!File.Exists(PendingImport)) return null;
        var pending = PendingImport + ".reading";
        File.Move(PendingImport, pending, true);
        try
        {
            var info = new FileInfo(pending);
            if (info.Length > 128 * 1024 || DateTime.UtcNow - info.LastWriteTimeUtc > TimeSpan.FromMinutes(2)) return null;
            var bytes = ProtectedData.Unprotect(File.ReadAllBytes(pending), null, DataProtectionScope.CurrentUser);
            try { return Encoding.UTF8.GetString(bytes); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        finally { File.Delete(pending); }
    }

    public void SaveConnection(ConnectSpec spec)
    {
        var dir = Path.Combine(Root, "runtime"); Directory.CreateDirectory(dir);
        var data = JsonSerializer.SerializeToUtf8Bytes(spec, Json.Options);
        try { File.WriteAllBytes(Path.Combine(dir, "connection.dpapi"), ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser)); }
        finally { CryptographicOperations.ZeroMemory(data); }
    }
}
#endif
public sealed class SafeLog(string directory, string name)
{
    private static readonly ConcurrentDictionary<string, object> Gates = new(StringComparer.OrdinalIgnoreCase);
    private readonly string path = Path.GetFullPath(Path.Combine(directory, name + ".log"));
    public void Write(string message)
    {
        // Parallel probe cores use different SafeLog instances for the same file.
        lock (Gates.GetOrAdd(path, static _ => new()))
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length > 1024 * 1024) { for (var i = 2; i >= 1; i--) if (File.Exists(path + "." + i)) File.Move(path + "." + i, path + "." + (i + 1), true); File.Move(path, path + ".1", true); }
                File.AppendAllText(path, DateTimeOffset.Now.ToString("O") + " " + Redact(message) + Environment.NewLine);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Logging is best effort: an external lock/full disk must never
                // throw out of a process-output callback and terminate the app.
            }
        }
    }
    public static string Recent(string directory, int count = 120)
    {
        if (count <= 0) return "";
        // Merge per-file tails chronologically. File enumeration order previously hid
        // all recent core events whenever the service had written enough messages.
        var lines = new List<string>();
        foreach (var name in new[] { "app", "service", "core" })
        {
            var path = Path.Combine(directory, name + ".log");
            try
            {
                if (!File.Exists(path)) continue;
                using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(input);
                var tail = new Queue<string>();
                while (reader.ReadLine() is { } line)
                {
                    if (tail.Count >= count) tail.Dequeue();
                    tail.Enqueue(line);
                }
                lines.AddRange(tail);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return string.Join(Environment.NewLine, lines.Order(StringComparer.Ordinal).TakeLast(count).Select(Redact));
    }

    public static string Redact(string message)
    {
        message = Regex.Replace(message, @"(?i)\b(?:https?|vless|vmess|ss|trojan|hysteria2?|hy2|tt|tuic|bebekon|socks5?)://\S+", "[private-link]");
        message = Regex.Replace(message, @"(?i)\b[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}\b", "[id]");
        message = Regex.Replace(message, @"(?i)\b(?:basic|bearer)\s+[^\s,]+", "[authorization]");
        message = Regex.Replace(message, """(?i)(uuid|password|public[_-]?key|private[_-]?key|short[_-]?id|token|secret|authorization|api[_-]?key)["']?\s*[:=]\s*(?:"(?:\\.|[^"\\])*"|'[^']*'|[^\s,]+)""", "$1=[secret]");
        return message.Length > 2000 ? message[..2000] : message;
    }
}
