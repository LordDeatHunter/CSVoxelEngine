using System.Linq;
using VoxelEngine.Content.Aspects;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.Magic;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Magic;

/// <summary>
/// Studying an item in the codex (<see cref="CodexStudy"/>): it takes a codex, an unstudied item that carries
/// an aspect and enough of it; a study spends the item once, counts for every aspect it carries and teaches
/// exactly the stages reached; the mana pool follows what was learned; creative spends nothing.
/// </summary>
public sealed class CodexStudyTests
{
    public CodexStudyTests() => TestContent.EnsureLoaded();

    private static ushort Codex => ItemRegistry.All.First(i => i.UseAction == ItemUseAction.OpenCodex).Id;

    private static Inventory WithCodex()
    {
        var inventory = Inventory.Empty();
        Assert.True(inventory.Add(Codex));
        return inventory;
    }

    // Holds enough of the item for one study and studies it
    private static void Study(Inventory inventory, ushort item, PlayerMana? mana = null)
    {
        inventory.Add(item, CodexStudy.CountNeeded(item));
        Assert.True(CodexStudy.TryStudy(inventory, item, creative: false, mana));
    }

    [Fact]
    public void AStudyNeedsACodexAnAspectAndEnoughOfTheItem()
    {
        var aspect = AspectRegistry.All.First();
        var item = aspect.Items.First(i => CodexStudy.CountNeeded(i.Id) > 1).Id;
        var needed = CodexStudy.CountNeeded(item);
        var plain = ItemRegistry.All.First(i => AspectRegistry.ForItem(i.Id).Count == 0
            && i.StorageCategory is not (InventoryCategory.Tools or InventoryCategory.Gear) && i.Id != Codex).Id;

        var bare = Inventory.Empty();
        bare.Add(item, needed);
        Assert.Equal(CodexVerdict.NoCodex, CodexStudy.Judge(bare, item, creative: false));
        Assert.False(CodexStudy.TryStudy(bare, item, creative: false, null));
        Assert.Equal(needed, bare.CountFor(item));

        var inventory = WithCodex();
        inventory.Add(plain, 10);
        inventory.Add(item, needed - 1);
        Assert.Equal(CodexVerdict.NoAspect, CodexStudy.Judge(inventory, plain, creative: false));
        Assert.Equal(CodexVerdict.NotEnough, CodexStudy.Judge(inventory, item, creative: false));
        Assert.False(CodexStudy.TryStudy(inventory, item, creative: false, null));
        Assert.Empty(inventory.StudiedItems);
        Assert.Equal(needed - 1, inventory.CountFor(item));
    }

    [Fact]
    public void AStudySpendsTheItemOnceAndIsNeverRepeated()
    {
        var inventory = WithCodex();
        var item = AspectRegistry.All.First().Items[0].Id;
        var needed = CodexStudy.CountNeeded(item);
        inventory.Add(item, needed * 2);
        var version = inventory.StudiedVersion;

        Assert.True(CodexStudy.TryStudy(inventory, item, creative: false, null));

        Assert.Equal(needed, inventory.CountFor(item));
        Assert.Contains(item, inventory.StudiedItems);
        Assert.NotEqual(version, inventory.StudiedVersion);
        Assert.Equal(CodexVerdict.AlreadyStudied, CodexStudy.Judge(inventory, item, creative: false));
        Assert.False(CodexStudy.TryStudy(inventory, item, creative: false, null));
        Assert.Equal(needed, inventory.CountFor(item));
    }

    [Fact]
    public void EachAspectTeachesExactlyTheStagesItsStudiesReach()
    {
        foreach (var aspect in AspectRegistry.All)
        {
            var inventory = WithCodex();
            foreach (var item in aspect.Items)
            {
                Study(inventory, item.Id);
                var studies = aspect.Studies(inventory.StudiedItems);
                foreach (var stage in aspect.Stages)
                foreach (var part in stage.Teaches)
                {
                    // A later stage's part may also be taught by another aspect this item carries
                    if (stage.Studies <= studies) Assert.True(inventory.KnowsPart(part.Key), $"{aspect.Name}: {part.Key}");
                    else if (AspectRegistry.ForItem(item.Id).Count == 1 && inventory.StudiedItems.Count == studies)
                        Assert.False(inventory.KnowsPart(part.Key), $"{aspect.Name}: {part.Key} too early");
                }
            }
            Assert.True(aspect.IsMastered(inventory.StudiedItems));
        }
    }

    [Fact]
    public void OneStudyCountsForEveryAspectTheItemCarries()
    {
        var shared = AspectRegistry.All.SelectMany(a => a.Items).Select(i => i.Id)
            .First(id => AspectRegistry.ForItem(id).Count > 1);
        var inventory = WithCodex();

        Study(inventory, shared);

        Assert.All(AspectRegistry.ForItem(shared), aspect => Assert.Equal(1, aspect.Studies(inventory.StudiedItems)));
        Assert.Equal(0, inventory.CountFor(shared));
    }

    [Fact]
    public void TheManaPoolFollowsWhatAStudyTeaches()
    {
        var inventory = WithCodex();
        var mana = new PlayerMana();
        KnownSpellParts.SizeMana(inventory, mana);
        var before = mana.Max;
        var aspect = AspectRegistry.All.First();

        foreach (var item in aspect.Items)
            Study(inventory, item.Id, mana);

        Assert.True(inventory.KnownPartCount > 0);
        Assert.True(mana.Max > before);
    }

    [Fact]
    public void CreativeStudiesWithoutSpending()
    {
        var inventory = WithCodex();
        var item = AspectRegistry.All.First().Items[0].Id;

        Assert.True(CodexStudy.TryStudy(inventory, item, creative: true, null));

        Assert.Contains(item, inventory.StudiedItems);
        Assert.Equal(0, inventory.CountFor(item));
    }

    [Fact]
    public void ANewPlayerCanReachACastableSpellFromStudyAlone()
    {
        // Every element and every form is reachable, so a first spell never depends on loot
        var inventory = WithCodex();
        foreach (var aspect in AspectRegistry.All)
        foreach (var item in aspect.Items)
            if (!inventory.StudiedItems.Contains(item.Id)) Study(inventory, item.Id);

        var staff = StaffFixture.Staff(ItemRegistry.All.OfType<StaffItem>().OrderBy(s => s.Tier).First().SourceName);
        Assert.All(StaffFixture.ValidRecipe(staff), part => Assert.True(inventory.KnowsPart(part.Key)));
    }
}
