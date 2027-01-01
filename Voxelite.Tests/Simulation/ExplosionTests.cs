using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Explosives;
using VoxelEngine.Simulation.Fluids;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>Blasts, what sets them off and what puts them out.</summary>
public sealed class ExplosionTests
{
    private readonly ExplosionManager _explosions = new(new Random(1));
    private readonly DropManager _drops = new();
    private readonly FluidManager _fluids = new();
    private readonly FallingBlockManager _falling = new();

    public ExplosionTests() => TestContent.EnsureLoaded();

    private static Item Stick => ContentRegistry.RequireItem("dynamite");

    private void Step(ChunkManager chunks, float dt) => _explosions.Update(dt, chunks, _drops, _fluids, _falling);

    // Runs until nothing burns any more; how many blasts there were
    private int BurnOut(ChunkManager chunks)
    {
        var blasts = 0;
        for (var i = 0; i < 400 && _explosions.Primed.Count + _explosions.Sticks.Count > 0; i++)
        {
            Step(chunks, 0.05f);
            blasts += _explosions.Blasts.Count;
        }
        Assert.Empty(_explosions.Primed);
        Assert.Empty(_explosions.Sticks);
        return blasts;
    }

    private static LitStick Lit(Vector3 at, Vector3 velocity = default) =>
        new(Stick.Id, Stick.Explosive!, at, velocity, Stick.Explosive!.FuseSeconds);

    [Fact]
    public void ABlastSetsOffTheExplosiveBlockAndTheLooseStickItReaches()
    {
        var (chunks, center) = MeshTestWorld.WalledArea();
        center.SetBlockRaw(10, 8, 8, TestExplosives.Block, 0);
        _drops.SpawnAt(Stick.Id, new Vector3(7.5f, 8.5f, 8.5f), Vector3.Zero, 0f);
        _explosions.Prime(new Vector3(8, 8, 8), TestExplosives.Block, 0f);

        Step(chunks, 1e-4f);
        Assert.Single(_explosions.Blasts);
        Assert.Equal(BlockType.Air, chunks.GetBlockGlobal(10, 8, 8));
        // Both burn now, so neither is left as an item
        Assert.Single(_explosions.Primed);
        Assert.Single(_explosions.Sticks);
        Assert.DoesNotContain(_drops.Drops, d => d.BlockId == TestExplosives.Block || d.BlockId == Stick.Id);

        Assert.Equal(2, BurnOut(chunks));
    }

    [Fact]
    public void ABlastHurtsLessTheFartherFromItsCenterAndNothingPastItsReach()
    {
        var blast = new Blast(Vector3.Zero, 4f, 70);
        var hits = Enumerable.Range(0, 9).Select(i => blast.DamageAt(i * 0.5f)).ToList();
        Assert.Equal(blast.Damage, hits[0]);
        Assert.Equal(hits.OrderDescending(), hits);
        Assert.Equal(hits.Count, hits.Distinct().Count());
        Assert.Equal(0, blast.DamageAt(blast.Radius + 0.1f));
    }

    [Fact]
    public void AThrownStickComesToRestAndGoesOffButWaterPutsItOutAndLeavesItWhole()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var stick = Lit(new Vector3(4.5f, 4f, 4.5f), new Vector3(4f, 2f, 0f));
        _explosions.Throw(stick);
        for (var t = 0f; t < Stick.Explosive!.FuseSeconds * 0.9f; t += 0.02f) Step(chunks, 0.02f);
        Assert.Same(stick, Assert.Single(_explosions.Sticks));
        Assert.True(stick.Position.Y < 1.2f && new Vector2(stick.Velocity.X, stick.Velocity.Z).Length() < 0.5f,
            $"at {stick.Position} still moving {stick.Velocity}");
        Assert.Equal(1, BurnOut(chunks));
        _drops.Clear();

        var (x, y, z) = (12, 1, 12);
        chunks.ChunkAt(x, y, z)!.SetBlockRaw(x, y, z, ContentRegistry.RequireBlock("water").Id, FluidState.Source);
        _explosions.Throw(Lit(new Vector3(x + 0.5f, y + 1.5f, z + 0.5f)));
        Assert.Equal(0, BurnOut(chunks));
        var drop = Assert.Single(_drops.Drops);
        Assert.Equal((Stick.Id, 1), (drop.BlockId, drop.Count));
    }
}
