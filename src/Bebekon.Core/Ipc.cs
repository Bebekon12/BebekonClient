using System.IO.Pipes;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text.Json;

namespace Bebekon.Core;

/// <param name="KeepBlocking">StopCore for a reconnect: leak protection stays on until the next StartCore.</param>
public sealed record StoredProtectionSpec(Profile Profile, bool Global, string? NetBirdPeer, bool NetBirdEnabled = true);
public sealed record ServiceRequest(string Operation, ConnectSpec? Spec = null, bool KeepBlocking = false,
    StoredProtectionSpec? Protection = null, RoutingRule? TestRule = null, string[]? GuardTargets = null, bool EnableGuard = true,
    string? Zapret = null, string[]? ZapretHosts = null, string[]? ZapretList = null);
public sealed record ProtectionStatus(int Filters, int PersistentFilters, string? Error = null, string[]? GuardTargets = null, int DestinationFilters = 0, bool DestinationGuardEnabled = false);
public sealed record ServiceStatus(ConnectionState State, string? Error = null, DateTimeOffset? ConnectedAt = null, int? CorePid = null,
    TrafficSnapshot? Traffic = null, ProtectionStatus? Protection = null, string? NetBirdInterface = null, bool HasHealthyFallback = false, string? NetBirdPolicyKey = null);
public sealed record ServiceResponse(bool Ok, ServiceStatus Status, string? Message = null, WfpTestResult[]? WfpTest = null, WfpBlockEvent[]? BlockEvents = null, RecentDestination[]? Recent = null, ZapretStatus? Zapret = null);
public static class PipeProtocol
{
    public const string ServiceName = "BebekonVPN";
    public const string PipeName = "BebekonVPN.v1";
    /// <summary>Commands that replace the TUN core. A slow Wintun teardown/re-creation must not abort a valid start.</summary>
    public static bool LongRunning(string operation) => operation is "StartCore" or "RestartCore" or "SetDestinationGuard";
    public static readonly TimeSpan LongRunningDeadline = TimeSpan.FromSeconds(70);
    public static async Task WriteAsync<T>(Stream stream, T value, CancellationToken ct)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, Json.Options);
        if (bytes.Length > 4 * 1024 * 1024) throw new UserError("Слишком много правил для одного запроса.");
        await stream.WriteAsync(BitConverter.GetBytes(bytes.Length), ct); await stream.WriteAsync(bytes, ct); await stream.FlushAsync(ct);
    }
    public static async Task<T> ReadAsync<T>(Stream stream, CancellationToken ct)
    {
        var header = new byte[4]; await stream.ReadExactlyAsync(header, ct); var size = BitConverter.ToInt32(header);
        if (size is < 1 or > 4 * 1024 * 1024) throw new InvalidDataException("Invalid frame.");
        var data = new byte[size]; await stream.ReadExactlyAsync(data, ct);
        return JsonSerializer.Deserialize<T>(data, Json.Options) ?? throw new InvalidDataException("Empty frame.");
    }
}
public interface IServiceClient
{
    Task<ServiceResponse> SendAsync(ServiceRequest request, bool startService = false, CancellationToken ct = default);
}
public sealed class ServiceClient : IServiceClient
{
    public async Task<ServiceResponse> SendAsync(ServiceRequest request, bool startService = false, CancellationToken ct = default)
    {
        if (startService) await Task.Run(() =>
        {
            try { using var service = new ServiceController(PipeProtocol.ServiceName); if (service.Status == ServiceControllerStatus.StopPending) service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15)); service.Refresh(); if (service.Status == ServiceControllerStatus.Stopped) service.Start(); service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10)); }
            catch (System.ServiceProcess.TimeoutException) { throw new UserError("Служба BebekonVPN не успела запуститься. Проверьте событие Bebekon.Service в журнале Windows «Приложение»."); }
            catch (Exception e) when (e.GetBaseException() is System.ComponentModel.Win32Exception)
            {
                var code = ((System.ComponentModel.Win32Exception)e.GetBaseException()).NativeErrorCode;
                throw new UserError(code switch {
                    5 => "Windows отказала в доступе к службе BebekonVPN (5). Проверьте владельца службы.",
                    1060 => "Служба BebekonVPN не установлена (1060). Восстановите установку через Setup.",
                    1053 or 1067 => $"Сбой запуска BebekonVPN ({code}). Проверьте событие Bebekon.Service в журнале Windows «Приложение».",
                    _ => $"Windows не запустила службу BebekonVPN. Код {code}."
                });
            }
        }, ct);
        using var pipe = new NamedPipeClientStream(".", PipeProtocol.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Impersonation);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(!startService ? 4 : PipeProtocol.LongRunning(request.Operation) ? 80 : 25));
        await pipe.ConnectAsync(timeout.Token);
        ServiceIdentity.Verify(pipe);
        await PipeProtocol.WriteAsync(pipe, request, timeout.Token); return await PipeProtocol.ReadAsync<ServiceResponse>(pipe, timeout.Token);
    }
}
