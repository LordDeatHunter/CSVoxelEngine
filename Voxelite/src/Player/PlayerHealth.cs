using System;
using VoxelEngine.Config;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Player.Climate;
using VoxelEngine.Status;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Player;

/// <summary>
/// The player's survival pool, 0-100 HP drawn as 10 hearts (1 heart = 10 HP).
/// Pure data and arithmetic, no GL: <see cref="World"/> feeds it fall landings and lava
/// contact every frame, and the HUD reads <see cref="Health"/> / <see cref="DamageFlash"/>.
/// </summary>
public sealed class PlayerHealth
{
    public const int MaxHealth = 100;
    public const int HeartCount = 10;
    public const int HpPerHeart = 10;

    /// <summary>Minimum fall height in blocks that hurts; anything shorter lands free.</summary>
    public const float FallMinBlocks = 5f;

    /// <summary>Lava burns 10 HP every half second, i.e. 20 HP/s.</summary>
    public const float LavaTickSeconds = 0.5f;
    public const int LavaDamagePerTick = 10;

    /// <summary>How long the damage vignette takes to fade after a hit.</summary>
    public const float DamageFlashSeconds = 1.5f;

    public int Health { get; private set; } = MaxHealth;

    private int _maxBonus;

    /// <summary>What this player wears, set by <see cref="ApplyGear"/>; null until then. Armor, effect immunities and
    /// passives read it live.</summary>
    public Equipment? Gear { get; private set; }

    /// <summary>The armor points worn right now.</summary>
    public int Armor => Gear?.Stats.Armor ?? 0;

    /// <summary>Whether worn gear makes this player immune to the named status effect.</summary>
    public bool IsImmuneToEffect(string effectName) => Gear?.IsImmuneTo(effectName) == true;

    /// <summary>Whether worn gear (the feather charm's no_fall_damage ability) negates fall damage: a
    /// <see cref="DamageSource.Fall"/> blow then does nothing.</summary>
    public bool NegatesFallDamage => Gear?.Has(GearAbility.NoFallDamage) == true;

    /// <summary>Mob blows taken so far (after armor, above 0), a counter the mob director reads to know when to fire
    /// the wearer's on-damaged passives.</summary>
    public int MobBlows { get; private set; }

    private int _blowsSeen;
    private float _passiveCooldown;

    /// <summary>Whether a mob blow landed since the last call (once per blow, then false): what fires the wearer's
    /// on-damaged passives.</summary>
    public bool ConsumeMobBlow()
    {
        if (_blowsSeen == MobBlows) return false;
        _blowsSeen = MobBlows;
        return true;
    }

    /// <summary>Whether a cooldown-gated passive (low health) may fire.</summary>
    public bool PassiveReady => _passiveCooldown <= 0f;

    /// <summary>Counts the passive cooldown down.</summary>
    public void TickPassiveCooldown(float deltaTime) => _passiveCooldown = Math.Max(0f, _passiveCooldown - Math.Max(0f, deltaTime));

    /// <summary>Starts the passive cooldown.</summary>
    public void StartPassiveCooldown(float seconds) => _passiveCooldown = seconds;

    public PlayerHealth() => Effects.ImmunityCheck = IsImmuneToEffect;

    /// <summary>
    /// Applies what worn gear changes: the health bonus, and (only where this pool is simulated, never on a
    /// client that mirrors its server's mana) the mana bonus and regeneration, and the lung's capacity (the extra_air
    /// ability, <see cref="GearConfig.ExtraAirFactor"/>). Armor, immunities, passives and the fall negation follow
    /// <paramref name="equipment"/> from here on.
    /// </summary>
    public void ApplyGear(Equipment equipment, bool simulatesMana)
    {
        Gear = equipment;
        Breath.SetMaxAir(equipment.Has(GearAbility.ExtraAir)
            ? PlayerConfig.AirSeconds * GearConfig.ExtraAirFactor
            : PlayerConfig.AirSeconds);
        var stats = equipment.Stats;
        SetMaxBonus(stats.MaxHealth);
        if (simulatesMana)
            Mana.SetGear(stats.MaxMana, stats.ManaRegenFactor);
    }

    /// <summary>The pool's size: <see cref="MaxHealth"/> plus what worn gear adds. The hearts scale to it.</summary>
    public int Max => MaxHealth + _maxBonus;

    /// <summary>
    /// Sets what worn gear adds to the pool (clamped to 0..<see cref="GearConfig.MaxHealthBonusCap"/>). A smaller
    /// pool pulls the health down with it; a larger one leaves it where it is, so putting gear on never heals.
    /// </summary>
    public void SetMaxBonus(int bonus)
    {
        _maxBonus = Math.Clamp(bonus, 0, GearConfig.MaxHealthBonusCap);
        if (Health > Max)
            Health = Max;
    }

    /// <summary>
    /// Damage feedback strength, 1 on a hit decaying to 0. Drives the screen-corner
    /// reddening; the screen shake is fired separately through <see cref="Camera.AddShake"/>.
    /// </summary>
    public float DamageFlash { get; private set; }

    public bool IsDead => Health <= 0;

    private float _lavaTimer;
    private BurnClock _carryBurn;
    private BurnClock _groundBurn;
    private float _suffocationTimer;

    /// <summary>
    /// Fall damage for a landing: nothing below <see cref="FallMinBlocks"/>, then 10 HP per
    /// block past the 4-block grace (5 blocks = 10 HP = 1 heart, 13 blocks = 90 HP), with no
    /// cap: armor and a ward take their share off this number and gear raises the pool, so a fall capped at the
    /// bare pool would leave anyone wearing something alive from any height. Takes the raw drop distance; callers own
    /// the threshold epsilon and the water/creative/flying immunity.
    /// </summary>
    public static int FallDamage(float dropBlocks)
    {
        if (dropBlocks < FallMinBlocks - 1e-3f)
            return 0;
        var blocks = (int)MathF.Floor(dropBlocks + 1e-3f);
        return Math.Max(0, (blocks - 4) * HpPerHeart);
    }

    /// <summary>
    /// Save-restore seam: sets the pool to a saved value, clamped to 0..<see cref="MaxHealth"/>,
    /// with no damage flash, no partial lava tick and no status effects. A saved 0 stays 0, so the owner's first
    /// tick respawns the player instead of loading them dead. The mana is left alone: the save
    /// restore and the client mirror set it explicitly.
    /// </summary>
    public void Restore(int health)
    {
        Health = Math.Clamp(health, 0, Max);
        ForgetLastBlow();
        DamageFlash = 0f;
        _lavaTimer = 0f;
        Breath.Refill();
        Effects.Clear();
        Exposure.Clear();
    }

    /// <summary>A blow with no named source: raw (no armor, no ward), and a death by it names no one.</summary>
    public void TakeDamage(int amount) => TakeDamage(amount, DamageSource.None);

    /// <summary><c>/kill</c>: the whole pool, past armor, under a cause and a line of its own.</summary>
    public void Kill() => TakeDamage(Health, DamageSource.Command,
        DeathMessages.CommandPhrases[Random.Shared.Next(DeathMessages.CommandPhrases.Length)]);

    /// <summary>Asked before anything takes health: true while nothing may (the player watches a scene). Null for never.</summary>
    internal Func<bool>? Spared { get; set; }

    // A cold hit flashes the frost crystals red instead of the whole screen (FrostVignette.Flash)
    private void Hurt(int amount, bool flash)
    {
        if (amount <= 0 || Spared?.Invoke() == true)
            return;
        Health = Math.Max(0, Health - amount);
        if (flash)
            DamageFlash = 1f;
        _secondsSinceCombat = 0f;
    }

    // A fresh pool starts out of combat, so it regenerates at once
    private float _secondsSinceCombat = PlayerConfig.RegenDelaySeconds;
    private float _regenCarry;

    /// <summary>The player just landed a blow: the combat clock restarts, like damage taken.</summary>
    public void NoteCombat() => _secondsSinceCombat = 0f;

    /// <summary>Told of every mob this player hits, hurt by it or not: its owner writes the kind into the player's Field
    /// Guide. Null where nothing is authoritative.</summary>
    internal Action<Mob>? Struck { get; set; }

    /// <summary>The player hit <paramref name="mob"/>, by hand, by a spell or by something they threw or shot.</summary>
    internal void NoteStruck(Mob mob) => Struck?.Invoke(mob);

    /// <summary>
    /// Passive regeneration, call every frame: out of combat (no damage taken or dealt for
    /// <see cref="PlayerConfig.RegenDelaySeconds"/>) the pool refills at
    /// <see cref="PlayerConfig.RegenPerSecond"/>, scaled by <see cref="PlayerConfig.RegenSprintFactor"/>
    /// while <paramref name="sprinting"/>; worn gear's <see cref="GearStats.HealthRegen"/> adds its points a second on
    /// top, in a fight too. Never past the pool, never while dead, and an <paramref name="immune"/> player (creative,
    /// flying) needs none.
    /// </summary>
    public void UpdateRegen(float deltaTime, bool sprinting, bool immune)
    {
        if (IsDead)
            return;
        _secondsSinceCombat += Math.Max(0f, deltaTime);
        var rate = RegenRate(sprinting, _secondsSinceCombat >= PlayerConfig.RegenDelaySeconds);
        if (immune || Health >= Max || rate <= 0f)
        {
            _regenCarry = 0f;
            return;
        }

        _regenCarry += rate * Math.Max(0f, deltaTime);
        var whole = (int)_regenCarry;
        if (whole <= 0)
            return;
        _regenCarry -= whole;
        Heal(whole);
    }

    /// <summary>The health a second this player regenerates: the out-of-combat rate (slowed by a sprint) once
    /// <paramref name="outOfCombat"/>, plus worn gear's regeneration always.</summary>
    public float RegenRate(bool sprinting, bool outOfCombat)
    {
        var gear = Gear?.Stats.HealthRegen ?? 0f;
        if (!outOfCombat) return gear;
        return PlayerConfig.RegenPerSecond * (sprinting ? PlayerConfig.RegenSprintFactor : 1f) + gear;
    }

    /// <summary>Whether there is anything to restore: alive and not at full health.</summary>
    public bool CanHeal => Health > 0 && Health < Max;

    /// <summary>Heals what a bandage or food restores, <paramref name="amount"/> raised by worn gear's
    /// <see cref="GearStats.HealingFactor"/>; false (nothing changes) when <see cref="Heal"/> would refuse.</summary>
    public bool HealFromItem(int amount) =>
        Heal((int)MathF.Round(amount * (Gear?.Stats.HealingFactor ?? 1f), MidpointRounding.AwayFromZero));

    /// <summary>The source of the last blow that landed, for the death message (see
    /// <see cref="DeathMessages"/>); <see cref="DamageSource.None"/> before any, after a respawn and after a source-less
    /// one. A dead pool records nothing further, so the death keeps its cause.</summary>
    public DamageSource LastSource { get; private set; }

    /// <summary>What the last blow's <see cref="DeathMessages.For"/> line names: a mob's display name, or a phrase;
    /// null for none.</summary>
    public string? LastKiller { get; private set; }

    /// <summary>A blow that names what dealt it, so the death
    /// message can say it, and worn armor reduces it (<see cref="ArmorRules"/>; the source-less overload is raw). The
    /// cold's hits leave <see cref="DamageFlash"/> alone: the frost crystals flash for them.</summary>
    public void TakeDamage(int amount, DamageSource source, string? killer = null)
    {
        if (IsDead || (source == DamageSource.Fall && NegatesFallDamage) || Spared?.Invoke() == true)
            return;
        // Worn armor takes points off the blow, down to its source's minimum (see ArmorRules)
        amount = ArmorRules.Reduce(amount, Armor, source);
        // A self cast's stone or iron skin softens a blow from outside (never magic, drowning or the weather)
        if (source is DamageSource.Mob or DamageSource.Fall or DamageSource.Lava or DamageSource.Cactus
            or DamageSource.Explosion)
            amount = (int)MathF.Round(amount * Effects.Ward.DamageFactor, MidpointRounding.AwayFromZero);
        if (amount <= 0)
            return;
        if (source == DamageSource.Mob)
            MobBlows++;
        LastSource = source;
        LastKiller = killer;
        Hurt(amount, flash: source != DamageSource.Cold);
    }

    /// <summary>
    /// Restores up to <paramref name="amount"/> HP (a bandage), clamped to the pool. False when
    /// there is nothing to restore (already full, or dead), so a use is never spent for nothing.
    /// </summary>
    public bool Heal(int amount)
    {
        if (amount <= 0 || !CanHeal)
            return false;
        Health = Math.Min(Max, Health + amount);
        return true;
    }

    /// <summary>Burns while <paramref name="inLava"/> and not <paramref name="immune"/>
    /// (creative/flight), and catches the <c>burning</c> status effect so the fire rides out of the
    /// pool. Leaving the lava (or going immune) clears the partial tick, so re-entry never eats an
    /// instant hit; the effect stays for its own duration.</summary>
    public void UpdateLava(float deltaTime, bool inLava, bool immune)
    {
        if (immune || !inLava)
        {
            _lavaTimer = 0f;
            return;
        }

        StatusEffects.Apply(this, immune: false, "burning");
        _lavaTimer += Math.Max(0f, deltaTime);
        while (_lavaTimer >= LavaTickSeconds)
        {
            _lavaTimer -= LavaTickSeconds;
            TakeDamage(LavaDamagePerTick, DamageSource.Lava);
        }
    }

    /// <summary>
    /// Burns the hands of a player carrying <paramref name="hotThings"/> hot things (<see cref="HotCarry"/>), softened by worn
    /// gloves and nothing for anyone immune to burning or <paramref name="immune"/> (creative and flight). It is only
    /// damage: the <c>burning</c> effect, which sets fire to things, stays out of it. True as the carrier starts to burn.
    /// </summary>
    public bool UpdateHotCarry(float deltaTime, int hotThings, bool immune) =>
        Burn(ref _carryBurn, deltaTime, HotCarry.DamagePerSecond(hotThings, Gear?.HeatproofOf(GearSlot.Gloves) ?? 0f),
            immune, DamageSource.HotCarry);

    /// <summary>Burns the feet of a player on ground that deals <paramref name="damagePerSecond"/>
    /// (<see cref="HotGround.Under"/>), softened by worn boots; the same rules as <see cref="UpdateHotCarry"/>. True as the
    /// burning starts.</summary>
    public bool UpdateHotGround(float deltaTime, float damagePerSecond, bool immune) =>
        Burn(ref _groundBurn, deltaTime, damagePerSecond * (1f - (Gear?.HeatproofOf(GearSlot.Feet) ?? 0f)),
            immune, DamageSource.HotGround);

    private bool Burn(ref BurnClock clock, float deltaTime, float damagePerSecond, bool immune, DamageSource source)
    {
        var safe = immune || IsDead || IsImmuneToEffect("burning");
        var points = clock.Step(deltaTime, safe ? 0f : damagePerSecond, out var begins);
        if (points > 0) TakeDamage(points, source);
        return begins;
    }

    /// <summary>Smothers while the head is stuck in a block (<see cref="BodyCollision.HeadStuck"/>) and not
    /// <paramref name="immune"/>. The first blow lands after a whole tick, and getting free clears the partial one, so
    /// a brush with a wall costs nothing.</summary>
    public void UpdateSuffocation(float deltaTime, bool headStuck, bool immune)
    {
        if (immune || !headStuck)
        {
            _suffocationTimer = 0f;
            return;
        }

        _suffocationTimer += Math.Max(0f, deltaTime);
        while (_suffocationTimer >= PlayerConfig.SuffocationTickSeconds)
        {
            _suffocationTimer -= PlayerConfig.SuffocationTickSeconds;
            TakeDamage(PlayerConfig.SuffocationDamagePerTick, DamageSource.Suffocation);
        }
    }

    /// <summary>Catches the <c>burning</c> status effect while the body stands in a lit campfire or in or on a
    /// burning block, unless
    /// <paramref name="immune"/> (creative and flight). Unlike lava it deals no damage of its own: the effect's damage
    /// over time does.</summary>
    public void UpdateCampfire(bool onFire, bool immune)
    {
        if (!onFire || immune) return;
        StatusEffects.Apply(this, immune: false, "burning");
    }

    /// <summary>The air under water; <see cref="UpdateBreath"/> advances it.</summary>
    public Breath Breath { get; } = new();

    /// <summary>Drains the air while the eye is under water and bills a drowning blow per tick once it
    /// is empty; <paramref name="immune"/> (creative/flight) never drains.</summary>
    public void UpdateBreath(float deltaTime, bool eyeUnderWater, bool immune)
    {
        var ticks = Breath.Step(deltaTime, eyeUnderWater, immune);
        for (var i = 0; i < ticks; i++)
            TakeDamage(PlayerConfig.DrownDamagePerTick, DamageSource.Drowning);
    }

    /// <summary>The mana pool; <see cref="UpdateMana"/> regenerates it.</summary>
    public PlayerMana Mana { get; } = new();

    /// <summary>Regenerates the mana; call every frame. A dead player does not regenerate.</summary>
    public void UpdateMana(float deltaTime)
    {
        if (IsDead)
            return;
        Mana.Regen(deltaTime);
    }

    /// <summary>The stamina pool. The side that moves the body ticks and spends it (the physics, through
    /// <see cref="Camera.Stamina"/>): singleplayer and a client for its own player.</summary>
    public PlayerStamina Stamina { get; } = new();

    /// <summary>The player's guard: raised by a held right-click on a shield or a sword, it blocks the next blow it can
    /// turn (<see cref="Guard.PlayerGuard"/>). Singleplayer's camera and each server player block through it.</summary>
    public Guard.PlayerGuard Guard { get; } = new();

    /// <summary>The status effects on the player; <see cref="UpdateEffects"/> ticks them in the
    /// authoritative simulation, and a client's copy is the server's mirror.</summary>
    public StatusEffectSet Effects { get; } = new();

    /// <summary>
    /// Ticks the status effects; call every frame in the authoritative simulation only. A dead or
    /// <paramref name="immune"/> player (creative, flight) has every effect cleared; otherwise a tick's
    /// damage lands as a <see cref="DamageSource.Magic"/> blow carrying the effect's death phrase.
    /// </summary>
    public void UpdateEffects(float deltaTime, bool immune)
    {
        if (IsDead || immune)
        {
            Effects.Clear();
            return;
        }
        var damage = Effects.Tick(deltaTime, Max);
        if (damage > 0)
            TakeDamage(damage, DamageSource.Magic, Effects.LastDamageEffect?.DeathMessage);
    }

    /// <summary>The climate's heat and cold gauges; <see cref="UpdateClimate"/> steps them in the authoritative
    /// simulation, and a client's copy is the server's mirror.</summary>
    public ClimateExposure Exposure { get; } = new();

    /// <summary>
    /// Steps the climate's gauges under <paramref name="conditions"/> against what worn gear holds off; call every
    /// frame in the authoritative simulation only. Past their threshold the heat bills <see cref="DamageSource.Heat"/>
    /// blows and the cold <see cref="DamageSource.Cold"/> hits (no armor; no status effect, so a frost spell's
    /// frostburn never stacks on the weather's damage). A dead or <paramref name="immune"/> player (creative, flight)
    /// has both gauges emptied.
    /// </summary>
    public void UpdateClimate(float deltaTime, in ClimateConditions conditions, bool immune)
    {
        if (IsDead || immune)
        {
            Exposure.Clear();
            return;
        }
        var step = Exposure.Step(deltaTime, conditions, Gear?.Climate ?? ClimateProtection.None);
        if (step.HeatDamage > 0)
            TakeDamage(step.HeatDamage, DamageSource.Heat);
        if (step.ColdDamage > 0)
            TakeDamage(step.ColdDamage, DamageSource.Cold);
    }

    /// <summary>A frost mob's cold lands on the body (<see cref="ClimateExposure.Chill"/>), softened by the worn warmth;
    /// nothing for a dead player. Authoritative simulation only.</summary>
    public void Chill(float amount)
    {
        if (!IsDead) Exposure.Chill(amount, Gear?.Climate ?? ClimateProtection.None);
    }

    /// <summary>Decays <see cref="DamageFlash"/>; call every frame.</summary>
    public void Update(float deltaTime) =>
        DamageFlash = Math.Max(0f, DamageFlash - Math.Max(0f, deltaTime) / DamageFlashSeconds);

    /// <summary>Simple respawn: full pool, fresh lava timer, full air and mana, no status effects. The
    /// caller owns the teleport.</summary>
    public void Respawn()
    {
        _suffocationTimer = 0f;
        _carryBurn.Clear();
        _groundBurn.Clear();
        Health = Max;
        _lavaTimer = 0f;
        Breath.Refill();
        Mana.Refill();
        Stamina.Refill();
        Guard.Lower();
        Effects.Clear();
        Exposure.Clear();
        ForgetLastBlow();
    }

    // A fresh pool died of nothing yet: a later death never names what hurt the life before
    private void ForgetLastBlow()
    {
        LastSource = DamageSource.None;
        LastKiller = null;
    }
}
