using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Networking;
using VoxelEngine.Particles.Crumble;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Particles.Crumble;

/// <summary>
/// A broken block comes apart in pieces that are the block at first, tumble without ever entering the terrain, come to
/// rest flat and are gone in time, however many blocks go at once; a server shows none and tells its clients instead.
/// </summary>
public sealed class BlockCrumblesTests
{
    public BlockCrumblesTests() => TestContent.EnsureLoaded();

    private static readonly Vector3 Cell = new(8, 1, 8);

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;

    private static float VolumeOf(IEnumerable<CrumblePiece> pieces) =>
        pieces.Sum(p => 8f * p.Box.Half.X * p.Box.Half.Y * p.Box.Half.Z);

    private static bool Overlap(CrumblePiece a, CrumblePiece b)
    {
        var apart = Vector3.Abs(a.Box.Center - b.Box.Center) - a.Box.Half - b.Box.Half;
        return apart.X < -1e-4f && apart.Y < -1e-4f && apart.Z < -1e-4f;
    }

    [Theory]
    [InlineData("stone")]
    [InlineData("grass")]
    [InlineData("oak_planks_slab")]
    [InlineData("oak_fence")]
    [InlineData("ice")]
    public void ThePiecesFillTheShapeOfTheBlockAtFirst(string block)
    {
        for (var seed = 0; seed < 8; seed++)
        {
            var world = new CrumbleWorld(seed: seed);
            world.Put(Cell, Id(block));
            var shape = BlockShape.BoxesAt(Id(block), world.Chunks, 8, 1, 8);
            world.Break(Cell);

            // No two share room, none reaches out of the shape, and together they are as big as it is
            var pieces = world.Pieces.ToList();
            Assert.True(pieces.Count > 1);
            for (var i = 0; i < pieces.Count; i++)
            {
                var (center, half) = (pieces[i].Box.Center - Cell, pieces[i].Box.Half - new Vector3(1e-4f));
                Assert.Contains(shape, box => Vector3.Min(center - half, box.Min) == box.Min
                                              && Vector3.Max(center + half, box.Max) == box.Max);
                for (var j = 0; j < i; j++) Assert.False(Overlap(pieces[i], pieces[j]));
            }
            Assert.Equal(shape.Sum(b => b.Size.X * b.Size.Y * b.Size.Z), VolumeOf(pieces), 3);
        }
    }

    [Theory]
    [InlineData("torch")]
    [InlineData("burning_lantern")]
    [InlineData("glass_pane")]
    public void AThinThingBreaksInPiecesNoBiggerThanItself(string block)
    {
        var world = new CrumbleWorld();
        world.Put(Cell, Id(block));
        world.Break(Cell);
        Assert.NotEmpty(world.Pieces);
        Assert.InRange(VolumeOf(world.Pieces), 0f, 0.5f);
    }

    [Fact]
    public void AWholeTrunkBreaksAsTheCubeItIs()
    {
        var world = new CrumbleWorld();
        world.Put(Cell, Id("oak_log"), WoodState.Detached);
        world.Break(Cell);
        Assert.Equal(1f, VolumeOf(world.Pieces), 3);
    }

    [Theory]
    [InlineData("oak_leaves")]
    [InlineData("cobweb")]
    public void WhatHasNoBodyShedsChipsInstead(string block)
    {
        var world = new CrumbleWorld();
        world.Put(Cell, Id(block));
        world.Break(Cell);
        Assert.Empty(world.Pieces);
        Assert.NotEmpty(world.Debris.Debris);
    }

    // Open ground, a ledge beside a wall, and a hole dug into solid stone
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void PiecesNeverEnterTheTerrainAndLieFlatOnceStill(bool wall, bool pit)
    {
        var rested = 0;
        for (var seed = 0; seed < 12; seed++)
        {
            var world = new CrumbleWorld(seed: seed);
            for (var x = 5; x <= 11 && wall; x++)
            for (var z = 5; z <= 11; z++)
                if (pit ? x != 8 || z != 8 : x > 8)
                    world.Put(new Vector3(x, 1, z), world.Stone);
            world.Put(Cell, world.Stone);
            world.Break(Cell, new Vector3(6.5f, 3f, 7f));

            while (world.Pieces.Any())
            {
                world.Crumbles.Update(CrumbleWorld.FrameSeconds);
                foreach (var piece in world.Pieces)
                {
                    AssertOutside(world, piece);
                    if (!piece.Box.AtRest) continue;
                    rested++;
                    // Flat: one of its own axes points straight up
                    var up = Vector3.Abs(Vector3.Transform(Vector3.UnitY, Quaternion.Conjugate(piece.Box.Rotation)));
                    Assert.True(MathF.Max(up.X, MathF.Max(up.Y, up.Z)) > 0.99f);
                }
            }
        }
        Assert.True(rested > 0);
    }

    // No corner deeper in a solid block than a step's slack
    private static void AssertOutside(CrumbleWorld world, CrumblePiece piece)
    {
        const float slack = 0.06f;
        for (var i = 0; i < 8; i++)
        {
            var half = piece.Box.Half;
            var arm = new Vector3((i & 1) == 0 ? half.X : -half.X, (i & 2) == 0 ? half.Y : -half.Y, (i & 4) == 0 ? half.Z : -half.Z);
            var corner = piece.Box.Center + Vector3.Transform(arm, piece.Box.Rotation);
            var (x, y, z) = corner.BlockCell();
            if (!BlockType.IsSolid(world.Chunks.GetBlockGlobal(x, y, z))) continue;
            var inside = Vector3.Min(corner - new Vector3(x, y, z), new Vector3(x + 1, y + 1, z + 1) - corner);
            Assert.True(MathF.Min(inside.X, MathF.Min(inside.Y, inside.Z)) < slack, $"{corner} is inside {x},{y},{z}");
        }
    }

    [Fact]
    public void EveryPieceIsGoneWithinItsLifeEvenAcrossAHitch()
    {
        foreach (var frame in new[] { CrumbleWorld.FrameSeconds, 0.4f })
        {
            var world = new CrumbleWorld();
            world.Put(Cell, world.Stone);
            world.Break(Cell);
            Assert.NotEmpty(world.Pieces);
            for (var t = 0f; t < CrumbleConfig.LifeSeconds * (1f + CrumbleConfig.LifeJitter); t += frame)
                world.Crumbles.Update(frame);
            Assert.Empty(world.Crumbles.Pool.Bursts);
        }
    }

    [Fact]
    public void AMassBreakStaysUnderTheLiveCap()
    {
        var world = new CrumbleWorld();
        var cells = new List<(Vector3, ushort, byte)>();
        for (var x = 2; x < 14; x++)
        for (var y = 1; y < 8; y++)
        for (var z = 2; z < 14; z++)
            cells.Add((new Vector3(x, y, z), world.Stone, (byte)0));

        for (var blast = 0; blast < 5; blast++)
        {
            world.Crumbles.Blast(cells, new Vector3(8f, 4f, 8f), 4f);
            Assert.InRange(world.Crumbles.Pool.LiveCount, 1, CrumbleConfig.MaxLivePieces);
        }
        // One by one in one frame, as a falling pillar goes, no less
        foreach (var (cell, id, _) in cells) world.Put(cell, id);
        foreach (var (cell, _, _) in cells) world.Break(cell);
        Assert.InRange(world.Crumbles.Pool.LiveCount, 1, CrumbleConfig.MaxLivePieces);
        Assert.Equal(world.Crumbles.Pool.LiveCount, world.Pieces.Count());
    }

    [Fact]
    public void AServerShowsNothingAndNotesTheCellOnce()
    {
        var world = new CrumbleWorld(serverMode: true);
        world.Put(Cell, world.Stone);
        world.Break(Cell);
        Assert.Empty(world.Pieces);
        Assert.True(world.Crumbles.TakeBroken(8, 1, 8));
        Assert.False(world.Crumbles.TakeBroken(8, 1, 8));
    }

    [Fact]
    public void AClientShowsOnlyTheBrokenCellsItStillHas()
    {
        var world = new CrumbleWorld();
        var other = Cell + new Vector3(3, 0, 0);
        world.Put(Cell, world.Stone);
        world.Put(other, world.Stone);
        NetCellChange Cleared(Vector3 cell, bool broken) =>
            new((int)cell.X, (int)cell.Y, (int)cell.Z, BlockType.Air, 0, Broken: broken);

        // Cleared without a break, then a cell it had already cleared itself
        world.Crumbles.ShowBroken([Cleared(other, false), Cleared(Cell + Vector3.UnitY, true)], []);
        Assert.Empty(world.Pieces);

        world.Crumbles.ShowBroken([Cleared(Cell, true)], []);
        Assert.Equal(1f, VolumeOf(world.Pieces), 3);
    }
}
