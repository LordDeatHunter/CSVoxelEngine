using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Loot;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Caves;

namespace VoxelEngine.Simulation;

/// <summary>
/// Owns the live slimes: ticks their hop AI and physics, shoves the ones a player walks into,
/// bills contact damage while they are airborne, rolls death loot, and spawns new ones on dry
/// forest surface in a ring around a player. Every rule runs against a list of
/// <see cref="IMobTarget"/>s (the local camera, or a server's connected players), each slime
/// chasing its nearest one. A slime a hit took across its half line splits into smaller ones
/// here, in the authoritative simulation only (a client merely mirrors). Every spawn is judged by
/// the global <see cref="MobCaps"/> it shares with the other mob kinds. Main thread only.
/// </summary>
public sealed class SlimeManager : IMobPopulation
{
    // Blocks a split child's body is kept inside its parent's, so rounding never sinks it into a block.
    private const float SplitInset = 0.01f;

    private readonly EntityType _type;
    private readonly MobCaps _caps;
    private readonly List<Slime> _slimes = [];
    private readonly List<ushort> _loot = [];
    // Reused by MergeTouching so a frame with merges allocates nothing once warm
    private readonly HashSet<Slime> _mergeUsed = [];
    private readonly List<(Slime A, Slime B, Vector3 Center, int Size)> _merges = [];
    // The camera overload's one-element target list, reused so it allocates nothing per frame.
    private readonly List<IMobTarget> _singleTarget = new(1);
    private float _spawnTimer;
    private int _spawnCursor;

    /// <summary>Joins <paramref name="caps"/> (the world's, shared with every other mob kind), or
    /// caps itself alone when none is given (tests, previews).</summary>
    public SlimeManager(EntityType type, MobCaps? caps = null)
    {
        _type = type;
        _caps = caps ?? new MobCaps();
        _caps.Register(this);
    }

    /// <summary>Plays a sound group at a position (set by <c>World</c> where the slimes are simulated: singleplayer,
    /// and a server, which sends it to the players near it); a slime's hop and landing call it with their groups at
    /// the slime. Null on a client, whose mirrors hear the server's.</summary>
    public Action<string, Vector3>? PlaySound { get; set; }

    /// <summary>Every slime still drawn: the living ones plus any playing their death
    /// (<see cref="Mob.IsDying"/>), which are no longer targets and do not count toward the cap.</summary>
    public IReadOnlyList<Slime> Slimes => _slimes;

    /// <inheritdoc />
    public int LivingWithin(Vector3 at, float radius) => MobCaps.CountLivingWithin(_slimes, at, radius);

    /// <summary>Slimes that are alive (not yet dying), what the global caps count.</summary>
    public int LivingCount
    {
        get
        {
            var count = 0;
            for (var i = 0; i < _slimes.Count; i++)
                if (!_slimes[i].IsDying) count++;
            return count;
        }
    }

    /// <summary>A client's network reconcile: the server no longer reports this slime, so it plays
    /// its death where it stands and is then dropped.</summary>
    public bool Remove(Slime slime)
    {
        if (!_slimes.Contains(slime)) return false;
        slime.BeginDying();
        return true;
    }

    /// <summary>Advances the death and spawn clocks of the slimes without simulating them (a
    /// client never ticks the AI), dropping the ones whose death is over. A dying slime spills gel
    /// as it flattens (<paramref name="debris"/>, null when nothing draws it).</summary>
    public void AnimateMirrors(float deltaTime, BlockDebrisSystem? debris = null)
    {
        for (var i = _slimes.Count - 1; i >= 0; i--)
        {
            _slimes[i].AnimateMirror(deltaTime);
            Melt(_slimes[i], debris);
            if (!_slimes[i].IsRemovable) continue;
            _slimes.RemoveAt(i);
        }
    }

    /// <summary>Health the slimes took off every target together during the most recent
    /// <c>Update</c>; each hit also reached its target through <see cref="IMobTarget.TakeHit"/>.
    /// The singleplayer caller applies it to its <see cref="PlayerHealth"/> and shakes.</summary>
    public int DamageDealtThisFrame { get; private set; }

    /// <summary>
    /// Adds a slime at an exact body-center position: a forced spawn (scenarios, save restores, a
    /// client's mirror, tests), which may go past the natural cap but never the hard cap. Null, and
    /// nothing added, once the hard cap is full. The ring spawner adds through here too, after its
    /// own natural-cap check. <paramref name="size"/> is clamped into the slime sizes.
    /// </summary>
    public Slime? Spawn(Vector3 position, int size = SlimeSize.Min)
    {
        if (_caps.ForcedRoom <= 0) return null;
        var slime = new Slime(_type, position, size);
        slime.Hopped += () => PlaySound?.Invoke(SfxLibrary.SlimeJumpGroup, slime.Position);
        slime.Landed += () => PlaySound?.Invoke(SfxLibrary.SlimeLandGroup, slime.Position);
        _slimes.Add(slime);
        return slime;
    }

    /// <summary>Ticks the slimes against the one local player (singleplayer and the tests); see
    /// <see cref="Update(float, ChunkManager, DropManager, IReadOnlyList{IMobTarget}, float, BlockDebrisSystem)"/>.</summary>
    public void Update(float deltaTime, ChunkManager chunks, DropManager drops, Camera camera, float night = 0f,
        BlockDebrisSystem? debris = null)
    {
        if (camera == null)
        {
            DamageDealtThisFrame = 0;
            return;
        }

        _singleTarget.Clear();
        _singleTarget.Add(camera);
        Update(deltaTime, chunks, drops, _singleTarget, night, debris);
    }

    /// <summary>
    /// Ticks every slime against <paramref name="targets"/>: each hops at its nearest target
    /// (<see cref="MobTargets.Nearest"/>), an airborne touch hurts whichever non-immune target it
    /// touches (<see cref="IMobTarget.TakeHit"/>, also summed into <see cref="DamageDealtThisFrame"/>),
    /// a grounded touch is shoved off by that target, a slime past the despawn radius of every
    /// target is culled, and the spawn ring cycles over the targets under the one shared cap and
    /// timer. With no targets nothing chases, despawns or spawns. <paramref name="night"/> is the
    /// lighting clock's <see cref="DayCycle.NightFactor"/>, which the ring spawn's size roll reads.
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, DropManager drops, IReadOnlyList<IMobTarget> targets,
        float night = 0f, BlockDebrisSystem? debris = null)
    {
        DamageDealtThisFrame = 0;
        if (chunks == null || targets == null) return;

        for (var i = _slimes.Count - 1; i >= 0; i--)
        {
            var slime = _slimes[i];
            // Its noticed target while it keeps interest (Mob.PickTarget), else a wander goal
            var chased = slime.PickTarget(targets, deltaTime, chunks);
            slime.Update(deltaTime, chunks,
                chased >= 0 && !slime.IsDying ? targets[chased].Eye : slime.WanderGoal(targets.Count, deltaTime));
            slime.UpdateHazards(deltaTime, chunks);

            if (slime.IsDying)
            {
                Melt(slime, debris);
                if (slime.IsRemovable) _slimes.RemoveAt(i);
                continue;
            }

            // A hit since the last update crossed the half line: the slime survived it, so its
            // children spawn even if a later hit killed it before this update. They are appended
            // past i, so this backward walk does not tick them until the next update.
            if (slime.TakeSplit())
                Split(slime);

            if (slime.IsDead)
            {
                DropLoot(slime, drops);
                slime.BeginDying();
                continue;
            }

            for (var t = 0; t < targets.Count; t++)
            {
                var target = targets[t];
                var eye = target.Eye;
                if (!MobTargets.BodyTouches(eye, slime.Position, slime.BodyHalfExtent)) continue;

                if (!target.IsImmune && slime.CanDealContactDamage)
                {
                    slime.NotifyContactDamage();
                    var damage = slime.DangerDamage(slime.ContactDamage);
                    var away = new Vector3(eye.X - slime.Position.X, 0f, eye.Z - slime.Position.Z);
                    if (target.TakeHit(damage, HitKind.Melee, away, MobConfig.SlimeKnockbackSpeed,
                            MobConfig.SlimeKnockbackLift, slime.LabelName))
                    {
                        DamageDealtThisFrame += damage;
                        PlaySound?.Invoke(SfxLibrary.SlimeSlapGroup, slime.Position);
                        RegionDanger.OnHit(slime, target);
                    }
                }
                else if (slime.IsGrounded)
                {
                    // Grounded contact is harmless: the player shoves the slime off instead.
                    var away = new Vector3(slime.Position.X - eye.X, 0f, slime.Position.Z - eye.Z);
                    slime.Shove(away, MobConfig.SlimeShoveSpeed);
                }
            }

            // Past every target's despawn radius, or idle long and far off: fades out through the
            // death pose, dropping nothing
            if (targets.Count > 0 && (MobTargets.OutOfPlay(targets, slime.Position, MobConfig.SlimeDespawnRadiusBlocks)
                                      || slime.ShouldIdleDespawn(targets)))
                slime.BeginDying();
        }

        MergeTouching(chunks);
        UpdateSpawning(deltaTime, chunks, targets, night);
    }

    // Two touching slimes of one size merge into one of the next (SlimeMerge, the split's inverse):
    // both vanish without loot and the merged slime pops in midway, carrying the pair's share of
    // health. Each slime merges at most once an update, and only where the larger body fits. The two
    // leave before the forced spawn, so the hard cap always has room for the one that replaces them.
    private void MergeTouching(ChunkManager chunks)
    {
        _mergeUsed.Clear();
        _merges.Clear();
        for (var i = 0; i < _slimes.Count; i++)
        {
            var a = _slimes[i];
            if (_mergeUsed.Contains(a) || !SlimeMerge.IsReady(a)) continue;
            for (var j = i + 1; j < _slimes.Count; j++)
            {
                var b = _slimes[j];
                if (_mergeUsed.Contains(b) || !SlimeMerge.CanMerge(a, b)) continue;
                var size = SlimeMerge.MergedSize(a.Size);
                var center = SlimeMerge.MergedCenter(a, b, size);
                if (Slime.IsColliding(center, Slime.HalfExtentFor(size), chunks)) continue;
                _mergeUsed.Add(a);
                _mergeUsed.Add(b);
                _merges.Add((a, b, center, size));
                break;
            }
        }

        foreach (var (a, b, center, size) in _merges)
        {
            _slimes.Remove(a);
            _slimes.Remove(b);
            Spawn(center, size)?.RestoreState(
                SlimeMerge.MergedHealth(a.Health, a.MaxHealth, b.Health, b.MaxHealth, SlimeSize.Health(_type.MaxHealth, size)),
                a.Facing, (a.Velocity + b.Velocity) * 0.5f);
        }
    }

    // The children of a split: the next smaller size, each spawned inside the parent's body (which
    // stood clear of every block) resting on its feet and shoved outward along its own spoke. They
    // are forced spawns, so only as many as the hard cap still has room for, and none at the cap.
    private void Split(Slime parent)
    {
        var count = Math.Min(MobConfig.SlimeSplitChildren, _caps.ForcedRoom);
        if (count <= 0) return;

        var childSize = SlimeSize.ChildSize(parent.Size);
        var childHalf = Slime.HalfExtentFor(childSize);
        // How far a child's center may sit from the parent's while its body stays inside the
        // parent's, kept a hair inside on every side so float rounding never pushes a child's face
        // into the floor or a wall the parent was resting flush against
        var reach = MathF.Max(0f, parent.BodyHalfExtent - childHalf - SplitInset);
        var feetY = parent.Position.Y - parent.BodyHalfHeight + SplitInset;
        var start = Random.Shared.NextSingle() * MathF.Tau;
        for (var k = 0; k < count; k++)
        {
            var angle = start + k * MathF.Tau / count;
            var spoke = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
            var center = new Vector3(parent.Position.X + spoke.X * reach, feetY + childHalf,
                parent.Position.Z + spoke.Z * reach);
            Spawn(center, childSize)?.Pop(spoke, MobConfig.SlimeSplitShoveSpeed,
                MobConfig.SlimeSplitLift);
        }
    }

    // A larger slime rolls its kind's loot table once per LootRolls, so its yield grows with it.
    private void DropLoot(Slime slime, DropManager drops)
    {
        if (_type.LootTable == null) return;

        _loot.Clear();
        var (lootX, lootY, lootZ) = slime.Position.BlockCell();
        var context = new LootContext(lootX, lootY, lootZ, 0);
        for (var roll = 0; roll < slime.LootRolls; roll++)
            _type.LootTable.Roll(context, _loot);
        MobLoot.ChampionExtra(slime, _type.LootTable, context, _loot);

        // Each kind arcs out of the body as one pile (MobLoot) rather than appearing at its feet
        drops.SpawnAllAt(_loot, slime.Position, MobLoot.RandomToss);
    }

    // One shared timer, under the natural cap every mob kind shares; each expiry tries the ring
    // round the next target in turn.
    private void UpdateSpawning(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, float night)
    {
        if (!_caps.AllowsNaturalSpawn) return;

        _spawnTimer += deltaTime * _caps.SpawnHaste;
        var interval = MathUtils.Lerp(MobConfig.SlimeSpawnIntervalDaySeconds, MobConfig.SlimeSpawnIntervalSeconds, night);
        if (_spawnTimer < interval) return;
        _spawnTimer = 0f;

        if (targets.Count == 0) return;
        var index = _spawnCursor % targets.Count;
        _spawnCursor = index + 1;

        if (TryFindSpawn(chunks, SpawnOrigin.Of(targets[index]), night, Random.Shared.NextSingle(), out var position,
                out var size)
            && _caps.AllowsNaturalSpawnAt(position))
            Spawn(position, size)?.ApplyRegionDanger(Random.Shared);
    }

    /// <summary>The smallest slime's spawn ring (a size roll that never grows); see
    /// <see cref="TryFindSpawn(ChunkManager, SpawnOrigin, float, float, out Vector3, out int)"/>.</summary>
    internal static bool TryFindSpawn(ChunkManager chunks, SpawnOrigin origin, out Vector3 position) =>
        TryFindSpawn(chunks, origin, 0f, 1f, out position, out _);

    /// <summary>
    /// The slime's spawn ring through <see cref="MobSpawner.TryFindSurfaceSpawn"/> and, for cave
    /// slimes, <see cref="MobSpawner.TryFindCaveSpawn"/>: a player standing underground
    /// (<see cref="SlimeSize.IsUnderground"/> at its feet) is searched for a dark cave floor first, one
    /// on the surface for surface ground first, each falling back to the other. The size comes
    /// from <see cref="SlimeSize.Roll"/> with <paramref name="night"/>, whether the ground cell is
    /// below its column's surface (<see cref="SlimeSize.IsUnderground"/>) and
    /// <paramref name="sizeRoll"/> (uniform in [0, 1)), and <paramref name="position"/> is that
    /// size's body center resting on the found ground cell. The ring only cleared the two cells above
    /// one ground cell, so a larger body that would overlap a solid cell beside them steps down a
    /// size at a time until it fits; the smallest body sits inside that column and always does.
    /// </summary>
    internal static bool TryFindSpawn(ChunkManager chunks, SpawnOrigin origin, float night, float sizeRoll,
        out Vector3 position, out int size)
    {
        int x, groundY, z;
        var found = MobSpawner.TargetUnderground(chunks, origin.Eye)
            ? TryFindCave(chunks, origin, out x, out groundY, out z)
              || TryFindSurface(chunks, origin, out x, out groundY, out z)
            : TryFindSurface(chunks, origin, out x, out groundY, out z)
              || TryFindCave(chunks, origin, out x, out groundY, out z);
        if (!found)
        {
            position = default;
            size = SlimeSize.Min;
            return false;
        }

        var column = chunks.WorldSource.GetColumn(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(z));
        var surface = column.Heights[VoxelCoords.ColumnIndex(VoxelCoords.WorldToLocal(x), VoxelCoords.WorldToLocal(z))];
        size = SlimeSize.Roll(night, SlimeSize.IsUnderground(groundY, surface), sizeRoll);

        while (true)
        {
            var half = Slime.HalfExtentFor(size);
            position = new Vector3(x + 0.5f, MobSpawner.StandingCenterY(groundY, half), z + 0.5f);
            if (size <= SlimeSize.Min || !Slime.IsColliding(position, half, chunks))
                return true;
            size--;
        }
    }

    private static bool TryFindSurface(ChunkManager chunks, SpawnOrigin origin, out int x, out int groundY, out int z) =>
        MobSpawner.TryFindSurfaceSpawn(chunks, origin,
            MobConfig.SlimeSpawnMinRadiusBlocks, MobConfig.SlimeSpawnMaxRadiusBlocks,
            MobConfig.SlimeSpawnTries, out x, out groundY, out z);

    // Cave slimes keep out of the magma deep (CaveSpawnRules.SlimeMask)
    private static readonly CaveSpawnSearch CaveSearch = new(
        MobConfig.SlimeSpawnMinRadiusBlocks, MobConfig.SlimeSpawnMaxRadiusBlocks,
        MobConfig.SlimeCaveSpawnTries, MobConfig.SlimeCaveSearchHalfHeight,
        MobConfig.SlimeCaveScanDepth, MobConfig.SlimeCaveMaxSkyLight,
        MobConfig.MobSpawnBlockLightLimit, CaveSpawnRules.SlimeMask);

    private static bool TryFindCave(ChunkManager chunks, SpawnOrigin origin, out int x, out int groundY, out int z) =>
        MobSpawner.TryFindCaveSpawn(chunks, origin, CaveSearch, null, out x, out groundY, out z, out _);

    private static void Melt(Slime slime, BlockDebrisSystem? debris)
    {
        if (debris == null || !slime.TryMelt() || slime.Type.BloodColor is not { } color) return;
        var size = slime.BodyHalfExtent * JuiceConfig.SlimePoolDropSize * 2f;
        var feet = slime.Position - Vector3.UnitY * (slime.BodyHalfHeight - size);
        // A slow central spill coalesces beneath the body. Smaller drops escape the perimeter.
        debris.Gore(feet, Vector3.Zero, color, JuiceConfig.GoreSpillCount, JuiceConfig.SlimePoolSpeed, size,
            lingerSeconds: JuiceConfig.GoreLingerSeconds);
        debris.Splat(feet, color, slime.BodyHalfExtent, JuiceConfig.GoreHitCount, JuiceConfig.GoreSpillSpeed,
            size * 0.4f, look: DebrisLook.Droplet);
    }
}
