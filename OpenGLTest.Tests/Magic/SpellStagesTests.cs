using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Spells;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Magic;
using VoxelEngine.Tests.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Magic;

/// <summary>
/// How a cast's stages are delivered and what a landing sets off (<see cref="SpellStages"/>), over a headless
/// server world with goblins as targets: a beam lands at once, an aura reaches only its radius, a burst and
/// a chain hit the other mobs near the landing for less, a payload casts the next stage from the landing,
/// and the per-cast hit budget ends a cast.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SpellStagesTests : IDisposable
{
    private readonly SupportTestWorld _world;
    private readonly float _ground;

    public SpellStagesTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _ground = _world.Top + 1;
        var context = _world.Player.Context;
        context.Eye = new Vector3(4.5f, _ground + 1.6f, 4.5f);
    }

    public void Dispose()
    {
        _world.Dispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static SpellPart Part(string key) =>
        SpellPartRegistry.TryGetByKey(key) ?? throw new InvalidOperationException(key);

    private static SpellDesign Design(params string[][] stages) =>
        new(stages.Select(stage => stage.Select(Part)));

    private Goblin Spawn(float x, float z)
    {
        _world.Load((int)MathF.Floor(x), (int)_ground, (int)MathF.Floor(z));
        var before = _world.World.Goblins.ToArray();
        Assert.True(_world.World.SpawnEntity("goblin", new Vector3(x, _ground, z)));
        _world.World.RefreshMobs();
        return _world.World.Goblins.Single(g => !before.Contains(g));
    }

    // Casts the design from the player's eye at the target and flies its bolts until none is left
    private void CastAt(Vector3 target, SpellDesign design)
    {
        var context = _world.Player.Context;
        var spells = _world.World.Spells!;
        spells.Fire(context, design, context.Eye, Vector3.Normalize(target - context.Eye));
        for (var i = 0; i < 600 && spells.Projectiles.Count > 0; i++)
            spells.Update(1f / 60f);
        Assert.Empty(spells.Projectiles);
    }

    private static int Direct(SpellDesign design, int stage = 0) =>
        SpellImpactRules.DamageFor(design.Stages[stage].Compile());

    private static int Secondary(SpellDesign design, int stage = 0) =>
        SpellImpactRules.SecondaryDamageFor(design.Stages[stage].Compile());

    [Fact]
    public void ABeamLandsItsDirectHitWithoutFlying()
    {
        var goblin = Spawn(9.5f, 4.5f);
        var design = Design(["element/fire", "shape/beam"]);
        var before = goblin.Health;
        var context = _world.Player.Context;

        _world.World.Spells!.Fire(context, design, context.Eye, Vector3.Normalize(goblin.Position - context.Eye));

        Assert.Empty(_world.World.Spells!.Projectiles);
        Assert.Equal(Direct(design), before - goblin.Health);
    }

    [Fact]
    public void AFireSpellDoesAStatueNothingButWakesItAndAnotherElementHurtsIt()
    {
        _world.Load(9, (int)_ground, 4);
        Assert.True(_world.World.SpawnEntity(WokenStatue.EntityName, new Vector3(9.5f, _ground, 4.5f)));
        _world.World.RefreshMobs();
        var statue = Assert.Single(_world.World.GardenMobs.Mobs);

        CastAt(statue.Position, Design(["element/fire", "shape/beam"]));
        Assert.Equal(statue.MaxHealth, statue.Health);
        Assert.Equal(0u, statue.Effects.Mask);
        Assert.False(statue.IsDormant);

        CastAt(statue.Position, Design(["element/frost", "shape/beam"]));
        Assert.True(statue.Health < statue.MaxHealth);
    }

    [Fact]
    public void AHeldBeamHitsOnEveryTickAndRollsItsFizzleOnce()
    {
        var goblin = Spawn(9.5f, 4.5f);
        StaffFixture.Hold(_world.Player.Inventory, "wooden_staff", out var staff, out var stack);
        var stats = StaffFixture.Bind(staff, stack, 0, [Part("element/fire"), Part("shape/beam")]);
        Assert.True(stats.Channeled);
        var context = _world.Player.Context;
        context.Forward = Vector3.Normalize(goblin.Position - context.Eye);
        context.ViewDirection = context.Forward;
        var rolls = 0;
        _world.World.Caster.FizzleRoll = () =>
        {
            rolls++;
            return 1f;
        };
        var pacing = new CastPacing();
        var health = goblin.Health;
        var mana = context.Health!.Mana.Current;

        const int Ticks = 3;
        for (var i = 0; i < Ticks; i++)
            Assert.Equal(CastVerdict.Cast,
                _world.World.CastFor(context, 0, pacing, 100.0 + i * SpellConfig.ChannelTickSeconds, 0));

        Assert.Equal(1, rolls);
        Assert.Equal(Ticks * SpellImpactRules.DamageFor(stats), health - goblin.Health);
        Assert.Equal(Ticks * stats.TickCost, mana - context.Health.Mana.Current, 3);
    }

    [Fact]
    public void ABeamStopsAtItsRange()
    {
        var design = Design(["element/fire", "shape/beam"]);
        var reach = SpellImpactRules.RangeFor(design.Stages[0].Compile());
        var context = _world.Player.Context;
        var goblin = Spawn(context.Eye.X + reach + 4f, 4.5f);
        var before = goblin.Health;

        CastAt(goblin.Position, design);

        Assert.Equal(before, goblin.Health);
    }

    [Fact]
    public void AnAuraHitsTheMobsInsideItsRadiusOnly()
    {
        var design = Design(["element/fire", "shape/aura"]);
        var radius = SpellImpactRules.RadiusFor(Part("shape/aura"), design.Stages[0].Compile());
        var near = Spawn(4.5f + radius * 0.5f, 4.5f);
        var far = Spawn(4.5f + radius * 2.5f, 4.5f);
        var nearBefore = near.Health;
        var farBefore = far.Health;

        CastAt(far.Position, design);

        Assert.Equal(Direct(design), nearBefore - near.Health);
        Assert.Equal(farBefore, far.Health);
    }

    [Fact]
    public void ABurstHitsTheOtherMobsAroundTheLandingForLess()
    {
        var design = Design(["element/fire", "shape/projectile", "trigger/burst"]);
        var radius = SpellImpactRules.RadiusFor(Part("trigger/burst"), design.Stages[0].Compile());
        var struck = Spawn(10.5f, 4.5f);
        var beside = Spawn(10.5f, 4.5f + radius * 0.6f);
        var away = Spawn(10.5f, 4.5f + radius * 3f);
        int struckBefore = struck.Health, besideBefore = beside.Health, awayBefore = away.Health;

        CastAt(struck.Position, design);

        Assert.Equal(Direct(design), struckBefore - struck.Health);
        Assert.Equal(Secondary(design), besideBefore - beside.Health);
        Assert.True(Secondary(design) <= Direct(design));
        Assert.Equal(awayBefore, away.Health);
        Assert.True(beside.Effects.IsActive(StatusEffectRegistry.Require(Part("element/fire").Effect!)));
    }

    [Fact]
    public void AChainJumpsToItsNearestTargetsOnly()
    {
        var design = Design(["element/fire", "shape/projectile", "trigger/arc"]);
        var arc = Part("trigger/arc");
        var radius = SpellImpactRules.RadiusFor(arc, design.Stages[0].Compile());
        var struck = Spawn(10.5f, 4.5f);
        // One more mob in reach than the chain has jumps, each farther than the last
        var others = Enumerable.Range(1, arc.Targets + 1)
            .Select(i => Spawn(10.5f, 4.5f + radius * i / (arc.Targets + 2f)))
            .ToArray();
        var before = others.Select(g => g.Health).ToArray();

        CastAt(struck.Position, design);

        for (var i = 0; i < others.Length; i++)
            Assert.Equal(i < arc.Targets ? Secondary(design) : 0, before[i] - others[i].Health);
    }

    [Fact]
    public void APayloadCastsTheNextStageFromTheLanding()
    {
        var design = Design(["element/fire", "shape/projectile", "trigger/conduit"], ["element/frost", "shape/aura"]);
        var radius = SpellImpactRules.RadiusFor(Part("shape/aura"), design.Stages[1].Compile());
        var struck = Spawn(4.5f + radius * 3f, 4.5f);
        var beside = Spawn(struck.Position.X, 4.5f + radius * 0.5f);
        var besideBefore = beside.Health;
        var burning = StatusEffectRegistry.Require(Part("element/fire").Effect!);
        var frostburn = StatusEffectRegistry.Require(Part("element/frost").Effect!);

        CastAt(struck.Position, design);

        // The frost aura is centered on the landing, far outside its radius from the caster
        Assert.True(struck.Effects.IsActive(burning));
        Assert.True(struck.Effects.IsActive(frostburn));
        Assert.True(beside.Effects.IsActive(frostburn));
        Assert.False(beside.Effects.IsActive(burning));
        Assert.Equal(Direct(design, 1), besideBefore - beside.Health);
    }

    [Fact]
    public void APayloadBoltPassesThroughTheMobItWasCastFrom()
    {
        var design = Design(["element/fire", "shape/projectile", "trigger/conduit"],
            ["element/frost", "shape/projectile"]);
        var struck = Spawn(9.5f, 4.5f);
        var next = Spawn(12.5f, 4.5f);
        var frostburn = StatusEffectRegistry.Require(Part("element/frost").Effect!);

        CastAt(struck.Position, design);

        Assert.False(struck.Effects.IsActive(frostburn));
        Assert.True(next.Effects.IsActive(frostburn));
    }

    private SpellFx[] Shown(SpellFxKind kind) => _world.World.SpellFx.Pending.Where(fx => fx.Kind == kind).ToArray();

    [Fact]
    public void AServerAnnouncesABoltAndItsLandingToEveryoneButTheCasterAndItsBurstToAll()
    {
        var design = Design(["element/fire", "shape/projectile", "trigger/burst"]);
        var struck = Spawn(10.5f, 4.5f);
        var caster = _world.Player.Context.PlayerId;
        Assert.NotEqual(0, caster);

        CastAt(struck.Position, design);

        var bolt = Assert.Single(Shown(SpellFxKind.Bolt));
        Assert.Equal(caster, bolt.ExceptPlayerId);
        Assert.True(bolt.Speed > 0f && bolt.Size > 0f);
        Assert.True(Vector3.Dot(bolt.To, Vector3.Normalize(struck.Position - bolt.From)) > 0.99f);
        var landing = Assert.Single(Shown(SpellFxKind.Impact));
        Assert.Equal(caster, landing.ExceptPlayerId);
        Assert.True(Vector3.Distance(landing.From, struck.Position) < 2f);
        // The caster's client predicted the bolt, never what it set off
        var burst = Assert.Single(Shown(SpellFxKind.Ring));
        Assert.Equal(0, burst.ExceptPlayerId);
        Assert.Equal(SpellImpactRules.RadiusFor(Part("trigger/burst"), design.Stages[0].Compile()), burst.Size);
    }

    [Fact]
    public void APayloadStageIsAnnouncedToTheCasterToo()
    {
        var design = Design(["element/fire", "shape/projectile", "trigger/conduit"],
            ["element/frost", "shape/projectile"]);
        var struck = Spawn(9.5f, 4.5f);
        Spawn(12.5f, 4.5f);
        var caster = _world.Player.Context.PlayerId;

        CastAt(struck.Position, design);

        var bolts = Shown(SpellFxKind.Bolt);
        Assert.Equal(2, bolts.Length);
        Assert.Equal(new[] { caster, 0 }, bolts.Select(b => b.ExceptPlayerId));
        Assert.Equal(new[] { caster, 0 }, Shown(SpellFxKind.Impact).Select(i => i.ExceptPlayerId));
        Assert.NotEqual(bolts[0].ColorSrgb, bolts[1].ColorSrgb);
    }

    [Fact]
    public void ABeamIsAnnouncedAsALaserGlowingByItsElementAndAChainJumpAsALine()
    {
        var design = Design(["element/fire", "shape/beam", "trigger/arc"]);
        var struck = Spawn(9.5f, 4.5f);
        var other = Spawn(9.5f, 6.5f);
        var caster = _world.Player.Context.PlayerId;

        CastAt(struck.Position, design);

        var beam = Assert.Single(Shown(SpellFxKind.Beam));
        Assert.Equal(caster, beam.ExceptPlayerId);
        Assert.Equal(SpellPartRegistry.Require(SpellPartKind.Element, "fire").Glow, beam.Size);
        var line = Assert.Single(Shown(SpellFxKind.Line));
        Assert.Equal(0, line.ExceptPlayerId);
        Assert.Equal(other.Position, line.To);
        Assert.Empty(Shown(SpellFxKind.Bolt));
    }

    [Fact]
    public void TheHitBudgetOnlyFallsAndEndsTheCast()
    {
        var run = new SpellRun(_world.Player.Context, Design(["element/fire", "shape/aura"]));
        var left = run.HitsLeft;
        Assert.True(left > 0);

        while (run.TakeHit())
        {
            Assert.Equal(left - 1, run.HitsLeft);
            left = run.HitsLeft;
        }

        Assert.Equal(0, run.HitsLeft);
        Assert.False(run.TakeHit());
        Assert.Equal(0, run.HitsLeft);
    }
}
