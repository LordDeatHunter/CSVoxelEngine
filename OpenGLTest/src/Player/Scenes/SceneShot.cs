using System.Numerics;

namespace VoxelEngine.Player.Scenes;

/// <summary>One fixed shot of a <see cref="SceneCamera"/>: the eye moves from <paramref name="From"/> to
/// <paramref name="To"/> over <paramref name="Seconds"/>, always looking at <paramref name="LookAt"/>.</summary>
public readonly record struct SceneShot(Vector3 From, Vector3 To, Vector3 LookAt, float Fov, float Seconds);
