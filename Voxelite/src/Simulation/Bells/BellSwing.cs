using System.Numerics;

namespace VoxelEngine.Simulation.Bells;

/// <summary>One bell that is swinging, as <see cref="BellSwings"/> reports it each tick.</summary>
/// <param name="Cell">The bell's cell.</param>
/// <param name="BlockId">The bell's block id.</param>
/// <param name="Lean">How far the bell leans along +X and +Z right now, in radians.</param>
public readonly record struct BellSwing(Vector3 Cell, ushort BlockId, Vector2 Lean)
{
    /// <summary>The transform of the bell's model (authored in cell space) at this moment: leaned about the middle of
    /// its cell's top, where it hangs, and set in its cell.</summary>
    public Matrix4x4 Matrix
    {
        get
        {
            var pivot = new Vector3(0.5f, 1f, 0.5f);
            var angle = Lean.Length();
            if (angle < 1e-5f) return Matrix4x4.CreateTranslation(Cell);
            // Turning about d x up carries what hangs below the pivot toward d
            var axis = Vector3.Normalize(Vector3.Cross(new Vector3(Lean.X, 0f, Lean.Y), Vector3.UnitY));
            return Matrix4x4.CreateTranslation(-pivot)
                   * Matrix4x4.CreateFromAxisAngle(axis, angle)
                   * Matrix4x4.CreateTranslation(Cell + pivot);
        }
    }
}
