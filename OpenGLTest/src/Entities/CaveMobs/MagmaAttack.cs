namespace VoxelEngine.Entities.CaveMobs;

/// <summary>The attacks a phrase of the fight is written in (<see cref="MagmaPhrases"/>).</summary>
public enum MagmaAttack : byte
{
    /// <summary>A one-armed slam; the arms alternate.</summary>
    Slam,

    /// <summary>The delayed two-fisted blow.</summary>
    Crush,

    /// <summary>A low sweep; the sides alternate.</summary>
    Sweep,

    /// <summary>Lobbed bombs at the farthest targets.</summary>
    Spit,

    /// <summary>The smash and its boulders (heavy).</summary>
    Smash,

    /// <summary>A surge down an arm (heavy).</summary>
    Surge,

    /// <summary>The ring erupting in order (heavy).</summary>
    Erupt,

    /// <summary>The ring erupts while a surge runs down the arms (heavy; phase 3).</summary>
    Cataclysm,
}
