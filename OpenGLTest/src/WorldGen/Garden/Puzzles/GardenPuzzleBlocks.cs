using System;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>The blocks the puzzles are built of, resolved once after content is loaded (see
/// <see cref="GardenPalette"/>).</summary>
internal static class GardenPuzzleBlocks
{
    static GardenPuzzleBlocks()
    {
        Flowers =
        [
            Flower("red", GardenIcon.FlowerRed, (255, 72, 64)),
            Flower("yellow", GardenIcon.FlowerYellow, (255, 222, 60)),
            Flower("blue", GardenIcon.FlowerBlue, (80, 150, 255)),
            Flower("white", GardenIcon.FlowerWhite, (240, 248, 255)),
            Flower("violet", GardenIcon.FlowerViolet, (196, 96, 255)),
            Flower("orange", GardenIcon.FlowerOrange, (255, 146, 40)),
        ];
        Mural = Id("garden_mural");
        MuralLeft = Id("garden_mural_left");
        MuralMiddle = Id("garden_mural_middle");
        MuralRight = Id("garden_mural_right");
        Curtain = Id("garden_curtain");
        Crumbs = Id("garden_crumbs");
        Dial = Id("garden_dial");
        SignStone = Id("garden_sign_stone");
        PullStone = Id("garden_pull_stone");
        Things =
        [
            new GardenThing(GardenIcon.MushroomPad, [Id("garden_mushroom_pad")], IsSetOut: true),
            new GardenThing(GardenIcon.Clover, [Id("garden_great_clover")], IsSetOut: true),
            new GardenThing(GardenIcon.Lily, [Id("garden_great_lily")], IsSetOut: true),
        ];
        FlowerThings = Array.ConvertAll(Flowers, f => f.Lower);
    }

    /// <summary>The tall flowers; the first four stand on a ground floor, more join them below.</summary>
    internal static PuzzleFlower[] Flowers { get; }

    /// <summary>The flower whose blossom is <paramref name="upper"/>, or null for any other block.</summary>
    internal static PuzzleFlower? FlowerOf(ushort upper) => Array.Find(Flowers, f => f.Upper == upper);

    /// <summary>The stems of all of them: what counts as one flower.</summary>
    internal static ushort[] FlowerThings { get; }

    /// <summary>What a counting puzzle can ask for and sets out itself.</summary>
    internal static GardenThing[] Things { get; }

    private static ushort Mural { get; }
    private static ushort MuralLeft { get; }
    private static ushort MuralMiddle { get; }
    private static ushort MuralRight { get; }

    /// <summary>The dense vines over a hidden mural.</summary>
    internal static ushort Curtain { get; }

    /// <summary>The crumbs of earth before a hidden hole.</summary>
    internal static ushort Crumbs { get; }

    /// <summary>A dial, the stone over it that shows what to count, and the stone that checks them.</summary>
    internal static ushort Dial { get; }
    internal static ushort SignStone { get; }
    internal static ushort PullStone { get; }

    /// <summary>The block of a mural's <paramref name="at"/>th panel from the left of <paramref name="width"/>.</summary>
    internal static ushort MuralAt(int at, int width) =>
        width == 1 ? Mural : at == 0 ? MuralLeft : at == width - 1 ? MuralRight : MuralMiddle;

    private static PuzzleFlower Flower(string color, GardenIcon icon, (byte, byte, byte) tint) =>
        new(Id("garden_flower_" + color), Id("garden_flower_" + color + "_upper"), icon, "garden_note_" + color, tint);

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;
}
