namespace VoxelEngine.Items;

/// <summary>
/// The ages a player goes through, by the best metal they have made: everyone starts in wood. Each has a look of the whole
/// interface (<see cref="VoxelEngine.UI.Look.UiLook"/>). In rising order; saved and sent by name.
/// </summary>
public enum MaterialAge
{
    Oak,
    Bronze,
    Steel,
    Magmasteel,
}
