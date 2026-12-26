using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Tests.Simulation.Caves;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;

namespace VoxelEngine.Tests.Entities.CaveMobs;

/// <summary>
/// The Magma Elemental against a fighter out on one of the deck's ribs, in the real chamber's plan: the arena knows the
/// rib as footing of its piece at its own height, and no attack leaves it a safe spot or marks it at another height.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class MagmaRibTests
{
    public MagmaRibTests() => TestContent.EnsureLoaded();

    private const float RibTop = VolcanoArena.DeckLevel - 0.5f;

    // Where a body stands on a rib: along its middle and as far over its sides and end as its feet still hold
    private static IEnumerable<Vector2> Standing(MagmaArena arena, VolcanoRib rib)
    {
        const float over = 0.5f + PlayerPhysics.PlayerRadius - 0.01f;
        for (var along = 0f; along <= rib.Length - 1 + over; along += 0.2f)
            foreach (var aside in new[] { -over, 0f, over })
                yield return arena.PointAt(rib.A + rib.OutA * along - rib.OutB * aside, rib.B + rib.OutB * along + rib.OutA * aside);
    }

    private static StubTarget On(Vector2 point) => new(StubTarget.EyeAt(new Vector3(point.X, RibTop, point.Y)));

    private static MagmaElemental BossIn(MagmaArena arena, int phase) =>
        new(EntityRegistry.Require(MagmaElemental.EntityName), new Vector3(arena.Center.X, arena.LavaTop, arena.Center.Y), 0)
        {
            Phase = phase,
        };

    private static void InBothArenas(Action<MagmaArena> test)
    {
        VolcanoBossTests.WithSite(site => test(MagmaArena.Of(site)));
        test(MagmaArena.Flat(new Vector2(40.5f, -7.5f), 15f));
    }

    [Fact]
    public void ARibIsFootingOfThePieceItGrowsFromHalfABlockUnderTheDeck()
    {
        InBothArenas(arena => Assert.All(MagmaArena.Ribs, rib =>
        {
            for (var i = -1; i < rib.Length; i++)
            {
                var (a, b) = rib.Cell(i);
                var point = arena.PointAt(a, b);
                Assert.True(arena.OnFooting(point));
                Assert.Equal(rib.Piece, arena.PieceAt(point));
            }
            var (pastA, pastB) = rib.Cell(rib.Length);
            Assert.False(arena.OnFooting(arena.PointAt(pastA, pastB)));
        }));
        VolcanoBossTests.WithSite(site =>
        {
            var arena = MagmaArena.Of(site);
            foreach (var rib in MagmaArena.Ribs)
            {
                Assert.Equal(RibTop, arena.HeightAt(arena.PointAt(rib.A, rib.B)));
                // Wherever on it a fighter stands, what is aimed at them lands at their feet, not on the lava under them
                foreach (var point in Standing(arena, rib))
                    Assert.InRange(MagmaRanged.GroundUnder(arena, On(point)).Y, RibTop - 0.01f, VolcanoArena.DeckLevel);
            }
        });
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void OutOnARibTheSurgeOrTheEruptionOfItsPieceStrikesAndNeverBoth(int phase) => VolcanoBossTests.WithSite(site =>
    {
        var arena = MagmaArena.Of(site);
        foreach (var rib in MagmaArena.Ribs)
        foreach (var point in Standing(arena, rib))
        {
            var boss = BossIn(arena, phase);
            var fighter = On(point);
            MagmaGroundAttacks.LaySurge(boss, arena, [fighter], fighter, 1f);
            MagmaGroundAttacks.LayEruption(boss, arena, fighter, clockwise: true, 1f);

            var covering = boss.Marks.Where(m => m.Covers(new Vector3(point.X, 0f, point.Y))).ToList();
            var expected = MagmaArena.WalkOfPiece(rib.Piece) >= 0 ? MagmaMarkKind.Surge : MagmaMarkKind.Eruption;
            Assert.NotEmpty(covering);
            Assert.All(covering, mark => Assert.Equal(expected, mark.Kind));
            // Its own mark lies on the rib, or on the deck half a block over it
            Assert.All(covering, mark => Assert.InRange(mark.Origin.Y, RibTop, VolcanoArena.DeckLevel));
        }
    });

    [Fact]
    public void AFighterWhoStaysOutOnARibIsStruckAndEveryCloseBlowIsMarkedNoLowerThanTheyStand() => VolcanoBossTests.WithSite(site =>
    {
        var arena = MagmaArena.Of(site);
        foreach (var piece in new[] { 0, VolcanoArena.RingPieces })
        {
            var rib = MagmaArena.Ribs.First(r => r.Piece == piece);
            var fighter = On(arena.PointAt(rib.A, rib.B));
            var mobs = new CaveMobManager(null, null, null, elementalType: EntityRegistry.Require(MagmaElemental.EntityName));
            var drops = new DropManager();
            var chunks = new ChunkManager(null!);
            var (x, y, z) = VolcanoArena.OpeningCell(site);
            var boss = (MagmaElemental)mobs.Spawn(MagmaElemental.EntityName,
                new Vector3(x + 0.5f, y + 1 + MagmaElementalConfig.SubmergedHeight * 0.5f, z + 0.5f), tier: 0)!;
            var close = new HashSet<MagmaMarkKind>();
            for (var frame = 0; frame < 2400; frame++)
            {
                mobs.Update(0.05f, chunks, drops, [fighter]);
                if (frame == 0) boss.Fight!.Random = new Random(5);
                foreach (var mark in boss.Marks)
                {
                    if (mark.Kind is not (MagmaMarkKind.Slam or MagmaMarkKind.Sweep or MagmaMarkKind.Boulder)) continue;
                    if (mark.Kind != MagmaMarkKind.Boulder) close.Add(mark.Kind);
                    else if (!mark.Covers(MagmaFightRig.FeetOf(fighter))) continue;
                    Assert.True(mark.Origin.Y >= RibTop, $"a {mark.Kind} marked at {mark.Origin.Y}, under the fighter at {RibTop}");
                }
            }
            Assert.True(close.Count == 2, "it never came within an arm's reach of the rib");
            Assert.True(fighter.DamageTaken > 0);
        }
    });
}
