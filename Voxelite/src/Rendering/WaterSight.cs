namespace VoxelEngine.Rendering;

/// <summary>
/// Whether any water pixel survived the depth test lately, which decides whether the water mirror
/// (<see cref="ReflectionPass.RenderReflection"/>) is worth rendering. The frustum test in
/// <see cref="TerrainPasses.CullWater"/> only says water <i>could</i> be on screen; a pond behind a
/// hill or under a jungle canopy passes it every frame while no pixel of it shows, and the mirror
/// then re-renders the whole world for nothing. The answer comes from an any-samples-passed
/// query around the translucent draw, read back a few frames late without stalling, so this
/// class only keeps the rules and stays GL-free:
/// <list type="bullet">
/// <item>Until a query has landed the water counts as visible, so a fresh view never loses its mirror.</item>
/// <item>A frame with no near water in the frustum (<see cref="NoNearWater"/>) forgets the answer
/// and starts a new epoch, so a query issued before that gap can never hide the water after it.</item>
/// <item>Only a query of the current epoch counts (<see cref="Landed"/>), and the latest one wins.</item>
/// </list>
/// The query also counts glass, which shares the translucent draw: a glass pane on screen keeps the
/// mirror alive, which only costs what it cost before. Render thread only.
/// </summary>
internal sealed class WaterSight
{
    private int _epoch;
    private bool? _lastSeen;

    /// <summary>The stamp a query issued now carries back to <see cref="Landed"/>.</summary>
    internal int Epoch => _epoch;

    /// <summary>False only when the latest landed query of this epoch saw no water pixel.</summary>
    internal bool MayBeVisible => _lastSeen != false;

    /// <summary>This frame had no near water in the frustum: the next answer has to come from a new query.</summary>
    internal void NoNearWater()
    {
        _epoch++;
        _lastSeen = null;
    }

    /// <summary>A query issued under <paramref name="epoch"/> came back; <paramref name="anyPassed"/> is its result.</summary>
    internal void Landed(int epoch, bool anyPassed)
    {
        if (epoch != _epoch) return;
        _lastSeen = anyPassed;
    }
}
