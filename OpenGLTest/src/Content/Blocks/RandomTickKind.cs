namespace VoxelEngine.Content.Blocks;

/// <summary>
/// What a random tick does to a cell of a block (its JSON <c>randomTick.behavior</c>, parsed once at
/// load into <see cref="BlockType.RandomTick"/>); <c>RandomTickManager</c> maps each kind to its handler
/// once, so the tick loop never branches on a block id. A new behavior is a new kind here, its name in
/// <see cref="BlockFieldRules.ParseRandomTick"/> and its handler in the manager's table.
/// </summary>
public enum RandomTickKind : byte
{
    /// <summary>Random ticks pass the block by.</summary>
    None,

    /// <summary>Grass: turns into <c>becomes</c> when a block covers its top, otherwise turns one
    /// exposed <c>target</c> cell of its 18-neighborhood into itself (<c>GrassSpread</c>).</summary>
    GrassSpread,

    /// <summary>Dirt: turns into <c>becomes</c> under the <c>target</c> fluid with enough of it around
    /// (<c>Soak</c>).</summary>
    Soak,

    /// <summary>A hanging plant (a vine): grows one cell of itself into the empty cell below, up to a
    /// hanging length cap (<c>GrowDown</c>).</summary>
    GrowDown,

    /// <summary>Farmland: wet or dry by the <c>target</c> fluid within reach (its state byte), turns into <c>becomes</c>
    /// when covered or dry and bare, and while wet grows the crop it holds a stage (<c>FarmlandTick</c>).</summary>
    Farmland,

    /// <summary>A harvestable plant that grows back by itself (cotton): one growth step toward its ripe stage
    /// (<c>Ripen</c>, <see cref="HarvestProfile.NextStage"/>).</summary>
    Ripen,

    /// <summary>A staged block worked by hand (a salted cheese): a stage on, and out of the last one into <c>becomes</c>;
    /// stage 0 waits for the hand (<c>Age</c>).</summary>
    Age,

    /// <summary>Snow and ice: heat in reach (<c>HeatField</c>: a <c>warms</c> block or a lit fire) melts it, nearer
    /// sooner; a stacked block (snow) loses a layer, a <c>meltsTo</c> block (ice) goes as a broken one does, and
    /// snow out of the cold also thaws slowly in the sun (<c>Melt</c>).</summary>
    Melt,
}
