using System;
using System.IO;
using System.Numerics;
using VoxelEngine.Magic.Book;
using VoxelEngine.Player.Dodge;

namespace VoxelEngine.Networking;

/// <summary>
/// The wire form of a <see cref="WorldIntent"/>: the sequence id, the kind, the eye and the aim,
/// then only the fields that kind reads. The reader is bounds-checked: an unknown kind or attack, a
/// non-finite or far-out eye, an aim that is not (close to) a unit vector, a face normal component
/// outside -1..1, a non-finite charge or a cast slot past any staff is a malformed frame (<see cref="InvalidDataException"/>),
/// which the server answers by dropping the sender; a short frame throws
/// <see cref="EndOfStreamException"/> the same way. The aim is renormalized and the charge clamped
/// to 0..1. Values that merely fail a rule (a cell out of reach, a refused tool) parse fine and are
/// refused by the server instead. GL-free and content-free.
/// </summary>
public static class WorldIntentCodec
{
    /// <summary>Largest eye coordinate accepted: well past any reachable world position.</summary>
    public const float MaxCoordinate = 3.0e7f;

    /// <summary>Largest recipe index a <see cref="NetIntentKind.PickRecipe"/> may name: far past any machine's recipe list
    /// (a pick past the list parses and the server refuses it).</summary>
    public const int MaxRecipePick = 4095;

    public static void Write(PacketWriter writer, int seq, in WorldIntent intent)
    {
        writer.Write(seq);
        writer.Write((byte)intent.Kind);
        writer.Write(intent.Eye);
        writer.Write(intent.Direction);
        switch (intent.Kind)
        {
            case NetIntentKind.BreakStart:
            case NetIntentKind.BreakComplete:
            case NetIntentKind.Hammer:
            case NetIntentKind.StumpHit:
            case NetIntentKind.Waystone:
            case NetIntentKind.Reap:
            case NetIntentKind.MapTeleport:
                WriteCell(writer, intent);
                break;
            case NetIntentKind.Place:
                WriteCell(writer, intent);
                writer.Write((byte)intent.NormalX);
                writer.Write((byte)intent.NormalY);
                writer.Write((byte)intent.NormalZ);
                break;
            case NetIntentKind.Use:
                writer.Write(intent.HasCell);
                if (intent.HasCell)
                    WriteCell(writer, intent);
                break;
            case NetIntentKind.Throw:
                writer.Write(intent.Charge);
                break;
            case NetIntentKind.Attack:
                writer.Write((byte)intent.Attack);
                if (NetAttacks.IsCharged(intent.Attack)) writer.Write(intent.Charge);
                break;
            case NetIntentKind.Respawn:
            case NetIntentKind.AirJump:
            case NetIntentKind.FishReel:
            case NetIntentKind.UseRelease:
            case NetIntentKind.Dismount:
            case NetIntentKind.MountRam:
            case NetIntentKind.ScanCancel:
            case NetIntentKind.HookStrike:
            case NetIntentKind.SceneSkip:
                break;
            case NetIntentKind.ScanStart:
            case NetIntentKind.ScanComplete:
                writer.Write((byte)intent.Slot);
                switch ((ScanTargetKind)intent.Slot)
                {
                    case ScanTargetKind.Block:
                        WriteCell(writer, intent);
                        break;
                    case ScanTargetKind.Moment:
                        writer.Write((byte)intent.Recipe);
                        break;
                    case ScanTargetKind.Item:
                        writer.WriteId(intent.Recipe);
                        break;
                }
                break;
            case NetIntentKind.FishCast:
                writer.Write(intent.Charge);
                break;
            case NetIntentKind.FishInput:
                writer.Write((byte)intent.Slot);
                break;
            case NetIntentKind.FishBait:
                writer.WriteId(intent.Recipe);
                break;
            case NetIntentKind.Cast:
            case NetIntentKind.ChargeStart:
            case NetIntentKind.ChargeRelease:
                writer.Write((byte)intent.Slot);
                writer.Write(intent.OnSelf);
                break;
            case NetIntentKind.Forge:
                WriteCell(writer, intent);
                writer.WriteId(intent.Recipe);
                break;
            case NetIntentKind.SelectMetal:
                WriteCell(writer, intent);
                writer.WriteMaterial(intent.Material);
                break;
            case NetIntentKind.SideConfig:
                WriteCell(writer, intent);
                writer.Write((byte)intent.Slot);
                writer.Write(intent.Material);
                writer.Write((byte)intent.Recipe);
                break;
            case NetIntentKind.OrbTable:
                WriteCell(writer, intent);
                writer.Write(intent.Material);
                writer.WriteId(intent.Recipe);
                writer.Write(intent.Slot);
                break;
            case NetIntentKind.TakeStationTool:
                WriteCell(writer, intent);
                writer.Write((byte)intent.Slot);
                break;
            case NetIntentKind.WireHang:
                WriteCell(writer, intent);
                writer.Write((byte)intent.NormalX);
                writer.Write((byte)intent.NormalY);
                writer.Write((byte)intent.NormalZ);
                writer.WriteId(intent.Recipe);
                break;
            case NetIntentKind.PlaceSite:
                WriteCell(writer, intent);
                writer.Write((byte)intent.NormalX);
                writer.Write((byte)intent.NormalY);
                writer.Write((byte)intent.NormalZ);
                writer.WriteId(intent.Recipe);
                break;
            case NetIntentKind.WireCut:
                writer.Write(intent.Slot);
                break;
            case NetIntentKind.Dodge:
                writer.Write((byte)intent.Dodge);
                break;
            case NetIntentKind.PickRecipe:
                WriteCell(writer, intent);
                writer.Write(intent.Slot);
                break;
            case NetIntentKind.BreakAbort:
                WriteCell(writer, intent);
                writer.Write(intent.Charge);
                break;
            case NetIntentKind.UseCharge:
                writer.Write(intent.Slot != 0);
                break;
            case NetIntentKind.HeavyCharge:
                writer.Write((byte)intent.Slot);
                break;
            case NetIntentKind.Shoot:
                writer.Write(intent.Charge);
                writer.Write(intent.Slot != 0);
                break;
            case NetIntentKind.RailStrike:
                writer.Write(intent.Slot);
                writer.Write(intent.Material != 0);
                if (intent.Material != 0) writer.Write(intent.Charge);
                break;
            case NetIntentKind.RailSteer:
                writer.Write(intent.Material);
                break;
            case NetIntentKind.RailTurn:
                writer.Write((byte)intent.Slot);
                break;
            default:
                throw new ArgumentException($"Unknown world intent {intent.Kind}.", nameof(intent));
        }
    }

    /// <summary>Reads one intent written by <see cref="Write"/>, starting at its sequence id.</summary>
    public static WorldIntent Read(PacketReader reader, out int seq)
    {
        seq = reader.ReadInt();
        var kind = (NetIntentKind)reader.ReadByte();
        if (kind is < NetIntentKind.BreakStart or > NetIntentKind.PlaceSite)
            throw new InvalidDataException($"unknown world intent {(byte)kind}");

        var eye = reader.ReadVector3();
        if (!IsFinite(eye) || MathF.Abs(eye.X) > MaxCoordinate || MathF.Abs(eye.Y) > MaxCoordinate
            || MathF.Abs(eye.Z) > MaxCoordinate)
            throw new InvalidDataException("world intent eye out of range");

        var direction = reader.ReadVector3();
        var length = IsFinite(direction) ? direction.Length() : float.NaN;
        if (!(length is >= 0.5f and <= 2f))
            throw new InvalidDataException("world intent aim is not a unit vector");
        direction /= length;

        switch (kind)
        {
            case NetIntentKind.BreakStart:
            case NetIntentKind.BreakComplete:
            case NetIntentKind.Hammer:
            case NetIntentKind.StumpHit:
            case NetIntentKind.Waystone:
            case NetIntentKind.Reap:
            case NetIntentKind.MapTeleport:
            {
                var (x, y, z) = ReadCell(reader);
                return new WorldIntent(kind, eye, direction, x, y, z, HasCell: true);
            }
            case NetIntentKind.Place:
            {
                var (x, y, z) = ReadCell(reader);
                var nx = ReadUnitComponent(reader);
                var ny = ReadUnitComponent(reader);
                var nz = ReadUnitComponent(reader);
                return new WorldIntent(kind, eye, direction, x, y, z, HasCell: true,
                    NormalX: nx, NormalY: ny, NormalZ: nz);
            }
            case NetIntentKind.Use:
            {
                if (!reader.ReadBool())
                    return new WorldIntent(kind, eye, direction);
                var (x, y, z) = ReadCell(reader);
                return new WorldIntent(kind, eye, direction, x, y, z, HasCell: true);
            }
            case NetIntentKind.BreakAbort:
            {
                var (x, y, z) = ReadCell(reader);
                var damage = reader.ReadFloat();
                if (!float.IsFinite(damage))
                    throw new InvalidDataException("world intent damage is not finite");
                return new WorldIntent(kind, eye, direction, x, y, z, HasCell: true, Charge: MathF.Max(0f, damage));
            }
            case NetIntentKind.Throw:
            {
                var charge = reader.ReadFloat();
                if (!float.IsFinite(charge))
                    throw new InvalidDataException("world intent charge is not finite");
                return new WorldIntent(kind, eye, direction, Charge: Math.Clamp(charge, 0f, 1f));
            }
            case NetIntentKind.Attack:
            {
                var attack = (NetAttackKind)reader.ReadByte();
                if (attack is < NetAttackKind.Punch or > NetAttacks.Last)
                    throw new InvalidDataException($"unknown attack {(byte)attack}");
                if (!NetAttacks.IsCharged(attack))
                    return new WorldIntent(kind, eye, direction, Attack: attack);
                var charge = reader.ReadFloat();
                if (!float.IsFinite(charge))
                    throw new InvalidDataException("world intent charge is not finite");
                return new WorldIntent(kind, eye, direction, Attack: attack, Charge: Math.Clamp(charge, 0f, 1f));
            }
            case NetIntentKind.Respawn:
            case NetIntentKind.AirJump:
            case NetIntentKind.FishReel:
            case NetIntentKind.UseRelease:
            case NetIntentKind.Dismount:
            case NetIntentKind.MountRam:
            case NetIntentKind.ScanCancel:
            case NetIntentKind.HookStrike:
            case NetIntentKind.SceneSkip:
                return new WorldIntent(kind, eye, direction);
            case NetIntentKind.RailStrike:
            {
                var id = reader.ReadInt();
                if (!reader.ReadBool()) return new WorldIntent(kind, eye, direction, Slot: id);
                var along = reader.ReadFloat();
                if (!float.IsFinite(along))
                    throw new InvalidDataException("world intent track distance is not finite");
                return new WorldIntent(kind, eye, direction, Slot: id, Material: 1, Charge: along);
            }
            case NetIntentKind.RailSteer:
                return new WorldIntent(kind, eye, direction, Material: (byte)(reader.ReadByte() & 15));
            case NetIntentKind.WireHang:
            {
                var (x, y, z) = ReadCell(reader);
                // Any distance reads: the server's own rules say how long a wire may be
                var (dx, dy, dz) = ((sbyte)reader.ReadByte(), (sbyte)reader.ReadByte(), (sbyte)reader.ReadByte());
                return new WorldIntent(kind, eye, direction, x, y, z, HasCell: true, NormalX: dx, NormalY: dy, NormalZ: dz,
                    Recipe: reader.ReadId());
            }
            case NetIntentKind.PlaceSite:
            {
                var (x, y, z) = ReadCell(reader);
                var nx = ReadUnitComponent(reader);
                var ny = ReadUnitComponent(reader);
                var nz = ReadUnitComponent(reader);
                return new WorldIntent(kind, eye, direction, x, y, z, HasCell: true,
                    NormalX: nx, NormalY: ny, NormalZ: nz, Recipe: reader.ReadId());
            }
            case NetIntentKind.WireCut:
                return new WorldIntent(kind, eye, direction, Slot: reader.ReadInt());
            case NetIntentKind.RailTurn:
                return new WorldIntent(kind, eye, direction, Slot: reader.ReadByte() & 15);
            case NetIntentKind.ScanStart:
            case NetIntentKind.ScanComplete:
            {
                var target = (ScanTargetKind)reader.ReadByte();
                // Only a completion may name an inventory item: it needs no hold
                if (target > ScanTargetKind.Item || (target == ScanTargetKind.Item && kind == NetIntentKind.ScanStart))
                    throw new InvalidDataException($"bad scan target {(byte)target}");
                switch (target)
                {
                    case ScanTargetKind.Block:
                    {
                        var (x, y, z) = ReadCell(reader);
                        return new WorldIntent(kind, eye, direction, x, y, z, HasCell: true, Slot: (int)target);
                    }
                    case ScanTargetKind.Moment:
                        return new WorldIntent(kind, eye, direction, Slot: (int)target, Recipe: reader.ReadByte());
                    case ScanTargetKind.Item:
                        return new WorldIntent(kind, eye, direction, Slot: (int)target, Recipe: reader.ReadId());
                    default:
                        return new WorldIntent(kind, eye, direction, Slot: (int)target);
                }
            }
            case NetIntentKind.FishCast:
            {
                var charge = reader.ReadFloat();
                if (!float.IsFinite(charge))
                    throw new InvalidDataException("world intent charge is not finite");
                return new WorldIntent(kind, eye, direction, Charge: Math.Clamp(charge, 0f, 1f));
            }
            case NetIntentKind.FishInput:
            {
                var buttons = reader.ReadByte();
                if ((buttons & ~(WorldIntent.FishLeftBit | WorldIntent.FishRightBit)) != 0)
                    throw new InvalidDataException($"bad fishing buttons {buttons}");
                return new WorldIntent(kind, eye, direction, Slot: buttons);
            }
            case NetIntentKind.FishBait:
                return new WorldIntent(kind, eye, direction, Recipe: reader.ReadId());
            case NetIntentKind.UseCharge:
                return new WorldIntent(kind, eye, direction, Slot: reader.ReadBool() ? 1 : 0);
            case NetIntentKind.HeavyCharge:
            {
                var step = reader.ReadByte();
                if (step > WorldIntent.LetGoSlot)
                    throw new InvalidDataException($"unknown step {step} of a held blow");
                return new WorldIntent(kind, eye, direction, Slot: step);
            }
            case NetIntentKind.Shoot:
            {
                var charge = reader.ReadFloat();
                if (!float.IsFinite(charge))
                    throw new InvalidDataException("world intent charge is not finite");
                return new WorldIntent(kind, eye, direction, Charge: Math.Clamp(charge, 0f, 1f),
                    Slot: reader.ReadBool() ? 1 : 0);
            }
            case NetIntentKind.Cast:
            case NetIntentKind.ChargeStart:
            case NetIntentKind.ChargeRelease:
            {
                var slot = reader.ReadByte();
                if (slot >= SpellConfig.StaffMaxSlots)
                    throw new InvalidDataException($"cast slot {slot}");
                var onSelf = reader.ReadBool();
                return new WorldIntent(kind, eye, direction, Slot: slot, Material: onSelf ? (byte)1 : (byte)0);
            }
            case NetIntentKind.Dodge:
            {
                var dodge = (DodgeDirection)reader.ReadByte();
                if (dodge > DodgeDirection.BackRight)
                    throw new InvalidDataException($"unknown dodge direction {(byte)dodge}");
                return new WorldIntent(kind, eye, direction, Dodge: dodge);
            }
            case NetIntentKind.Forge:
            {
                var (x, y, z) = ReadCell(reader);
                return new WorldIntent(kind, eye, direction, x, y, z, HasCell: true, Recipe: reader.ReadId());
            }
            case NetIntentKind.SelectMetal:
            {
                var (x, y, z) = ReadCell(reader);
                return new WorldIntent(kind, eye, direction, x, y, z, HasCell: true, Material: reader.ReadMaterial());
            }
            case NetIntentKind.SideConfig:
            {
                var (x, y, z) = ReadCell(reader);
                var face = reader.ReadByte();
                var config = reader.ReadByte();
                var port = reader.ReadByte();
                if (face >= 6 || (config & ~(WorldIntent.SideConfigOffBit | 3)) != 0
                    || !Simulation.Logistics.SideRoles.IsPort(port - 1))
                    throw new InvalidDataException($"bad side configuration {face}/{config}/{port}");
                return new WorldIntent(kind, eye, direction, x, y, z, HasCell: true, Slot: face, Material: config,
                    Recipe: port);
            }
            case NetIntentKind.OrbTable:
            {
                var (x, y, z) = ReadCell(reader);
                var action = reader.ReadByte();
                var id = reader.ReadId();
                var value = reader.ReadInt();
                if (action > (byte)Interaction.OrbTableAction.TakeFilled || value < 0)
                    throw new InvalidDataException($"bad orb table move {action}/{value}");
                return new WorldIntent(kind, eye, direction, x, y, z, HasCell: true, Slot: value, Recipe: id, Material: action);
            }
            case NetIntentKind.TakeStationTool:
            {
                var (x, y, z) = ReadCell(reader);
                var upgrade = reader.ReadByte();
                if (upgrade >= Content.Stations.StationUpgrade.MaxPerStation)
                    throw new InvalidDataException($"bad station upgrade {upgrade}");
                return new WorldIntent(kind, eye, direction, x, y, z, HasCell: true, Slot: upgrade);
            }
            case NetIntentKind.PickRecipe:
            {
                var (x, y, z) = ReadCell(reader);
                var pick = reader.ReadInt();
                if (pick is < -1 or > MaxRecipePick)
                    throw new InvalidDataException($"bad recipe pick {pick}");
                return new WorldIntent(kind, eye, direction, x, y, z, HasCell: true, Slot: pick);
            }
            default:
                throw new InvalidDataException($"unknown world intent {(byte)kind}");
        }
    }

    private static void WriteCell(PacketWriter writer, in WorldIntent intent)
    {
        writer.Write(intent.X);
        writer.Write(intent.Y);
        writer.Write(intent.Z);
    }

    private static (int X, int Y, int Z) ReadCell(PacketReader reader) =>
        (reader.ReadInt(), reader.ReadInt(), reader.ReadInt());

    private static sbyte ReadUnitComponent(PacketReader reader)
    {
        var value = (sbyte)reader.ReadByte();
        if (value is < -1 or > 1)
            throw new InvalidDataException($"world intent normal component {value}");
        return value;
    }

    private static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
