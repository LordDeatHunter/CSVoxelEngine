using System;
using System.Numerics;

namespace VoxelEngine.WorldGen.DryTowers;

/// <summary>
/// Lays out one group of dry towers round a spot: how many stand in the row, each one's plan, crown and height, the clefts
/// between them, and the slope under them. No two towers of a row wear the same crown. A pure function of the spot, the hash
/// and the land height.
/// </summary>
internal static class DryTowerLayout
{
    private static readonly DryTowerKind[] Kinds = Enum.GetValues<DryTowerKind>();

    // One tower before its place in the row is known
    private readonly record struct Piece(DryTowerPlan Plan, float Yaw, float HalfLength, float HalfWidth, float Share, ulong Hash);

    /// <summary>The group round (<paramref name="x"/>, <paramref name="z"/>), or null where the land leaves its towers too
    /// little room under <see cref="DryTowerConfig.MaxTopY"/> or the row would reach too far.</summary>
    internal static DryTowerGroup? Build(float x, float z, DryTowerRock rock, ulong hash)
    {
        float Roll(int index, float min, float max) => MathUtils.Lerp(min, max, SplitMix64.Unit(hash, index));
        var pick = SplitMix64.Unit(hash, 0);
        var count = pick < DryTowerConfig.TwoShare ? 2 : pick < DryTowerConfig.TwoShare + DryTowerConfig.ThreeShare ? 3 : 4;
        var heading = SplitMix64.Unit(hash, 1) * MathF.Tau;
        var (sin, cos) = MathF.SinCos(heading);
        var axis = new Vector2(cos, sin);
        var side = new Vector2(-sin, cos);
        var scale = Roll(2, DryTowerConfig.MinScale, DryTowerConfig.MaxScale) * (count == 4 ? DryTowerConfig.FourScale : 1f);

        // Along the row from 0: each tower as close to the last as the cleft between them lets it
        var pieces = new Piece[count];
        var places = new Vector2[count];
        var clefts = new float[count - 1];
        var tallest = (int)(SplitMix64.Unit(hash, 3) * count);
        var end = 0f;
        for (var k = 0; k < count; k++)
        {
            pieces[k] = PieceOf(SplitMix64.Mix(hash + 100 + (ulong)k), heading, scale, k == tallest);
            var gap = 0f;
            if (k > 0)
            {
                gap = SplitMix64.Unit(hash, 10 + k) < DryTowerConfig.WideCleftChance
                    ? Roll(20 + k, DryTowerConfig.MinWideCleft, DryTowerConfig.MaxWideCleft)
                    : Roll(20 + k, DryTowerConfig.MinCleft, DryTowerConfig.MaxCleft);
                clefts[k - 1] = end + gap * 0.5f;
            }
            var along = end + gap + pieces[k].Plan.Support(-axis);
            places[k] = axis * along + side * Roll(30 + k, -DryTowerConfig.MaxStagger, DryTowerConfig.MaxStagger);
            // Cut corners leave more room than the outlines' reach along the row says
            while (k > 0 && pieces[k - 1].Plan.GapTo(pieces[k].Plan, places[k] - places[k - 1] - axis) >= gap)
            {
                places[k] -= axis;
                along -= 1f;
            }
            end = along + pieces[k].Plan.Support(axis);
        }
        var half = end * 0.5f;
        for (var k = 0; k < count; k++) places[k] -= axis * half;
        for (var k = 0; k < clefts.Length; k++) clefts[k] -= half;

        var slope = new DryTowerSlope(axis, SplitMix64.Unit(hash, 4) < 0.5f ? -1f : 1f, half,
            Roll(5, DryTowerConfig.MinShoulder, DryTowerConfig.MaxShoulder), Roll(6, DryTowerConfig.MinLowEnd, DryTowerConfig.MaxLowEnd),
            Roll(7, DryTowerConfig.MinFront, DryTowerConfig.MaxFront), Roll(8, DryTowerConfig.MinBack, DryTowerConfig.MaxBack),
            Roll(9, DryTowerConfig.MinSag, DryTowerConfig.MaxSag), clefts);

        // The room under the ceiling is the same for the whole row, so a cut keeps the towers' proportions
        var feet = new float[count];
        var room = float.MaxValue;
        for (var k = 0; k < count; k++)
        {
            feet[k] = TerrainGenerator.LandHeightAt(x + places[k].X, z + places[k].Y) + slope.FootAt(places[k].X, places[k].Y);
            room = MathF.Min(room, (DryTowerConfig.MaxTopY - feet[k]) / pieces[k].Share);
        }
        var height = MathF.Min(room, Roll(40, DryTowerConfig.MinHeight, DryTowerConfig.MaxHeight) * MathF.Sqrt(scale));
        if (height < DryTowerConfig.MinTallest) return null;

        var towers = new DryTower[count];
        var kinds = (Kind: Math.Min((int)(SplitMix64.Unit(hash, 41) * Kinds.Length), Kinds.Length - 1), Step: 1 + (int)(SplitMix64.Unit(hash, 42) * (Kinds.Length - 1)));
        for (var k = 0; k < count; k++)
        {
            var piece = pieces[k];
            // Five kinds, a prime count, so every step walks all of them before one comes again
            var crown = new DryTowerCrown(Kinds[(kinds.Kind + k * kinds.Step) % Kinds.Length], piece.Yaw, piece.HalfLength, piece.HalfWidth,
                height * piece.Share, SplitMix64.Mix(piece.Hash + 7));
            towers[k] = new DryTower(piece.Plan, crown, x + places[k].X, z + places[k].Y, (int)MathF.Floor(feet[k]) - 3);
        }
        var group = new DryTowerGroup(x, z, towers, slope, rock, hash);
        const int reach = DryTowerConfig.Reach;
        return group.MinX >= x - reach && group.MaxX <= x + reach && group.MinZ >= z - reach && group.MaxZ <= z + reach ? group : null;
    }

    private static Piece PieceOf(ulong hash, float heading, float scale, bool tallest)
    {
        float Roll(int index, float min, float max) => MathUtils.Lerp(min, max, SplitMix64.Unit(hash, index));
        var yaw = heading + Roll(1, -DryTowerConfig.MaxTurn, DryTowerConfig.MaxTurn);
        var halfLength = scale * Roll(2, DryTowerConfig.MinHalfLength, DryTowerConfig.MaxHalfLength);
        var halfWidth = scale * Roll(3, DryTowerConfig.MinHalfWidth, DryTowerConfig.MaxHalfWidth);
        return new Piece(new DryTowerPlan(yaw, halfLength, halfWidth, SplitMix64.Mix(hash + 3)), yaw, halfLength, halfWidth,
            tallest ? 1f : Roll(4, DryTowerConfig.MinLesser, DryTowerConfig.MaxLesser), hash);
    }
}
