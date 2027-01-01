using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Items;

namespace VoxelEngine.UI.Look;

/// <summary>The looks of the interface, one for each <see cref="MaterialAge"/> (<see cref="UiLook.Of"/>).</summary>
internal static class UiLooks
{
    // A strap lies flush over the frame it holds together
    private const float StrapInward = 14f;

    /// <summary>Lashed oak: bark brown boards tied with rope, pale split wood where lit, near-black gaps.</summary>
    private static readonly UiLook Oak = new()
    {
        Age = MaterialAge.Oak,
        Name = "Lashed Oak",
        Greeting = "The Wood Age",
        Sheet = "assets/textures/ui/looks/oak.png",
        Title = "assets/textures/ui/looks/oak-title.png",
        SmallPlates = true,
        Paint = new Rgba(244, 230, 200),
        PaintLit = new Rgba(255, 246, 220),
        PlateInk = new Rgba(34, 18, 11),
        TextDim = new Rgba(179, 156, 124),
        Rule = new Rgba(63, 42, 30),
        Edge = new Rgba(122, 86, 56),
        RowHover = new Rgba(87, 58, 39),
        RowPressed = new Rgba(42, 26, 19),
        RowPicked = new Rgba(109, 74, 49),
        RowEdge = new Rgba(185, 141, 92),
        Backdrop = new Rgba(26, 18, 14),
        Ring = [new Rgba(29, 18, 16), new Rgba(185, 141, 92), new Rgba(122, 86, 56), new Rgba(63, 40, 30)],
        Card = new BevelStyle(new Rgba(63, 40, 30), new Rgba(56, 35, 25), new Rgba(20, 12, 10),
            new Rgba(109, 76, 52), new Rgba(31, 19, 15)),
        Tooltip = new BevelStyle(new Rgba(58, 37, 27), new Rgba(43, 27, 20), new Rgba(29, 18, 16),
            new Rgba(176, 142, 84), new Rgba(128, 98, 54), Chamfer: 0),
        Inset = new BevelStyle(new Rgba(23, 16, 12), new Rgba(31, 21, 16), new Rgba(13, 8, 7),
            new Rgba(8, 5, 4), new Rgba(109, 76, 52), Chamfer: 0),
        InsetHover = new BevelStyle(new Rgba(74, 48, 34), new Rgba(63, 40, 30), new Rgba(13, 8, 7),
            new Rgba(185, 141, 92), new Rgba(122, 86, 56), Chamfer: 0),
        Chip = new BevelStyle(new Rgba(122, 86, 56), new Rgba(94, 63, 43), new Rgba(29, 18, 16),
            new Rgba(154, 113, 72), new Rgba(63, 40, 30), Chamfer: 0),
        ChipHover = new BevelStyle(new Rgba(154, 113, 72), new Rgba(122, 86, 56), new Rgba(29, 18, 16),
            new Rgba(214, 184, 122), new Rgba(94, 63, 43), Chamfer: 0),
        ChipOn = new BevelStyle(new Rgba(199, 156, 106), new Rgba(185, 141, 92), new Rgba(29, 18, 16),
            new Rgba(226, 199, 147), new Rgba(122, 86, 56), Chamfer: 0),
        Fill = BevelStyle.Gradient(new Rgba(214, 184, 122), new Rgba(176, 142, 84)),
    };

    /// <summary>Cast bronze: warm brown plates, a golden frame with a little verdigris, near-black wells.</summary>
    private static readonly UiLook Bronze = new()
    {
        Age = MaterialAge.Bronze,
        Name = "Cast Bronze",
        Greeting = "The Bronze Age",
        Sheet = "assets/textures/ui/looks/bronze.png",
        Title = "assets/textures/ui/looks/bronze-title.png",
        Fittings =
        [
            new FrameFitting(SkinSheet.Sprue, -Vector2.UnitY, 0.28f, 0f),
            new FrameFitting(SkinSheet.Sprue, -Vector2.UnitY, 0.72f, 0f),
        ],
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

    /// <summary>Riveted steel: cold blue-gray plate, almost white where polished, blue-black wells.</summary>
    private static readonly UiLook Steel = new()
    {
        Age = MaterialAge.Steel,
        Name = "Riveted Steel",
        Greeting = "The Steel Age",
        Sheet = "assets/textures/ui/looks/steel.png",
        Title = "assets/textures/ui/looks/steel-title.png",
        SmallPlates = true,
        Fittings =
        [
            new FrameFitting(SkinSheet.Strap, -Vector2.UnitY, 0.5f, StrapInward),
            new FrameFitting(SkinSheet.Strap, Vector2.UnitY, 0.5f, StrapInward),
            new FrameFitting(SkinSheet.StrapSide, -Vector2.UnitX, 0.5f, StrapInward),
            new FrameFitting(SkinSheet.StrapSide, Vector2.UnitX, 0.5f, StrapInward),
        ],
        Paint = new Rgba(232, 240, 244),
        PaintLit = new Rgba(255, 255, 255),
        PlateInk = new Rgba(20, 28, 40),
        TextDim = new Rgba(157, 176, 190),
        Rule = new Rgba(51, 69, 90),
        Edge = new Rgba(91, 115, 136),
        RowHover = new Rgba(64, 86, 106),
        RowPressed = new Rgba(26, 36, 48),
        RowPicked = new Rgba(77, 102, 123),
        RowEdge = new Rgba(155, 180, 191),
        Backdrop = new Rgba(21, 28, 39),
        Ring = [new Rgba(18, 24, 36), new Rgba(186, 205, 209), new Rgba(122, 146, 164), new Rgba(42, 59, 80)],
        Card = new BevelStyle(new Rgba(47, 63, 80), new Rgba(40, 54, 69), new Rgba(10, 14, 21),
            new Rgba(109, 135, 154), new Rgba(19, 27, 38)),
        Tooltip = new BevelStyle(new Rgba(42, 58, 75), new Rgba(32, 44, 58), new Rgba(18, 24, 36),
            new Rgba(186, 205, 209), new Rgba(122, 146, 164), Chamfer: 0),
        Inset = new BevelStyle(new Rgba(16, 22, 31), new Rgba(22, 31, 43), new Rgba(8, 11, 17),
            new Rgba(5, 7, 11), new Rgba(91, 115, 136), Chamfer: 0),
        InsetHover = new BevelStyle(new Rgba(56, 76, 94), new Rgba(47, 65, 82), new Rgba(8, 11, 17),
            new Rgba(155, 180, 191), new Rgba(91, 115, 136), Chamfer: 0),
        Chip = new BevelStyle(new Rgba(91, 115, 136), new Rgba(66, 87, 108), new Rgba(18, 24, 36),
            new Rgba(155, 180, 191), new Rgba(42, 59, 80), Chamfer: 0),
        ChipHover = new BevelStyle(new Rgba(122, 146, 164), new Rgba(91, 115, 136), new Rgba(18, 24, 36),
            new Rgba(226, 236, 231), new Rgba(66, 87, 108), Chamfer: 0),
        ChipOn = new BevelStyle(new Rgba(186, 205, 209), new Rgba(155, 180, 191), new Rgba(18, 24, 36),
            new Rgba(226, 236, 231), new Rgba(91, 115, 136), Chamfer: 0),
        Fill = BevelStyle.Gradient(new Rgba(186, 205, 209), new Rgba(122, 146, 164)),
    };

    /// <summary>Magmasteel: plum-black slabs, edged and lit by the heat still in their seams.</summary>
    private static readonly UiLook Magmasteel = new()
    {
        Age = MaterialAge.Magmasteel,
        Name = "Magmasteel",
        Greeting = "The Magmasteel Age",
        Sheet = "assets/textures/ui/looks/magmasteel.png",
        Title = "assets/textures/ui/looks/magmasteel-title.png",
        Paint = new Rgba(255, 226, 188),
        PaintLit = new Rgba(255, 244, 220),
        PlateInk = new Rgba(255, 240, 210),
        TextDim = new Rgba(192, 154, 144),
        Rule = new Rgba(60, 26, 34),
        Edge = new Rgba(138, 56, 38),
        RowHover = new Rgba(71, 32, 42),
        RowPressed = new Rgba(25, 13, 20),
        RowPicked = new Rgba(106, 40, 32),
        RowEdge = new Rgba(202, 86, 37),
        Backdrop = new Rgba(18, 11, 18),
        Ring = [new Rgba(12, 8, 11), new Rgba(250, 135, 42), new Rgba(156, 60, 34), new Rgba(48, 23, 36)],
        Card = new BevelStyle(new Rgba(44, 24, 32), new Rgba(37, 20, 27), new Rgba(8, 5, 8),
            new Rgba(118, 45, 34), new Rgba(16, 9, 16)),
        Tooltip = new BevelStyle(new Rgba(40, 21, 29), new Rgba(28, 15, 22), new Rgba(12, 8, 11),
            new Rgba(250, 135, 42), new Rgba(202, 86, 37), Chamfer: 2),
        Inset = new BevelStyle(new Rgba(17, 10, 16), new Rgba(24, 15, 22), new Rgba(6, 4, 6),
            new Rgba(3, 2, 3), new Rgba(118, 45, 34), Chamfer: 2),
        InsetHover = new BevelStyle(new Rgba(71, 32, 42), new Rgba(60, 26, 34), new Rgba(6, 4, 6),
            new Rgba(202, 86, 37), new Rgba(118, 45, 34), Chamfer: 2),
        Chip = new BevelStyle(new Rgba(118, 45, 34), new Rgba(78, 32, 37), new Rgba(12, 8, 11),
            new Rgba(202, 86, 37), new Rgba(48, 23, 36), Chamfer: 2),
        ChipHover = new BevelStyle(new Rgba(156, 60, 34), new Rgba(118, 45, 34), new Rgba(12, 8, 11),
            new Rgba(250, 135, 42), new Rgba(78, 32, 37), Chamfer: 2),
        ChipOn = new BevelStyle(new Rgba(202, 86, 37), new Rgba(156, 60, 34), new Rgba(12, 8, 11),
            new Rgba(255, 202, 101), new Rgba(118, 45, 34), Chamfer: 2),
        Fill = BevelStyle.Gradient(new Rgba(255, 202, 101), new Rgba(250, 135, 42)),
    };

    /// <summary>In the order of the ages.</summary>
    internal static readonly UiLook[] All = [Oak, Bronze, Steel, Magmasteel];
}
