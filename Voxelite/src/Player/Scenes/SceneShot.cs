using System.Numerics;

namespace VoxelEngine.Player.Scenes;

/// <summary>One shot of a <see cref="SceneCamera"/>: the eye moves from <paramref name="From"/> to <paramref name="To"/> over
/// <paramref name="Seconds"/>, looking at <paramref name="LookAt"/>, or from there over to <paramref name="LookTo"/>.</summary>
public readonly record struct SceneShot(Vector3 From, Vector3 To, Vector3 LookAt, float Fov, float Seconds, Vector3? LookTo = null);
