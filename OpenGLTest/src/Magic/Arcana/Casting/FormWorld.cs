using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting.Forces;
using VoxelEngine.Player;
using VoxelEngine.Status;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// The world as a form or a trait acts on it, authoritative and main thread only: the mobs and cells to test, the one
/// way to hurt a mob (<see cref="Hit"/>, which also runs the cast's traits) and to touch a cell (<see cref="Touch"/>),
/// the block reactions a trait may ask for, what is shown (<see cref="Show"/>, <see cref="Impact"/>) and the bodies
/// that fly on (<see cref="Launch"/>). Forms never hit a player and never write a cell themselves: a spell only
/// reacts with the world (burn plants, thaw ice, freeze water, shatter generated glass) through <see cref="React"/>
/// and <see cref="Shatter"/>, the status effects' own writer, which touches nothing a player built. The one player a
/// spell may hurt or move is its own caster, and only where its aspect says so (<see cref="HurtCaster"/>,
/// <see cref="DrawCaster"/>).
/// </summary>
internal sealed class FormWorld
{
    private readonly World _world;
    private readonly StatusEffectBlockWriter _blocks;
    private readonly Action<SpellBody> _launch;
    private readonly Func<IReadOnlyList<SpellBody>> _bodies;
    private readonly ConditionalWeakTable<PlayerContext, StrongBox<float>> _carry = new();
    private readonly ConditionalWeakTable<PlayerContext, Dictionary<string, double>> _clocks = new();
    private double _impactHeardAt = double.NegativeInfinity;

    internal FormWorld(World world, ChunkManager chunks, StatusEffectBlockWriter blocks, Action<SpellBody> launch,
        Func<IReadOnlyList<SpellBody>> bodies)
    {
        _world = world;
        _blocks = blocks;
        _launch = launch;
        _bodies = bodies;
        Chunks = chunks;
        Missiles = new MissileGrip(world);
    }

    /// <summary>The arrows and enemy spells in flight, as the forms turn them.</summary>
    public MissileGrip Missiles { get; }

    /// <summary>The loose item drops.</summary>
    public IReadOnlyList<ItemDrop> Drops => _world.Drops;

    /// <summary>The live spell bodies, oldest first.</summary>
    public IReadOnlyList<SpellBody> Bodies => _bodies();

    /// <summary>Steps what the world keeps for the forms between casts (the returned missiles).</summary>
    public void Update(float deltaTime) => Missiles.Update(deltaTime);

    /// <summary>The loaded cells.</summary>
    public ChunkManager Chunks { get; }

    /// <summary>Every mob.</summary>
    public IReadOnlyList<Mob> Mobs => _world.Mobs;

    /// <summary>The world's clock, in seconds.</summary>
    public double Now => _world.Now;

    /// <summary>The mobs a soak left wet.</summary>
    public WetMobs Wet { get; } = new();

    /// <summary>Sends <paramref name="body"/> on its way.</summary>
    public void Launch(SpellBody body) => _launch(body);

    /// <summary>Shows one effect here, or sends it to the players near it.</summary>
    public void Show(SpellFx fx) => _world.SpellFx.Emit(fx);

    /// <summary>
    /// Hurts <paramref name="mob"/> for <paramref name="damage"/> (the caster's blow, knocking it back by the cast's
    /// tuning) and then applies every trait of the cast to it. A held form's damage is a fraction a tick: it is
    /// carried per caster until it makes a whole point, so strength is never lost to rounding. Returns whether the
    /// traits ran (the mob is one a spell can hit).
    /// </summary>
    public bool Hit(FormCast cast, Mob mob, float damage, Vector3 from, Vector3 direction)
    {
        if (mob.IsDead || mob.IsDying || mob.IsAmbient) return false;
        damage *= DamageFactor(cast, mob);
        var whole = cast.Reading.Held ? Carried(cast.Caster, damage) : Math.Max(1, (int)MathF.Round(damage, MidpointRounding.AwayFromZero));
        if (whole > 0)
            _world.Strikes.StrikeMob(mob, whole, from, cast.Caster.Health,
                MobConfig.SlimePunchShoveSpeed * cast.Traits.Tuning.Knockback);
        cast.Traits.HitMob(cast, mob, from, direction);
        return true;
    }

    /// <summary>What a hit of <paramref name="cast"/> on <paramref name="mob"/> is multiplied by: an undead one takes
    /// what the tuning says (glow), and every meal the cast has eaten adds its share (devour).</summary>
    public static float DamageFactor(FormCast cast, Mob mob) => DamageFactor(cast.Traits.Tuning, cast.Meals, mob.IsUndead);

    /// <summary>What a hit is multiplied by under <paramref name="tuning"/> after <paramref name="meals"/> meals, on an
    /// <paramref name="undead"/> mob or not.</summary>
    public static float DamageFactor(in FormTuning tuning, int meals, bool undead)
    {
        var factor = undead ? tuning.UndeadDamage : 1f;
        if (tuning.Hunger > 0)
            factor *= 1f + FieldTraitsConfig.DevourPerMeal * tuning.Hunger * Math.Min(meals, FieldTraitsConfig.DevourMaxMeals);
        return factor;
    }

    /// <summary>Applies every trait of the cast to the cell <paramref name="cell"/> it touched.</summary>
    public void Touch(FormCast cast, Vector3 cell) => cast.Traits.TouchCell(cast, cell);

    /// <summary>A block reaction around <paramref name="cell"/>: what burning, freezing or thawing does to the cells
    /// that react to it by their own data (<see cref="StatusEffectBlockWriter"/>). Returns the cells changed.</summary>
    public int React(Vector3 cell, StatusEffectBlockAction actions) =>
        _blocks.ApplyAt(cell, SpellConfig.ImpactReachBlocks, actions);

    /// <summary>A landing at <paramref name="at"/>: the impact sound (at most one per gap) and the cast's impact
    /// sprite and sparks, <paramref name="size"/> blocks across.</summary>
    public void Impact(FormCast cast, Vector3 at, float size = 1f)
    {
        if (Now - _impactHeardAt >= SpellConfig.ImpactSoundGapSeconds)
        {
            _impactHeardAt = Now;
            _world.Sounds.PlayAt(SfxLibrary.SpellImpactGroup, at);
        }
        Show(SpellFx.Impact(at, cast.ColorSrgb) with { Sprite = cast.Sprite, Size = size });
    }

    /// <summary>Shatters the <c>shatters</c> block at <paramref name="cell"/> (glass, ice) where the world generated
    /// it; a player-placed one stays. Returns whether it broke.</summary>
    public bool Shatter(Vector3 cell) => _blocks.ApplyAt(cell, 0, StatusEffectBlockAction.Shatter) > 0;

    /// <summary>Whether the cell at <paramref name="cell"/> is one <see cref="Shatter"/> would break.</summary>
    public bool Shatters(Vector3 cell) =>
        Chunks.TryGetCell((int)MathF.Floor(cell.X), (int)MathF.Floor(cell.Y), (int)MathF.Floor(cell.Z), out var id, out _)
        && BlockType.ShattersById[id]
        && !Chunks.IsPlayerPlaced((int)MathF.Floor(cell.X), (int)MathF.Floor(cell.Y), (int)MathF.Floor(cell.Z));

    /// <summary>
    /// The form arrived at <paramref name="at"/> and ended there: its impact (<see cref="Impact"/>) and every trait's
    /// landing (<see cref="ISpellTrait.OnLand"/>). <paramref name="struck"/> says it hit a mob on its way or at its end;
    /// <paramref name="gathered"/> that it already drew things in itself.
    /// </summary>
    public void Land(FormCast cast, Vector3 at, float size, bool struck, bool gathered = false)
    {
        Impact(cast, at, size);
        cast.Traits.Land(cast, at, size, struck, gathered);
    }

    /// <summary>
    /// The caster of <paramref name="cast"/> as the mobs see it (the local camera, or a connected player), or null when
    /// it is not in play or no hit can reach it right now (creative, flying, dead).
    /// </summary>
    public IMobTarget? CasterTarget(FormCast cast)
    {
        IMobTarget? target = null;
        if (cast.Caster.Camera != null) target = _world.Camera;
        else
            foreach (var player in _world.ServerPlayers)
                if (ReferenceEquals(player.Context, cast.Caster)) target = player;
        return target == null || target.IsImmune || target.IsDead ? null : target;
    }

    /// <summary>The caster's spell turned on it (a starved maw): <paramref name="damage"/> off its own pool and a
    /// shove away from <paramref name="from"/>. Nothing when no hit can reach it.</summary>
    public void HurtCaster(FormCast cast, int damage, Vector3 from)
    {
        if (CasterTarget(cast) is not { } target || damage <= 0) return;
        var away = target.Eye - from;
        // The local camera's hit only shoves; its pool is the world's own, so it is billed here
        if (cast.Caster.Camera != null) cast.Caster.Health?.TakeDamage(damage, DamageSource.Mob, "their own hungry spell");
        target.TakeHit(cast.Caster.Camera != null ? 0 : damage, HitKind.Area, away with { Y = 0f }, 3f, 1f,
            "their own hungry spell");
    }

    /// <summary>Draws the caster toward <paramref name="point"/> (its own black hole) at <paramref name="speed"/>
    /// blocks a second, through the same knockback a blow gives. Nothing when no hit can reach it.</summary>
    public void DrawCaster(FormCast cast, Vector3 point, float speed)
    {
        if (CasterTarget(cast) is not { } target) return;
        var toward = point - target.Eye;
        target.TakeHit(0, HitKind.Area, toward with { Y = 0f }, speed, MathF.Max(0f, MathF.Sign(toward.Y)) * speed * 0.3f);
    }

    /// <summary>
    /// Whether <paramref name="gap"/> seconds have passed since the last time <paramref name="caster"/>'s
    /// <paramref name="clock"/> said so (true the first time); saying true restarts it. What paces something a held form
    /// does now and then rather than every tick (its echoes).
    /// </summary>
    public bool Due(PlayerContext caster, string clock, double gap)
    {
        var clocks = _clocks.GetOrCreateValue(caster);
        if (clocks.TryGetValue(clock, out var last) && Now - last < gap) return false;
        clocks[clock] = Now;
        return true;
    }

    /// <summary>Whether the cell holding <paramref name="point"/> is solid (an unloaded one counts as solid, so nothing
    /// flies into the unknown).</summary>
    public bool IsSolidAt(Vector3 point)
    {
        int x = (int)MathF.Floor(point.X), y = (int)MathF.Floor(point.Y), z = (int)MathF.Floor(point.Z);
        return !Chunks.TryGetCell(x, y, z, out var id, out var state) || BlockType.IsSolidCell(id, state);
    }

    /// <summary>
    /// The ground under <paramref name="point"/>: the top of the first solid cell at most <paramref name="depth"/> cells
    /// down from it, straight below; the point itself when it is inside a solid cell's column top or nothing is found.
    /// </summary>
    public Vector3 GroundUnder(Vector3 point, int depth)
    {
        var start = (int)MathF.Floor(point.Y);
        for (var dy = 0; dy <= depth; dy++)
        {
            var cell = point with { Y = start - dy + 0.5f };
            if (!IsSolidAt(cell)) continue;
            // Inside a wall or a floor already: the top of the solid run it stands in
            var top = start - dy;
            while (top < start + depth && IsSolidAt(point with { Y = top + 1.5f })) top++;
            return point with { Y = top + 1f };
        }
        return point;
    }

    /// <summary>Whether nothing solid stands between <paramref name="from"/> and <paramref name="to"/>.</summary>
    public bool ClearWay(Vector3 from, Vector3 to)
    {
        var way = to - from;
        var length = way.Length();
        if (length <= SpellConfig.ProjectileMaxStepBlocks) return true;
        return new SpellProjectile(from, way, SpellConfig.ProjectileSpeed, length - SpellConfig.ProjectileMaxStepBlocks)
            .Resolve(Chunks, null) != SpellFlight.HitCell;
    }

    // The whole points in what the caster's held form has dealt so far
    private int Carried(PlayerContext caster, float damage)
    {
        var box = _carry.GetOrCreateValue(caster);
        box.Value += MathF.Max(0f, damage);
        var whole = (int)MathF.Floor(box.Value);
        box.Value -= whole;
        return whole;
    }
}
