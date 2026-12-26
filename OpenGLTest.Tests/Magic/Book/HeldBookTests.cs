using VoxelEngine.Magic.Book;
using VoxelEngine.UI.Book;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Magic.Book;

/// <summary>
/// The two books: the Codex Arcana takes the Field Guide to make, both are held and opened, only the codex scans, and
/// neither keeps what was learned: that is the player's.
/// </summary>
public sealed class HeldBookTests
{
    public HeldBookTests() => TestContent.EnsureLoaded();

    private static ushort Guide => ContentRegistry.ItemIds["field_guide"];
    private static ushort Codex => ContentRegistry.ItemIds["codex_arcana"];

    private static Inventory Holding(ushort book)
    {
        var inventory = Inventory.Empty();
        Assert.True(inventory.Add(book));
        for (var slot = 0; slot < Inventory.SlotCount && !HeldBook.IsAnyHeld(inventory); slot++) inventory.Select(slot);
        return inventory;
    }

    [Fact]
    public void TheFieldGuideIsHeldLikeTheCodexButOnlyTheCodexScans()
    {
        Assert.True(HeldBook.IsAnyHeld(Holding(Guide)));
        Assert.False(HeldBook.IsHeld(Holding(Guide)));
        Assert.True(HeldBook.IsAnyHeld(Holding(Codex)));
        Assert.True(HeldBook.IsHeld(Holding(Codex)));
        Assert.False(HeldBook.IsAnyInHands(Inventory.Empty()));
    }

    [Fact]
    public void TheFieldGuideOpensOnItsOwnPagesWhateverPageIsAskedFor()
    {
        var menu = new BookMenuView();
        menu.Open(BookMenuTab.Study, codex: false);
        Assert.Equal(BookMenuTab.Guide, menu.Tab);
        menu.Close();
        menu.Open(BookMenuTab.Study, codex: true);
        Assert.Equal(BookMenuTab.Study, menu.Tab);
    }

    [Fact]
    public void MakingTheCodexUsesTheGuideUpAndForgetsNothing()
    {
        var inventory = Inventory.Empty();
        var recipe = ContentRegistry.RecipeForResult(Codex)!;
        Assert.Contains(recipe.Ingredients, i => i.Id == Guide);
        foreach (var part in recipe.Ingredients) inventory.Add(part.Id, part.Count);
        inventory.Creatures.Add("deer");
        var known = inventory.KnownCount;

        foreach (var part in recipe.Ingredients) inventory.Remove(part.Id, part.Count);
        inventory.Add(Codex);

        Assert.Equal(0, inventory.CountFor(Guide));
        Assert.True(inventory.Knows(Guide));
        Assert.Equal(known + 1, inventory.KnownCount);
        Assert.True(inventory.Creatures.Contains("deer"));
    }
}
