namespace VoxelEngine.WorldGen.UnderJungle;

/// <summary>
/// One world column of the underground jungle: the run of cells the land opens in it and the water that lies there.
/// The land is a floor and a roof over a plane, so this is all there is to know of it at (x, z); every cell question
/// (<see cref="UnderJungleLand"/>) reads one of these.
/// </summary>
public readonly record struct LandColumn
{
    /// <summary>What <see cref="WaterTop"/>, <see cref="FallTop"/> and <see cref="Spring"/> hold where there is none.</summary>
    public const short None = short.MinValue;

    /// <summary>A column far from the land.</summary>
    internal static readonly LandColumn Far = new()
    {
        Floor = 0, Roof = -1, WaterTop = None, FallTop = None, Spring = None, Edge = -128,
    };

    /// <summary>The lowest open cell: the first air or water cell over the ground.</summary>
    public short Floor { get; init; }

    /// <summary>The highest open cell; under <see cref="Floor"/> in a column that is rock.</summary>
    public short Roof { get; init; }

    /// <summary>The highest still water cell, or <see cref="None"/> on dry ground.</summary>
    public short WaterTop { get; init; }

    /// <summary>The highest cell of the water falling into this column off the terrace beside it, or <see cref="None"/>.</summary>
    public short FallTop { get; init; }

    /// <summary>The cell in the rock over the roof a fall springs from, or <see cref="None"/>.</summary>
    public short Spring { get; init; }

    /// <summary>The land's floor level round here, also in the rock beside it.</summary>
    public short Level { get; init; }

    /// <summary>How far inside the land's outline the column lies, blocks; negative in the rock round it.</summary>
    public sbyte Edge { get; init; }

    /// <summary>How strongly the land's own haze glows here, 0..255: full in a hall, little in a low pocket, fading out
    /// into the caves beside it.</summary>
    public byte Glow { get; init; }

    /// <summary>How far this is a bright section, 0..255.</summary>
    public byte Bright { get; init; }

    /// <summary>How thickly the ground is grown over, 0..255: high by water, round pillars and in thickets.</summary>
    public byte Thicket { get; init; }

    /// <summary>Whether a cave under the floor is left to break through it here, so there may be no ground to stand on.</summary>
    public bool Burrowed { get; init; }

    /// <summary>Whether the trail between two halls runs over it: ground that nothing may bar.</summary>
    public bool OnTrail { get; init; }

    /// <summary>Whether the land opens the column at all.</summary>
    public bool IsOpen => Roof >= Floor;

    /// <summary>Whether water lies in it.</summary>
    public bool HasWater => WaterTop != None;

    /// <summary>The first cell over the ground or the water.</summary>
    public int Surface => HasWater ? WaterTop + 1 : Floor;

    /// <summary>Whether the land opens cell <paramref name="y"/> of the column (air or water).</summary>
    public bool Opens(int y) => y >= Floor && y <= Roof;
}
