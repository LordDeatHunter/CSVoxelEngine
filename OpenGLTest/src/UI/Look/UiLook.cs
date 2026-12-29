using VoxelEngine.Data;

namespace VoxelEngine.UI.Look;

/// <summary>
/// What the interface is made of: the sprite sheet of its frames, plates and slots (<see cref="SkinSheet"/>) and the
/// colors of everything drawn without a sprite. <see cref="UiTheme"/> hands the current one to every screen; the signal
/// colors (ready green, danger red, amber) are the theme's own, the same in every look.
/// </summary>
public sealed record UiLook
{
    /// <summary>The sheet's file under the working directory.</summary>
    public required string Sheet { get; init; }

    /// <summary>The picture of the game's name in this material, at the sheet's pixel size.</summary>
    public required string Title { get; init; }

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

    /// <summary>Cast bronze: warm brown plates, a golden frame with a little verdigris, near-black wells.</summary>
    public static readonly UiLook Bronze = new()
    {
        Sheet = "assets/textures/ui/looks/bronze.png",
        Title = "assets/textures/ui/looks/bronze-title.png",
        Paint = new Rgba(250, 234, 206),
        PaintLit = new Rgba(255, 246, 214),
        PlateInk = new Rgba(44, 20, 10),
        TextDim = new Rgba(186, 156, 124),
        Rule = new Rgba(74, 46, 31),
        Edge = new Rgba(138, 82, 40),
        RowHover = new Rgba(97, 58, 35),
        RowPressed = new Rgba(48, 27, 18),
        RowPicked = new Rgba(115, 64, 37),
        RowEdge = new Rgba(198, 135, 61),
        Backdrop = new Rgba(30, 20, 17),
        Ring = [new Rgba(34, 17, 15), new Rgba(224, 167, 88), new Rgba(175, 112, 49), new Rgba(79, 42, 32)],
        Card = new BevelStyle(new Rgba(70, 41, 28), new Rgba(60, 35, 24), new Rgba(21, 11, 9), new Rgba(142, 90, 48),
            new Rgba(28, 15, 11)),
        Tooltip = new BevelStyle(new Rgba(70, 41, 28), new Rgba(48, 27, 20), new Rgba(34, 17, 15), new Rgba(224, 167, 88),
            new Rgba(198, 135, 61), Chamfer: 1),
        Inset = new BevelStyle(new Rgba(26, 16, 13), new Rgba(32, 20, 15), new Rgba(15, 8, 7), new Rgba(10, 5, 4),
            new Rgba(138, 82, 40), Chamfer: 1),
        InsetHover = new BevelStyle(new Rgba(74, 44, 29), new Rgba(62, 36, 24), new Rgba(15, 8, 7), new Rgba(198, 135, 61),
            new Rgba(138, 82, 40), Chamfer: 1),
        Chip = new BevelStyle(new Rgba(148, 85, 41), new Rgba(115, 64, 37), new Rgba(34, 17, 15), new Rgba(198, 135, 61),
            new Rgba(79, 42, 32), Chamfer: 1),
        ChipHover = new BevelStyle(new Rgba(198, 135, 61), new Rgba(175, 112, 49), new Rgba(34, 17, 15),
            new Rgba(255, 230, 166), new Rgba(115, 64, 37), Chamfer: 1),
        ChipOn = new BevelStyle(new Rgba(247, 199, 119), new Rgba(224, 167, 88), new Rgba(34, 17, 15),
            new Rgba(255, 230, 166), new Rgba(148, 85, 41), Chamfer: 1),
        Fill = BevelStyle.Gradient(new Rgba(247, 199, 119), new Rgba(198, 135, 61)),
    };
}
