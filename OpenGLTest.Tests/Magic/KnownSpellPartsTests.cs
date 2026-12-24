using VoxelEngine.Content.Spells;
using VoxelEngine.Magic;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Magic;

/// <summary>The known-part rule: a fresh player knows nothing but creative knows all.</summary>
public sealed class KnownSpellPartsTests
{
    public KnownSpellPartsTests() => TestContent.EnsureLoaded();

    [Fact]
    public void AFreshInventoryKnowsNoPartButAReagentUnlessCreative()
    {
        var inventory = Inventory.Empty();

        Assert.NotEmpty(SpellPartRegistry.All);
        foreach (var part in SpellPartRegistry.All)
        {
            // A reagent is never learned: holding its item is what it takes
            Assert.Equal(part.Kind == SpellPartKind.Reagent, KnownSpellParts.Knows(inventory, part, creative: false));
            Assert.True(KnownSpellParts.Knows(inventory, part, creative: true));
        }
    }
}
