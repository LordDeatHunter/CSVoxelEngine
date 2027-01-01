using VoxelEngine.Content.Blocks;

namespace VoxelEngine.Entities;

/// <summary>
/// The harmful blocks a body touches at one moment (<see cref="ContactDamage.Touching"/>): the worst one that pricks a mere
/// touch (<see cref="Resting"/>, a cactus) and the worst one that pricks only a body moving inside it
/// (<see cref="Moving"/>, thorns), each null when there is none. The default touches nothing.
/// </summary>
public readonly record struct ContactTouch(ContactProfile? Resting, ContactProfile? Moving);
