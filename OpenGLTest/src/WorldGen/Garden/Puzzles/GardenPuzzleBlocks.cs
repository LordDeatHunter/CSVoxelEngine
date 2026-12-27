using System;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Garden.Statues;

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
            new GardenThing(GardenIcon.Statue, Array.ConvertAll(Enum.GetValues<StatueSign>(), GardenPalette.StatueOf), IsSetOut: false),
        ];
        ButtonHidden = Id("garden_button_hidden");
        Button = Id("garden_button");
        Tuft = Id("garden_tuft");
        Channels = [Id("garden_channel_straight"), Id("garden_channel_bend"), Id("garden_channel_tee")];
        Spring = Id("garden_spring");
        RootBasin = Id("garden_root_basin");
        RootPlanter = Id("garden_root_planter");
        WitheredRoot = Id("garden_withered_root");
        PathTile = Id("garden_leaf_tile");
        StartStone = Id("garden_start_stone");
        Thorns = Id("garden_thorns");
        Moss = Id("garden_moss");
        ClimbingVine = Id("garden_climbing_vine");
        BouncePad = Id("garden_mushroom_pad");
        CrownFlower = Id("garden_crown_flower");
        FlowerThings = Array.ConvertAll(Flowers, f => f.Lower);
    }

    /// <summary>The tall flowers; the first four stand on a ground floor, more join them below.</summary>
    internal static PuzzleFlower[] Flowers { get; }

    /// <summary>The flower whose blossom is <paramref name="upper"/>, or null for any other block.</summary>
    internal static PuzzleFlower? FlowerOf(ushort upper) => Array.Find(Flowers, f => f.Upper == upper);

    /// <summary>The stems of all of them: what counts as one flower.</summary>
    internal static ushort[] FlowerThings { get; }

    /// <summary>What a counting puzzle can ask for: what it sets out itself, and the statues where all of them can be
    /// reached.</summary>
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

    /// <summary>The watching statues' button, the tuft over the only one that gardens saved before its decoys have, and a
    /// plain tuft.</summary>
    internal static ushort ButtonHidden { get; }
    internal static ushort Button { get; }
    internal static ushort Tuft { get; }

    /// <summary>The channel tiles by <see cref="ChannelShape"/>, the spring they lead from, and the root they lead to in its
    /// planter over a basin in the floor.</summary>
    internal static ushort[] Channels { get; }
    internal static ushort Spring { get; }
    internal static ushort RootBasin { get; }
    internal static ushort RootPlanter { get; }
    internal static ushort WitheredRoot { get; }

    /// <summary>The leaf floor's tile (<see cref="PathTile"/>'s stages: whole, giving way, trodden), the stone before its first
    /// one and the thorns under it.</summary>
    internal static ushort PathTile { get; }
    internal static ushort StartStone { get; }
    internal static ushort Thorns { get; }

    /// <summary>The climb: the moss of its ledges and floor, onto which a fall does no harm, the vine nobody can cut, the pad
    /// and the flower at the top.</summary>
    internal static ushort Moss { get; }
    internal static ushort ClimbingVine { get; }
    internal static ushort BouncePad { get; }
    internal static ushort CrownFlower { get; }

    /// <summary>The block of a mural's <paramref name="at"/>th panel from the left of <paramref name="width"/>.</summary>
    internal static ushort MuralAt(int at, int width) =>
        width == 1 ? Mural : at == 0 ? MuralLeft : at == width - 1 ? MuralRight : MuralMiddle;

    private static PuzzleFlower Flower(string color, GardenIcon icon, (byte, byte, byte) tint) =>
        new(Id("garden_flower_" + color), Id("garden_flower_" + color + "_upper"), icon, "garden_note_" + color, tint);

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;
}
