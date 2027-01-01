using System;
using Voxelite.Entities.TowerMobs;
using Xunit;

namespace Voxelite.Tests.Entities.TowerMobs;

/// <summary>The skeleton's own rules, driven headless.</summary>
public sealed class SkeletonTests
{
    public SkeletonTests() => TestContent.EnsureLoaded();

    [Fact]
    public void TheLookByteRoundTripsEveryRoleAndOutfit()
    {
        foreach (var role in Enum.GetValues<SkeletonRole>())
        for (var code = 0; code < SkeletonOutfit.Count; code++)
        {
            var outfit = SkeletonOutfit.FromCode(code);
            Skeleton.UnpackLook(Skeleton.PackLook(role, outfit), out var readRole, out var readOutfit);
            Assert.Equal((role, outfit), (readRole, readOutfit));
        }
    }
}
