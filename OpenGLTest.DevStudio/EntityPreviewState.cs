using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Models;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Dummies;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.HellMobs;
using VoxelEngine.Entities.Posing;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Networking;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Garden;

namespace VoxelEngine.DevStudio;

/// <summary>
/// GL-free state behind DevStudio's ENTITIES tab: which entity is previewed and which
/// mode it is shown in. The modes are data-driven. A model with clips offers one per clip in file
/// order (idle and walk drive the locomotion layer at rest and at the walk reference speed; any other
/// clip is a one-shot that replays after <see cref="RestBetweenPlays"/>, and the preview consumes the
/// events it fires so none pile up) and <see cref="HurtMode"/> when it authored no <c>hurt</c> clip of
/// its own. A clip-less model (the slime) offers the life-cycle modes <see cref="SlimeModes"/>. An entity
/// with several model variants offers one static mode per variant instead,
/// named by its file (<see cref="SelectedVariant"/>), and an entity with no health pool is never offered
/// <see cref="HurtMode"/>. The chest models (<see cref="ChestModel"/>) are listed after the entities as
/// "Chest": no entity, but a Blockbench model with clips, each shown exactly as the game's lids show it (one
/// clip at a time on its own clock, no blending, see <see cref="PartMatrix"/>).
/// <para>
/// A goblin, a hell, sky or tower mob or a slime is previewed as the real <see cref="RiggedMob"/> (<see cref="Goblin"/>,
/// <see cref="Hellbrute"/>, <see cref="Cinderwitch"/>, <see cref="Galeraptor"/>, <see cref="Cloudgolem"/>,
/// <see cref="Skeleton"/>, the <see cref="SkeletonKing"/> unbound, its modes reading IDLE WALK SLAM VOLLEY
/// SUMMON INVOKE RISE CHARGE WHIRL HURT DEATH SPAWN, the cave mobs <see cref="Shardling"/>, <see cref="Sporeling"/>, <see cref="Magmaborn"/>
/// and the volcano dungeon's <see cref="CinderKnight"/> and <see cref="Ashcaller"/> at tier 0, reading IDLE WALK THROW
/// (or MELEE) HURT DEATH SPAWN, and its boss <see cref="MagmaElemental"/>, reading its own clips, and the Lost Garden's
/// room mobs (<see cref="GardenMobManager.Build"/>), awake and on a floor, reading theirs) or
/// <see cref="Slime"/> object, driven
/// the way a client drives a mob it does not simulate (<see cref="Mob.AnimateMirror"/>), so everything the
/// game layers on top of the clips shows up here too: the spawn pop, the hit recoil and flash (and the
/// goblin's overlay flinch), the death, the goblin's body pose (<see cref="BodyEffect"/>) and the slime's
/// spring squash. The slime hops on a hidden floor. Snapshots <see cref="EntityRegistry"/> on
/// construction, so build it only after content is loaded.
/// </para>
/// </summary>
public sealed class EntityPreviewState : IPreviewDriver
{
    /// <summary>Prefix that pins a name lookup to the entities (<c>entity/training_dummy</c>, which is also an item).</summary>
    public const string NamePrefix = "entity/";

    /// <summary>The mode that hurts the entity: the hit flash, recoil and (when authored) the hurt clip.</summary>
    public const string HurtMode = "hurt";

    /// <summary>Slime modes: standing, hopping toward the camera, taking hits, popping in, dying.</summary>
    public const string SlimeIdle = "idle";
    public const string SlimeHop = "hop";
    public const string SpawnMode = "spawn";
    public const string DeathMode = "death";

    /// <summary>Seconds a one-shot clip rests between the end of one play and the next.</summary>
    public const float RestBetweenPlays = 0.4f;

    /// <summary>Seconds between two hits in <see cref="HurtMode"/>.</summary>
    public const float HurtPeriod = 1f;

    /// <summary>The mode of a platform mob (<see cref="EntityType.IsPlatform"/>, a sky jellyfish): a body lands on
    /// it over and over (<see cref="Mob.LandedOn"/>) while it idles.</summary>
    public const string LandingMode = "landing";

    /// <summary>A mount's mode: tamed and saddled, standing idle with the saddle on, and its chests where it can carry
    /// them (every other mode shows it wild, with neither, as the game draws an unsaddled animal).</summary>
    public const string SaddledMode = "saddled";

    /// <summary>Seconds between two landings in <see cref="LandingMode"/>: long enough for the wobble to ring out.</summary>
    public const float LandingPeriod = 2.5f;

    /// <summary>How fast the body of <see cref="LandingMode"/> comes down, blocks per second (a drop of a few blocks).</summary>
    public const float LandingSpeed = 12f;

    /// <summary>Seconds one hit flash takes to fade from 1 to 0 (the in-game fade).</summary>
    public const float HitFlashSeconds = 0.25f;

    /// <summary>Seconds between two spawns in <see cref="SpawnMode"/>.</summary>
    public const float SpawnPeriod = 1.6f;

    private static readonly string[] HurtOnly = [HurtMode];
    private static readonly string[] SlimeModes = [SlimeIdle, SlimeHop, HurtMode, SpawnMode, DeathMode];

    // Where the previewed slime starts on the hidden floor, and how far ahead (toward the camera,
    // +Z) its hop target is.
    private static readonly Vector3 SlimeStart = new(8.5f, 1f + Slime.HalfExtent, 4.5f);
    private const float SlimeHopDistance = 3f;
    private const float SlimeHopCycleSeconds = 4f;

    private float _rest;
    private float _hurtTimer;
    private float _cycle;
    private RiggedMob? _rigged;
    private Slime? _slime;
    private ChunkManager? _floor;

    public EntityPreviewState()
    {
        var entries = new List<EntityType>(EntityRegistry.ByName.Values);
        entries.Sort((a, b) =>
        {
            var byDisplay = string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
            return byDisplay != 0 ? byDisplay : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        });
        if (ChestModel.IsLoaded)
            entries.Add(new EntityType
            {
                Name = "chest", DisplayName = "Chest", MaxHealth = 0, ModelPath = ChestModel.ModelPath,
                Model = ChestModel.Data,
            });
        foreach (var (name, data) in ChestModel.OwnModels)
            entries.Add(new EntityType
            {
                Name = name, DisplayName = name.Replace('_', ' '), MaxHealth = 0,
                ModelPath = ChestModel.PathIn(ContentRegistry.AssetsRoot, name), Model = data,
            });
        Entries = entries;
        Animator = EmptyAnimator();
        Modes = HurtOnly;
        Mode = HurtMode;
        SelectedIndex = -1;
        if (entries.Count > 0) Select(0);
    }

    /// <summary>Every registered entity, sorted by display name then file name.</summary>
    public IReadOnlyList<EntityType> Entries { get; }

    /// <summary>Index into <see cref="Entries"/> of the previewed entity; -1 when there is none.</summary>
    public int SelectedIndex { get; private set; }

    /// <summary>The previewed entity, or null when no entity is registered.</summary>
    public EntityType? Selected => SelectedIndex >= 0 ? Entries[SelectedIndex] : null;

    /// <summary>Plays the selected model's clips (a goblin's own animator); rebuilt on every selection.</summary>
    public EntityAnimator Animator { get; private set; }

    /// <summary>The selected model's modes: its clip names in file order (then <see cref="HurtMode"/> unless
    /// it has a <c>hurt</c> clip), or the slime's life-cycle modes.</summary>
    public IReadOnlyList<string> Modes { get; private set; }

    /// <summary>The active mode, always one of <see cref="Modes"/> as spelled there.</summary>
    public string Mode { get; private set; }

    /// <summary>True when the selected model authored at least one clip.</summary>
    public bool HasClips => Animator.Clips.Count > 0;

    /// <summary>True when the previewed mob is a goblin, which holds its flint in its hand.</summary>
    public bool ShowsHeldStone => _rigged is Goblin;

    /// <summary>Whether the modes replay by themselves (a one-shot after a rest, the hurt pulse, a death or spawn starting
    /// over). Off, each plays once and holds; the <see cref="AnimationClock"/> turns it off and owns the replay.</summary>
    public bool Replay { get; set; } = true;

    private float RestFor(float seconds) => Replay ? seconds : float.MaxValue / 4f;

    /// <summary>True for idle, walk, fly, an animal's sleep or stay and a variant mode: no start or end of their own, so a
    /// clock wraps them.</summary>
    public bool IsContinuous =>
        _variantModes
        || string.Equals(Mode, EntityAnimator.IdleClip, StringComparison.OrdinalIgnoreCase)
        || IsLocomotion(Mode)
        || IsSleep
        || IsStay
        || Mode == SaddledMode;

    // A pet's stay mode: tamed, told to stay and settled, as a client's mirror is told
    private bool IsStay => string.Equals(Mode, Animal.StayClip, StringComparison.OrdinalIgnoreCase);

    // A sleep mode (an animal's night sleep, a dungeon sleeper's rest): the preview puts the real mob to sleep as a
    // client's mirror is told to, so it lies down and breathes exactly as in the game, rather than playing the clip as a
    // one-shot
    private bool IsSleep => string.Equals(Mode, RiggedMob.SleepClip, StringComparison.OrdinalIgnoreCase);

    // The moving clips (a walker's walk, a flyer's fly), which the preview plays by moving the mob at the
    // clip's reference speed
    private static bool IsLocomotion(string mode) =>
        string.Equals(mode, EntityAnimator.WalkClip, StringComparison.OrdinalIgnoreCase)
        || string.Equals(mode, EntityAnimator.FlyClip, StringComparison.OrdinalIgnoreCase);

    /// <summary>Index into the selected type's <see cref="EntityType.Variants"/> the preview draws: the active
    /// mode's variant for a multi-variant entity (one mode per variant), 0 for every other entity.</summary>
    public int SelectedVariant { get; private set; }

    // True while Modes are the selected type's variants (one per model) rather than clips or life-cycle modes.
    private bool _variantModes;

    // True for the chest: its clips are shown one at a time at _clipTime, with no animator layers
    private bool _clipOnly;
    private float _clipTime;

    /// <summary>
    /// Fills <paramref name="parts"/> with the world matrix of every part of the previewed model standing at
    /// <paramref name="feet"/>: the animator's blended pose, or for the chest the active clip alone at its own time, which
    /// is what a chest's lid shows in the game (<c>ChestLids</c>), or for a crawler (a spider, the scorpion) its own pose,
    /// the legs solved onto the ground (<see cref="CrawlerMob.PoseParts"/>).
    /// </summary>
    public void PoseParts(RigSkeleton skeleton, Vector3 feet, Span<Matrix4x4> parts)
    {
        var root = Matrix4x4.CreateRotationY(FacingYaw) * Matrix4x4.CreateTranslation(feet);
        if (_clipOnly) skeleton.Pose(new ClipPose(Animator.Find(Mode), _clipTime), root, parts);
        else if (_rigged is CrawlerMob crawler) crawler.PoseParts(skeleton, parts);
        else if (_rigged != null) _rigged.PosePartsAt(skeleton, root, parts);
        else skeleton.Pose(Animator, root, parts);
    }

    /// <summary>Seconds one play of the active mode lasts: its clip's length, or the life-cycle mode's own length.</summary>
    public float Duration
    {
        get
        {
            if (string.Equals(Mode, HurtMode, StringComparison.OrdinalIgnoreCase)) return HurtPeriod;
            if (string.Equals(Mode, LandingMode, StringComparison.OrdinalIgnoreCase)) return LandingPeriod;
            if (string.Equals(Mode, SpawnMode, StringComparison.OrdinalIgnoreCase)) return 0.6f;
            if (string.Equals(Mode, DeathMode, StringComparison.OrdinalIgnoreCase))
                return (PreviewMob?.DeathSeconds ?? Mob.DefaultDeathSeconds) + 0.2f;
            if (string.Equals(Mode, SlimeHop, StringComparison.OrdinalIgnoreCase)) return 2.6f;
            if (Animator.Find(Mode) is { } clip && clip.Length > 0f) return clip.Length;
            return 2f;
        }
    }

    /// <summary>Back to the exact start of the active mode: a fresh mob (already settled unless the mode shows the spawn)
    /// or a fresh animator, so stepping it forward again reproduces the same frames.</summary>
    public void Restart()
    {
        var showSpawn = string.Equals(Mode, SpawnMode, StringComparison.OrdinalIgnoreCase);
        if (_rigged != null)
        {
            _rigged = NewRigged(showSpawn)!;
            Animator = _rigged.Animation;
        }
        else if (_slime != null)
        {
            _slime = NewSlime();
            if (!showSpawn) _slime.FinishSpawn();
        }
        else if (Selected != null)
        {
            Animator = new EntityAnimator(Selected.Model.Animations, MobConfig.GoblinWalkSpeed);
        }
        ResetTimers();
    }

    /// <summary>The mob being previewed (a goblin, a hell mob or a slime), or null for any other entity.</summary>
    public Mob? PreviewMob => (Mob?)_rigged ?? _slime;

    /// <summary>The hit-flash tint to draw with, 0..1.</summary>
    public float HitFlash => PreviewMob?.HitFlash ?? _flash;

    private float _flash;

    /// <summary>
    /// The previewed model's yaw, and the previewed mob's <see cref="Mob.Facing"/>, so whatever reads it (a crawler's
    /// body, a flinch, a death's fall, a flyer's pitch) agrees with what is drawn. It turns the head toward the default
    /// orbit camera on the +Z side: a half turn for a model that faces -Z at 0. The dung beetle is authored with its head
    /// at +Z (it walks ball first, backward), so it is not turned.
    /// </summary>
    public float FacingYaw => Selected?.Name == Beetle.DungName ? 0f : MathF.PI;

    /// <summary>Where the model's feet are relative to the orbit center: the origin, except for a hopping slime,
    /// which travels (and rises) with its hop.</summary>
    public Vector3 DrawOffset => _slime is { } s
        ? new Vector3(s.Position.X - SlimeStart.X, s.Position.Y - (1f + Slime.HalfExtent), s.Position.Z - SlimeStart.Z)
        : Vector3.Zero;

    /// <summary>
    /// The pose the clips cannot give, to multiply after each part's matrix (row-vector order): the
    /// goblin's or a hell mob's lean, flinch, death fall and spawn pop (<see cref="RiggedMob.BodyEffect"/>), or the slime's
    /// squash and stretch about its feet. Identity for any other entity.
    /// </summary>
    public Matrix4x4 BodyEffect()
    {
        var feet = DrawOffset;
        if (_rigged is { } rigged) return rigged.BodyEffect(feet);
        if (_slime is { } slime)
            return Matrix4x4.CreateTranslation(-feet)
                   * Matrix4x4.CreateScale(slime.HorizontalScale, slime.VerticalScale, slime.HorizontalScale)
                   * Matrix4x4.CreateTranslation(feet);
        return Matrix4x4.Identity;
    }

    /// <summary>Seconds fed to <see cref="Update"/> since the last <see cref="Select"/> or
    /// <see cref="SetMode"/>.</summary>
    public float Elapsed { get; private set; }

    /// <summary>Previews <see cref="Entries"/>[<paramref name="index"/>] (clamped): a fresh
    /// animator, its modes, the first mode active.</summary>
    public void Select(int index)
    {
        if (Entries.Count == 0) return;
        SelectedIndex = Math.Clamp(index, 0, Entries.Count - 1);
        var type = Entries[SelectedIndex];
        var clips = type.Model.Animations;
        _slime = null;
        _rigged = NewRigged();
        if (_rigged == null && string.Equals(type.Name, "slime", StringComparison.OrdinalIgnoreCase))
            _slime = NewSlime();
        Animator = _rigged?.Animation ?? new EntityAnimator(clips, MobConfig.GoblinWalkSpeed);
        _variantModes = PreviewMob == null && type.Variants.Count > 1;
        _clipOnly = ChestModel.IsChest(type.Model);
        SelectedVariant = 0;
        Modes = ModesFor(type, clips);
        Mode = Modes[0];
        ResetTimers();
    }

    // The selected type's modes: the slime's life cycle, one per variant (named by its file), or its clips in file
    // order plus HURT. An entity with no health pool is never offered HURT, and with no clips shows one static idle.
    private IReadOnlyList<string> ModesFor(EntityType type, IReadOnlyList<AnimationClip> clips)
    {
        if (_slime != null) return SlimeModes;
        if (_variantModes)
        {
            var names = new string[type.VariantPaths.Count];
            for (var i = 0; i < names.Length; i++) names[i] = Path.GetFileNameWithoutExtension(type.VariantPaths[i]);
            return names;
        }

        var hurts = type.MaxHealth > 0;
        var modes = new List<string>(clips.Count + 1);
        foreach (var clip in clips)
            if (hurts || !string.Equals(clip.Name, HurtMode, StringComparison.OrdinalIgnoreCase)) modes.Add(clip.Name);
        // A model with its own hurt clip lists it once: the mode hurts the mob and plays the clip.
        if (hurts && !Animator.HasClip(HurtMode)) modes.Add(HurtMode);
        if (type.IsPlatform) modes.Add(LandingMode);
        if (type.Mount != null) modes.Add(SaddledMode);
        if (modes.Count == 0) modes.Add(EntityAnimator.IdleClip);
        return modes;
    }

    /// <summary>Selects the entity whose file name or display name matches (ignoring case).</summary>
    public bool SelectByName(string name)
    {
        for (var i = 0; i < Entries.Count; i++)
        {
            if (!string.Equals(Entries[i].Name, name, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(Entries[i].DisplayName, name, StringComparison.OrdinalIgnoreCase)) continue;
            Select(i);
            return true;
        }
        return false;
    }

    /// <summary>Switches to one of <see cref="Modes"/> (ignoring case), restarting the replay
    /// rest, the hurt pulse and <see cref="Elapsed"/>; false for any other name. A goblin keeps its
    /// animator, so switching from walk to idle crossfades rather than snapping; only a mob that has
    /// died is replaced.</summary>
    public bool SetMode(string mode)
    {
        for (var i = 0; i < Modes.Count; i++)
        {
            if (!string.Equals(Modes[i], mode, StringComparison.OrdinalIgnoreCase)) continue;
            Mode = Modes[i];
            SelectedVariant = _variantModes ? i : 0;
            if (PreviewMob is { IsDying: true }) Respawn();
            if (_slime != null) _slime = NewSlime();
            ResetTimers();
            return true;
        }
        return false;
    }

    /// <summary>Advances the preview by <paramref name="deltaTime"/> seconds in the active mode.</summary>
    public void Update(float deltaTime)
    {
        if (deltaTime <= 0f) return;
        Elapsed += deltaTime;

        if (_slime != null) UpdateSlime(deltaTime);
        else if (_rigged != null) UpdateRigged(deltaTime);
        else UpdateGeneric(deltaTime);
    }

    // ---- goblin and hell mobs --------------------------------------------------------------

    private void UpdateRigged(float dt)
    {
        var mob = _rigged!;
        var walking = IsLocomotion(Mode);
        // The mirrored velocity is what walks the clip (a client's mob is driven the same way), forward along its
        // facing, since a crawler's legs step along it. A crawler stands on its own body center, on a floor, and takes
        // its heading from the surface it is told, not from the facing alone
        var crawler = mob as CrawlerMob;
        var center = crawler != null ? new Vector3(0f, crawler.BodyHalfHeight, 0f) : Vector3.Zero;
        var forward = new Vector3(-MathF.Sin(FacingYaw), 0f, -MathF.Cos(FacingYaw));
        mob.NetworkSetState(center, FacingYaw, mob.Health,
            walking ? forward * Animator.WalkReferenceSpeed : Vector3.Zero);
        crawler?.MirrorSurface(CrawlFrame.IndexOf(Vector3.UnitY));
        if (mob is Animal { Type.Tame: not null } pet)
            pet.MirrorBond(Mode == SaddledMode
                ? new NetBond((byte)(TameBond.TamedBit | TameBond.SaddledBit), TameBond.SharedOwnerId,
                    1, null, 1f, ChestId: pet.Type.Mount?.Chests != null ? 1 : 0)
                : IsStay
                    ? new NetBond((byte)(TameBond.TamedBit | TameBond.StayingBit | TameBond.SettledBit),
                        TameBond.SharedOwnerId, 0, null, 1f)
                    : default);
        if (mob is Animal animal)
            animal.MirrorNetPosture((byte)(IsSleep
                ? animal.PostureShowing(Mode) | Animal.AsleepBit
                : animal.PostureShowing(Mode) & ~Animal.AsleepBit));
        else mob.MirrorDormant(IsSleep);
        // The Magma Elemental's stance (down, spent, up) is state a mirror is told, and picks its loop
        var boss = mob as MagmaElemental;
        var move = MagmaMove.Submerge;
        var stance = boss != null && !MagmaElemental.TryMoveOf(Mode, out move)
                                  && !string.Equals(Mode, DeathMode, StringComparison.OrdinalIgnoreCase) && Mode != HurtMode;
        boss?.MirrorNet(MagmaElemental.StateShowing(Mode), 0f);
        if (stance && boss!.IsSubmerged != (Mode == MagmaElemental.UnderClip) && !boss.Animation.IsActionPlaying)
            boss.MirrorMove(Mode == MagmaElemental.UnderClip ? MagmaMove.Submerge : MagmaMove.Emerge);
        // So is a garden boss's: asleep, the bloom's petals open, the stag galloping or stuck
        var garden = mob as GardenBoss;
        stance |= garden?.PreviewStance(Mode) == true;

        if (string.Equals(Mode, DeathMode, StringComparison.OrdinalIgnoreCase))
        {
            if (!mob.IsDying) mob.BeginDying();
            _cycle += dt;
            if (Replay && mob.IsRemovable && _cycle >= mob.DeathSeconds + RestBetweenPlays)
            {
                _rigged = NewRigged()!;
                Animator = _rigged.Animation;
                _cycle = 0f;
            }
        }
        else if (string.Equals(Mode, SpawnMode, StringComparison.OrdinalIgnoreCase))
        {
            _cycle += dt;
            if (Replay && _cycle >= SpawnPeriod)
            {
                _rigged = NewRigged()!;
                Animator = _rigged.Animation;
                _cycle = 0f;
            }
        }
        else if (Mode == HurtMode)
        {
            HurtPulse(mob, dt);
        }
        else if (Mode == LandingMode)
        {
            LandingPulse(mob, dt);
        }
        else if (!walking && !IsSleep && !IsStay && !stance && Mode != SaddledMode && !string.Equals(Mode, EntityAnimator.IdleClip, StringComparison.OrdinalIgnoreCase))
        {
            // A one-shot (throw, melee): the rest only counts down between plays, so each play ends,
            // rests RestBetweenPlays, then starts again (the first starts at once).
            if (!mob.Animation.IsPlaying(Mode))
            {
                _rest -= dt;
                if (_rest <= 0f)
                {
                    // A boss's clips are told to it as a mirror's attack count tells them, wind-up stretch and all
                    if (boss != null) boss.MirrorMove(move);
                    else if (garden != null) garden.PreviewMove(Mode);
                    else mob.Animation.Play(Mode);
                    _rest = RestFor(RestBetweenPlays);
                }
            }
        }

        _rigged!.AnimateMirror(dt);
        _rigged.AnimateCosmetics(dt, null);
        _rigged.Animation.DrainEvents();
    }

    // ---- slime ---------------------------------------------------------------------------

    private void UpdateSlime(float dt)
    {
        var slime = _slime!;
        Vector3? target = null;

        if (string.Equals(Mode, SlimeHop, StringComparison.OrdinalIgnoreCase))
        {
            // Hop at a point ahead, toward the camera; start over once it has arrived (or a while has
            // passed), so the hop can be watched again and the slime stays near the frame.
            target = SlimeStart + new Vector3(0f, 0f, SlimeHopDistance);
            _cycle += dt;
            if (Replay && (_cycle >= SlimeHopCycleSeconds ||
                (slime.IsGrounded && MathF.Abs(slime.Position.Z - target.Value.Z) < 0.5f && _cycle > 0.5f)))
            {
                _slime = slime = NewSlime();
                _cycle = 0f;
            }
        }
        else if (string.Equals(Mode, SpawnMode, StringComparison.OrdinalIgnoreCase))
        {
            _cycle += dt;
            if (Replay && _cycle >= SpawnPeriod)
            {
                _slime = slime = NewSlime();
                _cycle = 0f;
            }
        }
        else if (string.Equals(Mode, DeathMode, StringComparison.OrdinalIgnoreCase))
        {
            if (!slime.IsDying)
            {
                slime.TakeDamage(slime.Health);
                slime.BeginDying();
            }
            _cycle += dt;
            if (Replay && slime.IsRemovable && _cycle >= slime.DeathSeconds + RestBetweenPlays)
            {
                _slime = slime = NewSlime();
                _cycle = 0f;
            }
        }
        else if (Mode == HurtMode)
        {
            HurtPulse(slime, dt);
        }

        _floor ??= BuildFloor();
        slime.Update(dt, _floor, target);
    }

    // ---- shared --------------------------------------------------------------------------

    // One hit per HurtPeriod; a mob that is nearly dead is topped back up so the loop never kills it.
    private void HurtPulse(Mob mob, float dt)
    {
        _hurtTimer -= dt;
        if (_hurtTimer > 0f) return;
        _hurtTimer += RestFor(HurtPeriod);
        if (mob.Health <= 2) mob.NetworkSetState(mob.Position, mob.Facing, mob.MaxHealth, mob.Velocity);
        mob.TakeDamage(1);
    }

    // One landing per LandingPeriod, on the hurt pulse's timer (the two modes never run together)
    private void LandingPulse(Mob mob, float dt)
    {
        _hurtTimer -= dt;
        if (_hurtTimer > 0f) return;
        _hurtTimer += RestFor(LandingPeriod);
        mob.LandedOn(LandingSpeed);
    }

    // A model that is neither a goblin nor a slime: clips only, with the plain hit-flash pulse.
    private void UpdateGeneric(float dt)
    {
        // The chest's clip runs on its own clock and replays after a rest, holding its last frame meanwhile
        if (_clipOnly)
        {
            _clipTime += dt;
            if (_clipTime >= Duration + RestFor(RestBetweenPlays)) _clipTime = 0f;
            return;
        }

        // A variant mode (a static model per size class) and an idle mode both just stand.
        if (_variantModes || string.Equals(Mode, EntityAnimator.IdleClip, StringComparison.OrdinalIgnoreCase))
        {
            Animator.Update(dt, 0f);
        }
        else if (IsLocomotion(Mode))
        {
            Animator.Update(dt, Animator.WalkReferenceSpeed);
        }
        else if (Mode == HurtMode && Selected!.MaxHealth > 0)
        {
            _hurtTimer -= dt;
            if (_hurtTimer <= 0f)
            {
                _flash = 1f;
                _hurtTimer += RestFor(HurtPeriod);
            }
            else
            {
                _flash = MathF.Max(0f, _flash - dt / HitFlashSeconds);
            }
            Animator.Update(dt, 0f);
        }
        else
        {
            if (!Animator.IsPlaying(Mode))
            {
                _rest -= dt;
                if (_rest <= 0f)
                {
                    Animator.Play(Mode);
                    _rest = RestFor(RestBetweenPlays);
                }
            }
            Animator.Update(dt, 0f);
            Animator.DrainEvents();
        }
    }

    private void Respawn()
    {
        if (_rigged != null)
        {
            _rigged = NewRigged()!;
            Animator = _rigged.Animation;
        }
        else if (_slime != null)
        {
            _slime = NewSlime();
        }
    }

    // The selected kind's own mob when it is a clip-animated one (a goblin with stones to hold, a hell, sky,
    // tower or cave mob), else null
    private RiggedMob? NewRigged(bool spawnIn = true)
    {
        var type = Selected!;
        if (string.Equals(type.Name, "goblin", StringComparison.OrdinalIgnoreCase))
            return new Goblin(type, Vector3.Zero, ammo: 3, spawnIn);
        if (string.Equals(type.Name, Hellbrute.EntityName, StringComparison.OrdinalIgnoreCase))
            return new Hellbrute(type, Vector3.Zero, spawnIn);
        if (string.Equals(type.Name, Cinderwitch.EntityName, StringComparison.OrdinalIgnoreCase))
            return new Cinderwitch(type, Vector3.Zero, spawnIn);
        if (string.Equals(type.Name, Galeraptor.EntityName, StringComparison.OrdinalIgnoreCase))
            return new Galeraptor(type, Vector3.Zero, spawnIn);
        if (string.Equals(type.Name, Cloudgolem.EntityName, StringComparison.OrdinalIgnoreCase))
            return new Cloudgolem(type, Vector3.Zero, spawnIn);
        if (string.Equals(type.Name, Skeleton.EntityName, StringComparison.OrdinalIgnoreCase))
            return new Skeleton(type, Vector3.Zero, spawnIn);
        if (string.Equals(type.Name, SkeletonKing.EntityName, StringComparison.OrdinalIgnoreCase))
            return new SkeletonKing(type, Vector3.Zero, SkeletonKingHome.Unbound(Vector3.Zero), spawnIn);
        if (string.Equals(type.Name, Shardling.EntityName, StringComparison.OrdinalIgnoreCase))
            return new Shardling(type, Vector3.Zero, tier: 0, spawnIn);
        if (string.Equals(type.Name, Sporeling.EntityName, StringComparison.OrdinalIgnoreCase))
            return new Sporeling(type, Vector3.Zero, tier: 0, spawnIn);
        if (string.Equals(type.Name, Magmaborn.EntityName, StringComparison.OrdinalIgnoreCase))
            return new Magmaborn(type, Vector3.Zero, tier: 0, spawnIn);
        if (string.Equals(type.Name, CinderKnight.EntityName, StringComparison.OrdinalIgnoreCase))
            return new CinderKnight(type, Vector3.Zero, tier: 0, spawnIn);
        if (string.Equals(type.Name, Ashcaller.EntityName, StringComparison.OrdinalIgnoreCase))
            return new Ashcaller(type, Vector3.Zero, tier: 0, spawnIn);
        if (string.Equals(type.Name, MagmaElemental.EntityName, StringComparison.OrdinalIgnoreCase))
        {
            // Up, as a mirror that first sees it risen: its first count only sets what it last did
            var elemental = new MagmaElemental(type, Vector3.Zero, tier: 0);
            elemental.MirrorMove(MagmaMove.Emerge);
            return elemental;
        }
        if (string.Equals(type.Name, OldBloom.EntityName, StringComparison.OrdinalIgnoreCase))
            return FirstSeen(new OldBloom(type, Vector3.Zero));
        if (string.Equals(type.Name, AntleredOne.EntityName, StringComparison.OrdinalIgnoreCase))
            return FirstSeen(new AntleredOne(type, Vector3.Zero));
        if (string.Equals(type.Name, ForestEnt.EntityName, StringComparison.OrdinalIgnoreCase))
            return FirstSeen(new ForestEnt(type, Vector3.Zero));
        if (string.Equals(type.Name, Pharaoh.EntityName, StringComparison.OrdinalIgnoreCase))
        {
            // Risen, as a mirror that first sees it so
            var pharaoh = new Pharaoh(type, Vector3.Zero);
            pharaoh.MirrorAttackCount((int)PharaohMove.Stand);
            return pharaoh;
        }
        if (Spider.KindOf(type.Name) is { } spider)
            return new Spider(type, Vector3.Zero, tier: 0, spider, spawnIn);
        if (string.Equals(type.Name, Scorpion.EntityName, StringComparison.OrdinalIgnoreCase))
            return new Scorpion(type, Vector3.Zero, tier: 0, spawnIn);
        if (string.Equals(type.Name, TrainingDummy.EntityName, StringComparison.OrdinalIgnoreCase))
            return new TrainingDummy(type, Vector3.Zero, yaw: 0f, spawnIn);
        return GardenMobManager.Build(type, Vector3.Zero, default, spawnIn)
               ?? (RiggedMob?)WildlifeSpecies.Create(type, Vector3.Zero, spawnIn);
    }

    // As a mirror that has seen the boss once: the next count it is told plays its move
    private static GardenBoss FirstSeen(GardenBoss boss)
    {
        boss.MirrorAttackCount(0);
        return boss;
    }

    private Slime NewSlime() => new(Selected!, SlimeStart);

    // The hidden floor a slime hops on: one chunk of stone with its top at y = 1.
    private static ChunkManager BuildFloor()
    {
        var chunks = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false) { IsBlockDataReady = true };
        chunks.Chunks[Vector3.Zero] = chunk;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        return chunks;
    }

    private void ResetTimers()
    {
        _rest = 0f;
        _hurtTimer = 0f;
        _cycle = 0f;
        _flash = 0f;
        _clipTime = 0f;
        Elapsed = 0f;
    }

    private static EntityAnimator EmptyAnimator() =>
        new(Array.Empty<AnimationClip>(), MobConfig.GoblinWalkSpeed);
}
