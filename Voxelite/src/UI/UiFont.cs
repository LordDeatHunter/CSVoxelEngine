namespace VoxelEngine.UI;

/// <summary>
/// The UI's two faces: the chunky display font (kongtext) for titles, headers, buttons, tabs and counts, and the
/// narrow body font (Pixel Operator) for rows, descriptions, labels and fields, which fits about half again as many
/// characters on a line. Both are sized by the same scale (the body font matches the display font's cap height).
/// </summary>
public enum UiFont
{
    Display,
    Body,
}
