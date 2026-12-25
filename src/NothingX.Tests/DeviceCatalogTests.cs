using NothingX.Core.Devices;
using NothingX.Core.Protocol;
using Xunit;

namespace NothingX.Tests;

public class DeviceCatalogTests
{
    [Fact]
    public void CatalogContains20ModelsAcrossNothingAndCmf()
    {
        Assert.Equal(20, DeviceCatalog.All.Count);
        Assert.Contains(DeviceCatalog.All, p => p.Brand == DeviceBrand.Nothing);
        Assert.Contains(DeviceCatalog.All, p => p.Brand == DeviceBrand.Cmf);
    }

    [Fact]
    public void ModelIdTakesPrecedenceOverMisleadingSerialSku()
    {
        // Regression test for BudsLink#14: CMF Buds 2 Plus (B184) SKU misidentifies as Ear (1)
        var resolved = DeviceCatalog.Resolve("B184", "SH2401123456", "CMF Buds 2 Plus");
        Assert.Equal("cmf_buds_2_plus", resolved.Id);
        Assert.False(resolved.Features.HasDirac);
        Assert.DoesNotContain(resolved.Presets, p => p.UsesDirac);
    }

    [Fact]
    public void ResolvesBothB172AndB187ToCmfBudsPro2()
    {
        Assert.Equal("cmf_buds_pro_2", DeviceCatalog.Resolve("B172", null, null).Id);
        var b187 = DeviceCatalog.Resolve("B187", null, null);
        Assert.Equal("cmf_buds_pro_2", b187.Id);
        Assert.True(b187.Features.SmartDial);
    }

    [Fact]
    public void ResolvesHeadphone1ByM3SerialPrefixAndEar2ByShSku()
    {
        Assert.Equal("headphone_1", DeviceCatalog.Resolve(null, "M346032540000326", null).Id);
        Assert.Equal("ear_2", DeviceCatalog.Resolve(null, "SH2417123456", null).Id);
    }

    [Fact]
    public void Ear3aExposesGesturesReadOnlyAndThreeStageBass()
    {
        var ear3a = DeviceCatalog.FindById("ear_3a")!;
        Assert.True(ear3a.Features.GesturesRead);
        Assert.True(ear3a.Features.ThreeStageBass);
        Assert.True(ear3a.Features.SpatialAudio);
    }
}
