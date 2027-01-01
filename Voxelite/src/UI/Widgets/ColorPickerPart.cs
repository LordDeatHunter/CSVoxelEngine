namespace VoxelEngine.UI.Widgets;

/// <summary>What of a color picker a point is on.</summary>
public enum ColorPickerPart
{
    None,
    /// <summary>The square of saturation (across) and brightness (up).</summary>
    Square,
    /// <summary>The strip of hues.</summary>
    Hue,
    /// <summary>The swatch of the color as it was, which a click brings back.</summary>
    Before,
    /// <summary>The hex field.</summary>
    Hex,
    /// <summary>One of the preset swatches.</summary>
    Preset,
}
