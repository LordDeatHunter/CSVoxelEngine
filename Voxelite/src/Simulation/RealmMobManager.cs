using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Loot;
using VoxelEngine.Entities;
using VoxelEngine.Particles;
using VoxelEngine.Simulation.SpawnBoosts;

namespace VoxelEngine.Simulation;

/// <summary>
/// What the realm mob managers (<see cref="HellMobManager"/>, <see cref="SkyMobManager"/>) share: the mob list
/// judged by the global <see cref="MobCaps"/>, the forced spawn, a client's death-on-removal and mirror clocks,
/// and the per-frame loop over the mobs (each chasing its noticed target, <see cref="Mob.PickTarget"/>, or
/// wandering; hazards; loot on death; the kind's attack; the shove off a player walking into it; the despawn by
/// distance or idleness), plus the one round-robin spawn timer. A subclass builds its kinds, lands their attacks
/// and runs its own ring search, or skips ring spawning altogether (a kind raised only by forced spawns).
/// Main thread only.
/// </summary>
public abstract class RealmMobManager<TMob> : IMobPopulation where TMob : RealmMob
{
    private readonly List<TMob> _mobs = [];
    private readonly List<ushort> _loot = [];
    private readonly SpawnTurnTimer _spawnTurn = new();

    /// <summary>Joins <paramref name="caps"/> (the world's), or caps itself alone when none is given (tests).</summary>
    protected RealmMobManager(MobCaps? caps)
    {
        Caps = caps ?? new MobCaps();
        Caps.Register(this);
    }

    /// <summary>The global caps every mob kind shares.</summary>
    protected MobCaps Caps { get; }

    /// <inheritdoc />
    public virtual bool IsWildlife => false;

    /// <inheritdoc />
    public virtual int LivingCritters => 0;

    /// <inheritdoc />
    public virtual int LivingUnderHostileCap => 0;

    /// <summary>Whether the cap this manager's ring spawns answer to has room: the hostile natural cap, or the
    /// wildlife budget for the animals' manager.</summary>
    protected virtual bool SpawnAllowed => Caps.AllowsNaturalSpawn;

    /// <summary>How fast the ring spawn timer runs (<see cref="MobCaps.SpawnHaste"/>, or the wildlife side's).</summary>
    protected virtual float SpawnHaste => Caps.SpawnHaste;

    /// <summary>Whether <paramref name="mob"/>, idle long and far from everybody, fades out
    /// (<see cref="Mob.ShouldIdleDespawn"/>). True for the hostile kinds; animals, idle by nature, stay.</summary>
    protected virtual bool DespawnsWhenIdle(TMob mob) => true;

    /// <summary>The index of the target <paramref name="mob"/> reacts to this frame, or -1: the shared notice and
    /// interest rule (<see cref="Mob.PickTarget"/>) by default.</summary>
    protected virtual int PickTarget(TMob mob, IReadOnlyList<IMobTarget> targets, float deltaTime, ChunkManager chunks) =>
        mob.PickTarget(targets, deltaTime, chunks);

    /// <summary>Every mob still drawn: the living ones plus any playing their death.</summary>
    public IReadOnlyList<TMob> Mobs => _mobs;

    /// <inheritdoc />
    public bool HasMinibossWithin(Vector3 at, float radius) => MobCaps.AnyMinibossWithin(_mobs, at, radius);

    /// <inheritdoc />
    public virtual int LivingWithin(Vector3 at, float radius) => MobCaps.CountLivingWithin(_mobs, at, radius);

    /// <inheritdoc />
    public int LivingBoosted
    {
        get
        {
            var count = 0;
            for (var i = 0; i < _mobs.Count; i++)
                if (_mobs[i] is { IsBoosted: true, IsDying: false }) count++;
            return count;
        }
    }

    /// <inheritdoc />
    public int LivingKept
    {
        get
        {
            var count = 0;
            for (var i = 0; i < _mobs.Count; i++)
                if (_mobs[i] is { IsKept: true, IsDying: false }) count++;
            return count;
        }
    }

    /// <summary>How many living mobs whose kind <paramref name="rule"/> boosts stand within its radius of
    /// <paramref name="at"/> (in 3D), boosted or not: what its headroom counts.</summary>
    public int LivingOfRuleWithin(SpawnBoostRule rule, Vector3 at)
    {
        var radiusSquared = rule.RadiusBlocks * rule.RadiusBlocks;
        var count = 0;
        for (var i = 0; i < _mobs.Count; i++)
        {
            var mob = _mobs[i];
            if (!mob.IsDying && rule.Boosts(mob.Type.Name) && Vector3.DistanceSquared(mob.Position, at) <= radiusSquared)
                count++;
        }
        return count;
    }

    /// <summary>Mobs that are alive (not yet dying), what the global caps count.</summary>
    public int LivingCount
    {
        get
        {
            var count = 0;
            for (var i = 0; i < _mobs.Count; i++)
                if (!_mobs[i].IsDying) count++;
            return count;
        }
    }

    /// <summary>Health the mobs took off every target together during the most recent update; each hit also
    /// reached its target through <see cref="IMobTarget.TakeHit"/>.</summary>
    public int DamageDealtThisFrame { get; private set; }

    /// <summary>
    /// Adds a mob of the named kind at an exact body-center position: a forced spawn (scenarios, save restores,
    /// a client's mirror, tests), which may pass the natural cap but never the hard cap. Null for an unknown or
    /// unregistered kind or a full hard cap. Its difficulty comes from the position.
    /// </summary>
    public TMob? Spawn(string kind, Vector3 position, bool spawnIn = true)
    {
        if (Caps.ForcedRoom <= 0) return null;
        var mob = Create(kind, position, spawnIn);
        return mob == null ? null : Track(mob);
    }

    /// <summary>Adds an already built <paramref name="mob"/> to the list (a subclass's own spawn, which has
    /// checked the caps itself) and returns it.</summary>
    protected TMob Track(TMob mob)
    {
        _mobs.Add(mob);
        return mob;
    }

    /// <summary>A new mob of the named kind, or null for a kind this manager does not run.</summary>
    protected abstract TMob? Create(string kind, Vector3 position, bool spawnIn);

    /// <summary>A client's network reconcile: the server no longer reports this mob, so it plays its
    /// death where it stands and is then dropped.</summary>
    public bool Remove(TMob mob)
    {
        if (!_mobs.Contains(mob)) return false;
        mob.BeginDying();
        return true;
    }

    /// <summary>Advances the death and spawn clocks of the mobs without simulating them (a client never
    /// ticks the AI), dropping the ones whose death is over, with their skin-colored burst.</summary>
    public void AnimateMirrors(float deltaTime, BlockDebrisSystem? debris = null)
    {
        for (var i = _mobs.Count - 1; i >= 0; i--)
        {
            if (!TickCarriedMirror(_mobs[i], deltaTime)) _mobs[i].AnimateMirror(deltaTime);
            if (!_mobs[i].IsRemovable) continue;
            if (debris != null) GroundDust.DeathPoof(_mobs[i], debris);
            _mobs.RemoveAt(i);
        }
    }

    /// <summary>
    /// The shared frame: resets <see cref="DamageDealtThisFrame"/>, then ticks every mob against
    /// <paramref name="targets"/>, rolls the loot of the dead, lands the kinds' attacks (<see cref="Attack"/>),
    /// lets a player shove a grounded one aside and fades out a mob no target keeps in play
    /// (<see cref="MobTargets.OutOfPlay"/> at <paramref name="despawnRadius"/>) or idle long and far off.
    /// </summary>
    protected void UpdateMobs(float deltaTime, ChunkManager chunks, DropManager drops,
        IReadOnlyList<IMobTarget> targets, BlockDebrisSystem? debris, float despawnRadius)
    {
        DamageDealtThisFrame = 0;
        FrameDelta = deltaTime;
        FrameChunks = chunks;
        for (var i = _mobs.Count - 1; i >= 0; i--)
        {
            var mob = _mobs[i];
            // A body something else moves (a ridden mount, which its rider steers) only lives and animates
            if (!TickCarried(mob, deltaTime))
            {
                var chased = PickTarget(mob, targets, deltaTime, chunks);
                mob.Update(deltaTime, chunks, chased >= 0 && !mob.IsDying ? targets[chased] : null,
                    chased < 0 ? WanderGoalOf(mob, targets, deltaTime, chunks) : null);
            }
            mob.UpdateHazards(deltaTime, chunks);

            if (mob.IsDying)
            {
                if (mob.IsRemovable)
                {
                    if (debris != null) GroundDust.DeathPoof(mob, debris);
                    _mobs.RemoveAt(i);
                }
                continue;
            }

            if (mob.IsDead)
            {
                OnDeath(mob);
                DropWorn(mob, drops);
                DropLoot(mob, drops);
                mob.BeginDying();
                continue;
            }

            Attack(mob, targets);
            ShoveOffTargets(mob, targets);

            // A kept one never fades: out of every target's play, or over a chunk that unloaded (it would fall through
            // air), it is set aside whole instead (Park)
            if (mob.IsKept)
            {
                if ((targets.Count > 0 && MobTargets.OutOfPlay(targets, mob.Position, despawnRadius)
                     || !GroundLoaded(mob, chunks)) && Park(mob))
                    _mobs.RemoveAt(i);
                continue;
            }

            // Out of every target's play, idle long and far off, or out of its hours: fades out, dropping nothing
            if (targets.Count > 0 && !StaysForever(mob) && (MobTargets.OutOfPlay(targets, mob.Position, despawnRadius)
                                      || (DespawnsWhenIdle(mob) && mob.ShouldIdleDespawn(targets))
                                      || IsOutOfHours(mob)))
            {
                OnDespawn(mob);
                mob.BeginDying();
            }
        }
    }

    // Whether the chunks holding the mob and the cell under its feet are loaded
    private static bool GroundLoaded(TMob mob, ChunkManager chunks)
    {
        var (x, y, z) = mob.Position.BlockCell();
        var (_, below, _) = (mob.Position - new Vector3(0f, mob.BodyHalfHeight + 0.5f, 0f)).BlockCell();
        return chunks.ChunkAt(x, y, z) != null && chunks.ChunkAt(x, below, z) != null;
    }

    /// <summary>A frame of <paramref name="mob"/> when something other than its AI moves it (a ridden mount): true when
    /// it was ticked so, and its AI is skipped. False by default.</summary>
    protected virtual bool TickCarried(TMob mob, float deltaTime) => false;

    /// <summary>A client's frame of a mirror this side moves itself (the mount its own player rides), in place of the
    /// glide toward the server's snapshots: true when it was ticked so. False by default.</summary>
    protected virtual bool TickCarriedMirror(TMob mob, float deltaTime) => false;

    /// <summary>Where <paramref name="mob"/> strolls this frame with nobody to react to: the shared wander rule by
    /// default (<see cref="Mob.WanderGoal"/>); a kept animal follows its owner instead.</summary>
    protected virtual Vector3? WanderGoalOf(TMob mob, IReadOnlyList<IMobTarget> targets, float deltaTime,
        ChunkManager chunks) =>
        mob.WanderGoal(targets.Count, deltaTime, chunks);

    /// <summary>Sets a kept <paramref name="mob"/> that left every target's play aside (its save data, to come back
    /// when a player is near again): true when it was, and it leaves the list without a death. False by default, which
    /// keeps it simulated where it is.</summary>
    protected virtual bool Park(TMob mob) => false;

    /// <summary>Whether a living <paramref name="mob"/> never fades out, however far every target is or however long
    /// it idles (a boss asleep in its arena). False by default.</summary>
    protected virtual bool StaysForever(TMob mob) => false;

    /// <summary>Where a dying <paramref name="mob"/>'s loot is dropped: where it is by default; a boss that dies over
    /// lava hands it to solid ground.</summary>
    protected virtual Vector3 LootPointOf(TMob mob) => mob.Position;

    /// <summary>Whether a killed <paramref name="mob"/> rolls its kind's loot: always, but for one a boss called up.</summary>
    protected virtual bool DropsLoot(TMob mob) => true;

    /// <summary>Called once for a mob that died, by any cause (never for one that fades out, <see cref="OnDespawn"/>), before
    /// it drops anything. Does nothing by default.</summary>
    protected virtual void OnDeath(TMob mob) { }

    /// <summary>Drops what a dying <paramref name="mob"/> wore (a saddle), before its loot. Nothing by default.</summary>
    protected virtual void DropWorn(TMob mob, DropManager drops) { }

    /// <summary>Whether a living mob is out of the hours it keeps (a night critter by day), so it fades out like a far
    /// one. Never by default.</summary>
    protected virtual bool IsOutOfHours(TMob mob) => false;

    /// <summary>Called once for a living mob that fades out for distance or idleness (never for a death), just
    /// before it starts dying. Does nothing by default.</summary>
    protected virtual void OnDespawn(TMob mob) { }

    /// <summary>Lands whatever attack <paramref name="mob"/>'s clip released this frame (at its timeline
    /// event), billing each hit through <see cref="Hit"/>.</summary>
    protected abstract void Attack(TMob mob, IReadOnlyList<IMobTarget> targets);

    /// <summary>The seconds of the frame <see cref="UpdateMobs"/> is running, for attacks that last longer than
    /// their impact event (a boss's fight clock).</summary>
    protected float FrameDelta { get; private set; }

    /// <summary>The world of the frame <see cref="UpdateMobs"/> is running, for attacks that ask it for more than a
    /// target.</summary>
    protected ChunkManager FrameChunks { get; private set; } = null!;

    /// <summary>How fast a player walking into a grounded <paramref name="mob"/> shoves it aside.</summary>
    protected abstract float ShoveSpeedOf(TMob mob);

    /// <summary>One <paramref name="kind"/> hit of <paramref name="damage"/> on <paramref name="target"/>, shoved
    /// horizontally away from <paramref name="from"/>, counted into <see cref="DamageDealtThisFrame"/> when it lands.
    /// Returns whether it landed (a raised guard can turn it, and nothing lands on a player no hit can hurt: a boss may fight
    /// one, but never harms them), so on-hit effects follow only a landed blow.</summary>
    protected bool Hit(IMobTarget target, int damage, HitKind kind, Vector3 from, float knockbackSpeed, float lift,
        string? attacker)
    {
        if (target.IsImmune) return false;
        var eye = target.Eye;
        if (!target.TakeHit(damage, kind, new Vector3(eye.X - from.X, 0f, eye.Z - from.Z), knockbackSpeed, lift, attacker))
            return false;
        DamageDealtThisFrame += damage;
        return true;
    }

    /// <summary>One blow of <paramref name="mob"/>'s own (a swing, a bite, a slam): <see cref="Hit"/> with its
    /// <paramref name="damage"/> raised for a champion (<see cref="Mob.DangerDamage"/>), shoved away from the mob and named
    /// by its label, and a landed blow carries a champion's trait (<see cref="RegionDanger.OnHit"/>). Returns whether it
    /// landed.</summary>
    protected bool Strike(Mob mob, IMobTarget target, int damage, HitKind kind, float knockbackSpeed, float lift)
    {
        if (!Hit(target, mob.DangerDamage(damage), kind, mob.Position, knockbackSpeed, lift, mob.LabelName)) return false;
        RegionDanger.OnHit(mob, target);
        return true;
    }

    /// <summary>
    /// The one shared spawn timer under the natural cap every mob kind shares: true once per
    /// <paramref name="intervalSeconds"/> (sooner the emptier the world is, <see cref="MobCaps.SpawnHaste"/>)
    /// while the cap allows, handing out the next target in turn (round-robin), whose surroundings the subclass
    /// then searches.
    /// </summary>
    protected bool TryTakeSpawnTurn(float deltaTime, IReadOnlyList<IMobTarget> targets, float intervalSeconds,
        out IMobTarget target) =>
        _spawnTurn.TryTake(deltaTime, targets, intervalSeconds, SpawnAllowed, SpawnHaste, out target);

    // Walking into a grounded realm mob is harmless: the player shoves it (a heavy one barely moves)
    private void ShoveOffTargets(TMob mob, IReadOnlyList<IMobTarget> targets)
    {
        if (!mob.IsGrounded) return;
        var speed = ShoveSpeedOf(mob);
        for (var t = 0; t < targets.Count; t++)
        {
            var eye = targets[t].Eye;
            if (!MobTargets.BodyTouches(eye, mob.Position, mob.BodyHalfExtent)) continue;
            mob.Shove(new Vector3(mob.Position.X - eye.X, 0f, mob.Position.Z - eye.Z), speed);
        }
    }

    private void DropLoot(TMob mob, DropManager drops)
    {
        if (mob.Type.LootTable == null || !DropsLoot(mob)) return;
        _loot.Clear();
        var (x, y, z) = mob.Position.BlockCell();
        var context = new LootContext(x, y, z, 0);
        mob.Type.LootTable.Roll(context, _loot);
        MobLoot.ChampionExtra(mob, mob.Type.LootTable, context, _loot);
        var at = LootPointOf(mob);
        drops.SpawnAllAt(_loot, at, MobLoot.RandomToss);
    }
}
