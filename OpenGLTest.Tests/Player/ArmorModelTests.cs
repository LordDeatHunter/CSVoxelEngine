using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Config;
using VoxelEngine.Content.Models;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// The authored armor models (plans/INVENTORY.md I-3): every armor slot's model loads with a texture, holds exactly the
/// rig parts that slot covers, pivots each like the player's own part (so it rides that part's matrix), and every one of
/// its cubes sits over the body part it is named for.
/// </summary>
public sealed class ArmorModelTests
{
    private static readonly PlayerRig Body = PlayerRig.FromBbmodel(BbmodelLoader.Load("assets/models/player/player.bbmodel"));

    [Fact]
    public void EverySlotsModelCoversItsPartsInThePlayersSpace()
    {
        for (var slot = 0; slot < GearConfig.ArmorSlotCount; slot++)
        {
            var model = ArmorModels.RigOf(slot);
            Assert.True(model != null, $"{ArmorModels.PathOf(slot)} did not load");
            Assert.NotEmpty(model!.TexturePixels);
            Assert.Equal(ArmorLook.PartsOf(slot).OrderBy(p => p, StringComparer.Ordinal),
                model.Parts.Keys.OrderBy(p => p, StringComparer.Ordinal));

            foreach (var (name, part) in model.Parts)
            {
                var body = Body.Parts[name];
                Assert.Equal(body.Pivot, part.Pivot);
                var (bodyMin, bodyMax) = Bounds(body);
                foreach (var cube in part.Cubes)
                    Assert.True(Overlaps(cube.Min, cube.Max, bodyMin, bodyMax),
                        $"{ArmorModels.PathOf(slot)}: a cube of {name} floats off the body part");
            }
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
