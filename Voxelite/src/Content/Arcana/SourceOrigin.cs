namespace VoxelEngine.Content.Arcana;

/// <summary>Where a block's or item's aspects came from, in the order <see cref="ArcanaSourceLoader"/> tries them.</summary>
public enum SourceOrigin : byte
{
    /// <summary>Nothing gave it any aspect.</summary>
    None,

    /// <summary>Listed by name in <c>sources/</c>.</summary>
    Listed,

    /// <summary>Derived from the recipes that make it, with a loss.</summary>
    Recipe,

    /// <summary>Matched by a rule in <c>families.json</c>.</summary>
    Family,
}
