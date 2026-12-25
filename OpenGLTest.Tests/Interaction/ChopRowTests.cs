using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// A chop on a wide trunk works on the whole row across the side faced: which blocks are in it, that a hit's damage is
/// shared out over them and brings them down together, and that their cuts are drawn as one slit (<see cref="ChopRow"/>).
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ChopRowTests : IDisposable
{
    private const float Dt = 1f / 60f;

    private World? _world;

    public ChopRowTests() => TestContent.EnsureLoaded();

    public void Dispose() => _world?.SaveAndDispose();

    private static ushort Log => ContentRegistry.RequireBlock("oak_log").Id;

    private static readonly byte Core = WoodState.Encode(WoodState.FullCube, WoodState.ParentRoot, false);

    // The state of the shell (dx, dz) off a trunk's core, its parent one step toward it
    private static byte Shell(int dx, int dz)
    {
        var parent = Math.Abs(dx) >= Math.Abs(dz) ? (dx > 0 ? 2 : 3) : dz > 0 ? 0 : 1;
        return WoodState.Encode(WoodState.FullCube, parent, true);
    }

    // One slice of a three-wide square trunk round its core
    private static void WriteSlice(ChunkManager chunks, int x, int y, int z)
    {
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
            StampedTree.WriteCell(chunks, (x + dx, y, z + dz), Log, dx == 0 && dz == 0 ? Core : Shell(dx, dz));
    }

    private static HashSet<(int X, int Y, int Z)> RowOf(ChunkManager chunks, (int X, int Y, int Z) cell, int face)
    {
        Assert.True(chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out var state));
        return ChopRow.Beside(chunks, cell.X, cell.Y, cell.Z, id, state, face).Append(cell).ToHashSet();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void TheRowIsTheTrunksWholeSideFacedWhicheverBlockOfItIsHit(int face)
    {
        var chunks = new ChunkManager(null!);
        WriteSlice(chunks, 8, 8, 8);
        var (nx, nz) = (TreeDirections.Dx[face], TreeDirections.Dz[face]);
        var side = Enumerable.Range(-1, 3).Select(i => (X: 8 + nx + i * Math.Abs(nz), Y: 8, Z: 8 + nz + i * Math.Abs(nx))).ToHashSet();

        foreach (var cell in side)
            Assert.Equal(side, RowOf(chunks, cell, face));
    }

    [Fact]
    public void ARowStopsAtWoodStandingInFrontAndAtLimbsAndOtherTrees()
    {
        var chunks = new ChunkManager(null!);
        WriteSlice(chunks, 8, 8, 8);
        // The front row (+Z) partly cut: the middle row's blocks behind what is left of it are not on the side faced
        StampedTree.WriteCell(chunks, (7, 8, 9), 0, 0);
        Assert.Equal([(7, 8, 8)], RowOf(chunks, (7, 8, 8), 1));

        // A thick limb growing out sideways from the trunk is not part of its side
        StampedTree.WriteCell(chunks, (10, 8, 9), Log, WoodState.Encode(WoodState.FullCube, 2, false));
        Assert.Equal([(8, 8, 9), (9, 8, 9)], RowOf(chunks, (9, 8, 9), 1));
        Assert.Equal([(10, 8, 9)], RowOf(chunks, (10, 8, 9), 1));

        // Two slim trunks side by side are two trees, and a placed log is no tree at all
        StampedTree.WriteCell(chunks, (8, 8, 20), Log, Core);
        StampedTree.WriteCell(chunks, (9, 8, 20), Log, Core);
        StampedTree.WriteCell(chunks, (7, 8, 20), Log, WoodState.Detached);
        Assert.Equal([(8, 8, 20)], RowOf(chunks, (8, 8, 20), 1));
        Assert.Equal([(7, 8, 20)], RowOf(chunks, (7, 8, 20), 1));
    }

    [Fact]
    public void AHitOnTheTopWorksAcrossTheSideThePlayerFaces()
    {
        Assert.Equal(ChopRow.FaceOf(Vector3.UnitZ, -Vector3.UnitZ),
            ChopRow.FaceOf(Vector3.UnitY, Vector3.Normalize(new Vector3(0.2f, -2f, -1f))));
        Assert.Equal(ChopRow.FaceOf(-Vector3.UnitX, Vector3.UnitX),
            ChopRow.FaceOf(Vector3.UnitY, Vector3.Normalize(new Vector3(1f, -2f, 0.2f))));
    }

    [Fact]
    public void AHitIsSharedOutOverTheRowWhichComesDownTogether()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null);
        // Up in open air, facing -Z at the middle of a three-wide trunk's front row
        _world.Camera.TestTeleport(new Vector3(5.5f, 300.5f, 0.5f), yaw: -90f, pitch: 0f);
        var chunks = _world.GetChunkManager();
        WriteSlice(chunks, 5, 300, -4);
        (int X, int Y, int Z)[] front = [(4, 300, -3), (5, 300, -3), (6, 300, -3)];
        var axe = ContentRegistry.RequireItem("primitive_axe");
        Assert.True(_world.Inventory.Add(axe.Id));
        _world.Inventory.Select(0);

        // The first hit lands at once: one hit's damage in all, the same for each, and none for the rows behind
        Step(1);
        var dealt = front.Select(DamageAt).ToList();
        Assert.All(dealt, d => Assert.Equal(dealt[0], d, 4));
        Assert.Equal(Mining.BlockDamage(axe, Log, _world.Inventory.Equipment.HandBlockBonus), dealt.Sum(), 3);
        Assert.Equal(0f, DamageAt((5, 300, -4)));

        // They stand together until the last hit, then all go at once, in no less time than one by one
        var frames = 1;
        while (IdAt(front[1]) == Log && frames < 100_000)
        {
            Assert.All(front, cell => Assert.Equal(Log, IdAt(cell)));
            Step(1);
            frames++;
        }
        Assert.All(front, cell => Assert.NotEqual(Log, IdAt(cell)));
        Assert.Equal(Log, IdAt((5, 300, -4)));
        var gap = Mining.BlockHitGapSeconds(axe, Log, 1f);
        var hits = 3 * Mining.HardnessOf(Log, Core) / dealt.Sum();
        Assert.True(frames * Dt >= (hits - 1f) * gap - 2 * Dt, $"the row fell after {frames * Dt} s");

        void Step(int count)
        {
            for (var i = 0; i < count; i++)
            {
                _world.LeftClick.UpdateSelection();
                _world.LeftClick.UpdateBlockBreaking(Dt, isHolding: true);
            }
        }

        ushort IdAt((int X, int Y, int Z) c) => chunks.GetBlockGlobal(c.X, c.Y, c.Z);
        float DamageAt((int X, int Y, int Z) c) => chunks.ChopDamage.TryGet(c.X, c.Y, c.Z, out var entry) ? entry.Damage : 0f;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void CutsSideBySideRunOnAsOneSlitWalledOnlyWhereOneIsDeeper(int face)
    {
        var (manager, center) = MeshTestWorld.WalledArea();
        var alongX = face < 2;
        center.SetBlockRaw(8, 8, 8, Log, Core);
        center.SetBlockRaw(alongX ? 9 : 8, 8, alongX ? 8 : 9, Log, alongX ? Shell(1, 0) : Shell(0, 1));
        var hardness = Mining.HardnessOf(Log, Core);

        Cut(0.5f, 0.5f);
        Assert.Equal(0f, WallArea());
        Cut(0.5f, 0.25f);
        var shallowBeside = WallArea();
        Cut(0.5f, 0f);
        Assert.InRange(shallowBeside, 1e-4f, WallArea() - 1e-4f);

        void Cut(float share, float beside)
        {
            manager.ChopDamage.Set(8, 8, 8, hardness * share, face);
            manager.ChopDamage.Set(alongX ? 9 : 8, 8, alongX ? 8 : 9, hardness * beside, face);
        }

        // How much of the plane the two blocks share is drawn
        float WallArea()
        {
            var mesh = center.GenerateMeshData(manager)!;
            var sum = 0f;
            for (var i = 0; i + 2 < mesh.Indices.Count; i += 3)
            {
                var corners = Enumerable.Range(i, 3).Select(k => mesh.Vertices[(int)mesh.Indices[k]].Position).ToArray();
                if (corners.Any(p => MathF.Abs((alongX ? p.X : p.Z) - 9f) > 1e-4f || p.Y is < 7.9f or > 9.1f)) continue;
                sum += Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]).Length() / 2f;
            }
            return sum;
        }
    }
}
