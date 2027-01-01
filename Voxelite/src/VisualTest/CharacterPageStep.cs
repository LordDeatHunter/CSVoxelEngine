using System.Text.Json;

namespace VoxelEngine.VisualTest;

/// <summary>What a scenario's <c>menu</c> step does to the character page it opened.</summary>
/// <param name="Style">The style whose tile on the open tab is clicked, first of all.</param>
/// <param name="Body"><c>male</c> or <c>female</c>.</param>
/// <param name="Bust">The size of a female body's bust, from 0.</param>
/// <param name="Side">The eye one-eyed eyewear goes on, <c>left</c> or <c>right</c>.</param>
/// <param name="TwoColors">Whether each eye gets its own color; the picker is then on the left one's.</param>
/// <param name="ClosedEye">The number of the button of the closed-eye row that is clicked, from 0.</param>
/// <param name="Scars">The ids of the scars whose tiles are clicked one after the other, each under its region.</param>
/// <param name="Region">The region whose scars are listed then: <c>face</c>, <c>torso</c>, <c>arms</c> or <c>legs</c>.</param>
/// <param name="Accent">Whether the picker is put on the piece's accent.</param>
/// <param name="Default">Whether the piece's own colors are brought back.</param>
/// <param name="Rows">Tile rows to scroll down.</param>
/// <param name="Hex">A text put in the picker's hex field, a color or not.</param>
/// <param name="Yaw">Degrees the preview is held at; null leaves it turning.</param>
/// <param name="Zoom">How far the preview is zoomed in, from 1.</param>
/// <param name="Randomize">Whether RANDOMIZE is clicked.</param>
/// <param name="Leave">Whether BACK is clicked, which asks first when something changed.</param>
public sealed record CharacterPageStep(float Rows = 0f, string? Hex = null, float? Yaw = null, float? Zoom = null,
    bool Randomize = false, bool Leave = false, string? Style = null, string? Body = null, int? Bust = null, string? Side = null,
    bool Accent = false, bool Default = false, bool TwoColors = false, int? ClosedEye = null,
    string[]? Scars = null, string? Region = null)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
}
