using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Magic.Book;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Discovery;
using VoxelEngine.UI.Guide;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.Guide;

/// <summary>
/// How things enter a player's Field Guide: a block or item however it is obtained, a creature by the player's own hit
/// (landed or not) and by nobody else's, and any of them by a scan of the Codex Arcana; what a save keeps, what an older
/// save's holdings and studies count for, and the one line that tells the player.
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
    public void AScanDiscoversTheThingOnceAndAMomentOrAKindTheGuideLeavesOutNothing()
    {
        var inventory = Inventory.Empty();

        Assert.True(ScanDiscovery.Note(inventory, ArcanaThings.Of(Stone)!));
        Assert.True(inventory.Knows(Stone));
        Assert.False(ScanDiscovery.Note(inventory, ArcanaThings.Of(Stone)!));

        Assert.True(ScanDiscovery.Note(inventory, ArcanaThings.Mob("deer")));
        Assert.Equal(["deer"], inventory.Creatures.Items);
        Assert.False(ScanDiscovery.Note(inventory, ArcanaThings.Mob("deer")));

        var known = inventory.KnownCount;
        foreach (var type in EntityRegistry.ByName.Values.Where(type => type.Fixture || type.Ambient))
            Assert.False(ScanDiscovery.Note(inventory, ArcanaThings.Mob(type.Name)), type.Name);
        Assert.False(ScanDiscovery.Note(inventory, ArcanaThings.Moment(Moments.Order[0])));
        Assert.Equal(["deer"], inventory.Creatures.Items);
        Assert.Equal(known, inventory.KnownCount);
    }

    [Theory]
    // Picked as another block: a wall torch, a burning lantern, the side half of a workbench
    [InlineData("wall_torch", "torch")]
    [InlineData("burning_lantern", "lantern")]
    [InlineData("workbench_side", "workbench")]
    // An item set down: a vessel, a pile of pebbles (which may hold a second rock)
    [InlineData("crucible_stand", "item/crucible")]
    [InlineData("pebble", "item/flint")]
    // A plant and a stump: what they give
    [InlineData("kelp", "item/kelp")]
    [InlineData("wheat_crop", "item/wheat_seeds")]
    [InlineData("oak_stump", "oak_log")]
    public void AScannedBlockWithoutAPageOfItsOwnOpensTheOneTheGuideLists(string block, string page)
    {
        var inventory = Inventory.Empty();
        var things = new[] { GuideSection.Blocks, GuideSection.Items }.SelectMany(GuideCatalog.Of).ToList();
        var scanned = ContentRegistry.RequireBlock(block).Id;
        Assert.DoesNotContain(things, entry => entry.Id == scanned);

        ScanDiscovery.Note(inventory, ArcanaThings.Of(scanned)!);

        var opened = Assert.Single(things, entry => entry.IsKnownTo(inventory));
        Assert.Equal(ContentRegistry.Require(page), opened.Id);
    }

    [Fact]
    public void AMultiblocksPageOpensByAScanOfAnyPartOfItOrOfEveryBlockItIsBuiltOf()
    {
        foreach (var structure in GuideCatalog.Of(GuideSection.Multiblocks))
        {
            var cells = BlockType.ById.Where(block => block?.MultiblockAnchorId == structure.Id).Select(block => block!.Id)
                .Append(structure.Id);
            foreach (var cell in cells)
            {
                var inventory = Inventory.Empty();
                ScanDiscovery.Note(inventory, ArcanaThings.Of(cell)!);
                Assert.True(structure.IsKnownTo(inventory), structure.Name);
            }

            var builder = Inventory.Empty();
            foreach (var material in structure.Pattern!.Materials) ScanDiscovery.Note(builder, ArcanaThings.Of(material.Id)!);
            Assert.True(structure.IsKnownTo(builder), structure.Name);
        }
    }

    [Fact]
    public void AScanOfWhatTheGuideLeavesOutIsNoNews()
    {
        var hidden = ItemRegistry.All.First(item => !item.InGuide && !HotMetals.IsHot(item.Id) && ArcanaThings.Of(item.Id) != null);
        var inventory = Inventory.Empty();
        var notices = new DiscoveryNotices();
        notices.Update(inventory);

        ScanDiscovery.Note(inventory, ArcanaThings.Of(hidden.Id)!);
        Assert.Null(notices.Update(inventory));

        ScanDiscovery.Note(inventory, ArcanaThings.Of(Stone)!);
        Assert.Contains(Inventory.DisplayName(Stone), notices.Update(inventory));
    }

    [Fact]
    public void WhatASaveHasStudiedIsDiscoveredOnceItIsLoaded()
    {
        var before = Inventory.Empty();
        before.Arcana.Scan(ArcanaThings.Of(Stone)!);
        before.Arcana.Scan(ArcanaThings.Mob("deer"));
        Assert.Equal(2, before.Arcana.Scanned.Count);
        var saved = new PlayerSaveData { Inventory = before.Export(), Arcana = before.Arcana.Export() };

        var after = Inventory.Empty();
        Assert.False(after.Knows(Stone));
        SavedPlayerPools.Apply(saved, after, new PlayerHealth());

        Assert.True(after.Knows(Stone));
        Assert.Equal(["deer"], after.Creatures.Items);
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
