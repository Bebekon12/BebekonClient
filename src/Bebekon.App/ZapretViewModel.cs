using System.Diagnostics;
using System.Windows.Input;

namespace Bebekon.App;

/// <summary>zapret (WinDivert) managed by the helper: one switch, an import, and an automatic profile search.</summary>
public sealed partial class MainViewModel
{
    private ZapretStatus? zapretStatus;
    public ZapretStatus? ZapretState { get => zapretStatus; private set { if (Set(ref zapretStatus, value)) { Notify(nameof(ZapretSummary)); Notify(nameof(ZapretEnabled)); } } }
    public string ZapretSummary => zapretStatus switch
    {
        null => T("Выберите «Настроить», чтобы проверить установку и выбрать профиль.", "Open settings to check the installation and choose a profile."),
        { Installed: false } => T("Обход блокировок без VPN через WinDivert. Папка zapret ещё не импортирована.", "Bypass blocks without VPN through WinDivert. No zapret folder imported yet."),
        { Running: true, Profile: { } profile } => (zapretStatus.Version2 ? "Zapret 2 · " : "Zapret · ") + T("работает · ", "running · ") + profile,
        { Error: { } problem } => problem,
        _ => T("Выключен · профиль ", "Off · profile ") + Settings.ZapretProfile
    };
    public bool ZapretEnabled
    {
        get => Settings.ZapretEnabled;
        set
        {
            if (Settings.ZapretEnabled == value) return;
            Settings.ZapretEnabled = value; Save(); Notify();
            _ = SetZapretEnabledAsync(value);
        }
    }
    private async Task SetZapretEnabledAsync(bool requested)
    {
        if (await ApplyZapretAsync() || lifetime.IsCancellationRequested || Settings.ZapretEnabled != requested) return;
        Settings.ZapretEnabled = ZapretState?.Running == true;
        Save(); Notify(nameof(ZapretEnabled)); Notify(nameof(ZapretSummary));
    }
    public ICommand ConfigureZapret => configureZapret ??= Async(async _ => { await RefreshZapretAsync(); Dialogs.ZapretSettings(this); });
    private ICommand? configureZapret;

    private readonly SemaphoreSlim zapretGate = new(1, 1);
    internal async Task SelectZapretProfileAsync(string name)
    {
        if (Settings.ZapretProfile == name) return;
        var previous = Settings.ZapretProfile;
        Settings.ZapretProfile = name;
        if (Settings.ZapretEnabled && !await ApplyZapretAsync())
        {
            Settings.ZapretProfile = previous;
            var failure = Banner;
            await ApplyZapretAsync();
            throw new UserError(failure ?? T("Не удалось сменить профиль.", "Could not switch profiles."));
        }
        Save(); Notify(nameof(ZapretSummary));
    }

    private IEnumerable<string> VpnServerHosts => Data.Servers.Select(s => s.Host).Where(h => h.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);
    private async Task<ServiceResponse> ZapretCommandAsync(ServiceRequest request)
    {
        await EnsureServiceAsync();
        ServiceResponse reply;
        try { reply = await service.SendAsync(request, true, lifetime.Token); }
        catch (Exception e) when (e is IOException or OperationCanceledException && !lifetime.IsCancellationRequested)
        { throw new UserError(T("Служба занята. Повторите после завершения подключения.", "The helper is busy. Retry when the connection finishes.")); }
        if (reply.Zapret is { } status) ZapretState = status;
        if (!reply.Ok) throw new UserError(reply.Message ?? T("zapret не ответил.", "zapret did not respond."));
        return reply;
    }
    internal async Task RefreshZapretAsync()
    {
        if (testProbe is not null) return;
        try { await ZapretCommandAsync(new("ZapretStatus")); } catch (UserError) { }
    }
    /// <summary>Starts or stops zapret to match the switch. Bebekon's own TLS splitting is turned off while zapret works.</summary>
    internal async Task<bool> ApplyZapretAsync()
    {
        if (!liveEnvironment) return true;
        try { await zapretGate.WaitAsync(lifetime.Token); }
        catch (OperationCanceledException) { return false; }
        try
        {
            if (Settings.ZapretEnabled)
            {
                await ZapretCommandAsync(new("ZapretStart", Zapret: Settings.ZapretProfile, ZapretHosts: [.. VpnServerHosts]));
                if (TlsFragmentEnabled) { TlsFragmentEnabled = false; Banner = T("Zapret запущен. Обход замедления Bebekon выключен.", "Zapret started. Bebekon's own splitting is off."); }
            }
            else await ZapretCommandAsync(new("ZapretStop"));
            return true;
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { return false; }
        catch (Exception e)
        {
            Banner = "Zapret · " + (e is UserError ? e.Message : T("Не удалось применить настройки.", "Failed to apply settings."));
            log.Write("Zapret action failed: " + e.GetType().Name);
            return false;
        }
        finally { zapretGate.Release(); }
    }
    internal async Task StartZapretAtLaunchAsync()
    {
        if (!Settings.ZapretEnabled) return;
        await RefreshZapretAsync();
        if (ZapretState is { Running: true } active && active.Profile == Settings.ZapretProfile) return;
        await ApplyZapretAsync();
    }

    /// <summary>One UAC prompt: an administrator copies the folder into the helper's protected storage.</summary>
    internal async Task ImportZapretAsync(string folder)
    {
        await ZapretCommandAsync(new("ZapretStop"));
        try
        {
            await RunImportAsync(folder);
            Settings.ObhodFolder = folder;
            await RefreshZapretAsync();
            if (ZapretState?.Profiles is { Length: > 0 } names && !names.Contains(Settings.ZapretProfile, StringComparer.OrdinalIgnoreCase))
                Settings.ZapretProfile = names[0];
            Save();
        }
        finally
        {
            if (Settings.ZapretEnabled && !lifetime.IsCancellationRequested) await ApplyZapretAsync();
        }
    }

    private async Task RunImportAsync(string folder)
    {
        var helper = ServiceInstaller.HelperExecutable ?? throw new UserError(T("Служба Bebekon не установлена.", "The Bebekon helper is not installed."));
        var info = new ProcessStartInfo(helper) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        info.ArgumentList.Add("--import-zapret"); info.ArgumentList.Add(folder);
        Process? process;
        try { process = Process.Start(info); }
        catch (System.ComponentModel.Win32Exception) { throw new UserError(T("Импорт отменён: нужны права администратора.", "Import cancelled: administrator rights are required.")); }
        if (process is null) throw new UserError(T("Не удалось запустить импорт.", "Could not start the import."));
        using (process)
        {
            await process.WaitForExitAsync(lifetime.Token);
            if (process.ExitCode == 2) throw new UserError(T("Проверьте папки bin, lists и профили general*.bat в выбранной сборке zapret.", "Check the bin, lists and general*.bat profiles in the selected zapret package."));
            if (process.ExitCode != 0) throw new UserError(process.ExitCode switch
            {
                3 => T("Файл пакета zapret занят другим процессом.", "Another process is using a zapret file."),
                4 => T("Windows отказала в доступе при импорте zapret.", "Windows denied access during zapret import."),
                5 => T("Проверка безопасности папки службы не прошла.", "The helper storage security check failed."),
                6 => T("На диске службы закончилось место.", "The helper storage drive is full."),
                _ => T($"Ошибка импорта zapret (код {process.ExitCode}).", $"Zapret import failed (code {process.ExitCode}).")
            });
        }
    }

    internal sealed record ZapretTrial(string Profile, bool Works, long? MedianMs, string? Failed);
    /// <summary>
    /// Starts each imported profile in turn and opens the test sites directly through it. Picks the
    /// fastest profile that opens all of them, saves it, and leaves it running if zapret is on.
    /// </summary>
    internal async Task<IReadOnlyList<ZapretTrial>> FindZapretProfileAsync(Action<string, ZapretTrial?> progress, CancellationToken ct)
    {
        var status = (await ZapretCommandAsync(new("ZapretStatus"))).Zapret;
        var profiles = status?.Profiles ?? [];
        if (profiles.Length == 0) throw new UserError(T("Сначала импортируйте папку zapret.", "Import a zapret folder first."));
        var sites = Settings.ZapretSites.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (sites.Length == 0) throw new UserError(T("Укажите сайты для проверки.", "Enter sites to check."));
        var uplink = System.Net.IPAddress.TryParse(NetworkAddresses.Read().Address, out var address) ? address : null;
        var singBox = Path.Combine(AppContext.BaseDirectory, "core", "sing-box.exe");
        var trials = new List<ZapretTrial>();
        try
        {
            foreach (var profile in profiles)
            {
                ct.ThrowIfCancellationRequested();
                progress(profile, null);
                ZapretTrial trial;
                try
                {
                    await ZapretCommandAsync(new("ZapretStart", Zapret: profile, ZapretHosts: [.. VpnServerHosts]));
                    var (works, median, failed) = await Task.Run(() => ThrottleProbe.TestSitesAsync(singBox, sites, uplink, ct), ct);
                    trial = new(profile, works, median, failed);
                }
                catch (UserError e) { trial = new(profile, false, null, e.Message); }
                trials.Add(trial); progress(profile, trial);
            }
        }
        finally
        {
            var best = trials.Where(t => t.Works).OrderBy(t => t.MedianMs).FirstOrDefault();
            if (best is not null) { Settings.ZapretProfile = best.Profile; Save(); }
            try
            {
                if (Settings.ZapretEnabled) await ZapretCommandAsync(new("ZapretStart", Zapret: Settings.ZapretProfile, ZapretHosts: [.. VpnServerHosts]));
                else await ZapretCommandAsync(new("ZapretStop"));
            }
            catch (UserError e) { Banner = "zapret: " + e.Message; }
            Notify(nameof(ZapretSummary));
        }
        return trials;
    }
    internal async Task<string[]> ReadZapretListAsync(string name) => ((await ZapretCommandAsync(new("ZapretReadList", Zapret: name))).Message ?? "").Split('\n');
    internal async Task SaveZapretListAsync(string name, string[] lines)
    {
        await ZapretCommandAsync(new("ZapretSaveList", Zapret: name, ZapretList: lines));
        if (Settings.ZapretEnabled && ZapretState?.Running == true) await ApplyZapretAsync();
    }
}
