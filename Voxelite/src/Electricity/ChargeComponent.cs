namespace VoxelEngine.Electricity;

/// <summary>What a battery item holds, in kilojoules: it keeps its charge when it is broken, picked up and set down
/// again.</summary>
public readonly record struct ChargeComponent(float Kilojoules);
