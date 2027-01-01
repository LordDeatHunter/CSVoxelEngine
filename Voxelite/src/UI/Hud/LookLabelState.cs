using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// What the HUD's look-at label draws with this frame, GL-free: the rule's text and flags
/// (<see cref="LookLabel.State"/>), the targeted cell and its block's state byte, and the voxel
/// light there (for the debug lines the profiler overlay adds), and an optional status line
/// (<see cref="Detail"/>, the heat of a bloomery, a hammered piece) drawn after the icon of <see cref="DetailIcon"/> when
/// one is set (what a stamp mill or a quern holds), and the station's progress <see cref="Bars"/>. Built by the world from
/// the selection raycast; null with no target. A mob under the crosshair (<see cref="EntityLookLabel"/>) fills the same
/// label with no block: <see cref="EntityDebugLine"/> is set, the cell is its body center, its health is a bar and
/// <see cref="Effects"/> its status-effect mask; the boss whose bar is up has an empty <see cref="Text"/>, no health and
/// no effects. <see cref="Aspects"/> is the Codex Arcana's line, set only while it is held.
/// </summary>
public readonly record struct LookLabelState(
    string Text,
    bool Known,
    bool Mineable,
    Vector3 Cell,
    ushort BlockId,
    byte BlockState,
    EntityLightSample Light,
    string? Detail = null,
    IReadOnlyList<StationBar>? Bars = null,
    ushort DetailIcon = 0,
    string? EntityDebugLine = null,
    uint Effects = 0,
    LookAspects? Aspects = null)
{
    /// <summary>Whether the label is a mob's (<see cref="EntityLookLabel"/>) rather than a block's.</summary>
    public bool IsEntity => EntityDebugLine != null;
}
