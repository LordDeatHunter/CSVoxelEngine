using VoxelEngine.Data;
using VoxelEngine.Items;

namespace VoxelEngine.UI.Look;

/// <summary>
/// What the interface is made of: the sprite sheet of its frames, plates and slots (<see cref="SkinSheet"/>) and the
/// colors of everything drawn without a sprite. <see cref="UiTheme"/> hands the current one to every screen; the signal
/// colors (ready green, danger red, amber) are the theme's own, the same in every look.
/// </summary>
public sealed record UiLook
{
    /// <summary>The age it stands for, and its name in the settings.</summary>
    public required MaterialAge Age { get; init; }
    public required string Name { get; init; }

    /// <summary>What a player reads when they reach the age.</summary>
    public required string Greeting { get; init; }

    /// <summary>The sheet's file under the working directory.</summary>
    public required string Sheet { get; init; }

    /// <summary>The picture of the game's name in this material, at the sheet's pixel size.</summary>
    public required string Title { get; init; }

    /// <summary>What sits on a big frame's edges between its corners: the bronze's sprues, the steel's straps.</summary>
    public FrameFitting[] Fittings { get; init; } = [];

    /// <summary>Whether its plates are fastened at their ends, so its sheet has plain ones for small buttons
    /// (<see cref="SkinSheet.SmallOf"/>).</summary>
    public bool SmallPlates { get; init; }

    /// <summary>The lettering of headings and resting labels, of what is lit under the pointer, on a polished plate, and of
    /// what is quiet.</summary>
    public required Rgba Paint { get; init; }
    public required Rgba PaintLit { get; init; }
    public required Rgba PlateInk { get; init; }
    public required Rgba TextDim { get; init; }

    /// <summary>A thin line between two rows, and the edge of a slot, a field or a chip.</summary>
    public required Rgba Rule { get; init; }
    public required Rgba Edge { get; init; }

    /// <summary>A list row under the pointer, held down and picked, and the bright line along a lit row's top.</summary>
    public required Rgba RowHover { get; init; }
    public required Rgba RowPressed { get; init; }
    public required Rgba RowPicked { get; init; }
    public required Rgba RowEdge { get; init; }

    /// <summary>What lies behind a full-screen page (the quest graph, the map's unexplored land).</summary>
    public required Rgba Backdrop { get; init; }

    /// <summary>A round frame's rings from its rim inward: outline, light, body, groove.</summary>
    public required Rgba[] Ring { get; init; }

    /// <summary>A raised section inside a panel, and the box of a tooltip or a menu of suggestions.</summary>
    public required BevelStyle Card { get; init; }
    public required BevelStyle Tooltip { get; init; }

    /// <summary>A sunken well (a list, a field, a tile), and a tile of one under the pointer.</summary>
    public required BevelStyle Inset { get; init; }
    public required BevelStyle InsetHover { get; init; }

    /// <summary>A small plain plate (a knob, a swatch, a toggle) at rest, under the pointer and lit.</summary>
    public required BevelStyle Chip { get; init; }
    public required BevelStyle ChipHover { get; init; }
    public required BevelStyle ChipOn { get; init; }

    /// <summary>A bar's fill (a slider, the loading bar).</summary>
    public required BevelStyle Fill { get; init; }

    /// <summary>What DevStudio and anything else without a player is drawn in.</summary>
    public static UiLook Bronze => Of(MaterialAge.Bronze);

    /// <summary>The look of <paramref name="age"/>.</summary>
    public static UiLook Of(MaterialAge age) => UiLooks.All[(int)age];
}
