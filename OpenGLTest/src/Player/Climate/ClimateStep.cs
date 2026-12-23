namespace VoxelEngine.Player.Climate;

/// <summary>What one <see cref="ClimateExposure.Step"/> asks of its caller: the heat's damage to bill (whole points)
/// and whether to renew the <c>frostburn</c> effect.</summary>
public readonly record struct ClimateStep(int HeatDamage, bool RenewFrostburn);
