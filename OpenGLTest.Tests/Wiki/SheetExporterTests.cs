using VoxelEngine.WikiExport;
using Xunit;

namespace VoxelEngine.Tests.Wiki;

/// <summary>The wiki's lava sheet (<see cref="SheetExporter"/>): the stored texels as the game shows them.</summary>
public sealed class SheetExporterTests
{
    [Fact]
    public void AStoredSheetComesOutOpaqueWithItsMoltenTexelsLiftedAndRowsBottomFirst()
    {
        // Two rows of one texel: molten over crust, both with a key in the alpha
        byte[] stored = [86, 47, 24, 170, 40, 34, 44, 230];
        var shown = SheetExporter.Shown(stored, 1, 2);
        Assert.Equal(255, shown[3]);
        Assert.Equal(255, shown[7]);
        // The crust (the last row) comes first and is never lifted; the molten texel is
        Assert.True(shown[0] <= 40 && shown[1] <= 34 && shown[2] <= 44 && shown[0] > 0);
        Assert.True(shown[4] > stored[0] && shown[5] > stored[1]);
    }
}
