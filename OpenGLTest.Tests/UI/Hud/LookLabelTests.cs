using VoxelEngine.Rendering.Overlays;
using VoxelEngine.Content.Arcana;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.Hud;

/// <summary>
/// The look-at label's rules (<see cref="LookLabel"/>): a block reads as "Unknown" until its item
/// has been obtained or the block studied, a block with no item is always known, creative mode always knows everything,
/// a staged block is named for the stage its cell is in,
/// the name is flagged red only when the held item cannot mine the block, and the label's
/// top-of-screen placement (<see cref="TopStripRenderer.LookLabelTop"/>) sits below the compass or clock
/// strip while one is equipped.
/// </summary>
public sealed class LookLabelTests
{
    public LookLabelTests() => TestContent.EnsureLoaded();

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;

    [Fact]
    public void ABlockIsUnknownUntilItsItemIsObtained()
    {
        var stone = Block("stone");
        var known = new System.Collections.Generic.HashSet<ushort>();

        var unknown = LookLabel.For(stone, creative: false, known.Contains, held: null);
        Assert.Equal("Unknown", unknown.Text);
        Assert.False(unknown.Known);

        known.Add(stone);
        var knownState = LookLabel.For(stone, creative: false, known.Contains, held: null);
        Assert.Equal("Stone", knownState.Text);
        Assert.True(knownState.Known);

        // No target reads as an empty label
        Assert.Equal("", LookLabel.For(BlockType.Air, creative: false, known.Contains, held: null).Text);
    }

    [Fact]
    public void ABlockStudiedWithTheBookIsKnownWithoutItsItem()
    {
        var inventory = Inventory.Empty();
        Assert.False(LookLabel.Recognizes(inventory, Block("stone")));

        inventory.Arcana.Scan(ArcanaThings.Of(Block("stone"))!);

        Assert.True(LookLabel.Recognizes(inventory, Block("stone")));
        Assert.False(LookLabel.Recognizes(inventory, Block("dirt")));
    }

    [Fact]
    public void CreativeAndItemlessBlocksAreAlwaysKnown()
    {
        var stone = Block("stone");
        var creative = LookLabel.For(stone, creative: true, _ => false, held: null);
        Assert.True(creative.Known);
        Assert.Equal("Stone", creative.Text);

        // A block with no item at all (pebbles) is always known, even in survival
        var pebble = Block("pebble");
        Assert.False(BlockType.ById[pebble]!.HasItem);
        var state = LookLabel.For(pebble, creative: false, _ => false, held: null);
        Assert.True(state.Known);
    }

    [Fact]
    public void APuzzlePieceIsNamedForWhatBecameOfIt()
    {
        // The label reads the cell's own state, so a reload and a client that joins later say the same
        string NameOf(string block, byte state) =>
            LookLabel.For(Block(block), creative: false, _ => false, held: null, state).Text;

        foreach (var piece in new[] { "garden_withered_root", "garden_petrified_key" })
            Assert.NotEqual(NameOf(piece, 0), NameOf(piece, 1));
    }

    [Fact]
    public void TheNameTurnsRedWhenTheHeldItemCannotMineIt()
    {
        var stone = Block("stone");
        var bare = LookLabel.For(stone, creative: false, _ => true, held: null);
        Assert.False(bare.Mineable);

        var pickaxe = ContentRegistry.RequireItem("primitive_pickaxe");
        var armed = LookLabel.For(stone, creative: false, _ => true, held: pickaxe);
        Assert.True(armed.Mineable);

        // Creative can always mine, whatever is held
        Assert.True(LookLabel.For(stone, creative: true, _ => true, held: null).Mineable);
    }

    [Fact]
    public void TheCompassStripPushesTheLabelBelowIt()
    {
        var free = TopStripRenderer.LookLabelTop(compass: false, clock: false, coordinates: false);
        var clock = TopStripRenderer.LookLabelTop(compass: false, clock: true, coordinates: false);
        var compass = TopStripRenderer.LookLabelTop(compass: true, clock: false, coordinates: false);
        var withCoords = TopStripRenderer.LookLabelTop(compass: true, clock: false, coordinates: true);

        // Equipping the compass or the clock pushes the label down;
        // the compass's coordinates line pushes it further; with neither it takes the free top
        Assert.True(clock > free);
        Assert.True(compass > free);
        Assert.True(withCoords > compass);

        // With both equipped the clock's card hangs under the compass and its coordinates, and the label under the card;
        // a clock alone has no coordinates line to clear
        foreach (var coordinates in new[] { false, true })
        {
            var card = TopStripRenderer.ClockTop(compass: true, coordinates);
            Assert.True(card > TopStripRenderer.ClockTop(compass: false, coordinates));
            Assert.True(TopStripRenderer.LookLabelTop(compass: true, clock: true, coordinates) > card);
            Assert.True(TopStripRenderer.LookLabelTop(compass: true, clock: true, coordinates)
                > TopStripRenderer.LookLabelTop(compass: true, clock: false, coordinates));
        }
        Assert.Equal(clock, TopStripRenderer.LookLabelTop(compass: false, clock: true, coordinates: true));
    }
}
