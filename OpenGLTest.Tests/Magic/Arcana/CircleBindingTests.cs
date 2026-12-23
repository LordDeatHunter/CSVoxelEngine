using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Items;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Saves;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana;

/// <summary>
/// Binding a circle to a staff (<see cref="CircleBinding"/>) and filling an orb (<see cref="OrbFilling"/>): a bind spends
/// one filled orb per placed orb and gives the same number of empty ones back, so orbs are never lost or made; a refused
/// bind changes nothing; creative is free; the staffs' limits hold; an orb never takes more than fits or a wrong gas.
/// </summary>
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
    public void CreativeBindsForFree()
    {
        var circle = Circle(out _);
        var ledger = new CountLedger(0);
        Assert.Equal(CircleVerdict.Ok,
            CircleBinding.TryBind(Crystal, default, 0, circle, new ArcanaStudy(), ledger, creative: true, out var bound));
        Assert.Equal(circle, bound.CircleAt(0));
        Assert.Empty(ledger.Held);
    }

    [Fact]
    public void TheWoodenStaffTakesOneEverydayRingOrbAndTheCrystalStaffTakesAFullRing()
    {
        var everyday = Catalog.Base.Where(a => a.Group == AspectGroup.Everyday).ToList();
        var force = Catalog.Base.First(a => a.Group == AspectGroup.Force);
        var wooden = Wooden.Arcana!;
        Assert.Equal(CircleVerdict.Ok, wooden.Check(SpellCircle.Of(everyday[0]).With(0, new ArcanaOrb(everyday[1]))));
        Assert.Equal(CircleVerdict.RingTooLarge, wooden.Check(SpellCircle.Of(everyday[0])
            .With(0, new ArcanaOrb(everyday[1])).With(2, new ArcanaOrb(everyday[2]))));
        Assert.Equal(CircleVerdict.GroupNotAllowed, wooden.Check(SpellCircle.Of(force)));
        Assert.Equal(CircleVerdict.TierNotAllowed, wooden.Check(SpellCircle.Of(everyday[0], 2)));
        var mixedFusion = Catalog.Fused.First(f => f.Parents!.Value.First.Group != f.Parents.Value.Second.Group
                                                   && (f.Parents.Value.First.Group == AspectGroup.Everyday
                                                       || f.Parents.Value.Second.Group == AspectGroup.Everyday));
        Assert.Equal(CircleVerdict.GroupNotAllowed, wooden.Check(SpellCircle.Of(everyday[0]).With(0, new ArcanaOrb(mixedFusion))));
        Assert.True(wooden.Spells < Crystal.Arcana!.Spells);

        var full = SpellCircle.Of(force, 2);
        for (var i = 0; i < 4; i++) full = full.With(i, new ArcanaOrb(Catalog.Base[i * 3], 2));
        Assert.Equal(CircleVerdict.Ok, Crystal.Arcana.Check(full));
        Assert.Equal(CircleVerdict.NoHeart, Crystal.Arcana.Check(SpellCircle.Empty));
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

    [Fact]
    public void EveryOrbACircleCanHoldIsAStackableItemExceptAGreaterFusion()
    {
        var orbs = Catalog.All.SelectMany(a => new[] { OrbItem.Filled(new ArcanaOrb(a)), OrbItem.Filled(new ArcanaOrb(a, 2)) })
            .Append(OrbItem.Empty(1)).Append(OrbItem.Empty(2));
        foreach (var orb in orbs)
        {
            var id = InventoryOrbLedger.IdOf(orb);
            if (orb.Aspect is { IsFused: true } && orb.Tier == 2)
            {
                // No greater fused orb exists: a bind that needs one is refused, never half done
                Assert.Null(id);
                continue;
            }
            Assert.True(id.HasValue, orb.ItemName);
            Assert.False(Inventory.IsInstanceKind(id.Value), orb.ItemName);
        }
        var fused = new ArcanaOrb(Catalog.Fused[0], 2);
        var inventory = Inventory.Empty();
        Assert.Equal(CircleVerdict.MissingOrbs, CircleBinding.TryBind(Crystal, default, 0,
            SpellCircle.Of(Catalog.Base[0]).With(0, fused), Knowing(new ArcanaOrb(Catalog.Base[0], 2), fused),
            new InventoryOrbLedger(inventory), false, out _));
    }

    [Fact]
    public void AnOrbTakesOnlyItsOwnGasAndNeverMoreThanFits()
    {
        var fire = new ArcanaOrb(Catalog.Base[0]);
        var other = new ArcanaOrb(Catalog.Base[1]);
        var fill = default(OrbFillComponent);
        var poured = 0;
        while (true)
        {
            var pour = OrbFilling.Pour(fill, 1, fire, 37);
            Assert.InRange(pour.Taken, 0, 37);
            poured += pour.Taken;
            fill = pour.Fill;
            Assert.Equal(poured, fill.Amount);
            Assert.True(fill.Amount <= OrbItem.Capacity(1));
            if (pour.Full) break;
            Assert.Equal(0, OrbFilling.Pour(fill, 1, other, 10).Taken);
        }
        Assert.Equal(0, OrbFilling.Pour(fill, 1, fire, 10).Taken);
        Assert.Equal(0, OrbFilling.Pour(default, 1, new ArcanaOrb(fire.Aspect, 2), 10).Taken);
        Assert.Equal(0, OrbFilling.Pour(default, 2, fire, 10).Taken);
    }

    [Fact]
    public void OrbItemNamesFollowTheSharedNaming()
    {
        var fire = Catalog.Base[0];
        Assert.Equal("orb_empty", OrbItem.Empty(1).ItemName);
        Assert.Equal("greater_orb_empty", OrbItem.Empty(2).ItemName);
        Assert.Equal("orb_" + fire.Id, OrbItem.Filled(new ArcanaOrb(fire)).ItemName);
        Assert.Equal("greater_orb_" + fire.Id, OrbItem.Filled(new ArcanaOrb(fire, 2)).ItemName);
        Assert.NotEqual(OrbItem.PartialItemName(1), OrbItem.PartialItemName(2));
    }
}
