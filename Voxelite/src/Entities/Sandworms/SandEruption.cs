namespace VoxelEngine.Entities.Sandworms;

/// <summary>
/// What the sand points erupting this step do to whoever stands by one (<see cref="SandwormBrain.SandBursts"/>): the
/// manager bills it, once a target for each <paramref name="Source"/>.
/// </summary>
/// <param name="Source">The ridge or the ring they belong to.</param>
/// <param name="Radius">How near a point a target has to stand, blocks.</param>
/// <param name="Height">How far over the sand it still catches one.</param>
/// <param name="Damage">What it deals.</param>
/// <param name="Lift">The upward speed it throws with.</param>
public readonly record struct SandEruption(object Source, float Radius, float Height, int Damage, float Lift);
