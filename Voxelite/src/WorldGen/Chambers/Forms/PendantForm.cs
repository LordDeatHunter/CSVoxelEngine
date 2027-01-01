using System;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A hanging rock: the surface's floating island (<see cref="FloatingRock"/>, a flat-topped dome over a tapering keel)
/// hung from a chamber's roof by a neck <paramref name="neckRadius"/> thick that rises from the dome's top to the roof at
/// <paramref name="roofY"/>, flaring into both. Its keel points down at the floor with headroom left under it. The neck
/// runs on up into the roof, so it is rooted.
/// </summary>
internal sealed class PendantForm(ChamberBox bounds, FloatingRock rock, float roofY, float neckRadius) : ChamberForm(bounds)
{
    private readonly float _neckBottom = rock.Top - 1f;

    public override bool Contains(int x, int y, int z, float siteDistance)
    {
        var cy = y + 0.5f;
        if (cy < _neckBottom) return rock.Contains(x, y, z);
        var dx = x + 0.5f - rock.CenterX;
        var dz = z + 0.5f - rock.CenterZ;
        var flare = 1f + 1.3f * MathF.Exp(-MathF.Max(roofY - cy, 0f) / 2f) + 0.8f * MathF.Exp(-(cy - _neckBottom) / 1.5f);
        var r = neckRadius * flare * (1f + 0.15f * Rough(x, y, z, 3f, rock.Hash));
        return dx * dx + dz * dz < r * r || rock.Contains(x, y, z);
    }

    /// <summary>Hangs one to four rocks from the roof round the focus, each over open floor with headroom under its keel.</summary>
    public static void PlaceHanging(FormRoom room)
    {
        var rng = room.Rng;
        var count = Math.Clamp((int)(room.Area / 900f) + 1, 1, 4);
        for (var i = 0; i < count; i++)
        {
            var (x, z) = i == 0 ? (room.Focus.X, room.Focus.Z) : room.NearFocus();
            var span = room.SpanAt(x, z);
            var radius = MathF.Min(rng.NextFloat(3f, 8f), room.Main.Rz * 0.35f);
            var dome = rng.NextFloat(0.25f, 0.45f);
            var keel = rng.NextFloat(0.8f, 1.6f);
            var neck = rng.NextFloat(1f, 3.5f);
            var tall = radius * (dome + keel) + neck;
            if (span - tall < ChamberFormConfig.MinHeadroom + 1f)
            {
                // A low roof takes a squatter rock
                radius *= (span - ChamberFormConfig.MinHeadroom - 1f - neck) / MathF.Max(radius * (dome + keel), 1f);
                if (radius < 2.5f) continue;
            }
            if (!room.RoofFree(x, z, radius)) continue;
            room.TakeRoof(x, z, radius);
            var roof = room.RoofAt(x, z) + 1f;
            var centerY = (int)MathF.Floor(roof - 1f - neck - radius * dome);
            var rock = new FloatingRock(x, centerY, z, radius, dome, keel, rng.NextULong());
            var b = rock.Bounds;
            room.Add(new PendantForm(new ChamberBox(b.MinX - 2, b.MinY, b.MinZ - 2, b.MaxX + 2, room.Box.MaxY, b.MaxZ + 2), rock, roof,
                MathF.Max(1.2f, radius * rng.NextFloat(0.2f, 0.35f))));
        }
    }
}
