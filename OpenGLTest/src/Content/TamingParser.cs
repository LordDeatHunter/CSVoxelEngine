using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Entities.Taming;

namespace VoxelEngine.Content;

/// <summary>
/// Parses an entity file's <c>tame</c> and <c>mount</c> blocks (<see cref="TameSpec"/>, <see cref="MountSpec"/>),
/// refusing the entity, by its path, over a food that is no registered item (items load before entities), a chance
/// outside 0..1, an unknown mount kind, a seat that is not three numbers or a mount without its stamina. A tag is kept by name and read when
/// fed, so it may list items the tag files add.
/// </summary>
internal static class TamingParser
{
    /// <summary>The model units of one block, in which a <c>seat</c> is authored.</summary>
    private const float ModelUnitsPerBlock = 16f;

    public static TameSpec? ParseTame(EntityDefinition.TameDefinition? tame, string path)
    {
        if (tame == null) return null;
        var chance = tame.Chance ?? 1f;
        if (chance is <= 0f or > 1f)
            throw new InvalidOperationException($"Entity '{path}' has tame.chance {chance}; expected above 0 and at most 1.");

        var items = new HashSet<ushort>();
        var tags = new List<string>();
        foreach (var name in Names(tame.Items, path))
        {
            if (name.StartsWith('#'))
            {
                tags.Add(name[1..]);
                continue;
            }
            // Named like a tag file's entries ("item/date") or bare
            if (!ContentRegistry.ItemIds.TryGetValue(name.StartsWith("item/") ? name[5..] : name, out var id))
                throw new InvalidOperationException($"Entity '{path}' is tamed with '{name}', which is not a registered item.");
            items.Add(id);
        }
        if (items.Count == 0 && tags.Count == 0)
            throw new InvalidOperationException($"Entity '{path}' has a tame block without items.");
        return new TameSpec(items, tags, chance, tame.Companion ?? false, tame.EatsOffGround ?? false,
            tame.OnlyWornOut ?? false);
    }

    public static MountSpec? ParseMount(EntityDefinition.MountDefinition? mount, string path)
    {
        if (mount == null) return null;
        var kind = mount.Kind?.Trim().ToLowerInvariant() switch
        {
            "ground" => MountKind.Ground,
            "flying" => MountKind.Flying,
            _ => throw new InvalidOperationException($"Entity '{path}' has mount.kind '{mount.Kind}'; expected ground or flying."),
        };
        var seats = Seats(mount, path);
        var speed = mount.Speed ?? 0f;
        if (speed <= 0f)
            throw new InvalidOperationException($"Entity '{path}' has mount.speed {speed}; expected above 0.");
        var walk = mount.Walk ?? speed;
        if (walk <= 0f || walk > speed)
            throw new InvalidOperationException($"Entity '{path}' has mount.walk {walk}; expected above 0 and at most its speed.");
        var flies = kind == MountKind.Flying;
        if (flies && (mount.Climb ?? 0f) <= 0f || flies && (mount.Ceiling ?? 0f) <= 0f)
            throw new InvalidOperationException($"Entity '{path}' flies as a mount without a climb and a ceiling above 0.");
        if (!flies && (mount.Turn != null || mount.OpenSky != null) || mount.Turn is <= 0f)
            throw new InvalidOperationException($"Entity '{path}' has a mount.turn or mount.openSky that is no flyer's.");
        if (mount.View is { Length: not 2 })
            throw new InvalidOperationException($"Entity '{path}' has a mount.view that is not two numbers.");
        var pose = mount.Pose?.Trim().ToLowerInvariant() switch
        {
            null => flies ? RiderPose.Leaning : RiderPose.Astride,
            "astride" => RiderPose.Astride,
            "leaning" => RiderPose.Leaning,
            "flat" => RiderPose.Flat,
            _ => throw new InvalidOperationException($"Entity '{path}' has mount.pose '{mount.Pose}'; expected astride, leaning or flat."),
        };

        return new MountSpec(kind, seats, speed, walk, mount.Jump ?? 0f, mount.Climb ?? 0f, mount.StepUp ?? 0f,
            Math.Clamp(mount.Swim ?? 0.5f, 0f, 1f), mount.Ceiling ?? 0f, ParseStamina(mount.Stamina, path),
            pose, MathUtils.ToRadians(mount.Turn ?? 0f), mount.OpenSky ?? false,
            mount.View is { } view ? new Vector2(view[0], view[1]) : Vector2.Zero, ParseChests(mount.Chests, path));
    }

    // The chests a mount can carry: the block they are, their slots and where they hang
    private static MountChestSpec? ParseChests(EntityDefinition.MountChestDefinition? chests, string path)
    {
        if (chests == null) return null;
        if (chests.Item is not { } name
            || !ContentRegistry.TryResolveBlock(name.StartsWith("block/") ? name[6..] : name, out var item))
            throw new InvalidOperationException($"Entity '{path}' has mount.chests of '{chests.Item}', which is no block.");
        if (chests.Slots is not (> 0 and <= ChestConfig.MaxSlots) || chests.At is not { Length: 3 } at || chests.Size is not { Length: 3 } size)
            throw new InvalidOperationException(
                $"Entity '{path}' has mount.chests without 1 to {ChestConfig.MaxSlots} slots, or an at and a size of three numbers.");
        return new MountChestSpec(item, chests.Slots.Value, new Vector3(at[0], at[1], at[2]) / ModelUnitsPerBlock,
            new Vector3(size[0], size[1], size[2]) * 0.5f / ModelUnitsPerBlock);
    }

    // The seats: a list of them, or the single seat of a one-rider mount
    private static Vector3[] Seats(EntityDefinition.MountDefinition mount, string path)
    {
        var authored = mount.Seats ?? (mount.Seat != null ? [mount.Seat] : null);
        if (authored is not { Length: > 0 and <= MountSpec.MaxSeats })
            throw new InvalidOperationException(
                $"Entity '{path}' has a mount without a seat, or more than {MountSpec.MaxSeats} seats.");
        var seats = new Vector3[authored.Length];
        for (var i = 0; i < authored.Length; i++)
        {
            if (authored[i] is not { Length: 3 } seat)
                throw new InvalidOperationException($"Entity '{path}' has a mount seat that is not three numbers.");
            seats[i] = new Vector3(seat[0], seat[1], seat[2]) / ModelUnitsPerBlock;
        }
        return seats;
    }

    // Every mount tires: its pool, the costs of a sprint, a jump and a climb, and its refill on the ground and off it
    private static MountStaminaSpec ParseStamina(EntityDefinition.StaminaDefinition? stamina, string path)
    {
        if (stamina?.Max is not > 0f || stamina.Regen is not > 0f)
            throw new InvalidOperationException($"Entity '{path}' has a mount without a stamina max and regen above 0.");
        var costs = new[] { stamina.Sprint ?? 0f, stamina.Jump ?? 0f, stamina.Climb ?? 0f, stamina.AirRegen ?? 0f };
        if (Array.Exists(costs, c => c < 0f))
            throw new InvalidOperationException($"Entity '{path}' has a negative mount stamina number.");
        return new MountStaminaSpec(stamina.Max.Value, stamina.Sprint ?? 0f, stamina.Jump ?? 0f, stamina.Climb ?? 0f,
            stamina.Regen.Value, stamina.AirRegen ?? stamina.Regen.Value / 3f);
    }

    // A tame block's items: one name or a list of names
    private static IEnumerable<string> Names(JsonElement? items, string path)
    {
        switch (items?.ValueKind)
        {
            case JsonValueKind.String:
                yield return items.Value.GetString()!.Trim();
                break;
            case JsonValueKind.Array:
                foreach (var entry in items.Value.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.String)
                        throw new InvalidOperationException($"Entity '{path}' has a tame item that is not a name.");
                    yield return entry.GetString()!.Trim();
                }
                break;
            default:
                throw new InvalidOperationException($"Entity '{path}' has a tame block without items.");
        }
    }
}
