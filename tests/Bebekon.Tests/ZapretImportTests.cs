using System.Security.AccessControl;
using System.Security.Principal;
using Bebekon.Core;
using Bebekon.Service;
using Xunit;

namespace Bebekon.Tests;

public sealed class ElevatedImportFactAttribute : FactAttribute
{
    public ElevatedImportFactAttribute()
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            Skip = "Creating the production Administrators-owned ACL requires elevation.";
    }
}

public sealed class ZapretImportTests
{
    [Fact]
    public async Task ExclusionResolutionDeduplicatesAddressesAndHonorsCancellation()
    {
        var hosts = new[] { "192.0.2.1", "2001:db8::1", "192.0.2.1" };
        Assert.Equal(["192.0.2.1/32", "2001:db8::1/128"], await ZapretRunner.ResolveAsync(hosts, default));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ZapretRunner.ResolveAsync(hosts, stop.Token));
    }

    [Fact]
    public void PreflightKeepsOnlyProfilesWithTheirRequiredLuaFilesAndNeverRunsScripts()
    {
        var root = Directory.CreateTempSubdirectory("bebekon-zapret2-");
        try
        {
            var bin = root.CreateSubdirectory("bin");
            root.CreateSubdirectory("lists");
            var lua = root.CreateSubdirectory("lua");
            foreach (var name in new[] { "winws2.exe", "WinDivert.dll", "WinDivert64.sys" })
                File.WriteAllText(Path.Combine(bin.FullName, name), "fixture");
            const string text = "start \"\" \"%BIN%winws2.exe\" --lua-init=@%LUA%fixture.lua --wf-tcp-out=443";
            File.WriteAllText(Path.Combine(root.FullName, "general.bat"), text);
            File.WriteAllText(Path.Combine(root.FullName, "general (ALT).bat"), text.Replace("fixture.lua", "absent.lua"));
            Assert.Empty(Zapret.ReadProfiles(root.FullName));
            File.WriteAllText(Path.Combine(lua.FullName, "fixture.lua"), "-- fixture");
            var profile = Assert.Single(Zapret.ReadProfiles(root.FullName)).Profile;
            Assert.Equal("general.bat", profile.Name);
            Assert.Equal("winws2.exe", profile.Executable);
        }
        finally { root.Delete(true); }
    }

    [ElevatedImportFact]
    public void ImportSurvivesRestartFailedReplacementAndInterruptedSwap()
    {
        var fixture = Directory.CreateTempSubdirectory("bebekon-import-");
        try
        {
            var admin = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var acl = new DirectorySecurity();
            acl.SetOwner(admin);
            acl.SetAccessRuleProtection(true, false);
            acl.AddAccessRule(new(admin, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None, AccessControlType.Allow));
            var runtime = new DirectoryInfo(Path.Combine(fixture.FullName, "runtime"));
            runtime.Create(acl);
            var source = fixture.CreateSubdirectory("source");
            var bin = source.CreateSubdirectory("bin");
            source.CreateSubdirectory("lists");
            foreach (var file in new[] { "winws.exe", "WinDivert.dll", "WinDivert64.sys" })
                File.WriteAllText(Path.Combine(bin.FullName, file), "inert fixture");
            var profile = Path.Combine(source.FullName, "general.bat");
            File.WriteAllText(profile, "start \"\" \"%BIN%winws.exe\" --wf-tcp=443");
            ZapretRunner.Import(runtime.FullName, source.FullName);
            ProtectedServiceStorage.Validate(runtime.FullName);
            var home = Path.Combine(runtime.FullName, "zapret");
            using (ZapretRunner.LockImport(runtime.FullName))
                Assert.Throws<IOException>(() => ZapretRunner.Import(runtime.FullName, source.FullName));
            File.Delete(profile);
            Assert.Throws<UserError>(() => ZapretRunner.Import(runtime.FullName, source.FullName));
            Assert.False(Directory.Exists(home + ".new"));
            Directory.Move(home, home + ".old");
            ZapretRunner.RecoverImport(runtime.FullName);
            ProtectedServiceStorage.Validate(runtime.FullName);
            Assert.True(File.Exists(Path.Combine(home, "profiles", "general.bat")));
            var oldImage = Path.Combine(home, "bin", "WinDivert64.sys");
            File.WriteAllLines(Path.Combine(home, "lists", "list-general-user.txt"), ["kept.example"]);
            File.WriteAllText(profile, "start \"\" \"%BIN%winws.exe\" --wf-tcp=8443");
            using (File.Open(oldImage, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                ZapretRunner.Import(runtime.FullName, source.FullName);
                var name = File.ReadAllText(Path.Combine(runtime.FullName, "zapret-current"));
                Assert.True(ProtectedServiceStorage.IsZapretPackage(name));
                Assert.Contains("8443", File.ReadAllText(Path.Combine(runtime.FullName, name, "profiles", "general.bat")));
                Assert.Equal(["kept.example"], File.ReadAllLines(Path.Combine(runtime.FullName, name, "lists", "list-general-user.txt")));
                ZapretRunner.Import(runtime.FullName, source.FullName);
                Assert.True(File.Exists(oldImage));
                ProtectedServiceStorage.Validate(runtime.FullName);
            }
            using (ZapretRunner.LockImport(runtime.FullName))
                ProtectedServiceStorage.DeleteValidatedTree(runtime);
            ProtectedServiceStorage.DeleteValidatedTree(new DirectoryInfo(runtime.FullName));
            Assert.False(Directory.Exists(runtime.FullName));
            Assert.True(File.Exists(Path.Combine(bin.FullName, "winws.exe")));
        }
        finally { fixture.Delete(true); }
    }
}
