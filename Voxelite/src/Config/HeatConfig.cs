namespace VoxelEngine.Config;

/// <summary>Tuning of hot metal: how it is heated, how far it glows and how hot things burn whoever carries or stands on them.</summary>
public static class HeatConfig
{
    /// <summary>Seconds of fire a kiln, a smeltery or a bloomery takes to heat one cold metal piece through.</summary>
    public const float ReheatSeconds = 4f;

    /// <summary>The point light of a hot piece in a hand or on the ground, relative to a torch.</summary>
    public const float LightStrength = 0.4f;

    /// <summary>What each hot thing on the hotbar burns off its carrier a second, a stack like a single piece. Lava does 20.</summary>
    public const float CarryDamagePerSecond = 2f;

    /// <summary>The most a hotbar full of hot things burns a second, well under lava.</summary>
    public const float CarryDamageCapPerSecond = 12f;

    /// <summary>Seconds between two burns of hot things in the hand or underfoot; what gloves or boots leave of the damage
    /// adds up until it makes a whole point.</summary>
    public const float BurnTickSeconds = 1f;
}
