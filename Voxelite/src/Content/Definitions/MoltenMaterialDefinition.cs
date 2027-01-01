namespace VoxelEngine.Content.Definitions;

/// <summary>JSON shape of <c>assets/data/molten/&lt;name&gt;.json</c>.</summary>
public sealed class MoltenMaterialDefinition
{
    /// <summary>Display name for tooltips and previews; defaults to the file name.</summary>
    public string? Name { get; set; }

    /// <summary>Atlas tile the molten pool is drawn with, e.g. <c>lava_still</c>.</summary>
    public string? Texture { get; set; }

    /// <summary>Marks that texture as a spritesheet of animation frames, as a block's
    /// <see cref="BlockDefinition.Spritesheet"/> does.</summary>
    public BlockDefinition.SpritesheetDefinition? Spritesheet { get; set; }

    /// <summary>Tint applied to that tile, exactly three components in 0..255.</summary>
    public float[]? Color { get; set; }

    /// <summary>The colors it shows in a bucket, darkest first (<c>FluidLayer.Shades</c> of them, each three components in
    /// 0..255).</summary>
    public float[][]? Ramp { get; set; }

    /// <summary>Whether it is hot (molten metal and glass, the default): a hot material glows, hisses and needs a
    /// heatproof vessel, and only a hot one enters a kiln or a smeltery. <c>false</c> for a cold liquid (latex).</summary>
    public bool? Hot { get; set; }

    /// <summary>Whether it is a metal, so what a mold makes of it comes out glowing (<c>HotMetals</c>). Default: whether it
    /// is hot; <c>false</c> for molten glass.</summary>
    public bool? Metal { get; set; }

    /// <summary>Seconds a liter of it keeps a fire going, 1..3600. Default: it does not burn.</summary>
    public float? BurnSeconds { get; set; }
}
