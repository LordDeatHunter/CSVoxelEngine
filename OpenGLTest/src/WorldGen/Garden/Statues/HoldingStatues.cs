using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Saves;

namespace VoxelEngine.WorldGen.Garden.Statues;

/// <summary>
/// The puzzle of the three holding statues: they stand in a row with their arms out, each under a sign, and each wants one
/// thing a player can gather in the garden or anywhere (<see cref="Offerings"/>). A hint elsewhere shows which sign wants
/// what (<see cref="Wanted"/>); a wrong gift is taken and does nothing. A pure function of the room and a hash, with no
/// state of its own: whoever runs the room adds <see cref="Statues"/> to the garden's plan, and after every gift
/// (<see cref="Simulation.Garden.GardenStatues.Used"/>) asks <see cref="IsSolvedBy"/> with what the statues hold.
/// </summary>
public sealed class HoldingStatues
{
    /// <summary>What a statue may want, by content name: the garden's own plants, common flowers and everyday finds.</summary>
    public static readonly IReadOnlyList<string> Offerings =
    [
        "block/honey_mushroom", "block/amber_bellflower", "block/glowfruit_vine", "block/buttercup", "block/poppy",
        "block/cornflower", "block/rose", "item/stone_pebble", "item/feather", "item/apple",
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

    /// <summary>Whether every statue holds what it wants: <paramref name="held"/> are the items in their hands, in the order
    /// of <see cref="Statues"/>, 0 for none.</summary>
    public bool IsSolvedBy(IEnumerable<ushort> held) => held.SequenceEqual(Wanted);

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
