using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Structures;

/// <summary>
/// Where a battle tower's own lights (<see cref="TowerPalette.Light"/>) are set into its walls, GL-free and pure:
/// <list type="bullet">
/// <item>each room has <see cref="WorldGenerationConfig.TowerRoomLights"/> of them spread evenly round its inner wall, just
/// over the height of a doorway, the doorway halfway between two;</item>
/// <item>the stair has one in the outer wall every <see cref="WorldGenerationConfig.TowerFloorHeight"/> half-steps, at a
/// walker's eyes, so each floor's closed door has one on either side.</item>
/// </list>
/// Each takes the place of one brick with a face open to its room or stair. The outer wall is thicker than one cell, so none
/// shows from outside.
/// </summary>
internal static class TowerLights
{
    private const int StepsPerTurn = WorldGenerationConfig.TowerStairStepsPerTurn;

    // How far from the ideal spot on the wall a cell of it is looked for: the ring of a circle always has one this near
    private const int SearchReach = 2;

    // Two cells mirrored about the ideal angle score the same but for rounding: the first scanned wins, on any machine
    private const float TieMargin = 1e-4f;

    /// <summary>The world cells of <paramref name="s"/>'s lights.</summary>
    internal static HashSet<(int X, int Y, int Z)> Of(TowerSite s)
    {
        var lights = new HashSet<(int X, int Y, int Z)>();
        const int spacing = StepsPerTurn / WorldGenerationConfig.TowerRoomLights;
        for (var k = 0; k < s.Floors; k++)
        {
            var doorway = k == 0 ? StepsPerTurn - 1 - WorldGenerationConfig.TowerEntranceSteps / 2 : s.LandingStep(k);
            var y = s.FloorY(k) + WorldGenerationConfig.TowerStairHeadroom + 1;
            for (var i = 0; i < WorldGenerationConfig.TowerRoomLights; i++)
                lights.Add(CellAt(s, TowerRing.InnerWall, TowerRing.Room, s.RoomRadius, doorway + spacing / 2 + i * spacing, y));

            var landing = s.DoorStep(k) - WorldGenerationConfig.TowerDoorStepOffset;
            for (var i = 0; i < 2; i++)
            {
                var t = landing + WorldGenerationConfig.TowerStairLightOffset + i * WorldGenerationConfig.TowerFloorHeight;
                lights.Add(CellAt(s, TowerRing.OuterWall, TowerRing.Corridor, s.CorridorRadius, t, TowerShell.StepY(s, t) + 2));
            }
        }
        return lights;
    }

    // The cell of the wall ring with a face on the ring inside it (whose outer edge is at radius edge) that lies nearest the
    // middle of a stair strip, at height y
    private static (int X, int Y, int Z) CellAt(TowerSite s, TowerRing wall, TowerRing inside, int edge, int strip, int y)
    {
        // The inverse of TowerShell.StepOf
        var (sin, cos) = MathF.SinCos(2 * MathF.PI * ((strip + 0.5f) / StepsPerTurn - s.Turns * 0.25f));
        var x0 = (int)MathF.Round((edge + 1) * cos);
        var z0 = (int)MathF.Round((edge + 1) * sin);
        var best = (X: x0, Z: z0);
        var bestScore = -1f;
        for (var dz = z0 - SearchReach; dz <= z0 + SearchReach; dz++)
        for (var dx = x0 - SearchReach; dx <= x0 + SearchReach; dx++)
        {
            if (Ring(s, dx, dz) != wall || !Touches(s, dx, dz, inside)) continue;
            var score = (dx * cos + dz * sin) / MathF.Sqrt(dx * dx + dz * dz);
            if (score <= bestScore + TieMargin) continue;
            bestScore = score;
            best = (dx, dz);
        }
        return (s.CenterX + best.X, y, s.CenterZ + best.Z);
    }

    private static bool Touches(TowerSite s, int dx, int dz, TowerRing ring) =>
        Ring(s, dx - 1, dz) == ring || Ring(s, dx + 1, dz) == ring || Ring(s, dx, dz - 1) == ring || Ring(s, dx, dz + 1) == ring;

    // The strip only tells the apron from the outside, which no light is near
    private static TowerRing Ring(TowerSite s, int dx, int dz) => TowerShell.RingOf(s, dx, dz, 0);
}
