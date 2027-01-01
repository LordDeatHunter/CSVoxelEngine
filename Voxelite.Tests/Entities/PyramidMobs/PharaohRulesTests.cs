using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities.PyramidMobs;
using Xunit;

namespace VoxelEngine.Tests.Entities.PyramidMobs;

/// <summary>What the pharaoh's fight stands on: nowhere in the hall is a shelter from him, his rage can be lived through, and
/// nothing of it is left when it is over.</summary>
public sealed class PharaohRulesTests
{
    /// <summary>Places somebody might take for safe: how far in, how far across, how high, and whether walled in.</summary>
    public static TheoryData<float, float, int, bool> Perches => new()
    {
        { 5.5f, 0.5f, 3, false }, // a pillar of placed blocks
        { 4.5f, 3.5f, 0, true }, // boxed in on the floor
        { 0.5f, 9.5f, 0, false }, // a corner
    };

    [Theory]
    [MemberData(nameof(Perches))]
    public void No_place_in_the_hall_is_out_of_his_reach(float along, float across, int up, bool walled)
    {
        var hall = new PharaohHall();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var (a, c) = ((int)MathF.Floor(along), (int)MathF.Floor(across));
        for (var y = 1; y <= up; y++) hall.Set(a, y, c, stone);
        if (walled)
            foreach (var (da, dc) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                for (var y = 1; y <= up + 2; y++) hall.Set(a + da, y, c + dc, stone);
        var body = hall.Join(along, across, up);
        Assert.True(hall.Run(45f, () => body.HitsTaken > 1), $"nothing reached {along}, {across}, {up} up");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void When_it_is_over_no_mark_orb_or_block_of_it_is_left(bool heDies)
    {
        var hall = new PharaohHall();
        var before = Cells(hall);
        var body = hall.Join(3f, 5f);
        // Until as much of it as there can be is about
        Assert.True(hall.Run(120f, () => hall.Pharaoh.Marks.Count > 3 && hall.Pharaoh.Marks.Any(mark => mark.IsRunning)));
        if (heDies) hall.Pharaoh.TakeDamage(int.MaxValue);
        else body.IsDead = true;
        hall.Tick();
        hall.Tick();
        Assert.Empty(hall.Pharaoh.Marks);
        Assert.Empty(hall.Mobs.Curses);
        Assert.Equal(before, Cells(hall));
    }

    private static List<ushort> Cells(PharaohHall hall)
    {
        var cells = new List<ushort>();
        for (var x = -5; x < 20; x++)
        for (var y = 0; y < 12; y++)
        for (var z = -4; z < 21; z++) cells.Add(hall.Chunks.GetBlockGlobal(x, y, z));
        return cells;
    }

    [Fact]
    public void Half_dead_he_calls_the_sun_and_only_an_obelisks_shade_saves_from_it()
    {
        var hall = new PharaohHall();
        var body = hall.Join(8f, 0f);
        hall.Tick();
        hall.Pharaoh.TakeDamage(hall.Pharaoh.MaxHealth / 2 + 1);
        PharaohMark? flare = null;
        Assert.True(hall.Run(20f, () => (flare = hall.Pharaoh.Marks.Cast<PharaohMark?>()
            .FirstOrDefault(mark => mark is { Kind: PharaohMarkKind.Judgment, Left: < 0.2f })) != null));
        var marks = hall.Pharaoh.Marks;
        var obelisk = marks.First(mark => mark.Kind == PharaohMarkKind.Obelisk);
        var away = Vector3.Normalize((obelisk.Origin - flare!.Value.Origin) with { Y = 0f });
        Assert.False(PharaohGround.Covers(marks, flare.Value, obelisk.Origin + away * 1.5f));
        Assert.True(PharaohGround.Covers(marks, flare.Value, obelisk.Origin - away * 1.5f));

        body.Eye = body.Eye with { X = obelisk.Origin.X + away.X * 1.5f, Z = obelisk.Origin.Z + away.Z * 1.5f };
        var hits = body.HitsTaken;
        var id = flare.Value.Id;
        hall.Run(1f, () => hall.Pharaoh.Marks.All(mark => mark.Id != id));
        Assert.Equal(hits, body.HitsTaken);
    }
}
