using System.Collections.Generic;
using VoxelEngine.Rendering;
using Xunit;

namespace VoxelEngine.Tests.Rendering;

/// <summary>The opaque terrain passes draw in the order they sort: only the tail of the list is blended.</summary>
public sealed class FadeOrderTests
{
    [Fact]
    public void FadedInTerrainDrawsFrontToBackAndWhatStillFadesComesLast()
    {
        List<(bool FadedIn, float DistSq)> list = [(true, 400f), (false, 25f), (true, 100f), (false, 1f), (true, 900f)];
        list.Sort((a, b) => FadeOrder.Compare(a.FadedIn, a.DistSq, b.FadedIn, b.DistSq));
        Assert.Equal([(true, 100f), (true, 400f), (true, 900f), (false, 1f), (false, 25f)], list);
    }
}
