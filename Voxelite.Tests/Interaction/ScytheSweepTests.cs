using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The scythe (<see cref="ReapSwing"/>, <see cref="ScytheSweep"/>, <see cref="Interaction.Players.PlayerActions.ReapFor"/>): its one slow swing
/// strikes and reaps once, at its impact, and starts no second swing before it is over; the harvest cuts the grass within its radius and nothing else,
/// never the ground it grows on; a scythe mines no block at all; and it hits about as hard as its metal's sword, far
/// less often.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ScytheSweepTests : IDisposable
{
    private SupportTestWorld? _world;

    public ScytheSweepTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose()
    {
        _world?.Dispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;

    // A plateau patch with a plant on every cell of a square around (cx, cz), returning the grass's y
    private int Meadow(int cx, int cz, int half, ushort plant)
    {
        _world = new SupportTestWorld();
        var ground = _world.Top;
        _world.Load(cx, ground, cz);
        for (var x = cx - half; x <= cx + half; x++)
        for (var z = cz - half; z <= cz + half; z++)
        {
            _world.Set(x, ground, z, Block("grass"));
            _world.Set(x, ground + 1, z, plant);
        }
        return ground + 1;
    }

    private void Hold(string item)
    {
        var id = ContentRegistry.RequireItem(item).Id;
        Assert.True(_world!.Player.Inventory.Add(id));
        for (var slot = 0; slot < VoxelEngine.UI.InventoryPanel.Inventory.SlotCount && _world.Player.Inventory.SelectedBlockId != id; slot++)
            _world.Player.Inventory.Select(slot);
        Assert.Equal(id, _world.Player.Inventory.SelectedBlockId);
    }

    [Fact]
    public void AReapCutsTheGrassWithinItsSweepAndNoFurtherAndLeavesTheGround()
    {
        var grass = Block("tall_grass");
        var turf = Block("grass");
        var radius = ContentRegistry.RequireItem("copper_scythe").Sweep!.Radius;
        var (cx, cz) = (8, 8);
        var y = Meadow(cx, cz, radius + 1, grass);
        // A flower inside the sweep is not grass
        var flower = Block("rose");
        _world!.Set(cx + 1, y, cz, flower);
        Hold("copper_scythe");

        // Centered on the turf under the crosshair: the grass standing on it is one cell up
        Assert.True(_world.World.Actions.ReapFor(_world.Player.Context, new Vector3(cx, y - 1, cz)) > 0);
        for (var dx = -radius - 1; dx <= radius + 1; dx++)
        for (var dz = -radius - 1; dz <= radius + 1; dz++)
        {
            var inside = Math.Abs(dx) <= radius && Math.Abs(dz) <= radius;
            var id = _world.IdAt(cx + dx, y, cz + dz);
            if (dx == 1 && dz == 0) Assert.Equal(flower, id);
            else if (inside) Assert.NotEqual(grass, id);
            else Assert.Equal(grass, id);
            Assert.Equal(turf, _world.IdAt(cx + dx, y - 1, cz + dz));
        }
    }

    [Fact]
    public void TheDeathScytheKillsWhatNoBlowCanHurtButCutsNothing()
    {
        var cobweb = Block("cobweb");
        var (cx, cz) = (8, 8);
        var y = Meadow(cx, cz, 1, cobweb);
        Hold("death_scythe");
        var world = _world!.World;
        Assert.Equal(0, world.Actions.ReapFor(_world.Player.Context, new Vector3(cx, y, cz)));
        world.LeftClick.SwordFor(_world.Player.Context, SwordSwing.ScytheReap, 0f);
        Assert.Equal(cobweb, _world.IdAt(cx, y, cz));

        // Asleep in its lava, far over the threshold of its next phase
        var boss = new MagmaElemental(EntityRegistry.Require(MagmaElemental.EntityName), new Vector3(cx, y + 2, cz), 0);
        var from = boss.Position + Vector3.UnitX * 3f;
        Assert.False(world.Strikes.StrikeMob(boss, 1000, from, weapon: ContentRegistry.RequireItem("iron_scythe")));
        Assert.True(world.Strikes.StrikeMob(boss, 1, from, weapon: ContentRegistry.RequireItem("death_scythe")));
        Assert.True(boss.IsDead);
    }

    [Fact]
    public void OnlyAScytheReaps()
    {
        var grass = Block("tall_grass");
        var (cx, cz) = (8, 8);
        var y = Meadow(cx, cz, 1, grass);
        Hold("flint_knife");
        Assert.Equal(0, _world!.World.Actions.ReapFor(_world.Player.Context, new Vector3(cx, y, cz)));
        Assert.Equal(grass, _world.IdAt(cx, y, cz));
        Assert.Equal(grass, _world.IdAt(cx + 1, y, cz));
    }

    [Fact]
    public void AReapMeshesEachChunkItTouchesOnceNotOncePerCell()
    {
        var grass = Block("tall_grass");
        var (cx, cz) = (8, 8);
        var y = Meadow(cx, cz, 3, grass);
        Hold("copper_scythe");
        var chunk = _world!.World.GetChunkManager().ChunkAt(cx, y, cz)!;
        var before = chunk.MeshRevision;
        var cut = _world.World.Actions.ReapFor(_world.Player.Context, new Vector3(cx, y, cz));
        Assert.True(cut > 4);
        Assert.InRange(chunk.MeshRevision - before, 1, 2);
    }

    [Fact]
    public void AScytheMinesNothingAndItsHarvestIsNeverAFullBlock()
    {
        var scythe = ContentRegistry.RequireItem("iron_scythe");
        foreach (var name in new[] { "tall_grass", "bush", "grass", "dirt", "stone", "cobweb" })
            Assert.False(Mining.CanMine(Block(name), scythe), name);

        // What a sweep may cut is ground cover a body walks through, never a block of the ground itself
        var harvest = BlockType.ById.Where(block => block != null && ContentRegistry.IsInTag(scythe.Sweep!.Tag, block.Id)).ToList();
        Assert.NotEmpty(harvest);
        Assert.All(harvest, block => Assert.False(block!.Solid));
    }

    [Fact]
    public void TheHarvestIsCenteredOnTheAimedBlockElseAheadOfTheFeet()
    {
        var eye = new Vector3(8.5f, 70f + Camera.EyeHeight, 8.5f);
        var aimed = new Vector3(11f, 69f, 6f);
        Assert.Equal(aimed, ScytheSweep.Center(aimed, eye, Vector3.UnitX));

        // With nothing under the crosshair: ahead along the look's level heading, at the feet's height, whatever the pitch
        var level = ScytheSweep.Center(null, eye, Vector3.UnitX);
        Assert.Equal(70f, level.Y);
        Assert.True(level.X > 8f);
        Assert.Equal(8f, level.Z);
        Assert.Equal(level, ScytheSweep.Center(null, eye, Vector3.Normalize(new Vector3(1f, -0.8f, 0f))));
        Assert.Contains(level, ScytheSweep.Cells(level, 1));
    }

    [Fact]
    public void ASwingStrikesAndReapsOnceAtItsImpactAndLastsUntilItHasPlayedOut()
    {
        var impact = PlayerModel.SwordImpactProgress(SwordSwing.ScytheReap);
        var swing = new ReapSwing();
        Assert.Equal(ReapStep.None, swing.Update(wanted: false, swinging: false, progress: 1f));
        Assert.Equal(ReapStep.Start, swing.Update(wanted: true, swinging: false, progress: 1f));
        Assert.True(swing.InFlight);

        // The button held down starts no second swing, and nothing lands before the impact
        Assert.Equal(ReapStep.None, swing.Update(wanted: true, swinging: true, progress: impact * 0.5f));
        Assert.Equal(ReapStep.Land, swing.Update(wanted: true, swinging: true, progress: impact));
        Assert.Equal(ReapStep.None, swing.Update(wanted: true, swinging: true, progress: impact + 0.1f));
        // Through the pull-back: nothing more, and no second swing, however long it is held
        Assert.Equal(ReapStep.None, swing.Update(wanted: true, swinging: true, progress: 0.95f));
        Assert.True(swing.InFlight);
        Assert.Equal(ReapStep.None, swing.Update(wanted: false, swinging: false, progress: 1f));
        Assert.False(swing.InFlight);
        Assert.Equal(ReapStep.Start, swing.Update(wanted: true, swinging: false, progress: 1f));
    }

    [Fact]
    public void ASwingCutShortReapsNothing()
    {
        var swing = new ReapSwing();
        Assert.Equal(ReapStep.Start, swing.Update(wanted: true, swinging: false, progress: 1f));
        Assert.Equal(ReapStep.None, swing.Update(wanted: false, swinging: true, progress: 0.1f));
        swing.Cancel();
        Assert.False(swing.InFlight);
        Assert.Equal(ReapStep.None, swing.Update(wanted: false, swinging: false, progress: 1f));
    }

    [Fact]
    public void AScytheHitsAboutAsHardAsItsMetalsSwordButFarLessOften()
    {
        var reap = PlayerModel.SwordDuration(SwordSwing.ScytheReap);
        foreach (var chained in SwordSwings.All)
            Assert.True(reap > PlayerModel.SwordDuration(chained) * 1.2f);

        var pairs = 0;
        foreach (var scythe in ItemRegistry.All.Where(item => item.Attack == AttackPattern.Scythe))
        {
            var swordName = scythe.SourceName.Replace("_scythe", "_sword");
            if (ItemRegistry.All.FirstOrDefault(item => item.SourceName == swordName) is not { } sword) continue;
            pairs++;
            var blow = Combat.SwordDamage(scythe, SwordSwing.ScytheReap);
            var cut = Combat.SwordDamage(sword, SwordSwing.Cut);
            Assert.InRange((float)blow, cut * 0.8f, cut * 1.2f);
            Assert.True(WeaponPace.DamagePerSecond(scythe) < WeaponPace.DamagePerSecond(sword), scythe.SourceName);
        }
        Assert.True(pairs > 3);
    }
}
