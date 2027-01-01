namespace VoxelEngine.Player.Climate;

/// <summary>What one <see cref="ClimateExposure.Step"/> asks of its caller: the heat's drain and the cold's hit to bill,
/// in whole points (0 for none).</summary>
public readonly record struct ClimateStep(int HeatDamage, int ColdDamage);
