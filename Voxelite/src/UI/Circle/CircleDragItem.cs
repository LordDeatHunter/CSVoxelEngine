using VoxelEngine.Magic.Arcana;

namespace VoxelEngine.UI.Circle;

/// <summary>The orb under the pointer while a button is down on the circle screen, and where it was picked up
/// (<see cref="CirclePlaces"/>).</summary>
public readonly record struct CircleDragItem(ArcanaOrb Orb, int From);
