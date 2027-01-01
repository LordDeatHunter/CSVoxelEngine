using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Content.Stations;

/// <summary>Reads and validates a block's <c>electric</c> object into its <see cref="ElectricProfile"/>, each error naming
/// the block file.</summary>
internal static class ElectricParser
{
    /// <summary>The profile of a block's <c>electric</c> object, or null when it has none.</summary>
    internal static ElectricProfile? Parse(BlockDefinition definition, bool horizontalFacing, bool facesAny, string path)
    {
        if (definition.Electric is not { } electric) return null;
        var kind = electric.Kind switch
        {
            "connector" => ElectricKind.Connector,
            "dynamo" => ElectricKind.Dynamo,
            "motor" => ElectricKind.Motor,
            "battery" => ElectricKind.Battery,
            "furnace" => ElectricKind.Furnace,
            "lamp" => ElectricKind.Lamp,
            _ => throw new InvalidOperationException(
                $"Block '{path}' has electric.kind '{electric.Kind}'; expected connector, dynamo, motor, battery, furnace or lamp."),
        };
        Require(kind is ElectricKind.Connector or ElectricKind.Lamp == (electric.Wires != null), "wires", "a connector and a lamp take");
        Require(electric.Wires != null == (electric.Attach != null), "attach", "a block with electric.wires has");
        Require(kind == ElectricKind.Dynamo == (electric.Supply != null), "supply", "a dynamo gives");
        Require(kind is ElectricKind.Motor or ElectricKind.Furnace or ElectricKind.Lamp == (electric.Draw != null), "draw",
            "a motor, a furnace and a lamp have");
        var battery = kind == ElectricKind.Battery;
        Require(battery == (electric.Capacity != null) && battery == (electric.Rate != null) && battery == (electric.Keeps != null),
            "capacity, rate and keeps", "a battery has");
        Require(kind == ElectricKind.Lamp || electric.Levels == null, "levels", "a lamp has");
        ValidatePartner(definition, kind, path);

        if (electric.Wires is < 1 or > ElectricProfile.MaxWires)
            throw new InvalidOperationException($"Block '{path}' has electric.wires {electric.Wires}; expected 1..{ElectricProfile.MaxWires}.");
        if (electric.Keeps is { } keeps && !(keeps is > 0f and < 1f))
            throw new InvalidOperationException($"Block '{path}' has electric.keeps {keeps}; a battery always loses some, so above 0 and below 1.");
        return new ElectricProfile(kind, electric.Wires ?? 0, Attach(electric.Attach, horizontalFacing, facesAny, path),
            Amount(electric.Supply, "supply", ElectricProfile.MaxPower, path), Amount(electric.Draw, "draw", ElectricProfile.MaxPower, path),
            Amount(electric.Capacity, "capacity", ElectricProfile.MaxCharge, path), Amount(electric.Rate, "rate", ElectricProfile.MaxPower, path),
            electric.Keeps ?? 0f);

        void Require(bool holds, string field, string who)
        {
            if (!holds)
                throw new InvalidOperationException($"Block '{path}' ({electric.Kind}) is wrong about electric.{field}: {who} it, and nothing else.");
        }
    }

    // The kinds that are half of something else name that half too
    private static void ValidatePartner(BlockDefinition definition, ElectricKind kind, string path)
    {
        if (kind == ElectricKind.Dynamo != (definition.Power?.Machine == "dynamo"))
            throw new InvalidOperationException($"Block '{path}': an electric dynamo is a power machine \"dynamo\" too, and only it.");
        if (kind == ElectricKind.Motor != (definition.Power?.Kind == "motor"))
            throw new InvalidOperationException($"Block '{path}': an electric motor is a power source \"motor\" too, and only it.");
        if (kind == ElectricKind.Furnace && definition.Kiln == null)
            throw new InvalidOperationException($"Block '{path}' is an electric furnace without a kiln object.");
    }

    private static float Amount(float? value, string field, float most, string path)
    {
        if (value is not { } amount) return 0f;
        if (!(amount > 0f && amount <= most))
            throw new InvalidOperationException($"Block '{path}' has electric.{field} {amount}; expected above 0 and at most {most}.");
        return amount;
    }

    private static Vector3[][] Attach(float[][]? points, bool horizontalFacing, bool facesAny, string path)
    {
        if (points == null) return [[]];
        if (points.Length == 0 || !Array.TrueForAll(points, p => p.Length == 3 && Array.TrueForAll(p, v => v is >= 0f and <= 16f)))
            throw new InvalidOperationException($"Block '{path}' has an electric.attach that is not a list of [x, y, z] in 0..16.");
        var local = points.Select(p => new Vector3(p[0], p[1], p[2]) / 16f).ToArray();
        if (facesAny)
            return [.. Enumerable.Range(0, FaceMount.Shapes).Select(state =>
                local.Select(p => FaceMount.TurnPoint(p, FaceMount.FaceOf((byte)state))).ToArray())];
        if (!horizontalFacing) return [local];
        return [.. Enumerable.Range(0, 4).Select(facing => local.Select(p => HorizontalFacing.RotatePoint(p, facing, 1f)).ToArray())];
    }

    /// <summary>The kiln of an electric furnace: heated by its network alone, laid out as
    /// <see cref="KilnLayout.Electric"/>. Any other kiln stays as it is.</summary>
    internal static KilnProfile? Furnace(KilnProfile? kiln, ElectricProfile? electric) =>
        kiln != null && electric is { Kind: ElectricKind.Furnace }
            ? kiln with { Electric = true, Layout = KilnLayout.Electric }
            : kiln;
}
