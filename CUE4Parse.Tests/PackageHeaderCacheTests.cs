using CUE4Parse.FileProvider.Vfs;
using CUE4Parse.Tests.Fixtures;
using CUE4Parse.UE4.IO.Objects;

namespace CUE4Parse.Tests;

public class PackageHeaderCacheTests
{
    [Fact]
    public void EvictionAllowsReloadWithoutBreakingAnOutstandingUpgrade()
    {
        using var provider = FixtureTestUtilities.CreateMountedIoStoreProvider(FixtureSerialization.Tagged);
        provider.UseHeaderOnlyImportResolution = true;
        var full = provider.LoadPackage("CUE4ParseFixtures/Content/Fixtures/Properties/DA_AllProperties.uasset");
        var id = FPackageId.FromName(full.Name);
        Assert.True(provider.TryLoadPackageHeader(id, out var first));
        Assert.True(first!.HeaderOnly);
        Assert.True(provider.TryLoadPackageHeader(id, out var hit));
        Assert.Same(first, hit);
        for (ulong i = 0; i < PackageHeaderCache.Capacity; ++i)
            provider.TryLoadPackageHeader(new FPackageId(i), out _);
        Assert.True(provider.TryLoadPackageHeader(id, out var reload));
        Assert.NotSame(first, reload);
        var expected = full.ExportsLazy.Select(e => e.Value.Name).ToArray();
        Assert.Contains("DA_AllProperties", expected);
        Assert.Equal(expected, first.ExportsLazy.Select(e => e.Value.Name));
        Assert.Equal(expected, reload!.ExportsLazy.Select(e => e.Value.Name));

        var cache = new PackageHeaderCache();
        Assert.Null(cache.Store(id, null));
        Assert.Same(first, cache.Store(id, first));
        Assert.Same(first, cache.Store(id, null));
        Assert.Same(first, cache.Store(id, reload));
    }

    [Fact]
    public void RepeatedConcurrentMissesUseOneSlotAndColdFailuresExpire()
    {
        var cache = new PackageHeaderCache();
        var shared = new FPackageId(0);
        Parallel.For(0, 2 * PackageHeaderCache.Capacity, _ => cache.Store(shared, null));
        for (ulong i = 1; i < PackageHeaderCache.Capacity; ++i)
            cache.Store(new FPackageId(i), null);

        Assert.True(cache.TryGetValue(shared, out var missing));
        Assert.Null(missing);
        cache.Store(new FPackageId(PackageHeaderCache.Capacity), null);
        Assert.False(cache.TryGetValue(new FPackageId(1), out _));
        Assert.True(cache.TryGetValue(shared, out _));
        for (ulong i = 2; i <= PackageHeaderCache.Capacity; ++i)
            Assert.True(cache.TryGetValue(new FPackageId(i), out _));
    }
}
