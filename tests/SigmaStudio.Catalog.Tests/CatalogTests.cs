global using Xunit;
using SigmaStudio.Catalog;
using SigmaStudio.Contracts;

namespace SigmaStudio.Catalog.Tests;

public sealed class CatalogTests
{
    [Fact]
    public void Built_in_catalog_has_provenance_and_valid_ranges()
    {
        var blocks = new CatalogStore().Blocks;
        Assert.NotEmpty(blocks);
        Assert.Empty(new CatalogValidator().Validate(blocks));
        Assert.All(blocks, block => Assert.Equal("Analog Devices", block.Source.Publisher));
        Assert.Contains(blocks, block => block.Adau1701Compatibility == CatalogCompatibility.Supported);
    }

    [Fact]
    public void Wiki_importer_keeps_runtime_insertion_unverified()
    {
        const string page = """
            ====== Example Gain ======
            This is a documented block for ADAU1701 audio designs.
            ^ Pin ^ Description ^
            | Pin 0: Input | audio input |
            | Pin 1: Output | audio output |
            """;

        var block = new AdiWikiCatalogImporter().ParsePage(page, "https://wiki.analog.com/example.txt");

        Assert.Equal(CatalogCompatibility.Supported, block.Adau1701Compatibility);
        Assert.Equal(2, block.Inputs.Count + block.Outputs.Count);
        Assert.Equal("runtime-discovery-required", block.Automation["insert"]);
        Assert.False(block.AvailableInInstalledSigmaStudio);
        Assert.Equal("Analog Devices Wiki", block.Source.Publisher);
    }

    [Fact]
    public void Shipped_catalog_directory_contains_valid_adau1452_blocks()
    {
        var repoRoot = FindRepoRoot();
        var store = CatalogStore.LoadFromDirectory(Path.Combine(repoRoot, "data", "catalog"));
        var blocks = store.Blocks;

        Assert.Empty(new CatalogValidator().Validate(blocks));
        Assert.Contains(blocks, block => block.Id == "adau1452.hw_gain" && block.Adau1452Compatibility == CatalogCompatibility.Supported);
        Assert.Contains(blocks, block => block.Id == "volume.linear_gain" && block.Adau1701Compatibility == CatalogCompatibility.Supported);

        var adau1452 = blocks.Where(block => block.Id.StartsWith("adau1452.", StringComparison.Ordinal)).ToArray();
        Assert.Equal(17, adau1452.Length);
        Assert.All(adau1452, block =>
        {
            Assert.Equal(CatalogCompatibility.Supported, block.Adau1452Compatibility);
            Assert.Contains("ADAU1452", block.CoresSupported);
            Assert.True(block.AvailableInInstalledSigmaStudio);
            Assert.Equal("Analog Devices", block.Source.Publisher);
            Assert.NotNull(block.NativeType);
        });

        var gain = adau1452.Single(block => block.Id == "adau1452.hw_gain");
        Assert.Contains(gain.Controls, control => control.Name == "Gain`max");
        Assert.Contains(gain.Controls, control => control.Name == "slewType");
        Assert.Contains(gain.Warnings, warning => warning.Contains("slewType", StringComparison.Ordinal));
        Assert.Equal("HWGainADAU145XAlg", gain.NativeType);

        var output = adau1452.Single(block => block.Id == "adau1452.output");
        Assert.Contains(output.Controls, control => control.Name == "SelectedChannel");
    }

    [Fact]
    public void Catalog_directory_missing_falls_back_to_builtin_catalog()
    {
        var store = CatalogStore.LoadFromDirectory(Path.Combine(Path.GetTempPath(), "does-not-exist-" + Guid.NewGuid().ToString("N")));
        Assert.NotEmpty(store.Blocks);
        Assert.Empty(new CatalogValidator().Validate(store.Blocks));
    }

    private static string FindRepoRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SigmaStudioMcp.sln"))) return directory.FullName;
        }
        throw new InvalidOperationException("Could not locate the repository root from the test output directory.");
    }
}
