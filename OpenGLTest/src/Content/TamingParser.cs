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
/// outside 0..1, an unknown mount kind or a seat that is not three numbers. A tag is kept by name and read when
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
        return new TameSpec(items, tags, chance);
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
        if (mount.Seat is not { Length: 3 } seat)
            throw new InvalidOperationException($"Entity '{path}' has a mount without a seat of three numbers.");
        var speed = mount.Speed ?? 0f;
        if (speed <= 0f)
            throw new InvalidOperationException($"Entity '{path}' has mount.speed {speed}; expected above 0.");
        var flies = kind == MountKind.Flying;
        if (flies && (mount.Climb ?? 0f) <= 0f || flies && (mount.Ceiling ?? 0f) <= 0f)
            throw new InvalidOperationException($"Entity '{path}' flies as a mount without a climb and a ceiling above 0.");

        return new MountSpec(kind, new Vector3(seat[0], seat[1], seat[2]) / ModelUnitsPerBlock, speed,
            mount.Jump ?? 0f, mount.Climb ?? 0f, mount.StepUp ?? 0f, Math.Clamp(mount.Swim ?? 0.5f, 0f, 1f),
            mount.Ceiling ?? 0f);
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
