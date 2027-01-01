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
using VoxelEngine.WorldGen.Trees;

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
        Wards = new Self.SelfWards(this);
    }

    /// <summary>The arrows and enemy spells in flight, as the forms turn them.</summary>
    public MissileGrip Missiles { get; }

    /// <summary>The live spell bodies, oldest first.</summary>
    public IReadOnlyList<SpellBody> Bodies => _bodies();

    /// <summary>Steps what the world keeps for the forms between casts (the returned missiles, the self wards).</summary>
    public void Update(float deltaTime)
    {
        Missiles.Update(deltaTime);
        Wards.Update(deltaTime);
    }

    /// <summary>The loaded cells.</summary>
    public ChunkManager Chunks { get; }

    /// <summary>Every mob.</summary>
    public IReadOnlyList<Mob> Mobs => _world.Mobs;

    /// <summary>The world's clock, in seconds.</summary>
    public double Now => _world.Clock.Now;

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
        // A spell led by an effect the body is proof against does it nothing
        if (mob.ShrugsOff(cast.Traits.LeadingEffect))
        {
            _world.Strikes.Glance(mob, from, held: cast.Reading.Held);
            cast.Traits.HitMob(cast, mob, from, direction, 0f);
            return true;
        }
        damage *= DamageFactor(cast, mob);
        var whole = cast.Reading.Held ? Carried(cast.Caster, damage) : Math.Max(1, (int)MathF.Round(damage, MidpointRounding.AwayFromZero));
        if (whole > 0)
            _world.Strikes.StrikeMob(mob, whole, from, cast.Caster.Health,
                MobConfig.SlimePunchShoveSpeed * cast.Traits.Tuning.Knockback);
        cast.Traits.HitMob(cast, mob, from, direction, damage);
        return true;
    }

    /// <summary>What a hit of <paramref name="cast"/> on <paramref name="mob"/> is multiplied by: an undead one takes
    /// what the tuning says (glow), every meal the cast has eaten adds its share (devour), and a spell of water on a mob
    /// water hurts, or of frost on one weak to it, hits <see cref="MobConfig.WeaknessDamageFactor"/> times as hard.</summary>
    public static float DamageFactor(FormCast cast, Mob mob) =>
        DamageFactor(cast.Traits.Tuning, cast.Meals, mob.IsUndead) * WeaknessFactor(cast.Traits, mob);

    /// <summary>What a spell of <paramref name="traits"/> is multiplied by on <paramref name="mob"/> for the water or
    /// the frost in it.</summary>
    public static float WeaknessFactor(SpellTraits traits, Mob mob) =>
        (traits.Wets && mob.Harm.Water) || (mob.IsWeakToFrost && traits.Leaves(Mob.FrostEffect))
            ? MobConfig.WeaknessDamageFactor : 1f;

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
    public IMobTarget? CasterTarget(FormCast cast) => TargetOf(cast.Caster);

    /// <summary>
    /// <paramref name="player"/> as the mobs see it (the local camera, or a connected player), or null when it is not
    /// in play or no hit can reach it right now (creative, flying, dead).
    /// </summary>
    public IMobTarget? TargetOf(PlayerContext player)
    {
        IMobTarget? target = null;
        if (player.Camera != null) target = _world.Camera;
        else
            foreach (var connected in _world.ServerPlayers)
                if (ReferenceEquals(connected.Context, player)) target = connected;
        return target == null || target.IsImmune || target.IsDead ? null : target;
    }

    /// <summary>The players a self cast's wards watch over: the local one in singleplayer, each connected one on a
    /// server, each with its body as the mobs see it (null while no hit reaches it).</summary>
    public void Players(System.Collections.Generic.List<(PlayerContext Player, IMobTarget? Body)> into)
    {
        into.Clear();
        if (_world.IsServerMode)
        {
            foreach (var connected in _world.ServerPlayers) into.Add((connected.Context, TargetOf(connected.Context)));
            return;
        }
        var local = _world.LocalPlayer.LocalContext();
        into.Add((local, TargetOf(local)));
    }

    /// <summary>What watches the bodies a self cast warded (the still healing, the static crackle, the blows).</summary>
    public Self.SelfWards Wards { get; }

    /// <summary>
    /// Counts the wild plants (<see cref="Forms.MawBody.IsPlant"/>, no player placed) within <paramref name="reach"/>
    /// cells of <paramref name="feet"/>, at most <paramref name="max"/>; <paramref name="last"/> is the cell of the last
    /// one counted. Nothing is removed: a plant is grazed, never eaten away.
    /// </summary>
    public int PlantsNear(Vector3 feet, int reach, int max, out Vector3 last)
    {
        last = feet;
        var (cx, cy, cz) = feet.BlockCell();
        var count = 0;
        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            if (count >= max) return count;
            int x = cx + dx, y = cy + dy, z = cz + dz;
            if (!Chunks.TryGetCell(x, y, z, out var id, out _) || !Forms.MawBody.IsPlant(id)
                || Chunks.IsPlayerPlaced(x, y, z)) continue;
            last = new Vector3(x, y, z);
            count++;
        }
        return count;
    }

    /// <summary>The static crackle's answer to a blow: <paramref name="mob"/> takes <paramref name="damage"/> as the
    /// caster's blow, and an arc in <paramref name="colorSrgb"/> jumps to it from <paramref name="from"/>.</summary>
    public void Shock(PlayerContext caster, Mob mob, int damage, Vector3 from, Vector3 colorSrgb)
    {
        if (!Forms.FormTargets.IsTarget(mob)) return;
        _world.Strikes.StrikeMob(mob, damage, from, caster.Health, MobConfig.SlimePunchShoveSpeed);
        Show(SpellFx.Line(from, mob.Position + Vector3.UnitY * mob.BodyHalfHeight * 0.5f, colorSrgb));
        Sound(SfxLibrary.SpellImpactGroup, mob.Position);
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

    /// <summary>Whether the body whose eye is at <paramref name="eye"/> stands or swims in water (never lava or oil, which
    /// conduct nothing).</summary>
    public bool Wades(Vector3 eye) => PlayerBodyProbe.InWetFluid(eye, Chunks);

    /// <summary>Whether the cell <paramref name="point"/> lies in holds water (<see cref="BlockType.IsWater"/>).</summary>
    public bool InWater(Vector3 point)
    {
        var (x, y, z) = point.BlockCell();
        return Chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.IsWater(id);
    }

    /// <summary>Whether the cell <paramref name="point"/> lies in holds a fluid that cold turns solid
    /// (<see cref="BlockType.FreezesToId"/>: water and lava, never oil).</summary>
    public bool InFreezingFluid(Vector3 point)
    {
        var (x, y, z) = point.BlockCell();
        return Chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.FreezesToById[id] != 0;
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
    /// player placed goes by the status effects' own writer, with no fire (<see cref="StatusEffectBlockRule.Wilts"/>). Returns the cells changed.</summary>
    public int Wilt(Vector3 cell)
    {
        var (cx, cy, cz) = cell.BlockCell();
        var wilted = 0;
        for (var y = cy; y <= cy + 1; y++)
        for (var x = cx - 1; x <= cx + 1; x++)
        for (var z = cz - 1; z <= cz + 1; z++)
        {
            wilted += _blocks.ApplyAt(new Vector3(x, y, z), 0, StatusEffectBlockAction.Wilt, wildOnly: true);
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
        return _world.Trees.TryGrowTree(species.Name, x, y, z, steps: 1).Succeeded;
    }

    /// <summary>A pool or an effect of <paramref name="caster"/> changed between two status ticks: a server sends it now.</summary>
    internal void MarkStatus(PlayerContext caster)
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
