using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Player;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Statues;

namespace VoxelEngine.VisualTest;

/// <summary>
/// A scenario's <c>garden</c> step: a place in the Lost Garden nearest the camera, found from its layout, so a scenario
/// films a kind of room without knowing where the seed put one. GL-free.
/// </summary>
internal static class ScenarioGarden
{
    /// <summary>What the step's <c>at</c> may name: three views from outside, a space of a floor, a closed
    /// gate, or a statue.</summary>
    internal static readonly string[] Places =
        ["air", "hill", "mouth", "entrance", "hub", "hall", "room", "stair", "gate", "approach", "bosshall", "treasury", "statue"];

    /// <summary>The eye and the look, in degrees, of the place: a view of the hill from the open air, or a stand in the
    /// <paramref name="index"/>th space (or before the gate) of that kind on <paramref name="floor"/>, looking across
    /// it.</summary>
    internal static (Vector3 Eye, float Yaw, float Pitch) Stand(Vector3 from, string place, int floor, int index)
    {
        if (!GardenPlacement.TryFindNearest((int)MathF.Floor(from.X), (int)MathF.Floor(from.Z), GardenConfig.LocateRings, out var site))
            throw new InvalidOperationException("The garden step found no Lost Garden near the camera.");

        return place switch
        {
            "air" => Look(site, (-110, 55), site.BaseY + 50, (0, 0), site.BaseY + 30),
            "hill" => Look(site, (-85, -45), site.BaseY + 14, (-20, 0), site.BaseY + 16),
            "mouth" => Look(site, (GardenMouth.FaceU - 14, 0), site.BaseY + 3, (GardenMouth.FaceU, 0), site.BaseY + 4),
            "gate" => BeforeGate(site, floor, index),
            "statue" => BeforeStatue(site, floor, index),
            _ => InSpace(site, Enum.Parse<GardenSpaceKind>(place, ignoreCase: true), floor, index),
        };
    }

    // From one corner of the open floor to the other, where a stair's shaft is seen from its upper landing
    private static (Vector3 Eye, float Yaw, float Pitch) InSpace(GardenSite site, GardenSpaceKind kind, int floor, int index)
    {
        var space = site.Layout.Spaces.Where(s => s.Kind == kind && s.Floor == floor).ElementAtOrDefault(index)
                    ?? throw new InvalidOperationException($"The garden step found no {kind} {index} on floor {floor}.");
        if (kind == GardenSpaceKind.Stair)
        {
            var way = site.Layout.Links.First(l => l.B == space.Index);
            return Look(site, way.ColumnAt(GardenConfig.ShellBlocks, 0), way.FloorY + 1, (space.Box.CenterU, space.Box.V1),
                way.FloorY - 3);
        }
        var area = space.FreeArea;
        return Look(site, (area.U0, area.V0), space.FloorY + 1, (area.U1, area.V1), space.FloorY + 2);
    }

    // Three blocks before the statue, looking into its face
    private static (Vector3 Eye, float Yaw, float Pitch) BeforeStatue(GardenSite site, int floor, int index)
    {
        var spot = site.Statues.Spots.Where(s => site.Layout.Spaces.Any(space => space.Floor == floor && space.Holds(s.U, s.Y, s.V)))
                       .ElementAtOrDefault(index)
                   ?? throw new InvalidOperationException($"The garden step found no statue {index} on floor {floor}.");
        var front = StatueBody.Forward(spot.Yaw, 0f) * 3f;
        return Look(site, (spot.U + (int)MathF.Round(front.X), spot.V + (int)MathF.Round(front.Z)), spot.Y, (spot.U, spot.V), spot.Y + 1);
    }

    // Four blocks before the closed gate, on the side the players come from
    private static (Vector3 Eye, float Yaw, float Pitch) BeforeGate(GardenSite site, int floor, int index)
    {
        var layout = site.Layout;
        var gate = layout.Links.Where(l => l.Kind != GardenGateKind.Open && layout.Spaces[l.A].Floor == floor).ElementAtOrDefault(index)
                   ?? throw new InvalidOperationException($"The garden step found no gate {index} on floor {floor}.");
        return Look(site, gate.ColumnAt(-4, 0), gate.FloorY + 1, gate.ColumnAt(0, 0), gate.FloorY + 2);
    }

    // A body standing in the local column with its feet in row feetY, looking at the middle of a cell
    private static (Vector3 Eye, float Yaw, float Pitch) Look(GardenSite site, (int U, int V) stand, int feetY, (int U, int V) at,
        int atY)
    {
        var (x, z) = site.ToWorld(stand.U, stand.V);
        var (atX, atZ) = site.ToWorld(at.U, at.V);
        var eye = new Vector3(x + 0.5f, feetY + Camera.EyeHeight, z + 0.5f);
        var to = Vector3.Normalize(new Vector3(atX + 0.5f, atY + 0.5f, atZ + 0.5f) - eye);
        return (eye, MathUtils.ToDegrees(MathF.Atan2(to.Z, to.X)), MathUtils.ToDegrees(MathF.Asin(Math.Clamp(to.Y, -1f, 1f))));
    }
}
