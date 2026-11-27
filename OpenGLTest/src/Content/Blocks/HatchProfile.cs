namespace VoxelEngine.Content.Blocks;

/// <summary>
/// What a block hatches when it is broken by any means (a hit, a body landing on it, a passer-by bursting it): between
/// <see cref="Min"/> and <see cref="Max"/> of <see cref="Entity"/> (a spider egg sac's spiders). A block's JSON
/// <c>hatch</c>; <see cref="Simulation.Dens.SpiderDenManager.Hatch"/> spawns them, on the authoritative side only.
/// </summary>
public sealed record HatchProfile(string Entity, int Min, int Max);
