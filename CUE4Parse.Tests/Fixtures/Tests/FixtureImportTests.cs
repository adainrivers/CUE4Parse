using CUE4Parse.FileProvider;
using CUE4Parse.FileProvider.Objects;
using CUE4Parse.UE4.Assets;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Engine;
using CUE4Parse.UE4.Objects.UObject;
using CUE4Parse.UE4.Versions;
using static CUE4Parse.Tests.Fixtures.FixtureTestUtilities;

namespace CUE4Parse.Tests.Fixtures;

public class FixtureImportTests
{
    [Fact]
    public async Task ConcurrentReadersSeeTheSameImportedExport()
    {
        using var barrier = new Barrier(2);
        // Force independent package instances even if the provider's cache default changes.
        using var provider = new ConcurrentProvider { PackageCacheSize = 0 };
        provider.Initialize();
        Assert.Equal(1, provider.Mount());
        var package = provider.LoadPackage("CUE4ParseFixtures/Content/Fixtures/Properties/DA_AllProperties.uasset");
        var reference = package.GetExports().Single(x => x.Name == "DA_AllProperties").Get<FPackageIndex>("HardObjectReference");
        Assert.True(reference.IsImport);

        provider.BeforeReturn = barrier;
        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(
            () => package.ResolvePackageIndex(reference), TestContext.Current.CancellationToken)));
        provider.BeforeReturn = null;

        Assert.Equal(1, barrier.CurrentPhaseNumber);
        var cached = package.ResolvePackageIndex(reference);
        Assert.IsType<UDataTable>(cached?.Object?.Value);
        Assert.All(results, result => Assert.Equal(cached, result));
    }

    // Hold each actual table load until both readers have missed the same import slot.
    private sealed class ConcurrentProvider() : DefaultFileProvider(
        FixturePath("LegacyPak", "Tagged", "Uncompressed"), SearchOption.TopDirectoryOnly,
        new VersionContainer(FixtureGame), StringComparer.OrdinalIgnoreCase)
    {
        public Barrier? BeforeReturn { get; set; }

        public override IPackage LoadPackage(GameFile file)
        {
            var package = base.LoadPackage(file);
            if (BeforeReturn?.SignalAndWait(TimeSpan.FromSeconds(10)) == false) throw new TimeoutException();
            return package;
        }
    }
}
