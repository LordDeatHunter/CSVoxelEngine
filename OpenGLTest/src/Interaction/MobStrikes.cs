using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Entities.Guarding;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Items;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Overlays;
using VoxelEngine.Status;

namespace VoxelEngine.Interaction;

/// <summary>
/// What a landed hit does to a mob: its damage and shove, the pale hit sparks off its body and the
/// floating damage number and sound over it. Every strike path (punch, slice, thrown items) and the client's
/// snapshot health drops go through it. Owned by <see cref="World"/>, whose
/// <see cref="UI.Hud.Passing.HudState.DamageNumbers"/> pool it fills; main thread only.
/// </summary>
internal sealed class MobStrikes
{
    private readonly World _world;
    private readonly BlockDebrisSystem _debris;
    private readonly WorldSounds _sounds;
    private readonly bool _serverMode;
    private double _lastHeldGlance = double.NegativeInfinity;

    private DamageNumberPool DamageNumbers => _world.Hud.DamageNumbers;

    internal MobStrikes(World world, BlockDebrisSystem debris, WorldSounds sounds, bool serverMode)
    {
        _world = world;
        _debris = debris;
        _sounds = sounds;
        _serverMode = serverMode;
    }

    /// <summary>Deals <paramref name="damage"/> to <paramref name="mob"/> and shoves it away from
    /// <paramref name="from"/> (the striker's eye, or where a thrown item left it) at
    /// <paramref name="shoveSpeed"/> (a punch's by default; a sword's chop throws harder). A landed blow
    /// from a player (<paramref name="striker"/>) puts that player in combat, which pauses their regeneration, and
    /// that player's worn undead bonus raises a blow against an undead mob. A landed blow also sprays
    /// <paramref name="shrapnel"/>, the payload the weapon path resolved from the held item and the striker's
    /// gear; it stays empty for a thrown item, a spell and a fragment's own hit, so shrapnel never cascades.
    /// The blade it was struck with (<paramref name="weapon"/>), or the tool a punch is thrown with, puts its <c>onHit</c>
    /// effect on the mob, and so do the
    /// worn gloves of an empty-handed punch (<paramref name="fists"/>, <see cref="UI.InventoryPanel.Equipment.BareFists"/>),
    /// whose undead share also raises a blow against an undead mob. The item that dealt the blow (<paramref name="tool"/>:
    /// held or thrown) is measured against what bites this kind harder (<see cref="EntityType.ToolFactor"/>), and one that
    /// leaves frostburn strikes a kind weak to frost harder (<see cref="Combat.VersusFrost"/>).
    /// <paramref name="at"/> is the point of the body it lands on, when the caller knows it (a swing's aim point, where a
    /// missile struck): a long body takes it on that part.
    /// A <paramref name="weapon"/> that slays (<see cref="Item.Slays"/>) kills here outright (<see cref="Mob.Slay"/>), a tamed
    /// animal too, and nothing that turns or weakens a blow is asked: no guard, armor, ward, sleep or boss phase. The mob's
    /// owner then runs its death as for any kill. A dummy is no living thing and takes the blow's plain damage.
    /// Returns whether the mob's pool accepted the blow.</summary>
    internal bool StrikeMob(Mob mob, int damage, Vector3 from, PlayerHealth? striker = null,
        float shoveSpeed = MobConfig.SlimePunchShoveSpeed, in ShrapnelProfile shrapnel = default, Item? weapon = null,
        MobBlow blow = MobBlow.Ranged, FistProfile? fists = null, Item? tool = null, Vector3? at = null)
    {
        if (!Combat.CanStrike(mob, weapon)) return false;
        var slays = weapon?.Slays == true && !mob.IsFixture;
        striker?.NoteStruck(mob);
        // A player's pet shrugs off every player's blow (a misclick from the saddle, a stranger's spite): it only flinches
        if (!slays && mob is Entities.Wildlife.Animal { IsTamed: true } pet)
        {
            pet.Flinch();
            return false;
        }
        // A raised guard turns a frontal melee blow, and a heavy one smashes it (the staggered mob takes more)
        var guard = slays
            ? GuardOutcome.None
            : mob.Guard?.Receive(blow, mob.Position, mob.FacingDirection, from, Random.Shared.NextSingle) ?? GuardOutcome.None;
        if (guard == GuardOutcome.Blocked)
        {
            ShowBlock(mob, from);
            return false;
        }
        if (mob.Guard?.IsStaggered == true)
            damage = (int)MathF.Round(damage * MobConfig.GuardStaggerDamageFactor, MidpointRounding.AwayFromZero);
        if (guard == GuardOutcome.Broken) _sounds.PlayAt(MobConfig.GuardBlockSound, mob.Position);
        var hits = mob.HitsTaken;
        var wasAlive = !mob.IsDead;
        var toolFactor = mob.Type.ToolFactor(tool);
        damage = Combat.VersusTool(damage, toolFactor);
        damage = Combat.VersusFrost(damage, mob.IsWeakToFrost, (tool ?? weapon)?.OnHit, fists?.OnHit);
        if (mob.IsUndead && fists != null) damage += fists.UndeadDamage;
        damage = Combat.VersusUndead(damage, mob.IsUndead, striker?.Gear?.Stats.UndeadDamage ?? 0f);
        if (striker != null)
            damage = Combat.WhenWounded(damage, (float)striker.Health / striker.Max, striker.Gear?.Stats.WoundedDamage ?? 0f);
        if (slays) mob.Slay();
        else mob.TakeDamage(at is { } point ? mob.ScaleBlow(damage, from, point) : mob.ScaleDamage(damage, from));
        var landed = mob.HitsTaken != hits;
        if (landed)
        {
            (mob as Entities.Wildlife.Animal)?.Resent(from);
            // No world only in a headless check of one blow, where nobody listens
            _world?.Populations.MakeNoise(mob.Position, TRexConfig.FightNoiseBlocks);
            // The killing blow credits the striker's quests
            if (wasAlive && mob.IsDead)
            {
                mob.KillerQuests = _world.Accounts.QuestsOf(striker);
                mob.KillerQuests?.OnKilled(mob.Type.Name);
            }
            // A dummy is no fight: the striker keeps regenerating
            if (!mob.IsFixture) striker?.NoteCombat();
            // Worn gear's on-hit passives (a client never strikes a mob: its mobs are mirrors)
            GearPassives.OnHit(striker, mob, Random.Shared.NextSingle);
            // The blade's own on-hit effects, each rolled on its own (a cinder sword sets its target alight), those of
            // the tool a punch is thrown with (a rimesteel pickaxe) and a bare fist's gloves' (magmasteel knuckles singe
            // what they punch)
            if ((weapon ?? (blow == MobBlow.Melee ? tool : null)) is { } struckWith) ApplyOnHit(mob, struckWith.OnHit);
            if (fists != null) ApplyOnHit(mob, fists.OnHit);
            if (!shrapnel.IsEmpty) _world.Shrapnel.Burst(mob, shrapnel, striker);
            // A blade that calls a swarm sets it on what it hit, unless the blow killed it
            if (weapon?.HitSwarm is { } called) _world.Swarms.RiseAt(mob, called, striker, from);
            // A skin that carries an effect (a dart frog's) gives it to a bare hand: gloves keep it off, as a blade does
            if (blow == MobBlow.Melee && weapon == null && striker is { Gear: var gear }
                && mob is Animal { TouchEffect: { } touch } && gear?.Wears(GearSlot.Gloves) != true)
                StatusEffects.Apply(striker, immune: false, touch, WildlifeConfig.DartFrogVenomScale);
        }
        ShowLandedHit(mob, hits);
        if (landed && toolFactor > 1f && mob.Type.ToolSfx is { } bite) _sounds.PlayAt(bite, mob.Position);
        SpawnHitSparks(mob, from, tool, at);
        // A mob mid-attack is not knocked back, so a hit never cancels its swing or throw
        if (mob.IsMidAttack) return landed;
        // A flyer is knocked away in 3D (up off a blow from below), a ground mob sideways
        var away = mob.Position - from;
        if (!mob.Flies) away.Y = 0f;
        // A blow from straight above (a bolt out of the sky) knocks a ground mob nowhere
        if (away.LengthSquared() > 1e-8f) mob.Shove(away, shoveSpeed);
        return landed;
    }

    /// <summary>
    /// Deals the bites of a called swarm (<see cref="Simulation.Swarms.SwarmManager"/>) to <paramref name="mob"/>: plain
    /// damage judged as coming from <paramref name="from"/>, where its caller struck, and counted as
    /// <paramref name="owner"/>'s. Unlike a blow it never shoves or stops the mob, asks no guard, rolls no worn or on-hit
    /// effect and throws no sparks; the mob is heard only when <paramref name="cries"/>, or when it dies of it.
    /// </summary>
    internal void Bite(Mob mob, int damage, Vector3 from, PlayerHealth? owner, bool cries)
    {
        var hits = mob.HitsTaken;
        var wasAlive = !mob.IsDead;
        mob.TakeDamage(mob.ScaleDamage(damage, from));
        if (mob.HitsTaken == hits) return;
        if (wasAlive && mob.IsDead)
        {
            mob.KillerQuests = _world.Accounts.QuestsOf(owner);
            mob.KillerQuests?.OnKilled(mob.Type.Name);
        }
        if (!mob.IsFixture) owner?.NoteCombat();
        ShowLandedHit(mob, hits, audible: cries || mob.IsDead);
    }

    /// <summary>
    /// A blast at <paramref name="center"/> deals <paramref name="damage"/> to <paramref name="mob"/>, counted as
    /// <paramref name="owner"/>'s: plain damage no guard turns, which an ambient critter never feels and a tamed animal only
    /// flinches at, as from any player's blow. The caller shoves the mob.
    /// </summary>
    internal void Blast(Mob mob, int damage, Vector3 center, PlayerHealth? owner)
    {
        if (!Combat.CanStrike(mob, null)) return;
        if (mob is Animal { IsTamed: true } pet)
        {
            pet.Flinch();
            return;
        }
        var hits = mob.HitsTaken;
        Bite(mob, damage, center, owner, cries: true);
        if (mob.HitsTaken != hits) (mob as Animal)?.Resent(center);
    }

    // Each on-hit effect rolled on its own; the mob's own immunities still hold (StatusEffects.Apply)
    private static void ApplyOnHit(Mob mob, IReadOnlyList<GearPassive> onHit)
    {
        foreach (var effect in onHit)
            if (Random.Shared.NextSingle() < effect.Chance)
                StatusEffects.Apply(mob, effect.Effect, effect.Scale);
    }

    /// <summary>A blow of a kind <paramref name="mob"/> is proof against (<see cref="EntityType.ArrowProof"/>,
    /// <see cref="Mob.ShrugsOff"/>) glances off: no damage and no shove, a spark and a stone tick where it struck, and a
    /// mob that lay dormant knows it was struck. A <paramref name="held"/> spell, which hits every tick, rings off only once
    /// per <see cref="JuiceConfig.HeldGlanceGapSeconds"/>.</summary>
    internal void Glance(Mob mob, Vector3 from, bool held = false)
    {
        if (mob is RiggedMob rigged) rigged.Rouse();
        if (held)
        {
            if (_world.Clock.Now - _lastHeldGlance < JuiceConfig.HeldGlanceGapSeconds) return;
            _lastHeldGlance = _world.Clock.Now;
        }
        ShowBlock(mob, from);
    }

    // A blow that did not get through rings off the body: the block sound at the mob and sparks off the side it came from
    // (cosmetic sparks; a server draws none, its sound reaches the players near it)
    private void ShowBlock(Mob mob, Vector3 from)
    {
        _sounds.PlayAt(MobConfig.GuardBlockSound, mob.Position);
        if (_serverMode) return;
        var toward = from - mob.Position;
        toward.Y = 0f;
        var direction = toward.LengthSquared() > 1e-6f ? Vector3.Normalize(toward) : mob.FacingDirection;
        _debris.Spark(mob.Position + direction * (mob.BodyHalfExtent + 0.2f), JuiceConfig.HitSparkColor,
            mob.BodyHalfExtent * 0.4f, JuiceConfig.HitSparkCount * 2, JuiceConfig.HitSparkSpeed, JuiceConfig.HitSparkSize);
    }

    // A connecting hit throws a few pale chips off the mob's body where the striker faces it
    // (cosmetic: a server draws nothing, and a client sparks its own predicted connect instead)
    internal void SpawnHitSparks(Mob mob, Vector3 from, Item? tool = null, Vector3? at = null)
    {
        if (_serverMode) return;
        var part = mob.PartAt(at ?? from);
        var toward = from - part;
        toward.Y = 0f;
        var direction = toward.LengthSquared() > 1e-6f ? Vector3.Normalize(toward) : Vector3.UnitZ;
        var contact = part + direction * (mob.BodyHalfExtent * 0.6f);
        _debris.Spark(contact, JuiceConfig.HitSparkColor, mob.BodyHalfExtent * 0.5f,
            JuiceConfig.HitSparkCount, JuiceConfig.HitSparkSpeed,
            JuiceConfig.HitSparkSize);
        // A tool that bites this kind harder also knocks chips of it loose, back toward the striker
        if (mob.Type.ToolFactor(tool) > 1f)
            _debris.Spark(contact + direction * (mob.BodyHalfExtent * 0.4f), mob.Type.BloodColor ?? JuiceConfig.HitSparkColor,
                mob.BodyHalfExtent * 0.6f, JuiceConfig.ToolChipCount, JuiceConfig.ToolChipSpeed, JuiceConfig.ToolChipSize);
        SpawnGore(mob, contact, -direction);
    }

    // The mob's blood (its entity file's `blood`) spurts out the far side of the blow, as much as its size sheds
    // (GoreAmount); a kill sprays more, and that blood stays on the ground past the corpse
    private void SpawnGore(Mob mob, Vector3 contact, Vector3 away)
    {
        if (mob.Type.BloodColor is not { } color || !mob.Bleeds) return;
        var height = mob.BodyHalfHeight * 2f;
        var count = GoreAmount.Count(mob.IsDead ? JuiceConfig.GoreKillCount : JuiceConfig.GoreHitCount, height);
        _debris.Gore(contact + new Vector3(0f, mob.BodyHalfHeight * 0.2f, 0f), away, color, count,
            JuiceConfig.GoreSpeed, GoreAmount.Size(JuiceConfig.GoreSize, height) * mob.Type.BloodSizeScale,
            lingerSeconds: mob.IsDead ? mob.DeathSeconds + JuiceConfig.GoreLingerSeconds : 0f);
    }

    // Plays the mob's hit (or, when it killed, death) sound at the mob and floats the damage of the hit over it
    // when TakeDamage accepted the hit (its hit count moved). A headless server draws nothing, but sends the
    // sound to the players near the mob (a client's mirrors are never struck, so it hears only the server's).
    internal void ShowLandedHit(Mob mob, int hitsBefore, bool audible = true)
    {
        if (mob.HitsTaken == hitsBefore) return;
        var sound = mob.IsDead ? mob.DeathSoundGroup : mob.HitSoundGroup;
        if (sound != null && audible) _sounds.PlayAt(sound, mob.StruckPart);
        if (!_serverMode && !mob.IsFixture) ShowDamageNumber(mob, mob.LastHitDamage);
    }

    internal void ShowDamageNumber(Mob mob, int amount)
    {
        var part = mob.StruckPart;
        DamageNumbers.Spawn(part with { Y = EntityHealthbarRenderer.BarCenterY(part.Y, mob.HeadAboveCenter)
                                            + MobConfig.DamageNumberLiftBlocks }, amount);
    }
}
