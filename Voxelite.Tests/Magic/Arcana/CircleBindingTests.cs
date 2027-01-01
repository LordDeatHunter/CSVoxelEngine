using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Items;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Saves;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana;

/// <summary>Binding a circle to a staff (<see cref="CircleBinding"/>) and filling an orb (<see
/// cref="OrbFilling"/>).</summary>
public sealed class CircleBindingTests
{
    public CircleBindingTests() => TestContent.EnsureLoaded();

    private static ArcanaCatalog Catalog => ArcanaRegistry.Catalog;

    private static StaffItem Staff(string name) => (StaffItem)ItemRegistry.TryGet(ContentRegistry.ItemIds[name])!;

    private static StaffItem Crystal => Staff("crystal_staff");

    private static StaffItem Wooden => Staff("wooden_staff");

    /// <summary>A count table with a room limit on everything held.</summary>
    private sealed class CountLedger(int room) : IOrbLedger
    {
        public Dictionary<OrbItem, int> Held { get; } = new();

        public int CountOf(OrbItem orb) => Held.GetValueOrDefault(orb);

        public bool Fits(IReadOnlyDictionary<OrbItem, int> delta) =>
            delta.All(p => CountOf(p.Key) + p.Value >= 0) && Held.Values.Sum() + delta.Values.Sum() <= room;

        public void Apply(IReadOnlyDictionary<OrbItem, int> delta)
        {
            foreach (var (orb, change) in delta) Held[orb] = CountOf(orb) + change;
        }

        public int Total(int tier) => Held.Where(p => p.Key.Tier == tier).Sum(p => p.Value);
    }

    private static ArcanaStudy Knowing(params ArcanaOrb[] orbs)
    {
        var study = new ArcanaStudy();
        study.Import(new ArcanaSaveData
        {
            Learned = orbs.SelectMany(o => o.Aspect.Parents is var (a, b) ? new[] { a, b } : new[] { o.Aspect })
                .SelectMany(a => orbs.Any(o => o.IsGreater) ? new[] { a.Id, a.Id + "+" } : new[] { a.Id })
                .Distinct().ToList(),
        });
        return study;
    }

    private static SpellCircle Circle(out ArcanaOrb[] orbs)
    {
        var heart = new ArcanaOrb(Catalog.Base[0]);
        var ring = new ArcanaOrb(Catalog.Base[1], 2);
        var fused = new ArcanaOrb(Catalog.Fused[0]);
        orbs = [heart, ring, ring, fused];
        return SpellCircle.Empty.WithHeart(heart).With(0, ring).With(2, ring).With(3, fused);
    }

    private static CountLedger Stocked(SpellCircle circle, int room = 100)
    {
        var ledger = new CountLedger(room);
        foreach (var orb in circle.Orbs) ledger.Held[OrbItem.Filled(orb)] = ledger.CountOf(OrbItem.Filled(orb)) + 1;
        return ledger;
    }

    [Fact]
    public void ABindSpendsTheFilledOrbsAndGivesTheEmptyOnesBackSoNoneAreLostOrMade()
    {
        var circle = Circle(out var orbs);
        var ledger = Stocked(circle);
        var before = (ledger.Total(1), ledger.Total(2));
        var verdict = CircleBinding.TryBind(Crystal, default, 1, circle, Knowing(orbs), ledger, creative: false, out var bound);
        Assert.Equal(CircleVerdict.Ok, verdict);
        Assert.Equal(circle, bound.CircleAt(1));
        Assert.Equal(before, (ledger.Total(1), ledger.Total(2)));
        Assert.All(circle.Orbs, o => Assert.Equal(0, ledger.CountOf(OrbItem.Filled(o))));
        Assert.Equal(circle.Orbs.Count(o => o.Tier == 1), ledger.CountOf(OrbItem.Empty(1)));
        Assert.Equal(circle.Orbs.Count(o => o.Tier == 2), ledger.CountOf(OrbItem.Empty(2)));
    }

    [Fact]
    public void ARefusedBindChangesNothing()
    {
        var circle = Circle(out var orbs);
        void Refused(CircleVerdict expected, StaffItem staff, ArcanaStudy study, CountLedger ledger, int slot = 0)
        {
            var held = new Dictionary<OrbItem, int>(ledger.Held);
            var current = default(StaffCirclesComponent).With(0, SpellCircle.Of(Catalog.Base[2]));
            Assert.Equal(expected, CircleBinding.TryBind(staff, current, slot, circle, study, ledger, false, out var result));
            Assert.Equal(current, result);
            Assert.Equal(held, ledger.Held);
        }

        Refused(CircleVerdict.NotLearned, Crystal, new ArcanaStudy(), Stocked(circle));
        var missing = Stocked(circle);
        missing.Held[OrbItem.Filled(orbs[1])] = 1;
        Refused(CircleVerdict.MissingOrbs, Crystal, Knowing(orbs), missing);
        Refused(CircleVerdict.NoRoom, Crystal, Knowing(orbs), Stocked(circle, room: 2));
        Refused(CircleVerdict.NoSuchSlot, Crystal, Knowing(orbs), Stocked(circle), slot: Crystal.Arcana!.Spells);
        Refused(CircleVerdict.RingTooLarge, Wooden, Knowing(orbs), Stocked(circle));
    }

    [Fact]
    public void AnInventoryBindSwapsRealOrbItemsEvenWhenItsPoolIsFull()
    {
        var heart = new ArcanaOrb(Catalog.Base[0]);
        var ring = new ArcanaOrb(Catalog.Base[1], 2);
        var circle = SpellCircle.Empty.WithHeart(heart).With(0, ring);
        var filled = InventoryOrbLedger.IdOf(OrbItem.Filled(heart))!.Value;
        var greater = InventoryOrbLedger.IdOf(OrbItem.Filled(ring))!.Value;
        var inventory = Inventory.Empty();
        var ledger = new InventoryOrbLedger(inventory);
        Assert.Equal(CircleVerdict.MissingOrbs,
            CircleBinding.TryBind(Crystal, default, 0, circle, Knowing(heart, ring), ledger, false, out _));

        // The pool full to the last unit: the bind takes before it gives, so the empties land in the room it frees
        Assert.True(inventory.Add(filled, 1, autoEquip: false));
        Assert.True(inventory.Add(greater, 1, autoEquip: false));
        var category = Inventory.CategoryOf(filled)!.Value;
        var room = Inventory.CapacityOf(category) - inventory.UsedOf(category);
        Assert.True(inventory.Add(filled, room, autoEquip: false));
        Assert.Equal(CircleVerdict.Ok,
            CircleBinding.TryBind(Crystal, default, 0, circle, Knowing(heart, ring), ledger, false, out _));
        Assert.Equal(room, inventory.CountFor(filled));
        Assert.Equal(0, inventory.CountFor(greater));
        Assert.Equal(1, inventory.CountFor(InventoryOrbLedger.IdOf(OrbItem.Empty(1))!.Value));
        Assert.Equal(1, inventory.CountFor(InventoryOrbLedger.IdOf(OrbItem.Empty(2))!.Value));
        Assert.Equal(Inventory.CapacityOf(category), inventory.UsedOf(category));
    }
}
