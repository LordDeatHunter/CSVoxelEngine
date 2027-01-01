using System.Numerics;

namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>A cursed orb the pharaoh's fight lets fly this frame, for the manager to launch.</summary>
/// <param name="Origin">Where it leaves him.</param>
/// <param name="Velocity">How it leaves him.</param>
/// <param name="Damage">What it does to whom it strikes.</param>
/// <param name="LifeSeconds">How long it flies.</param>
/// <param name="Hunts">Whom it turns after, or null for one that flies straight.</param>
internal readonly record struct PharaohShot(Vector3 Origin, Vector3 Velocity, int Damage, float LifeSeconds, IMobTarget? Hunts);
