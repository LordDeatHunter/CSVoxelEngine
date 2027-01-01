namespace VoxelEngine.Effects.Climate;

/// <summary>
/// One mesh build's tint fields, every palette, which come out of one corner lookup each
/// (<see cref="BiomeTint.FieldsAt"/>).
/// </summary>
public readonly record struct BiomeTintFields(BiomeTintField Grass, BiomeTintField Foliage, BiomeTintField Sky)
{
    /// <summary>The field of <paramref name="palette"/>.</summary>
    public BiomeTintField Field(BiomeTintPalette palette) => palette switch
    {
        BiomeTintPalette.Foliage => Foliage,
        BiomeTintPalette.Sky => Sky,
        _ => Grass,
    };
}
