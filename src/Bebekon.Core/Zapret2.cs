using System.Text.RegularExpressions;

namespace Bebekon.Core;

public static partial class Zapret
{
    // Read only the declarative assignments used by the distribution. The resulting
    // arguments still pass through ParseV2, including those supplied by service.bat.
    public static string ExpandYoutubeWs(string batch, string service, string mode)
    {
        if (!batch.Contains("%YoutubeWS", StringComparison.OrdinalIgnoreCase)) return batch;
        string options = "", profile = "";
        if (mode != "disabled")
        {
            if (!Regex.IsMatch(mode, @"^[a-z0-9-]{1,48}$")) throw new UserError("Неизвестный режим YouTube WS.");
            var definition = Regex.Match(service.Replace("\r",""), "^call :youtube_ws_mode " + Regex.Escape(mode) +
                " \"([^\"\\n]*)\"(?: \"([^\"\\n]*)\")?[ \\t]*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            if (!definition.Success) throw new UserError("В service.bat отсутствует выбранный режим YouTube WS.");
            string Assignment(string variable)
            {
                var match = Regex.Match(service.Replace("\r",""), "^set \"" + variable + "=([^\n]+)\"[ \\t]*$",
                    RegexOptions.Multiline | RegexOptions.IgnoreCase);
                return match.Success ? match.Groups[1].Value : throw new UserError("Не найдены параметры YouTube WS.");
            }
            options = Assignment("YoutubeWSOptions") + " " + definition.Groups[2].Value;
            profile = Assignment("YoutubeWSProfile").Replace("%YoutubeWSActions%", definition.Groups[1].Value, StringComparison.OrdinalIgnoreCase);
        }
        return batch.Replace("%YoutubeWSOptions%", options, StringComparison.OrdinalIgnoreCase)
            .Replace("%YoutubeWSProfile%", profile, StringComparison.OrdinalIgnoreCase);
    }

    private static ZapretProfile ParseV2(string name, string command, string bin, string lists)
    {
        var lua = Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(bin))!, "lua");
        var args = new List<string>();
        static string FileIn(string value, string prefix, string directory, string extension)
        {
            if (!value.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) throw new UserError("Недопустимый путь профиля zapret2.");
            var leaf = value[prefix.Length..];
            if (!Regex.IsMatch(leaf, @"^[A-Za-z0-9_()-][A-Za-z0-9_(). -]{0,99}$") ||
                !Path.GetExtension(leaf).Equals(extension,StringComparison.OrdinalIgnoreCase))
                throw new UserError("Недопустимое имя файла zapret2.");
            return Path.Combine(directory,leaf);
        }
        foreach (var token in Tokens(command))
        {
            if (token == "--new") { args.Add(token); continue; }
            var split = token.IndexOf('=');
            if (split <= 2) throw new UserError("Некорректный параметр zapret2.");
            var key = token[..split];
            var value = token[(split+1)..].Replace("%GameFilterTCP%",GameFilterOff,StringComparison.OrdinalIgnoreCase)
                .Replace("%GameFilterUDP%",GameFilterOff,StringComparison.OrdinalIgnoreCase);
            switch (key)
            {
                case "--lua-init" when value == "zero256=string.rep(string.char(0),256)": break;
                case "--lua-init":
                    var prefix = value.StartsWith(@"@..\lua\",StringComparison.OrdinalIgnoreCase) ? @"@..\lua\" : "@%LUA%";
                    value = "@" + FileIn(value,prefix,lua,".lua"); break;
                case "--hostlist": case "--hostlist-exclude": case "--ipset": case "--ipset-exclude":
                    value = FileIn(value,"%LISTS%",lists,".txt"); break;
                case "--blob":
                    if (!Regex.IsMatch(value,@"^[A-Za-z0-9_]+:0x(?:[A-Fa-f0-9]{2})+$")) throw new UserError("Недопустимый blob zapret2.");
                    break;
                case "--name":
                    if (value.Length is 0 or > 160 || value.Any(char.IsControl)) throw new UserError("Недопустимое название стратегии zapret2.");
                    break;
                case "--wf-tcp-out": case "--wf-udp-out": case "--wf-tcp-empty":
                case "--filter-tcp": case "--filter-udp": case "--filter-l7": case "--template":
                case "--import": case "--payload": case "--in-range": case "--out-range": case "--lua-desync":
                case "--ipcache-hostname": case "--ipcache-lifetime": case "--hostlist-domains": case "--hostlist-exclude-domains":
                    if (!Regex.IsMatch(value,@"^[A-Za-z0-9_.,=:+-]+$")) throw new UserError("Недопустимое значение параметра zapret2: " + key);
                    break;
                default: throw new UserError("Неподдерживаемый параметр zapret2: " + key);
            }
            args.Add(key + "=" + value);
        }
        if (!args.Any(a => a.StartsWith("--wf-tcp-out=") || a.StartsWith("--wf-udp-out="))) throw new UserError("Нет фильтра трафика zapret2.");
        var methods = args.Where(a => a.StartsWith("--lua-desync=")).Select(a => a["--lua-desync=".Length..].Split(':')[0]).Distinct();
        return new(name,[..args],"Zapret 2 · " + string.Join(", ",methods)) { Executable = "winws2.exe" };
    }
}
