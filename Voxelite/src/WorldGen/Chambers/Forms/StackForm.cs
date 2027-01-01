using System;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A bedded rock stack standing on a chamber's floor: the surface's layered rock (<see cref="LayeredRock"/>, strata
/// stepping in and out), its foot running straight down into the floor, so it is rooted.
/// </summary>
internal sealed class StackForm(ChamberBox bounds, LayeredRock rock) : ChamberForm(bounds)
{
    public override bool Contains(int x, int y, int z, float siteDistance) => rock.Contains(x, y, z);

    /// <summary>
    /// Places stacks round the focus in one mood: a few broad buttes, a crowd of slim hoodoos, or top-heavy stacks
    /// wider above than below, standing in a loose group.
    /// </summary>
    public static void PlaceStacks(FormRoom room)
    {
        var rng = room.Rng;
        var mood = rng.NextInt(3);
        var count = room.Count(mood == 1 ? 0.55f : 0.3f, mood == 1 ? 3 : 1);
        for (var i = 0; i < count; i++)
        {
            var bottom = mood switch
            {
                0 => rng.NextFloat(3.5f, 6.5f),
                1 => rng.NextFloat(1.6f, 3f),
                _ => rng.NextFloat(2f, 3.5f),
            };
            var stretch = rng.NextFloat(1f, 1.6f);
            var reach = bottom * stretch * 1.6f + 1f;
            if (!room.TryFloorSpot(reach, out var x, out var z)) continue;
            var floor = (int)MathF.Floor(room.FloorAt(x, z)) - 1;
            var span = room.RoofAt(x, z) - floor;
            var height = (int)MathF.Min(mood == 0 ? rng.NextFloat(4f, 9f) : rng.NextFloat(6f, 16f), span - 3f);
            if (height < 4) continue;
            var top = mood switch
            {
                0 => bottom * rng.NextFloat(0.75f, 0.95f),
                1 => bottom * rng.NextFloat(0.5f, 0.8f),
                _ => bottom * rng.NextFloat(1.15f, 1.45f),
            };
            room.TakeFloor(x, z, reach);
            var yaw = rng.NextFloat() * MathF.Tau;
            var rock = new LayeredRock(x, z, floor, height, bottom, top, stretch, MathF.Cos(yaw), MathF.Sin(yaw),
                rng.NextFloat(2f, 3.2f), rng.NextInt(1, 4), rng.NextFloat(1f, 2f), 0.18f, rng.NextULong());
            room.Add(new StackForm(room.Column(x, z, rock.MaxRadius + 1f), rock));
        }
    }
}
