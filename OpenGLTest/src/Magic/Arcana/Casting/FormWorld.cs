using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Player;
using VoxelEngine.Status;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// The world as a form or a trait acts on it, authoritative and main thread only: the mobs and cells to test, the one
/// way to hurt a mob (<see cref="Hit"/>, which also runs the cast's traits) and to touch a cell (<see cref="Touch"/>),
/// the block reactions a trait may ask for, what is shown (<see cref="Show"/>, <see cref="Impact"/>) and the bodies
/// that fly on (<see cref="Launch"/>). Forms never hit a player and never write a cell themselves: a spell only
/// reacts with the world (burn plants, thaw ice, freeze water) through <see cref="React"/>, the status effects'
/// own writer, which touches nothing a player built.
/// </summary>
internal sealed class FormWorld
{
    private readonly World _world;
    private readonly StatusEffectBlockWriter _blocks;
    private readonly Action<SpellBody> _launch;
    private readonly ConditionalWeakTable<PlayerContext, StrongBox<float>> _carry = new();
    private double _impactHeardAt = double.NegativeInfinity;

    internal FormWorld(World world, ChunkManager chunks, StatusEffectBlockWriter blocks, Action<SpellBody> launch)
    {
        _world = world;
        _blocks = blocks;
        _launch = launch;
        Chunks = chunks;
    }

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
        var whole = cast.Reading.Held ? Carried(cast.Caster, damage) : Math.Max(1, (int)MathF.Round(damage, MidpointRounding.AwayFromZero));
        if (whole > 0)
            _world.Strikes.StrikeMob(mob, whole, from, cast.Caster.Health,
                MobConfig.SlimePunchShoveSpeed * cast.Traits.Tuning.Knockback);
        cast.Traits.HitMob(cast, mob, from, direction);
        return true;
    }

    /// <summary>Applies every trait of the cast to the cell <paramref name="cell"/> it touched.</summary>
    public void Touch(FormCast cast, Vector3 cell) => cast.Traits.TouchCell(cast, cell);

    /// <summary>A block reaction around <paramref name="cell"/>: what burning, freezing or thawing does to the cells
    /// that react to it by their own data (<see cref="StatusEffectBlockWriter"/>). Returns the cells changed.</summary>
    public int React(Vector3 cell, StatusEffectBlockAction actions) =>
        _blocks.ApplyAt(cell, SpellConfig.ImpactReachBlocks, actions);

    /// <summary>Puts out the block fires around <paramref name="cell"/> (water and frost do); returns how many.</summary>
    public int Douse(Vector3 cell)
    {
        const int reach = SpellConfig.ImpactReachBlocks;
        int x = MathUtils.FloorToInt(cell.X), y = MathUtils.FloorToInt(cell.Y), z = MathUtils.FloorToInt(cell.Z);
        return _world.Fires.Extinguish(x - reach, y - reach, z - reach, x + reach, y + reach, z + reach);
    }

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
