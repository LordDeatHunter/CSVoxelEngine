namespace VoxelEngine.Config;

/// <summary>Tuning of hot metal: how it is heated and how far it glows.</summary>
public static class HeatConfig
{
    /// <summary>Seconds of fire a kiln, a smeltery or a bloomery takes to heat one cold metal piece through.</summary>
    public const float ReheatSeconds = 4f;

    /// <summary>The point light of a hot piece in a hand or on the ground, relative to a torch.</summary>
    public const float LightStrength = 0.4f;
}
