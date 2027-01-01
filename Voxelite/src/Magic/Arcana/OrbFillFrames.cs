using VoxelEngine.Content;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// Which frame of <c>textures/arcana/orb_fill.png</c> shows an orb's gas (5 gray fill levels of 32x32, multiplied by the
/// aspect's color over the empty orb): frame <c>ceil(Amount * Frames / Capacity) - 1</c>, none for an empty orb. The
/// greater orb's glass sits <see cref="GreaterOffsetTexels"/> higher. The world's orb table and the inventory icon both
/// read this, so they show the same level.
/// </summary>
public static class OrbFillFrames
{
    /// <summary>Path of the sheet.</summary>
    public const string SheetPath = "assets/textures/arcana/orb_fill.png";

    /// <summary>Fill levels in the sheet.</summary>
    public const int Frames = 5;

    /// <summary>Texels (of 32) the fill sits higher on a greater orb.</summary>
    public const int GreaterOffsetTexels = 2;

    /// <summary>The tier of the partly filled orb item <paramref name="id"/>, or 0 when it is none.</summary>
    public static int PartialTierOf(ushort id)
    {
        for (var tier = 1; tier <= 2; tier++)
            if (ContentRegistry.TryResolveItem(OrbItem.PartialItemName(tier), out var partial) && partial == id) return tier;
        return 0;
    }

    /// <summary>The frame showing <paramref name="amount"/> units in an orb of <paramref name="tier"/>, or -1 for none.</summary>
    public static int FrameOf(int amount, int tier)
    {
        if (amount <= 0) return -1;
        var capacity = OrbItem.Capacity(tier);
        var frame = (amount * Frames + capacity - 1) / capacity - 1;
        return frame < 0 ? 0 : frame >= Frames ? Frames - 1 : frame;
    }
}
