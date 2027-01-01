using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;
using VoxelEngine.Networking;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Tests.Interaction;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Statues;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Garden;

/// <summary>The statues of a Lost Garden the way the world keeps them.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenStatuesTests : IDisposable
{
    private readonly SupportTestWorld _world;
    private readonly ushort _apple;

    public GardenStatuesTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _apple = ContentRegistry.RequireItem("apple").Id;
    }

    public void Dispose()
    {
        _world.Dispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private GardenStatues Statues => _world.World.Landmarks.Statues;

    // A statue on the plateau, its blocks set
    private GardenStatue Stand(bool holds, int x = 6, int z = 6)
    {
        var spot = new GardenStatueSpot(x, z, _world.Top + 1, 0f, Holds: holds);
        _world.Load(x, spot.Y, z);
        SetBlocks((x, spot.Y, z), GardenPalette.StatueOf(spot.Sign));
        return Statues.StandLoose(spot);
    }

    private void SetBlocks((int X, int Y, int Z) cell, ushort lower)
    {
        _world.Set(cell.X, cell.Y, cell.Z, lower);
        _world.Set(cell.X, cell.Y + 1, cell.Z, GardenPalette.StatueUpper);
    }

    // A garden with a quiet room, moved so that its first statue stands in the plateau's cell (6, top + 1, 6)
    private GardenSite SiteOverThePlateau()
    {
        for (var i = 0ul; ; i++)
        {
            var hash = SplitMix64.Mix(i);
            GardenSite At(int centerX, int centerZ) => new(9, 9, 0, centerX, centerZ, _world.Top, 1, hash);
            var probe = At(0, 0);
            if (probe.Statues.Count == 0 || probe.Statues[0].Holds || probe.Statues[0].Y != _world.Top + 1) continue;
            var (x, z) = probe.ToWorld(probe.Statues[0].U, probe.Statues[0].V);
            return At(6 - x, 6 - z);
        }
    }

    private bool Click(GardenStatue statue)
    {
        var eye = statue.Middle + new Vector3(0f, 0.6f, -2.5f);
        _world.Player.Aim(eye, Vector3.Normalize(statue.Middle - eye));
        return _world.World.RightClick.TryUseSelected(World.InteractionReach, _world.Player.Context, out var outcome, beginTimedUse: true)
               && outcome == RightClickOutcome.Station;
    }

    private void Hold(ushort id, int count)
    {
        _world.Player.Inventory.Add(id, count);
        Assert.True(_world.Player.Inventory.PickBlock(id));
    }

    private void Update(float seconds, params IMobTarget[] targets)
    {
        for (var t = 0f; t < seconds; t += 0.05f)
            Statues.Update(0.05f, targets, _world.World.DropSpawner, _world.World.Sounds);
    }

    [Fact]
    public void OpenHandsTakeOneOfTheHeldItemAndGiveItBack()
    {
        var statue = Stand(holds: true);
        var uses = new List<StatueUse>();
        Statues.Used += uses.Add;
        Hold(_apple, 2);

        Assert.True(Click(statue));
        Assert.Equal(_apple, statue.HeldId);
        Assert.Equal(1, _world.Player.Inventory.SelectedCount);

        Assert.True(Click(statue));
        Assert.Equal(0, statue.HeldId);
        Assert.Equal(2, _world.Player.Inventory.SelectedCount);
        Assert.Equal(new[] { _apple, (ushort)0 }, uses.Select(use => use.ItemId));
        Assert.All(uses, use => Assert.Same(statue, use.Statue));
    }

    [Fact]
    public void AConqueredGardensStatueLeavesOneBlockOfRubbleAndDropsItsGiftOnce()
    {
        var site = SiteOverThePlateau();
        var record = _world.World.Landmarks.Gardens.Track(site);
        var statue = Statues.Of(site)[0];
        var (x, y, z) = statue.Cell;
        _world.Load(x, y, z);
        SetBlocks(statue.Cell, statue.Block);
        Statues.SetHeld(statue, _apple);
        var player = new StubTarget(statue.Middle + new Vector3(4f, 0f, 0f));

        Update(5f, player);
        Assert.True(Statues.TryGetAt(x, y + 1, z, out var found) && found == statue, "it crumbled before its garden was conquered");

        _world.World.Landmarks.Gardens.Conquer(record);
        Update(0.1f, player);
        Assert.True(Statues.Stands(statue) && statue.Tremor > 0f, "it broke without a tremor");
        Update(10f, player);
        Assert.Equal(GardenPalette.StatueRubble, _world.IdAt(x, y, z));
        Assert.Equal(BlockType.Air, _world.IdAt(x, y + 1, z));
        Assert.Single(_world.World.Drops, drop => drop.BlockId == _apple);
        Assert.False(Statues.TryGetAt(x, y, z, out _));

        // Rubble carried off stays gone
        _world.Set(x, y, z, BlockType.Air);
        Update(5f, player);
        Assert.Equal(BlockType.Air, _world.IdAt(x, y, z));
        Assert.Single(_world.World.Drops, drop => drop.BlockId == _apple);
    }

    [Fact]
    public void ASaveAndTheWireBringBackWhatStatuesHoldAndWhereTheyLook()
    {
        var site = SiteOverThePlateau();
        _world.World.Landmarks.Gardens.Track(site);
        var statue = Statues.Of(site)[0];
        Assert.Null(Statues.Capture());
        Statues.SetHeld(statue, _apple);
        Statues.Seal(statue);
        Statues.TurnHead(statue, 0.5f, -0.25f);

        // A save is restored before its garden is come near, and saved again before that too
        var reloaded = Elsewhere(out var gardens);
        Assert.Equal(0, reloaded.Restore(Statues.Capture()));
        Assert.Equal(0, reloaded.Restore(reloaded.Capture()));
        gardens.Track(site);
        Assert.Equal(statue.Change, reloaded.Of(site)[0].Change);
        Assert.Equal(1, reloaded.Restore([new() { Cell = [1, 2, 3], Held = "item/no_such_thing" }]));

        var mirror = Elsewhere(out var mirrored);
        mirror.Replace(Sent(Statues.Changes()));
        mirrored.Track(site);
        Assert.Equal(statue.Change, mirror.Of(site)[0].Change);
        // What the server no longer names is as it was carved
        mirror.Replace(Sent([]));
        Assert.Empty(mirror.Changes());
    }

    private GardenStatues Elsewhere(out GardenManager gardens)
    {
        gardens = new GardenManager(null);
        return new GardenStatues(gardens, _world.Manager, null);
    }

    private static StatueChange[] Sent(IReadOnlyList<StatueChange> changes)
    {
        using var writer = new PacketWriter(NetMessage.GardenStatues);
        StatueNetCodec.Write(writer, changes);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.GardenStatues, reader.Message);
        return StatueNetCodec.Read(reader);
    }
}
