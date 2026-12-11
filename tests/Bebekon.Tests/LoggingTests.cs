using Bebekon.Core;
using Xunit;

namespace Bebekon.Tests;

public class LoggingTests
{
    [Fact]
    public void ImportBetweenInstancesIsProtectedAndReadOnce()
    {
        var folder = Directory.CreateTempSubdirectory("bebekon-handoff-");
        try
        {
            var store = new StateStore(folder.FullName);
            const string link = "bebekon://add/https://fixture.invalid/sample-link";
            store.SavePendingImport(link);
            Assert.DoesNotContain("sample-link", File.ReadAllText(Assert.Single(Directory.GetFiles(folder.FullName))));
            Assert.Equal(link, store.TakePendingImport());
            Assert.Null(store.TakePendingImport());
            Assert.Empty(Directory.GetFiles(folder.FullName));
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"uploadTotal\":null,\"downloadTotal\":32}")]
    [InlineData("{\"uploadTotal\":-1,\"downloadTotal\":0}")]
    [InlineData("{\"uploadTotal\":2.5,\"downloadTotal\":0}")]
    public void BrokenTrafficSnapshotDoesNotThrow(string json)
    {
        using var data = System.Text.Json.JsonDocument.Parse(json);
        Assert.False(CoreTraffic.TryReadTotals(data.RootElement, out _, out _));
    }

    [Fact]
    public void RedactsProviderLinksAndQuotedFields()
    {
        var line = SafeLog.Redact("""tuic://private-value bebekon://private-value Authorization: Bearer private-value "password":"two words" privateKey=private-value""");
        Assert.DoesNotContain("private-value", line);
        Assert.DoesNotContain("two words", line);
    }
    [Fact]
    public void LogTailIncludesBothSourcesInTimeOrder()
    {
        var folder = Directory.CreateTempSubdirectory("bebekon-logs-");
        try
        {
            File.WriteAllLines(Path.Combine(folder.FullName, "core.log"), ["01 core", "03 core"]);
            File.WriteAllLines(Path.Combine(folder.FullName, "service.log"), ["02 service", "04 service"]);
            Assert.Equal(["02 service", "03 core", "04 service"], SafeLog.Recent(folder.FullName, 3).Split(Environment.NewLine));
        }
        finally { folder.Delete(true); }
    }
    [Fact]
    public async Task ParallelLoggerInstancesSerializeWritesToOneFile()
    {
        var root = Path.Combine(Path.GetTempPath(), "BebekonTests", Guid.NewGuid().ToString("N"));
        try
        {
            await Task.WhenAll(Enumerable.Range(0, 16).Select(index => Task.Run(() =>
            {
                var log = new SafeLog(root, "core");
                for (var line = 0; line < 100; line++) log.Write($"Worker {index}, line {line}.");
            })));
            var lines = File.ReadAllLines(Path.Combine(root, "core.log"));
            Assert.Equal(1600, lines.Length); Assert.Equal(1600, lines.Distinct().Count());
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    [Fact]
    public void ExternalFileLockCannotThrowFromLoggingAndLaterWritesRecover()
    {
        var root = Path.Combine(Path.GetTempPath(), "BebekonTests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var log = new SafeLog(root, "core");
            using (var locked = File.Open(Path.Combine(root, "core.log"), FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                Assert.Null(Record.Exception(() => log.Write("Core started.")));
            log.Write("Recovered."); Assert.Contains("Recovered.", File.ReadAllText(Path.Combine(root, "core.log")));
        }
        finally { Directory.Delete(root, true); }
    }
}
