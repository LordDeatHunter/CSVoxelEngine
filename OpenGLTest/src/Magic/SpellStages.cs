using System;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Spells;
using VoxelEngine.Entities;
using VoxelEngine.Player;
using VoxelEngine.Status;

namespace VoxelEngine.Magic;

/// <summary>
/// How one stage of a cast is delivered and what its landing sets off, authoritative and main thread only
/// (built by <see cref="SpellEffects"/>). <see cref="Deliver"/> reads the stage's shape
/// (<see cref="SpellPart.Delivery"/>): a projectile is handed to the launch callback to be flown, a beam is
/// the same bolt flown to its end at once, an aura hits every mob in its radius, and self applies to the
/// caster. Every landing runs the stage's trigger (<see cref="SpellPart.OnHit"/>): a burst and a chain hit
/// the mobs around it for <see cref="SpellImpactRules.SecondaryDamageFor"/>, a payload delivers the next
/// stage from the landing. Every mob hit draws on the cast's <see cref="SpellRun.TakeHit"/> budget and the
/// stages only ever go deeper, so no design runs away. Everything a stage shows is emitted as
/// <see cref="SpellFx"/> (drawn here, or sent by a server to the players near it); what the first stage
/// delivers is left out for the caster, whose own client predicted it.
/// </summary>
internal sealed class SpellStages
{
    private readonly World _world;
    private readonly ChunkManager _chunks;
    private readonly SpellBlockImpact _blocks;
    private readonly Action<SpellFx> _show;
    private readonly bool _serverMode;
    private readonly Action<SpellProjectile> _launch;
    private double _impactHeardAt = double.NegativeInfinity;

    internal SpellStages(World world, ChunkManager chunks, SpellBlockImpact blocks, Action<SpellFx> show,
        bool serverMode, Action<SpellProjectile> launch)
    {
        _world = world;
        _chunks = chunks;
        _blocks = blocks;
        _show = show;
        _serverMode = serverMode;
        _launch = launch;
    }

    /// <summary>
    /// Delivers stage <paramref name="stage"/> of <paramref name="run"/> from <paramref name="origin"/> along
    /// <paramref name="direction"/>. The first stage's origin is where the cast leaves the caster
    /// (<see cref="Tip.SpellAim"/>: the staff's tip, else just ahead of the eye); a payload stage's is where
    /// the stage before it landed, and <paramref name="ignore"/> is the mob it landed on, which a payload
    /// bolt passes through. A stage missing its element or shape does nothing.
    /// </summary>
    internal void Deliver(SpellRun run, int stage, Vector3 origin, Vector3 direction, Mob? ignore)
    {
        if (stage >= run.Design.Stages.Count) return;
        var recipe = run.Design.Stages[stage];
        var element = recipe.First(SpellPartKind.Element);
        var shape = recipe.First(SpellPartKind.Shape);
        if (element == null || shape == null) return;
        var stats = run.StatsOf(stage);

        switch (shape.Delivery)
        {
            case SpellDelivery.Self:
                DeliverSelf(run, stage, element, direction);
                break;
            case SpellDelivery.Aura:
                DeliverAura(run, stage, element, SpellImpactRules.RadiusFor(shape, stats),
                    stage == 0 ? BodyCenter(run.Caster) : origin);
                break;
            case SpellDelivery.Beam:
                var beam = NewBolt(run, stage, element, stats, origin, direction, ignore);
                var flight = beam.Resolve(_chunks, _world.Mobs);
                // A held channel's laser is the channel's own, drawn every frame from the caster's staff
                // (ChannelBeams); any other beam flashes once
                if (stage > 0 || !run.Caster.Channel.IsHeld)
                    _show(SpellFx.Beam(beam.Origin, beam.Position, beam.SparkColor, element.Glow, Predicted(run, stage)));
                Land(beam, flight);
                break;
            default:
                var bolt = NewBolt(run, stage, element, stats, origin, direction, ignore);
                _launch(bolt);
                // A world that draws frames trails the real bolt; a server's players fly a copy of it, from the
                // caster's drawn staff when it left the tip
                if (_serverMode)
                    _show(SpellFx.Bolt(bolt.Origin, bolt.Direction, bolt.Velocity.Length(), bolt.Range, bolt.SparkColor,
                        Predicted(run, stage), stage == 0 && run.LeavesTip ? run.Caster.PlayerId : 0));
                break;
        }
    }

    /// <summary>
    /// Lands a bolt (or a resolved beam) of a run: a direct hit on a mob or the element's impacts on a
    /// cell, the impact sound and sparks, then the stage's trigger. A spent bolt does nothing.
    /// </summary>
    internal void Land(SpellProjectile bolt, SpellFlight flight)
    {
        if (flight is SpellFlight.Spent or SpellFlight.Flying || bolt.Run is not { } run || bolt.Element is not { } element)
            return;
        var stats = run.StatsOf(bolt.Stage);
        var normal = Vector3.Zero;
        if (flight == SpellFlight.HitMob)
        {
            Hit(run, element, stats, bolt.HitMob!, SpellImpactRules.DamageFor(stats), bolt.Origin);
        }
        else
        {
            normal = bolt.ImpactNormal;
            _blocks.ApplyAt(element, bolt.ImpactCell, normal);
        }

        // One impact sound per gap, so a volley landing together or a held beam does not stack clips; a server
        // sends it to the players near it except the caster, whose client heard its own preview land
        if (_world.Clock.Now - _impactHeardAt >= SpellConfig.ImpactSoundGapSeconds)
        {
            _impactHeardAt = _world.Clock.Now;
            _world.Sounds.PlayAt(SfxLibrary.SpellImpactGroup, bolt.Position, run.Caster.PlayerId);
        }
        _show(SpellFx.Impact(bolt.Position, bolt.SparkColor, Predicted(run, bolt.Stage)));

        OnHit(run, bolt.Stage, bolt.Position, bolt.HitMob, bolt.Direction, normal);
    }

    private SpellProjectile NewBolt(SpellRun run, int stage, SpellPart element, SpellStats stats, Vector3 origin,
        Vector3 direction, Mob? ignore) =>
        new(run.Caster, element, stats, origin, direction, 0f)
        {
            Run = run, Stage = stage, Ignore = ignore, SparkColor = SpellSparks.ColorOf(element),
        };

    // The element on the caster and around its feet; the trigger then fires from the caster's body
    private void DeliverSelf(SpellRun run, int stage, SpellPart element, Vector3 direction)
    {
        ApplyToCaster(run.Caster, element, run.StatsOf(stage).EffectFactor);
        _blocks.ApplyAtFeet(element, Feet(run.Caster));
        OnHit(run, stage, BodyCenter(run.Caster), null, direction, Vector3.Zero);
    }

    // Every mob in the radius takes the stage's direct hit, nearest first, and each of those landings runs the trigger
    private void DeliverAura(SpellRun run, int stage, SpellPart element, float radius, Vector3 center)
    {
        _blocks.ApplyAround(element, center, radius);
        _show(SpellFx.Ring(center, radius, SpellSparks.ColorOf(element), Predicted(run, stage)));

        var stats = run.StatsOf(stage);
        var damage = SpellImpactRules.DamageFor(stats);
        foreach (var mob in SpellTargeting.Within(_world.Mobs, center, radius))
        {
            if (!Hit(run, element, stats, mob, damage, center)) return;
            OnHit(run, stage, mob.Position, mob, DirectionTo(center, mob.Position, Vector3.UnitY), Vector3.Zero);
        }
    }

    // What the stage's trigger does at a landing on hitMob (null for a cell or the caster) that came in along direction
    private void OnHit(SpellRun run, int stage, Vector3 point, Mob? hitMob, Vector3 direction, Vector3 normal)
    {
        var recipe = run.Design.Stages[stage];
        var trigger = recipe.First(SpellPartKind.Trigger);
        var element = recipe.First(SpellPartKind.Element);
        if (trigger == null || element == null) return;
        var stats = run.StatsOf(stage);
        var color = SpellSparks.ColorOf(element);

        switch (trigger.OnHit)
        {
            case SpellOnHit.Burst:
            {
                var radius = SpellImpactRules.RadiusFor(trigger, stats);
                _blocks.ApplyAround(element, point, radius);
                _show(SpellFx.Ring(point, radius, color));
                foreach (var mob in SpellTargeting.Within(_world.Mobs, point, radius, hitMob))
                    if (!Hit(run, element, stats, mob, SpellImpactRules.SecondaryDamageFor(stats), point)) return;
                break;
            }
            case SpellOnHit.Chain:
            {
                var reached = SpellTargeting.Within(_world.Mobs, point, SpellImpactRules.RadiusFor(trigger, stats),
                    hitMob, trigger.Targets + stats.ExtraTargets);
                foreach (var mob in reached)
                {
                    if (!Hit(run, element, stats, mob, SpellImpactRules.SecondaryDamageFor(stats), point)) return;
                    _show(SpellFx.Line(point, mob.Position, color));
                }
                break;
            }
            case SpellOnHit.Payload:
            {
                // Off the face it landed on, aimed at the nearest other mob, else onward (bounced off a cell)
                var start = point + normal * SpellConfig.PayloadLiftBlocks;
                var seen = SpellTargeting.Within(_world.Mobs, start, SpellConfig.PayloadSeekBlocks, hitMob, 1);
                var onward = normal == Vector3.Zero ? direction : Vector3.Reflect(direction, normal);
                var aim = seen.Count > 0 ? DirectionTo(start, seen[0].Position, onward) : onward;
                Deliver(run, stage + 1, start, aim, hitMob);
                break;
            }
        }
    }

    // One mob hit of the cast: the strike and the element's status effect, lasting by the stage's effect factor;
    // false, doing nothing, once the budget is spent
    private bool Hit(SpellRun run, SpellPart element, SpellStats stats, Mob mob, int damage, Vector3 from)
    {
        if (!run.TakeHit()) return false;
        if (mob.ShrugsOff(element.Effect))
        {
            _world.Strikes.Glance(mob, from, held: stats.Channeled);
            return true;
        }
        if (mob.IsWeakToFrost && element.Effect == Mob.FrostEffect)
            damage = (int)MathF.Round(damage * MobConfig.WeaknessDamageFactor);
        _world.Strikes.StrikeMob(mob, damage, from, run.Caster.Health);
        if (element.Effect != null)
            StatusEffects.Apply(mob, element.Effect, stats.EffectFactor);
        return true;
    }

    // The caster as the immune-aware target it is: the local camera, a server's connected player, or
    // failing both its own pool with creative as the immunity
    private void ApplyToCaster(PlayerContext caster, SpellPart element, float durationScale)
    {
        var effect = element.Effect;
        if (effect == null) return;
        if (caster.Camera != null)
        {
            StatusEffects.Apply((IMobTarget)caster.Camera, effect, durationScale);
            return;
        }
        var players = _world.ServerPlayers;
        for (var i = 0; i < players.Count; i++)
        {
            if (!ReferenceEquals(players[i].Context, caster)) continue;
            StatusEffects.Apply(players[i], effect, durationScale);
            return;
        }
        if (caster.Health != null)
            StatusEffects.Apply(caster.Health, caster.IsCreative, effect, durationScale);
    }

    // Who already saw what stage delivers: the caster's own client predicts the first stage of its cast
    private static int Predicted(SpellRun run, int stage) => stage == 0 ? run.Caster.PlayerId : 0;

    private static Vector3 Feet(PlayerContext caster) => caster.Eye - new Vector3(0f, Camera.EyeHeight, 0f);

    private static Vector3 BodyCenter(PlayerContext caster) => caster.Eye - new Vector3(0f, Camera.EyeHeight * 0.5f, 0f);

    private static Vector3 DirectionTo(Vector3 from, Vector3 to, Vector3 fallback)
    {
        var delta = to - from;
        return delta.LengthSquared() < 1e-8f ? fallback : Vector3.Normalize(delta);
    }
}
