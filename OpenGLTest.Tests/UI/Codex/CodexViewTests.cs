using System.Linq;
using VoxelEngine.Content.Aspects;
using VoxelEngine.Magic;
using VoxelEngine.UI.Codex;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.Codex;

/// <summary>
/// What the codex's study strip lists (<see cref="CodexView.Refresh"/>): the held, unstudied items that carry
/// an aspect, the ones with enough for a study first; a studied item leaves it; creative lists what it does
/// not hold.
/// </summary>
public sealed class CodexViewTests
{
    public CodexViewTests() => TestContent.EnsureLoaded();

    private static ushort[] AspectItems() =>
        AspectRegistry.All.SelectMany(a => a.Items).Select(i => i.Id).Distinct().ToArray();

    [Fact]
    public void OnlyHeldUnstudiedAspectItemsAreListedReadyOnesFirst()
    {
        var items = AspectItems();
        var enough = items.First(id => CodexStudy.CountNeeded(id) > 1);
        var short1 = items.First(id => id != enough && CodexStudy.CountNeeded(id) > 1);
        var studied = items.First(id => id != enough && id != short1);
        var inventory = Inventory.Empty();
        inventory.Add(short1, 1);
        inventory.Add(enough, CodexStudy.CountNeeded(enough));
        inventory.Add(studied, CodexStudy.CountNeeded(studied));
        inventory.MarkStudied(studied);
        var view = new CodexView();

        view.Refresh(inventory, creative: false);

        Assert.Equal(new[] { enough, short1 }, view.Rows.Select(r => r.Id));
        Assert.True(view.Rows[0].Ready);
        Assert.False(view.Rows[1].Ready);
        Assert.All(view.Rows, r => Assert.Equal(inventory.CountFor(r.Id), r.Have));
        Assert.All(view.Rows, r => Assert.Equal(CodexStudy.CountNeeded(r.Id), r.Need));
    }

    [Fact]
    public void AStudiedItemLeavesTheStrip()
    {
        var item = AspectItems()[0];
        var inventory = Inventory.Empty();
        inventory.Add(item, CodexStudy.CountNeeded(item) * 2);
        var view = new CodexView();
        view.Refresh(inventory, creative: false);
        Assert.Contains(view.Rows, r => r.Id == item);

        inventory.MarkStudied(item);
        view.Refresh(inventory, creative: false);

        Assert.DoesNotContain(view.Rows, r => r.Id == item);
    }

    [Fact]
    public void CreativeListsWhatItDoesNotHoldAndTheStripIsCapped()
    {
        var view = new CodexView();
        var inventory = Inventory.Empty();

        view.Refresh(inventory, creative: false);
        Assert.Empty(view.Rows);

        view.Refresh(inventory, creative: true);
        Assert.NotEmpty(view.Rows);
        Assert.True(view.Rows.Count <= CodexLayout.MaxStudyTiles);
        Assert.Equal(view.Rows.Count, view.Rows.Select(r => r.Id).Distinct().Count());
    }

    [Fact]
    public void TheChosenAspectStaysWithinTheAspectsThereAre()
    {
        var view = new CodexView();

        view.SelectAspect(-3);
        Assert.Equal(0, view.Aspect);
        view.SelectAspect(AspectRegistry.All.Count + 5);
        Assert.Equal(AspectRegistry.All.Count - 1, view.Aspect);
    }
}
