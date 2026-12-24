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
using VoxelEngine.WorldGen.Trees;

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
        cast.Traits.HitMob(cast, mob, from, direction, damage);
        return true;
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

    /// <summary>Whether nothing solid stands between <paramref name="from"/> and <paramref name="to"/>.</summary>
    public bool ClearWay(Vector3 from, Vector3 to)
    {
        var way = to - from;
        var length = way.Length();
        if (length <= SpellConfig.ProjectileMaxStepBlocks) return true;
        return new SpellProjectile(from, way, SpellConfig.ProjectileSpeed, length - SpellConfig.ProjectileMaxStepBlocks)
            .Resolve(Chunks, null) != SpellFlight.HitCell;
    }

    /// <summary>The item drops lying or flying about.</summary>
    public IReadOnlyList<ItemDrop> Drops => _world.Drops;

    /// <summary>The thrown items and arrows in flight.</summary>
    public IReadOnlyList<ThrownProjectile> Projectiles => _world.Projectiles;

    /// <summary>What paces the things a trait does at most now and then for one caster.</summary>
    public TraitGate Gate { get; } = new();

    /// <summary>Plays the sound <paramref name="group"/> at <paramref name="at"/> for everyone near.</summary>
    public void Sound(string group, Vector3 at) => _world.Sounds.PlayAt(group, at);

    /// <summary>Hurts <paramref name="mob"/> for whole <paramref name="damage"/> as the caster's blow with no
    /// knockback and no traits: what a wound that keeps bleeding deals.</summary>
    public void Wound(FormCast cast, Mob mob, int damage)
    {
        if (damage > 0 && !mob.IsDead && !mob.IsDying && !mob.IsAmbient)
            _world.Strikes.StrikeMob(mob, damage, mob.Position, cast.Caster.Health, 0f);
    }

    /// <summary>Gives <paramref name="caster"/> back <paramref name="amount"/> health; false when it took none.</summary>
    public bool Heal(PlayerContext caster, int amount)
    {
        if (caster.Health is not { } health || !health.Heal(amount)) return false;
        MarkStatus(caster);
        return true;
    }

    /// <summary>Hurts <paramref name="caster"/> with its own spell (never in creative), named
    /// <paramref name="deathMessage"/> if it kills.</summary>
    public void Backlash(PlayerContext caster, int amount, string deathMessage)
    {
        if (amount <= 0 || caster.IsCreative || caster.Health is not { IsDead: false } health) return;
        health.TakeDamage(amount, DamageSource.Magic, deathMessage);
        MarkStatus(caster);
    }

    /// <summary>Whether the body whose eye is at <paramref name="eye"/> stands or swims in a fluid.</summary>
    public bool Wades(Vector3 eye) => PlayerBodyProbe.InWater(eye, Chunks);

    /// <summary>Whether the cell <paramref name="point"/> lies in holds a fluid.</summary>
    public bool InFluid(Vector3 point)
    {
        var (x, y, z) = point.BlockCell();
        return Chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.IsFluid(id);
    }

    /// <summary>
    /// Grows what stands in <paramref name="cell"/> or on top of it by one stage: a crop that is not ripe through the
    /// state write every crop grows by, a sapling through the tree growth writer. Returns whether something grew.
    /// </summary>
    public bool Grow(Vector3 cell)
    {
        var (x, y, z) = cell.BlockCell();
        return GrowCell(x, y, z) || GrowCell(x, y + 1, z);
    }

    /// <summary>Wilts the wild plants in and around <paramref name="cell"/>: a plant rooted in the ground that no
    /// player placed is burned away by the status effects' own writer. Returns the cells changed.</summary>
    public int Wilt(Vector3 cell)
    {
        var (cx, cy, cz) = cell.BlockCell();
        var wilted = 0;
        for (var y = cy; y <= cy + 1; y++)
        for (var x = cx - 1; x <= cx + 1; x++)
        for (var z = cz - 1; z <= cz + 1; z++)
        {
            if (!Chunks.TryGetCell(x, y, z, out var id, out _) || BlockType.ById[id] is not { SwaysFromRoot: true }) continue;
            wilted += _blocks.ApplyAt(new Vector3(x, y, z), 0, StatusEffectBlockAction.Ignite, wildOnly: true);
        }
        return wilted;
    }

    private bool GrowCell(int x, int y, int z)
    {
        if (!Chunks.TryGetCell(x, y, z, out var id, out var state) || id == 0) return false;
        if (BlockType.ById[id]?.Harvest is { } harvest)
        {
            if (harvest.IsRipe(state)) return false;
            _world.Interactions.WriteCellState(new Vector3(x, y, z), harvest.Advance(state, 1));
            return true;
        }
        // Only a sapling: a spell never adds wood to a grown tree
        if (BlockType.IsSolid(id) || TreeSpeciesRegistry.ForBlock(id) is not { } species) return false;
        return _world.TryGrowTree(species.Name, x, y, z, steps: 1).Succeeded;
    }

    // A pool changed between two status ticks: a server sends it now
    private void MarkStatus(PlayerContext caster)
    {
        var players = _world.ServerPlayers;
        for (var i = 0; i < players.Count; i++)
            if (ReferenceEquals(players[i].Context, caster)) players[i].StatusDirty = true;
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
