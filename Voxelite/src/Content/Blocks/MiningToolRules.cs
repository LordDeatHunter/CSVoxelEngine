using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Interaction;

namespace VoxelEngine.Content.Blocks;

/// <summary>
/// Which tool kinds are a block's right tools (<see cref="BlockType.MiningTools"/>): a right tool mines it with its own
/// damage and pace, anything else like a bare hand (<see cref="Mining"/>). A block's authored <c>tools</c> table wins
/// (its tag names, gate or not); a block without one takes the kinds of its hit sound, the material it is made of: wood
/// gives the axe, rock, metal, glass and anvils the pickaxe, plants the blade and the axe. There is no shovel, so the
/// pickaxe digs loose ground too: sand, gravel and snow by their sound, and soil by its own <c>tools</c> table, since
/// bedding, rope and raw clay share soil's sound and name none.
/// </summary>
internal static class MiningToolRules
{
    private static readonly string[] Axe = ["axe"];
    private static readonly string[] Pickaxe = ["pickaxe"];
    private static readonly string[] Plant = [Mining.BladeTool, "axe"];

    // Keyed by the block's hit sound group (its sfx)
    private static readonly Dictionary<string, string[]> BySound = new(StringComparer.Ordinal)
    {
        ["hit_wood"] = Axe,
        ["hit_rock"] = Pickaxe,
        ["hit_pottery"] = Pickaxe,
        ["hit_metal"] = Pickaxe,
        ["hit_anvil"] = Pickaxe,
        ["hit_glass"] = Pickaxe,
        ["hit_sand"] = Pickaxe,
        ["hit_gravel"] = Pickaxe,
        ["hit_snow"] = Pickaxe,
        ["hit_plant"] = Plant,
    };

    /// <summary>The right tool kinds of a block with authored <paramref name="tools"/> (null for none) and hit sound
    /// <paramref name="sfx"/>; empty when nothing is a right tool.</summary>
    internal static IReadOnlyList<string> For(IReadOnlyDictionary<string, float>? tools, string sfx)
    {
        if (tools is { Count: > 0 }) return tools.Keys.ToArray();
        return BySound.TryGetValue(sfx, out var kinds) ? kinds : [];
    }
}
