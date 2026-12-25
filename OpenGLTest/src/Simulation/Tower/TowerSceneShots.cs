using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Player.Scenes;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.Simulation.Tower;

/// <summary>
/// The camera's three shots of a tower's end (<see cref="TowerDomeFalls"/>), all from outside: from the ground up at the roof
/// and its dome while the altar gathers light, close over the parapet as it fires, and level with the dome while that
/// dissolves. Round the tower may stand hills and trees, so each shot tries the bearings, distances and heights of its
/// <see cref="Stand"/> from the best down and takes the first whose eye is in open air at both ends of its way with nothing
/// before the dome; where every one is blocked, the least blocked.
/// </summary>
internal static class TowerSceneShots
{
    // How a shot may stand: the distances out from the tower's edge and the heights to try, the best first, and what its
    // heights count from (the ground below the camera, or the dome's base)
    private readonly record struct Stand(float[] Distances, float[] Heights, bool OverGround, float PushIn, float Rise);

    private static readonly Stand Wide = new([26f, 32f, 20f], [4f, 8f, 14f, 22f, 32f], true, 4f, 1.5f);
    private static readonly Stand Altar = new([16f, 20f, 13f], [10f, 13f, 16f], false, 3.5f, -1f);
    private static readonly Stand Dome = new([22f, 26f, 18f], [2f, 6f, 10f, 15f], false, -3f, 2f);

    // The eye keeps this much open air round it, and over the ground below it
    private const float EyeRoom = 1.2f;

    internal static SceneShot[] Of(TowerRecord tower, ChunkManager chunks)
    {
        var dome = TowerDomeShape.Of(tower);
        var used = new List<float>(3);
        var axis = new Vector3(dome.Hit.X, 0f, dome.Hit.Z);
        Vector3 At(float y) => axis with { Y = y };

        var (from, to) = Place(tower, dome, Wide, used, chunks);
        var wide = new SceneShot(from, to, At(dome.BaseY - 6f), TowerSceneConfig.WideFov, TowerSceneConfig.WideShotSeconds,
            At(dome.BaseY + 5f));
        (from, to) = Place(tower, dome, Altar, used, chunks);
        var altar = new SceneShot(from, to, At(dome.Altar.Y + 5f), TowerSceneConfig.AltarFov, TowerSceneConfig.AltarShotSeconds,
            At(dome.Altar.Y + 8f));
        (from, to) = Place(tower, dome, Dome, used, chunks);
        var film = new SceneShot(from, to, At(dome.BaseY + 6f), TowerSceneConfig.DomeFov, TowerSceneConfig.DomeShotSeconds,
            At(dome.BaseY + 9f));
        return [wide, altar, film];
    }

    // The way of one shot's camera. The bearing it takes goes to used, whose bearings the next one keeps clear of.
    private static (Vector3 From, Vector3 To) Place(TowerRecord tower, TowerDomeShape dome, Stand stand, List<float> used,
        ChunkManager chunks)
    {
        // The same tower is always filmed from the same places, and not every one from the same side
        var first = (tower.Key.CellX * 7 + tower.Key.CellZ * 13 + used.Count * 5) * MathF.Tau / TowerSceneConfig.ShotBearings;
        var fewest = int.MaxValue;
        (Vector3 From, Vector3 To) best = default;
        var bestBearing = first;
        foreach (var (height, distance, bearing) in Candidates(stand, first))
        {
            if (IsNear(bearing, used)) continue;
            var way = WayOf(tower, dome, stand, bearing, distance, height, chunks);
            var blocked = Blocked(way.From, dome, bearing, chunks) + Blocked(way.To, dome, bearing, chunks);
            if (blocked >= fewest) continue;
            (best, bestBearing, fewest) = (way, bearing, blocked);
            if (blocked == 0) break;
        }
        used.Add(bestBearing);
        return best;
    }

    private static IEnumerable<(float Height, float Distance, float Bearing)> Candidates(Stand stand, float first)
    {
        foreach (var height in stand.Heights)
        foreach (var distance in stand.Distances)
            for (var i = 0; i < TowerSceneConfig.ShotBearings; i++)
                yield return (height, distance, first + i * MathF.Tau / TowerSceneConfig.ShotBearings);
    }

    private static bool IsNear(float bearing, List<float> used)
    {
        foreach (var other in used)
            if (MathF.Cos(bearing - other) > MathF.Cos(MathUtils.ToRadians(TowerSceneConfig.ShotTurnDegrees))) return true;
        return false;
    }

    private static (Vector3 From, Vector3 To) WayOf(TowerRecord tower, TowerDomeShape dome, Stand stand, float bearing,
        float distance, float height, ChunkManager chunks)
    {
        var (sin, cos) = MathF.SinCos(bearing);
        Vector3 Out(float blocks, float y) => new(dome.Hit.X + cos * blocks, y, dome.Hit.Z + sin * blocks);
        var from = Out(tower.OuterRadius + distance, 0f);
        var ground = GroundAt(tower, dome, from, chunks);
        from.Y = stand.OverGround ? ground + height : MathF.Max(dome.BaseY + height, ground + 2f);
        return (from, Out(tower.OuterRadius + distance - stand.PushIn, from.Y + stand.Rise));
    }

    // The top of whatever stands in the column at the point, trees included, looked for from well over the dome down
    private static float GroundAt(TowerRecord tower, TowerDomeShape dome, Vector3 at, ChunkManager chunks)
    {
        var (x, _, z) = at.BlockCell();
        var bottom = tower.Floors[0].BottomY;
        for (var y = (int)dome.Hit.Y + 8; y > bottom - 24; y--)
            if (chunks.TryGetCell(x, y, z, out var id, out _) && id != BlockType.Air) return y + 1f;
        return bottom + 1f;
    }

    // How many of the dome's marks the eye does not see: its apex, the rim before it and to either side. An eye with no room
    // round it sees none.
    private static int Blocked(Vector3 eye, TowerDomeShape dome, float bearing, ChunkManager chunks)
    {
        ReadOnlySpan<(float Turn, float Lift)> marks = [(0f, 1f), (0f, 0.15f), (1.35f, 0.2f), (-1.35f, 0.2f), (0f, 0.6f)];
        ReadOnlySpan<Vector3> sides = [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ];
        foreach (var side in sides)
            if (!CameraSight.Sees(eye, eye + side * EyeRoom, chunks)) return marks.Length;
        var blocked = 0;
        foreach (var (turn, lift) in marks)
        {
            var (sin, cos) = MathF.SinCos(bearing + turn);
            if (!CameraSight.Sees(eye, dome.On(cos, sin, lift), chunks, TowerPalette.ForcefieldBlock)) blocked++;
        }
        return blocked;
    }
}
