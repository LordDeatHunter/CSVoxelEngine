using System;
using System.IO;
using System.Numerics;
using VoxelEngine.Player;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Networking;

/// <summary>
/// One <see cref="NetMessage.PlayerStatus"/>: the creative and flight modes the server granted, the
/// player's health and whether it is dead, and a mob hit's shove for the client's own physics to
/// apply (<see cref="Knockback"/>, a horizontal impulse in blocks/s, and <see cref="Lift"/>; both
/// zero when no hit is pending), the player's air in <see cref="Breath.NetSteps"/> (a full lung
/// unless stated), and its mana and the mana max in whole units (<see cref="PlayerMana.NetMana"/>,
/// <see cref="PlayerMana.Max"/>; a fresh full pool unless stated), and its active status effects as a
/// bitmask of each effect's <c>StatusEffect.Bit</c> (<see cref="EffectMask"/>; none unless stated), and the cave
/// biome at its eye (<see cref="CaveBiome"/>, CB-3; plain outside caves and unless stated), and
/// whether the player may run operator commands (<see cref="Operator"/>, which only shapes the chat's autocomplete and
/// help: the server decides every command line), and how many mob blows its raised guard blocked since the last status
/// (<see cref="GuardBlocks"/>, which the client mirrors into its own guard and stamina; none unless stated), and the
/// surface biome under its eye (<see cref="SurfaceBiome"/>, whose own air the client's sky, fog and mist take; forest
/// unless stated), and the climate's heat and cold gauges in <see cref="ClimateConfig.NetSteps"/> steps
/// (<see cref="Heat"/>, <see cref="Cold"/>; empty unless stated) with the count of the cold's hits, wrapping
/// (<see cref="ColdHits"/>, whose change flashes the client's frost crystals; 0 unless stated), and how strongly the
/// underground jungle's haze glows at its eye (<see cref="CaveGlow"/>; 0 unless stated), and whether that surface biome's column lies in a bamboo forest
/// (<see cref="InBambooForest"/>, for the biome's shown name).
/// </summary>
public readonly record struct PlayerStatusData(NetPlayerFlags Modes, int Health, bool Dead, Vector3 Knockback, float Lift,
    byte Air = Breath.NetSteps, int Mana = ManaConfig.StartMax, int MaxMana = ManaConfig.StartMax, uint EffectMask = 0,
    CaveBiome CaveBiome = CaveBiome.Plain, bool Operator = false, byte GuardBlocks = 0, Biome SurfaceBiome = Biome.Forest,
    byte Heat = 0, byte Cold = 0, byte ColdHits = 0, string DeathLine = "", byte CaveGlow = 0,
    bool InBambooForest = false);

/// <summary>
/// The wire form of a <see cref="PlayerStatusData"/>: <c>(byte flags, int health, bool dead,
/// Vector3 knockbackImpulse, float lift, byte air, int mana, int maxMana, uint effectMask, byte caveBiome, bool operator,
/// byte guardBlocks, byte surfaceBiome, byte heat, byte cold, byte coldHits, byte caveGlow, bool inBambooForest, then only when dead: string deathLine)</c>. The reader is bounds-checked: mode bits other than
/// creative and flight are dropped, the health is clamped to 0..<see cref="PlayerHealth.MaxHealth"/> plus the most gear can add, the air to 0..<see cref="Breath.NetSteps"/>,
/// the mana max to 1..<see cref="PlayerMana.WireMaxCap"/> and the mana into that max, the gauges to
/// 0..<see cref="ClimateConfig.NetSteps"/>,
/// the effect mask is taken raw (the client drops the bits no loaded effect owns when it mirrors it),
/// an undefined cave biome reads as <see cref="CaveBiome.Plain"/> and an undefined surface biome as forest,
/// and a non-finite knockback or lift is a malformed frame (<see cref="InvalidDataException"/>), which
/// the client answers by leaving the server; a short frame throws <see cref="EndOfStreamException"/>
/// the same way. GL-free and content-free.
/// </summary>
public static class PlayerStatusCodec
{
    public static void Write(PacketWriter writer, in PlayerStatusData status)
    {
        writer.Write((byte)status.Modes);
        writer.Write(status.Health);
        writer.Write(status.Dead);
        writer.Write(status.Knockback);
        writer.Write(status.Lift);
        writer.Write(status.Air);
        writer.Write(status.Mana);
        writer.Write(status.MaxMana);
        writer.Write(status.EffectMask);
        writer.Write((byte)status.CaveBiome);
        writer.Write(status.Operator);
        writer.Write(status.GuardBlocks);
        writer.Write((byte)status.SurfaceBiome);
        writer.Write(status.Heat);
        writer.Write(status.Cold);
        writer.Write(status.ColdHits);
        writer.Write(status.CaveGlow);
        writer.Write(status.InBambooForest);
        if (status.Dead) writer.Write(status.DeathLine);
    }

    /// <summary>Reads one status written by <see cref="Write"/>, starting after the message id.</summary>
    public static PlayerStatusData Read(PacketReader reader)
    {
        var modes = (NetPlayerFlags)reader.ReadByte() & (NetPlayerFlags.Creative | NetPlayerFlags.Flying);
        var health = Math.Clamp(reader.ReadInt(), 0, PlayerHealth.MaxHealth + GearConfig.MaxHealthBonusCap);
        var dead = reader.ReadBool();
        var knockback = reader.ReadVector3();
        if (!float.IsFinite(knockback.X) || !float.IsFinite(knockback.Y) || !float.IsFinite(knockback.Z))
            throw new InvalidDataException("player status knockback is not finite");
        var lift = reader.ReadFloat();
        if (!float.IsFinite(lift))
            throw new InvalidDataException("player status lift is not finite");
        var air = Math.Min(reader.ReadByte(), (byte)Breath.NetSteps);
        var mana = reader.ReadInt();
        var maxMana = Math.Clamp(reader.ReadInt(), 1, PlayerMana.WireMaxCap);
        mana = Math.Clamp(mana, 0, maxMana);
        var effectMask = reader.ReadEffectMask();
        var rawCave = (CaveBiome)reader.ReadByte();
        var cave = Enum.IsDefined(rawCave) ? rawCave : CaveBiome.Plain;
        var isOperator = reader.ReadBool();
        var guardBlocks = reader.ReadByte();
        var rawSurface = (Biome)reader.ReadByte();
        var surface = Enum.IsDefined(rawSurface) ? rawSurface : Biome.Forest;
        var heat = Math.Min(reader.ReadByte(), (byte)ClimateConfig.NetSteps);
        var cold = Math.Min(reader.ReadByte(), (byte)ClimateConfig.NetSteps);
        var coldHits = reader.ReadByte();
        var caveGlow = reader.ReadByte();
        var inBambooForest = reader.ReadBool();
        var deathLine = dead ? reader.ReadString() : "";
        return new PlayerStatusData(modes, health, dead, knockback, lift, air, mana, maxMana, effectMask, cave, isOperator,
            guardBlocks, surface, heat, cold, coldHits, deathLine, caveGlow, inBambooForest);
    }
}
