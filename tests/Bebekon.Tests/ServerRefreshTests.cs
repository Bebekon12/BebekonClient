using Bebekon.Core;
using Xunit;

namespace Bebekon.Tests;

public class ServerRefreshTests
{
    [Fact]
    public void RecycledNameCannotTakeTheSelectionOfAnExactMatchLaterInTheDownload()
    {
        var old = CoreTests.Node(); old.SubscriptionId = "a"; old.Id = "a:stable"; old.Favorite = true;
        var inserted = CoreTests.Node(); inserted.Id = "inserted"; inserted.Host = "other.example";
        var stable = CoreTests.Node(); stable.Id = "stable"; stable.Name = "New label";
        var result = ServerRefresh.Merge("a", [old], [inserted, stable], old.Id);
        Assert.Equal(["a:inserted", "a:stable"], result.Select(s => s.Id));
        Assert.False(result[0].Favorite);
        Assert.True(result[1].Favorite);
    }

    [Fact]
    public void ReorderedAliasesAreMatchedByConnectionAndNameWithoutCopyingPendingChecks()
    {
        var old = CoreTests.Node(); old.SubscriptionId = "a"; old.Id = "first"; old.Name = "First"; old.Latency = "Queued";
        var other = CoreTests.Node(); other.SubscriptionId = "a"; other.Id = "second"; other.Name = "Second";
        var alias = CoreTests.Node(); alias.Id = "alias"; alias.Name = "New";
        var first = CoreTests.Node(); first.Id = "renamed"; first.Name = "first";
        var result = ServerRefresh.Merge("a", [old, other], [alias, first], old.Id);
        Assert.Equal(["second", "first"], result.Select(s => s.Id));
        Assert.NotEqual("Queued", first.Latency);
    }

    [Fact]
    public void RenameAndReorderPreserveSelectionFavoriteAndPing()
    {
        var first = CoreTests.Node(); first.SubscriptionId = "a"; first.Favorite = true; first.LatencyMs = 57; first.Latency = "57 мс";
        var other = CoreTests.Node(); other.Id = "other"; other.Host = "other.example"; other.SubscriptionId = "a";
        var renamed = CoreTests.Node(); renamed.Id = "new-provider-id"; renamed.Name = "New label";
        var result = ServerRefresh.Merge("a", [first, other], [other, renamed], first.Id);
        var selected = Assert.Single(result, s => s.Id == first.Id);
        Assert.True(selected.Favorite); Assert.Equal(57, selected.LatencyMs); Assert.Equal("New label", selected.Name);
        Assert.Equal(ServerRefresh.ConnectionKey(first), ServerRefresh.ConnectionKey(selected));
    }
    [Fact]
    public void DetectedCountryFollowsOnlyAnUnchangedConnection()
    {
        var old = CoreTests.Node(); old.SubscriptionId = "a"; old.Name = "Node"; old.DetectedCountry = "FI";
        var same = CoreTests.Node(); same.Id = old.Id; same.Name = "Node";
        Assert.Equal("FI", Assert.Single(ServerRefresh.Merge("a", [old], [same], old.Id)).DetectedCountry);
        var moved = CoreTests.Node(); moved.Id = old.Id; moved.Name = "Node"; moved.Host = "moved.example";
        Assert.Equal("", Assert.Single(ServerRefresh.Merge("a", [old], [moved], old.Id)).DetectedCountry);
    }
    [Fact]
    public void RotatedFrontDomainKeepsSessionKeyButNotConnectionKey()
    {
        var old = CoreTests.Node(); var rotated = CoreTests.Node(); rotated.Host = "front-2.example";
        Assert.NotEqual(ServerRefresh.ConnectionKey(old), ServerRefresh.ConnectionKey(rotated));
        Assert.Equal(ServerRefresh.SessionKey(old), ServerRefresh.SessionKey(rotated));
        var rekeyed = CoreTests.Node(); rekeyed.Host = "front-2.example"; rekeyed.Uuid = Guid.NewGuid().ToString();
        Assert.NotEqual(ServerRefresh.SessionKey(old), ServerRefresh.SessionKey(rekeyed));
    }
    [Fact]
    public void RemovedSelectionStaysAvailableInsteadOfSwitchingServers()
    {
        var selected = CoreTests.Node(); selected.SubscriptionId = "a";
        Assert.Same(selected, Assert.Single(ServerRefresh.Merge("a", [selected], [], selected.Id)));
    }
    [Fact]
    public void RotatedCredentialsKeepTheLogicalSelectionButChangeConnectionKey()
    {
        var old = CoreTests.Node(); old.SubscriptionId = "a";
        var fresh = CoreTests.Node(); fresh.Id = "rotated"; fresh.Uuid = Guid.NewGuid().ToString();
        var result = Assert.Single(ServerRefresh.Merge("a", [old], [fresh], old.Id));
        Assert.Equal(old.Id, result.Id); Assert.NotEqual(ServerRefresh.ConnectionKey(old), ServerRefresh.ConnectionKey(result));
    }
    [Fact]
    public void DifferentSubscriptionsNeverTakeEachOthersIdentity()
    {
        var old = CoreTests.Node(); old.SubscriptionId = "a";
        var result = Assert.Single(ServerRefresh.Merge("b", [old], [CoreTests.Node()], old.Id));
        Assert.NotEqual(old.Id, result.Id); Assert.Equal("b", result.SubscriptionId);
    }
}
