namespace VoxelEngine.WorldGen.Funky;

/// <summary>
/// What a sealed funky column's band wears (<see cref="FunkyColumns.Cover"/>), read by the fill in place of the column's
/// own cover rule.
/// </summary>
internal enum BandCover : byte
{
    /// <summary>The column's own rule: the biome's cover, a sealed band's cover straight on stone.</summary>
    Default,

    /// <summary>Earth: grass over dirt on every exposed top of the band, whatever the biome or shore under it (a
    /// floating island, a hollow hill's roof).</summary>
    Earthen,

    /// <summary>Bare rock all through, ground cell included (a desert form, whose sand would hang in the air).</summary>
    Bare,
}
