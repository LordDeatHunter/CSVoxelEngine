using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// Makes a <see cref="GardenArena"/> from the blocks around a boss that was placed by hand (the <c>spawn</c> op, a test):
/// the open cells it can reach at chest height are the hall, their bounding box its walls, the solid cells left inside its
/// pillars (one per connected clump), and the first solid block over its head the ceiling. In the open, where nothing
/// bounds it, the hall is <see cref="Reach"/> blocks to every side under a ceiling <see cref="OpenHeight"/> up. GL-free.
/// </summary>
public static class GardenArenaSurvey
{
    /// <summary>How far from the boss the survey looks for walls, in blocks.</summary>
    public const int Reach = 22;

    /// <summary>The height of the hall when no ceiling is found.</summary>
    public const int OpenHeight = 16;

    // The row surveyed, over the floor: above a chest or a low mushroom, under any arch
    private const int ChestRow = 2;
    private const int Side = Reach * 2 + 1;

    /// <summary>The hall round <paramref name="feet"/>.</summary>
    public static GardenArena At(ChunkManager chunks, Vector3 feet)
    {
        var (cx, floorY, cz) = (feet + new Vector3(0f, 0.01f, 0f)).BlockCell();
        var open = new bool[Side * Side];
        var pending = new Queue<(int X, int Z)>();
        Visit(0, 0);
        var (minX, maxX, minZ, maxZ) = (0, 0, 0, 0);
        while (pending.TryDequeue(out var cell))
        {
            (minX, maxX) = (Math.Min(minX, cell.X), Math.Max(maxX, cell.X));
            (minZ, maxZ) = (Math.Min(minZ, cell.Z), Math.Max(maxZ, cell.Z));
            Visit(cell.X + 1, cell.Z);
            Visit(cell.X - 1, cell.Z);
            Visit(cell.X, cell.Z + 1);
            Visit(cell.X, cell.Z - 1);
        }

        var ceiling = floorY + OpenHeight;
        for (var y = floorY + ChestRow; y < floorY + OpenHeight + 8; y++)
        {
            if (!Solid(chunks, cx, y, cz)) continue;
            ceiling = y;
            break;
        }

        var low = new Vector2(cx + minX, cz + minZ);
        var high = new Vector2(cx + maxX + 1, cz + maxZ + 1);
        var middle = (low + high) * 0.5f;
        return new GardenArena(new Vector3(middle.X, floorY, middle.Y), (high.X - low.X) * 0.5f, (high.Y - low.Y) * 0.5f,
            ceiling, Pillars(open, minX, maxX, minZ, maxZ, cx, cz));

        void Visit(int x, int z)
        {
            if (Math.Abs(x) > Reach || Math.Abs(z) > Reach) return;
            ref var seen = ref open[IndexOf(x, z)];
            if (seen || Solid(chunks, cx + x, floorY + ChestRow, cz + z)) return;
            seen = true;
            pending.Enqueue((x, z));
        }
    }

    private static int IndexOf(int x, int z) => (z + Reach) * Side + x + Reach;

    private static bool Solid(ChunkManager chunks, int x, int y, int z) =>
        chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.IsSolid(id);

    // Every clump of cells inside the walls the survey could not enter, as its bounding box
    private static List<GardenPillar> Pillars(bool[] open, int minX, int maxX, int minZ, int maxZ, int cx, int cz)
    {
        var pillars = new List<GardenPillar>();
        var pending = new Stack<(int X, int Z)>();
        for (var z = minZ; z <= maxZ; z++)
        for (var x = minX; x <= maxX; x++)
        {
            if (open[IndexOf(x, z)]) continue;
            var (lowX, highX, lowZ, highZ) = (x, x, z, z);
            open[IndexOf(x, z)] = true;
            pending.Push((x, z));
            while (pending.TryPop(out var cell))
            {
                (lowX, highX) = (Math.Min(lowX, cell.X), Math.Max(highX, cell.X));
                (lowZ, highZ) = (Math.Min(lowZ, cell.Z), Math.Max(highZ, cell.Z));
                for (var side = 0; side < 4; side++)
                {
                    var nx = cell.X + (side == 0 ? 1 : side == 1 ? -1 : 0);
                    var nz = cell.Z + (side == 2 ? 1 : side == 3 ? -1 : 0);
                    if (nx < minX || nx > maxX || nz < minZ || nz > maxZ || open[IndexOf(nx, nz)]) continue;
                    open[IndexOf(nx, nz)] = true;
                    pending.Push((nx, nz));
                }
            }
            pillars.Add(new GardenPillar(new Vector2(cx + lowX, cz + lowZ), new Vector2(cx + highX + 1, cz + highZ + 1)));
        }
        return pillars;
    }
}
