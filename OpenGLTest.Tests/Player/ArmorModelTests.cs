using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Config;
using VoxelEngine.Content.Models;
using VoxelEngine.Player;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// The authored armor models (plans/INVENTORY.md I-3): every wearable model loads with a texture, holds exactly the
/// rig parts that slot covers, pivots each like the player's own part (so it rides that part's matrix), and every one of
/// its cubes sits over the body part it is named for.
/// </summary>
public sealed class ArmorModelTests
{
    private static readonly PlayerRig Body = PlayerRig.FromBbmodel(BbmodelLoader.Load("assets/models/player/player.bbmodel"));

    [Fact]
    public void EveryVisiblePieceFitsItsSlotOnThePlayer()
    {
        TestContent.EnsureLoaded();
        var pieces = ItemRegistry.All.OfType<GearItem>()
            .Where(p => p.Info.Visible && (uint)p.Info.Slot < GearConfig.ArmorSlotCount).ToArray();
        Assert.NotEmpty(pieces);
        foreach (var piece in pieces)
            CheckFit(ArmorModels.PathOf(piece), ArmorLook.PartsOf((int)piece.Info.Slot), Body);
    }

    [Theory]
    [InlineData(Skeleton.EntityName)]
    [InlineData(Skeleton.WarriorEntityName)]
    public void EveryOutfitFitsTheSkeletonThatWearsIt(string kind)
    {
        var body = PlayerRig.FromBbmodel(BbmodelLoader.Load($"assets/models/entity/{kind}.bbmodel", ArmorModels.OutfitParts));
        foreach (var material in Enum.GetValues<SkeletonArmor>())
            if (material != SkeletonArmor.None)
                CheckFit(ArmorModels.OutfitPath(kind, material), ArmorModels.OutfitParts, body);
    }

    private static void CheckFit(string path, string[] parts, PlayerRig wearer)
    {
        var model = ArmorModels.Load(path, parts);
        Assert.NotEmpty(model.TexturePixels);
        Assert.Equal(parts.OrderBy(p => p, StringComparer.Ordinal),
            model.Parts.Keys.OrderBy(p => p, StringComparer.Ordinal));

        foreach (var (name, part) in model.Parts)
        {
            var body = wearer.Parts[name];
            Assert.Equal(body.Pivot, part.Pivot);
            var (bodyMin, bodyMax) = Bounds(body);
            foreach (var cube in part.Cubes)
                Assert.True(Overlaps(cube.Min, cube.Max, bodyMin, bodyMax),
                    $"{path}: a cube of {name} floats off the body part");
        }
    }

    private static (Vector3 Min, Vector3 Max) Bounds(PlayerRig.RigPart part) =>
        (part.Cubes.Aggregate(new Vector3(float.MaxValue), (m, c) => Vector3.Min(m, c.Min)),
            part.Cubes.Aggregate(new Vector3(float.MinValue), (m, c) => Vector3.Max(m, c.Max)));

    // Touching counts: a plate laid flush on a face of the part sits over it. A small slack covers authored rounding
    private static bool Overlaps(Vector3 aMin, Vector3 aMax, Vector3 bMin, Vector3 bMax)
    {
        const float slack = 1.5f / 16f;
        return aMin.X <= bMax.X + slack && aMax.X >= bMin.X - slack
            && aMin.Y <= bMax.Y + slack && aMax.Y >= bMin.Y - slack
            && aMin.Z <= bMax.Z + slack && aMax.Z >= bMin.Z - slack;
    }
}
