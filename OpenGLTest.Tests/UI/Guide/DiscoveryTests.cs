using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Saves;
using VoxelEngine.UI.Guide;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.Guide;

/// <summary>
/// How things enter a player's Field Guide: a block or item however it is obtained, a creature by the player's own hit
/// (landed or not) and by nobody else's; what a save keeps, what an older save's holdings count for, and the one line
/// that tells the player.
/// </summary>
public sealed class DiscoveryTests
{
    public DiscoveryTests() => TestContent.EnsureLoaded();

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;

    // Server mode draws no sparks or damage numbers, so neither the world nor the debris is ever read
    private static MobStrikes Strikes() => new(null!, null!, new WorldSounds(null, serverMode: true), serverMode: true);

    private static StillMob Mob(string kind = "slime") => new(new Vector3(8.5f, 2f, 8.5f), kind);

    [Fact]
    public void ABlockOrItemIsKnownHoweverItWasObtained()
    {
        var inventory = Inventory.Empty();
        var bucket = ItemRegistry.All.First(i => i.LiquidForms.Count > 0 && Inventory.IsInstanceKind(i.Id));
        var filled = bucket.LiquidForms.Values.First();

        inventory.Add(Stone);
        inventory.Add(bucket.Id);
        Assert.False(inventory.Knows(filled));
        Assert.True(inventory.MorphTool(inventory.ToolEntries().Single(t => t.ItemId == bucket.Id).InstanceId, filled));

        Assert.True(inventory.Knows(Stone));
        Assert.True(inventory.Knows(filled));
        inventory.Remove(Stone, 1);
        Assert.True(inventory.Knows(Stone));
    }

    [Fact]
    public void AHitDiscoversTheCreatureForTheStrikerAlone()
    {
        var striker = new ServerPlayer(1, "Ana", Vector3.Zero);
        var other = new ServerPlayer(2, "Bo", Vector3.Zero);
        var mob = Mob();
        striker.InventoryChanged = false;

        Strikes().StrikeMob(mob, 1, Vector3.Zero, striker: null);
        Assert.Empty(striker.Inventory.Creatures.Items);

        Strikes().StrikeMob(mob, 1, Vector3.Zero, striker.Status);
        Assert.Equal([mob.Type.Name], striker.Inventory.Creatures.Items);
        Assert.True(striker.InventoryChanged, "the server never resends the snapshot that carries the creature");
        Assert.Empty(other.Inventory.Creatures.Items);

        // A second hit is no news
        striker.InventoryChanged = false;
        Strikes().StrikeMob(Mob(), 1, Vector3.Zero, striker.Status);
        Assert.False(striker.InventoryChanged);
    }

    [Fact]
    public void AFixtureIsNoCreature()
    {
        var striker = new ServerPlayer(1, "Ana", Vector3.Zero);
        var fixture = EntityRegistry.ByName.Values.First(type => type.Fixture);

        striker.Status.NoteStruck(Mob(fixture.Name));

        Assert.Empty(striker.Inventory.Creatures.Items);
    }

    [Fact]
    public void ASaveKeepsWhatWasDiscoveredAndDropsAKindThatIsGone()
    {
        var before = Inventory.Empty();
        before.Add(Stone);
        before.Remove(Stone, 1);
        before.Creatures.Add("deer");
        before.Creatures.Add("slime");
        var data = before.Export();
        data.Creatures!.Add("no_such_creature");

        var after = Inventory.Empty();
        after.Import(data);

        Assert.True(after.Knows(Stone));
        Assert.Equal(before.Creatures.Items, after.Creatures.Items);
    }

    [Fact]
    public void WhatAnOlderSaveHoldsCountsAtOnce()
    {
        var before = Inventory.Empty();
        var tool = ItemRegistry.All.First(i => Inventory.CategoryOf(i.Id) == InventoryCategory.Tools).Id;
        var item = ItemRegistry.All.First(i => Inventory.CategoryOf(i.Id) == InventoryCategory.Misc).Id;
        foreach (var id in new[] { Stone, tool, item }) before.Add(id);
        var data = before.Export();
        data.Known = null;
        data.Creatures = null;

        var after = Inventory.Empty();
        after.Import(data);

        Assert.All(new[] { Stone, tool, item }, id => Assert.True(after.Knows(id), Inventory.DisplayName(id)));
    }

    [Fact]
    public void ANoticeNamesWhatIsNewOnceAndNeverWhatWasKnownBefore()
    {
        var inventory = Inventory.Empty();
        inventory.Add(Stone);
        var notices = new DiscoveryNotices();
        Assert.Null(notices.Update(inventory));

        inventory.Creatures.Add("deer");
        Assert.Contains(EntityRegistry.Require("deer").DisplayName, notices.Update(inventory));
        Assert.Null(notices.Update(inventory));
        inventory.Add(Stone);
        Assert.Null(notices.Update(inventory));
    }

    [Fact]
    public void AJoiningPlayersFirstSnapshotIsNoNews()
    {
        var mirror = Inventory.Empty();
        var notices = new DiscoveryNotices();
        notices.Update(mirror);
        var server = Inventory.Empty();
        server.Add(Stone);

        mirror.Import(server.Export());
        notices.SnapshotArrived(mirror);
        Assert.Null(notices.Update(mirror));

        server.Add(ContentRegistry.RequireBlock("dirt").Id);
        mirror.Import(server.Export());
        notices.SnapshotArrived(mirror);
        Assert.NotNull(notices.Update(mirror));
    }

    [Fact]
    public void TheLastMaterialOfAMultiblockAnnouncesTheStructure()
    {
        var structure = GuideCatalog.Of(GuideSection.Multiblocks)[0];
        var inventory = Inventory.Empty();
        var notices = new DiscoveryNotices();
        notices.Update(inventory);

        foreach (var material in structure.Pattern!.Materials) inventory.Add(material.Id);

        Assert.Contains(structure.Name, notices.Update(inventory));
    }
}
