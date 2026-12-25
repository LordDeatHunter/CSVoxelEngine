namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// The pictures a mural or a dial can show, in the order of the sheet's frames (<c>textures/garden/puzzle_icons.png</c>, one
/// row of them, drawn by <c>tools/generate-garden-puzzle-art.py</c>). A new puzzle adds its icons at the end of both.
/// </summary>
public enum GardenIcon : byte
{
    FlowerRed,
    FlowerYellow,
    FlowerBlue,
    FlowerWhite,
    FlowerViolet,
    FlowerOrange,
    /// <summary>One dot of a row that counts.</summary>
    Pip,
    ArrowLeft,
    ArrowRight,
    ArrowUp,
    ArrowDown,
    MushroomPad,
    Clover,
    Lily,
    Statue,
    CrackedWall,
    Chest,
    Pickaxe,
    Torch,
    Eye,
    /// <summary>Any of the tall flowers.</summary>
    AnyFlower,
    Digit0,
    Digit1,
    Digit2,
    Digit3,
    Digit4,
    Digit5,
    Digit6,
    Digit7,
    Digit8,
    Digit9,
    /// <summary>The signs on the holding statues' plinths.</summary>
    Moon,
    Sun,
    Star,
    /// <summary>What those statues want.</summary>
    HoneyMushroom,
    GlowMushroom,
    Buttercup,
    Poppy,
    Cornflower,
    Rose,
    /// <summary>A tuft of grass with something under it.</summary>
    Tuft,
    /// <summary>The leaf floor from above: a tile that holds, one that does not, where to start, and nothing.</summary>
    SafeTile,
    LooseTile,
    Footprints,
    Blank,
}
