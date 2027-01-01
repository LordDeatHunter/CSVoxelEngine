namespace VoxelEngine.Content;

/// <summary>
/// What makes a block or an item an explosive (its <c>explosive</c> object): a blast clears <paramref name="Radius"/>
/// blocks around it and deals up to <paramref name="Damage"/>, <paramref name="FuseSeconds"/> after it is lit. A block that
/// has one, or a barrel with powder in it (<see cref="Simulation.Barrels.BarrelRules.ChargeOf"/>), burns as a
/// <see cref="Entities.PrimedBlock"/> once fire or another blast reaches it
/// (<see cref="Simulation.Explosives.ExplosionManager"/>), and breaking it by hand just takes it; an item is lit by
/// throwing it (<see cref="Entities.LitStick"/>), drawn as <paramref name="LitTexture"/> while it burns.
/// </summary>
public sealed record ExplosiveProfile(float Radius, int Damage, float FuseSeconds, string? LitTexture = null);
