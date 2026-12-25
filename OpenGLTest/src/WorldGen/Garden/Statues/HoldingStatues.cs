using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Saves;

namespace VoxelEngine.WorldGen.Garden.Statues;

/// <summary>
/// The puzzle of the three holding statues: they stand in a row with their arms out, each under a sign, and each wants one
/// plant that grows in the garden and nearly anywhere else (<see cref="Offerings"/>). A hint elsewhere shows which sign wants
/// what (<see cref="Wanted"/>); a wrong gift is taken and does nothing. A pure function of the room and a hash, with no
/// state of its own: <see cref="Puzzles.StatueGifts"/> stands them in a room and plants what they want.
/// </summary>
public sealed class HoldingStatues
{
    /// <summary>What a statue may want, by content name: plants of one block that can stand along a wall as furniture. In the
    /// order of their icons (<see cref="Puzzles.GardenIcon.HoneyMushroom"/> and on).</summary>
    public static readonly IReadOnlyList<string> Offerings =
    [
        "block/honey_mushroom", "block/glow_mushroom", "block/buttercup", "block/poppy", "block/cornflower", "block/rose",
    ];

    private static readonly StatueSign[] Signs = [StatueSign.Moon, StatueSign.Sun, StatueSign.Star];

    private HoldingStatues(IReadOnlyList<GardenStatueSpot> statues, IReadOnlyList<ushort> wanted)
    {
        Statues = statues;
        Wanted = wanted;
    }

    /// <summary>The three statues.</summary>
    public IReadOnlyList<GardenStatueSpot> Statues { get; }

    /// <summary>The item each of <see cref="Statues"/> wants, in their order: no two the same.</summary>
    public IReadOnlyList<ushort> Wanted { get; }

    /// <summary>Lays the puzzle out in <paramref name="room"/>.</summary>
    public static HoldingStatues Lay(GardenLayout layout, GardenSpace room, ulong hash)
    {
        var rng = new SplitMix64(hash);
        var (columns, yaw) = StatueRow.Find(layout, room, Signs.Length, rng.NextULong());
        var signs = Shuffled(Signs, rng);
        var gifts = Shuffled(Offerings, rng);
        var statues = columns.Select((column, i) =>
            new GardenStatueSpot(column.U, column.V, room.FloorY + 1, yaw, Holds: true, Sign: signs[i])).ToArray();
        return new HoldingStatues(statues, gifts.Take(statues.Length).Select(Resolve).ToArray());
    }

    /// <summary>The place of a wanted item in <see cref="Offerings"/>.</summary>
    internal static int OfferingOf(ushort item)
    {
        for (var i = 0; i < Offerings.Count; i++)
            if (Resolve(Offerings[i]) == item) return i;
        throw new InvalidOperationException($"No statue wants item {item}.");
    }

    private static ushort Resolve(string name) => SaveNames.TryResolve(name, out var id)
        ? id
        : throw new InvalidOperationException($"The holding statues want '{name}', which is no content.");

    private static T[] Shuffled<T>(IReadOnlyList<T> from, SplitMix64 rng)
    {
        var items = from.ToArray();
        for (var i = items.Length - 1; i > 0; i--)
        {
            var j = rng.NextInt(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
        return items;
    }
}
