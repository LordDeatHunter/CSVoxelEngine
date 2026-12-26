using System.Text.Json;

namespace VoxelEngine.VisualTest;

/// <summary>What a scenario's <c>menu</c> step does to the character page it opened.</summary>
/// <param name="Rows">Tile rows to scroll down.</param>
/// <param name="Hex">A text put in the picker's hex field, a color or not.</param>
/// <param name="Yaw">Degrees the preview is held at; null leaves it turning.</param>
/// <param name="Zoom">How far the preview is zoomed in, from 1.</param>
/// <param name="Randomize">Whether RANDOMIZE is clicked.</param>
/// <param name="Leave">Whether BACK is clicked, which asks first when something changed.</param>
public sealed record CharacterPageStep(float Rows = 0f, string? Hex = null, float? Yaw = null, float? Zoom = null,
    bool Randomize = false, bool Leave = false)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
}
