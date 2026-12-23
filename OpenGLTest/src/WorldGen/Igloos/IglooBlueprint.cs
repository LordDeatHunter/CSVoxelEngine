using System;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Igloos;

/// <summary>
/// Every cell one igloo writes, in its own coordinates (x and z from the hall's center column, y from its floor
/// bricks): built once from an <see cref="IglooSite"/> in fixed order (the hall, the side domes, the tunnel, the
/// cellar, the lamps, the fire pit, the dressing, an abandoned one's decay), so it is a pure function of the site and
/// every chunk copies its own part of the same igloo. A cell it leaves alone is <see cref="Keep"/>; one it clears is air.
/// Round shapes follow the pixel-circle rule (a cell is inside radius r when its squared distance is at most r*r + r),
/// which keeps a one-brick shell closed.
/// </summary>
internal sealed class IglooBlueprint
{
    /// <summary>A cell the igloo does not touch: the terrain stays.</summary>
    internal const ushort Keep = ushort.MaxValue;

    private const int Reach = IglooConfig.Reach;
    private const int Width = 2 * Reach + 1;

    // The height of the lamps set into the hall's wall, and of a side dome's
    private const int LampHeight = 3;
    private const int SideLampHeight = 2;

    private static readonly ushort Bricks = ContentRegistry.RequireBlock("igloo_bricks").Id;
    private static readonly ushort Lamp = ContentRegistry.RequireBlock("igloo_lamp").Id;
    private static readonly ushort Brazier = ContentRegistry.RequireBlock("brazier").Id;
    private static readonly ushort Hearth = ContentRegistry.RequireBlock("cobbled_frost_stone").Id;
    private static readonly ushort Chest = ContentRegistry.RequireBlock("igloo_chest").Id;
    private static readonly ushort Hoard = ContentRegistry.RequireBlock("igloo_hoard_chest").Id;
    private static readonly ushort Pelt = ContentRegistry.RequireBlock("fur_pelt").Id;
    private static readonly ushort Rack = ContentRegistry.RequireBlock("drying_rack").Id;
    private static readonly ushort Pot = ContentRegistry.RequireBlock("clay_pot").Id;
    private static readonly ushort Urn = ContentRegistry.RequireBlock("clay_urn").Id;
    private static readonly ushort Bones = ContentRegistry.RequireBlock("bone_pile").Id;
    private static readonly ushort Skull = ContentRegistry.RequireBlock("bleached_skull").Id;
    private static readonly ushort Snow = ContentRegistry.RequireBlock("snow").Id;

    private readonly ushort[] _ids;
    private readonly byte[] _state;
    private readonly int _depth;
    private readonly int _height;

    private IglooBlueprint(int depth, int top)
    {
        _depth = depth;
        _height = depth + top + 1;
        _ids = new ushort[Width * Width * _height];
        _state = new byte[_ids.Length];
        Array.Fill(_ids, Keep);
    }

    /// <summary>The block and state the igloo writes at (<paramref name="x"/>, <paramref name="y"/>,
    /// <paramref name="z"/>) from its center and floor; <see cref="Keep"/> where it writes nothing.</summary>
    internal (ushort Id, byte State) At(int x, int y, int z)
    {
        var index = IndexOf(x, y, z);
        return index < 0 ? (Keep, (byte)0) : (_ids[index], _state[index]);
    }

    private int IndexOf(int x, int y, int z)
    {
        if (Math.Abs(x) > Reach || Math.Abs(z) > Reach || y < -_depth || y >= _height - _depth) return -1;
        return x + Reach + Width * (z + Reach + Width * (y + _depth));
    }

    private ushort Get(int x, int y, int z)
    {
        var index = IndexOf(x, y, z);
        return index < 0 ? Keep : _ids[index];
    }

    private void Set(int x, int y, int z, ushort id, byte state = 0)
    {
        var index = IndexOf(x, y, z);
        if (index < 0) return;
        _ids[index] = id;
        _state[index] = state;
    }

    // Bricks wherever the hall's own air is not: a later shape never walls off a room an earlier one cleared
    private void Wall(int x, int y, int z)
    {
        if (Get(x, y, z) != BlockType.Air) Set(x, y, z, Bricks);
    }

    private static bool Within(int radius, int squared) => squared <= radius * radius + radius;

    internal static IglooBlueprint Build(IglooSite site)
    {
        var plan = new IglooBlueprint(site.Depth, site.Radius);
        plan.Dome(0, 0, site.Radius, site.Depth);
        // The smoke hole over the fire
        plan.Set(0, site.Radius, 0, BlockType.Air);
        for (var side = 0; side < 2; side++)
            if ((site.SideDomes & (1 << side)) != 0) plan.SideDome(site, side == 0 ? 1 : -1);
        plan.Tunnel(site);
        if (site.Cellar) plan.Cellar(site);
        plan.HallLamps(site.Radius);
        plan.FirePit();
        plan.Dress(site);
        if (!site.LivedIn) plan.Decay(site);
        return plan;
    }

    // A brick floor disc on its foundation, and over it a hemisphere one brick thick round a cleared room. A dome
    // raised against another clears its own room through the other's wall, which is its doorway
    private void Dome(int cx, int cz, int radius, int depth)
    {
        for (var x = -radius; x <= radius; x++)
        for (var z = -radius; z <= radius; z++)
        {
            var flat = x * x + z * z;
            if (!Within(radius, flat)) continue;
            for (var y = -depth; y <= 0; y++)
                if (Get(cx + x, y, cz + z) == Keep) Set(cx + x, y, cz + z, Bricks);
            for (var y = 1; y <= radius; y++)
            {
                var squared = flat + y * y;
                if (!Within(radius, squared)) break;
                if (Within(radius - 1, squared)) Set(cx + x, y, cz + z, BlockType.Air);
                else Wall(cx + x, y, cz + z);
            }
        }
    }

    private void SideDome(IglooSite site, int sign)
    {
        var (lx, lz) = site.Left;
        var far = site.Radius + IglooConfig.SideDomeOffset;
        var cx = lx * sign * far;
        var cz = lz * sign * far;
        const int radius = IglooConfig.SideDomeRadius;
        Dome(cx, cz, radius, IglooConfig.FoundationDepth);

        // Its lamp, in the wall farthest from the hall
        for (var k = 1; k <= radius; k++)
        {
            var x = cx + lx * sign * k;
            var z = cz + lz * sign * k;
            if (Get(x, SideLampHeight, z) != Bricks) continue;
            Set(x, SideLampHeight, z, Lamp);
            break;
        }

        // A second, plain chest against that wall with a pot beside it, the chest facing the hall
        var facing = FacingOf(-lx * sign, -lz * sign);
        Furnish(cx + lx * sign * (radius - 2), 1, cz + lz * sign * (radius - 2), Chest, facing);
        var (ox, oz) = site.Out;
        Furnish(cx + lx * sign * (radius - 2) + ox, 1, cz + lz * sign * (radius - 2) + oz,
            Roll(site, 40 + sign) < 0.5f ? Pot : Urn);
    }

    // The crawl tunnel: one block wide and two high inside, walled and arched in brick, from inside the hall's wall
    // out past it, with the ground beyond its mouth cleared so a drift never plugs it
    private void Tunnel(IglooSite site)
    {
        var (ox, oz) = site.Out;
        var (lx, lz) = site.Left;
        var end = site.Radius + site.TunnelLength;
        for (var t = site.Radius - 2; t <= end + IglooConfig.TunnelApproach; t++)
        for (var w = -1; w <= 1; w++)
        {
            var x = ox * t + lx * w;
            var z = oz * t + lz * w;
            if (t > end)
            {
                Set(x, 1, z, BlockType.Air);
                Set(x, 2, z, BlockType.Air);
                continue;
            }

            for (var y = -IglooConfig.FoundationDepth; y <= 0; y++)
                if (Get(x, y, z) == Keep) Set(x, y, z, Bricks);
            if (w != 0)
            {
                Wall(x, 1, z);
                Wall(x, 2, z);
                continue;
            }

            Set(x, 1, z, BlockType.Air);
            Set(x, 2, z, BlockType.Air);
            Wall(x, 3, z);
        }
    }

    // A brick room under the back of the hall, down three brick steps through an opening in the floor, with a lamp in
    // its wall and a chest and pots at its far end
    private void Cellar(IglooSite site)
    {
        var (bx, bz) = (-site.Out.X, -site.Out.Z);
        var (lx, lz) = site.Left;
        const int floor = -IglooConfig.CellarDepth;
        for (var u = -3; u <= 3; u++)
        for (var v = 1; v <= 6; v++)
        for (var y = floor; y <= -1; y++)
        {
            var wall = Math.Abs(u) == 3 || v == 1 || v == 6 || y == floor;
            Set(lx * u + bx * v, y, lz * u + bz * v, wall ? Bricks : BlockType.Air);
        }

        for (var step = 0; step < 3; step++)
        {
            var x = lx * -2 + bx * (2 + step);
            var z = lz * -2 + bz * (2 + step);
            for (var y = floor + 1; y <= -1 - step; y++) Set(x, y, z, Bricks);
            // The two upper steps come up through the hall's floor
            for (var y = -step; y <= (step < 2 ? 0 : -1); y++) Set(x, y, z, BlockType.Air);
        }

        Set(lx * 3 + bx * 3, floor + 2, lz * 3 + bz * 3, Lamp);
        var chestX = lx * 2 + bx * 5;
        var chestZ = lz * 2 + bz * 5;
        Set(chestX, floor + 1, chestZ, Chest, (byte)FacingOf(-lx, -lz));
        Set(chestX - lx, floor + 1, chestZ - lz, Urn);
        Set(chestX - bx, floor + 1, chestZ - bz, Pot);
    }

    // Four lamps set into the hall's wall on its diagonals
    private void HallLamps(int radius)
    {
        for (var sx = -1; sx <= 1; sx += 2)
        for (var sz = -1; sz <= 1; sz += 2)
            MountLamp(sx, sz, radius);
    }

    // Walks a quadrant's diagonal out to the shell and sets the lamp into its first brick; a round wall can step past
    // the exact diagonal, so the cells beside it count too
    private void MountLamp(int sx, int sz, int radius)
    {
        ReadOnlySpan<(int X, int Z)> beside = [(0, 0), (0, -1), (-1, 0)];
        for (var k = 1; k <= radius; k++)
            foreach (var (bx, bz) in beside)
            {
                var (x, z) = (sx * (k + bx), sz * (k + bz));
                if (Get(x, LampHeight, z) != Bricks) continue;
                Set(x, LampHeight, z, Lamp);
                return;
            }
    }

    // The fire that keeps the hall warm: a brazier on a hearth of frost stone
    private void FirePit()
    {
        for (var x = -1; x <= 1; x++)
        for (var z = -1; z <= 1; z++)
            Set(x, 0, z, Hearth);
        Set(0, 1, 0, Brazier);
    }

    // The hall's goods. A lived-in one holds the hoard at the back between a pot and an urn, pelts round the fire,
    // drying racks to either side and the yeti's leavings by the door; an abandoned one keeps a plain chest among bones
    private void Dress(IglooSite site)
    {
        var (ox, oz) = site.Out;
        var (lx, lz) = site.Left;
        var back = site.Radius - 2;
        Furnish(-ox * back, 1, -oz * back, site.LivedIn ? Hoard : Chest, site.Entrance);
        Furnish(-ox * back + lx, 1, -oz * back + lz, site.LivedIn ? Pot : Bones);
        Furnish(-ox * back - lx, 1, -oz * back - lz, site.LivedIn ? Urn : Bones);

        if (!site.LivedIn)
        {
            Furnish(ox * 2 + lx * 2, 1, oz * 2 + lz * 2, Skull);
            Furnish(-ox * 2 - lx * 3, 1, -oz * 2 - lz * 3, Bones);
            return;
        }

        ReadOnlySpan<(int U, int V)> ring = [(3, 1), (1, 3), (-1, 3), (-3, 1), (-3, -1), (-1, -3), (1, -3), (3, -1)];
        for (var i = 0; i < ring.Length; i++)
            if (Roll(site, 50 + i) < 0.6f)
                Furnish(lx * ring[i].U + ox * ring[i].V, 1, lz * ring[i].U + oz * ring[i].V, Pelt);

        var reach = site.Radius - 4;
        for (var sign = -1; sign <= 1; sign += 2)
            Furnish(lx * sign * reach - ox * 3, 1, lz * sign * reach - oz * 3, Rack, FacingOf(-lx * sign, -lz * sign));
        Furnish(ox * (site.Radius - 3) + lx * 2, 1, oz * (site.Radius - 3) + lz * 2, Bones);
        Furnish(ox * (site.Radius - 3) - lx * 2, 1, oz * (site.Radius - 3) - lz * 2, Bones);
    }

    // An abandoned hall: bricks fallen out of the upper dome, and snow drifted over the floor under them
    private void Decay(IglooSite site)
    {
        var radius = site.Radius;
        for (var x = -radius; x <= radius; x++)
        for (var z = -radius; z <= radius; z++)
        {
            for (var y = radius / 2 + 1; y <= radius; y++)
                if (Get(x, y, z) == Bricks && Within(radius, x * x + y * y + z * z)
                    && CellRoll(site, x, y, z) < IglooConfig.RuinHoleChance)
                    Set(x, y, z, BlockType.Air);
            if (CellRoll(site, x, 1, z) < IglooConfig.RuinDriftChance) Furnish(x, 1, z, Snow);
        }
    }

    // A furnishing stands only in the hall's own air, on its bricks
    private void Furnish(int x, int y, int z, ushort id, int facing = 0)
    {
        if (Get(x, y, z) != BlockType.Air || Get(x, y - 1, z) != Bricks) return;
        Set(x, y, z, id, (byte)facing);
    }

    private static int FacingOf(int x, int z) => z < 0 ? 0 : z > 0 ? 1 : x < 0 ? 2 : 3;

    private static float Roll(IglooSite site, int index) => SplitMix64.Unit(site.Hash, index);

    private static float CellRoll(IglooSite site, int x, int y, int z) =>
        SplitMix64.Unit(SplitMix64.Hash(x * 64 + y, z, (int)site.Hash), 0);
}
