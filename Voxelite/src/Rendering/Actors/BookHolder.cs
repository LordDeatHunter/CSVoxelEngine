using System.Numerics;
using VoxelEngine.Player;

namespace VoxelEngine.Rendering.Actors;

/// <summary>One player holding the open Codex Arcana this frame: the model (its <c>Book</c> pose and page) and the eye and
/// look the book hangs before.</summary>
internal readonly record struct BookHolder(PlayerModel Model, Vector3 Eye, float YawDeg, float PitchDeg);
