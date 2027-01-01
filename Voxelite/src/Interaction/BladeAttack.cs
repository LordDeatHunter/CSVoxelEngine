using System;
using VoxelEngine.Audio;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Player;

namespace VoxelEngine.Interaction;

/// <summary>
/// The left click with a blade in hand, for the local player: the short blade's slice combo (<see cref="SliceCombo"/>),
/// the sword's chain (<see cref="SwordCombo"/>) with its charged heavy blow, and the scythe's sweep
/// (<see cref="ReapSwing"/>). A combo goes on only with a click let go in time (<see cref="HeavyCharge"/> tells it from
/// a hold), so a button held down never chains swings: on a sword it charges the heavy blow, once the swing playing is
/// over. The swings' animation lives in <see cref="PlayerModel"/>, and what a landed one strikes in
/// <see cref="LeftClickAction.LandSwing"/>. Owned by <see cref="LeftClickAction"/>; main thread only.
/// </summary>
internal sealed class BladeAttack(World world, LeftClickAction leftClick, bool clientMode)
{
    private readonly SliceCombo _slice = new();
    private readonly SwordCombo _sword = new();
    private readonly HeavyCharge _press = new();
    private readonly ReapSwing _reap = new();
    // The per-swing latch that lands a combo swing's damage once, at its impact frame
    private bool _landed;
    // The share of a full charge the heavy blow in flight was let go with
    private float _heavyShare;
    // The blade the state above belongs to: another one in hand starts over
    private ushort _bladeId;

    private Camera Camera => world.Camera;
    private PlayerModel Player => world.Player;

    /// <summary>Whether a scythe's sweep is in flight, its slow pull-back included.</summary>
    internal bool IsReaping => _reap.InFlight;

    /// <summary>Whether <paramref name="held"/> is a blade, whose left click swings it and never mines.</summary>
    internal static bool Owns(Item held) => held.Attack is AttackPattern.Slice or AttackPattern.Sword or AttackPattern.Scythe;

    /// <summary>Advances the held <paramref name="blade"/> by one frame of the attack button.</summary>
    internal void Update(Item blade, bool justPressed, bool isHolding, float deltaTime, PlayerContext player)
    {
        if (blade.Id != _bladeId)
        {
            Reset();
            _bladeId = blade.Id;
        }

        switch (blade.Attack)
        {
            case AttackPattern.Slice:
                UpdateSlice(blade, justPressed, isHolding, deltaTime, player);
                break;
            case AttackPattern.Sword:
                UpdateSword(blade, justPressed, isHolding, deltaTime, player);
                break;
            case AttackPattern.Scythe:
                UpdateScythe(blade, isHolding, player);
                break;
        }
    }

    /// <summary>Abandons everything in flight: a swing not landed yet strikes nothing, a buffered one never starts and a
    /// raised blade comes down unstruck (the item was switched away, a guard came up, the player went down).</summary>
    internal void Reset()
    {
        DropPress();
        _slice.Reset();
        _sword.Reset();
        _reap.Cancel();
        _landed = false;
        _bladeId = 0;
    }

    /// <summary>
    /// The short blade's two-phase combo. A press with no swing playing starts a right-to-left swing at once; a click made
    /// while one plays adds the left-to-right return at half power when it is let go in time (<see cref="SliceCombo"/>).
    /// Damage lands once per swing at the impact frame (<see cref="PlayerModel.SliceImpactProgress"/>), so targets must
    /// still be in the hemisphere then; a connected client sends the swing to the server instead of striking anything itself.
    /// </summary>
    private void UpdateSlice(Item blade, bool justPressed, bool isHolding, float deltaTime, PlayerContext player)
    {
        _slice.Update(deltaTime);
        if (justPressed && _slice.Press())
        {
            StartSlice(blade);
            justPressed = false;
        }
        var step = _press.Update(deltaTime, justPressed, isHolding, heavy: null, canCharge: false);
        if (step == HeavyChargeStep.Tap ? _slice.Click() : step == HeavyChargeStep.Late && _slice.Press())
            StartSlice(blade);

        if (!_slice.Active)
            return;

        if (!_landed && Player.SliceProgress >= PlayerModel.SliceImpactProgress)
        {
            _landed = true;
            var returnSwing = _slice.ReturnSwing;
            leftClick.LandSwing(player, returnSwing ? NetAttackKind.SliceReturn : NetAttackKind.Slice,
                Combat.SliceDamage(blade, returnSwing, DamageFactor(player)), Combat.SliceTargets, cone: false,
                MobConfig.SlimePunchShoveSpeed, hitStopWeight: 0f);
        }

        if (!Player.IsSlicing && _slice.Advance())
            StartSlice(blade);
    }

    /// <summary>
    /// The sword's chain and its heavy blow. A click let go while a swing plays buffers the next of the chain, one let go
    /// soon after continues it, and a later one starts over at the cut (<see cref="SwordCombo"/>); a press held past a tap
    /// charges the heavy blow instead (<see cref="UpdatePress"/>). Damage lands once per swing at its impact frame
    /// (<see cref="PlayerModel.SwordImpactProgress"/>) with that swing's reach, power and shove (<see cref="SwordSwings"/>);
    /// a connected client sends the swing to the server instead of striking anything itself.
    /// </summary>
    private void UpdateSword(Item blade, bool justPressed, bool isHolding, float deltaTime, PlayerContext player)
    {
        _sword.Update(deltaTime);
        // Without a heavy blow there is nothing to tell a first press from, so it swings at once
        if (justPressed && blade.Heavy == null && _sword.Press())
        {
            StartSword(blade);
            justPressed = false;
        }
        UpdatePress(blade, justPressed, isHolding, deltaTime);

        if (!_sword.Active)
            return;

        var swing = _sword.Swing;
        if (!_landed && Player.SwordProgress >= PlayerModel.SwordImpactProgress(swing))
        {
            _landed = true;
            LandSword(blade, swing, player, swing == SwordSwing.Heavy ? _heavyShare : 0f);
        }

        if (!Player.IsSwordSwinging && _sword.Advance())
            StartSword(blade);
    }

    /// <summary>
    /// Tells the sword's clicks from its holds (<see cref="HeavyCharge"/>): a click goes to the chain; a hold raises the
    /// blade (slowing the walk) once no swing is playing and while the player can pay the full blow, and a release then
    /// always brings the heavy blow down (<see cref="BringDown"/>). A hold let go before the blade went up starts the chain
    /// over, or does nothing while a swing still plays, so it never adds a combo swing.
    /// </summary>
    private void UpdatePress(Item blade, bool justPressed, bool isHolding, float deltaTime)
    {
        var heavy = blade.Heavy;
        var stamina = Camera.Stamina;
        var free = Camera.IsCreative || Camera.IsFlying;
        var canCharge = heavy != null && !_sword.Active
                        && (free || stamina == null || stamina.Current >= heavy.StaminaCost);
        var step = _press.Update(deltaTime, justPressed, isHolding, heavy, canCharge);
        Camera.ChargingHeavy = _press.Charging;
        switch (step)
        {
            case HeavyChargeStep.BeginCharge:
                Player.StartSwordCharge(Combat.SwordPace(blade));
                RaiseHeavyCharge(lowered: false);
                break;
            case HeavyChargeStep.Heavy:
                BringDown(heavy!, free ? null : stamina);
                break;
            case HeavyChargeStep.Tap:
                if (_sword.Click()) StartSword(blade);
                break;
            case HeavyChargeStep.Late:
                if (_sword.Restart()) StartSword(blade);
                break;
        }
    }

    /// <summary>
    /// Lets the raised blade go: the heavy blow comes down as strong as the share of its charge
    /// (<see cref="HeavyProfile.DamageFactorAt"/>), which costs <paramref name="stamina"/> (null for a player who pays
    /// nothing) the same share of the full blow. A pool that ran low while charging (a jump) weakens the blow to what it
    /// can still pay instead of refusing it. The animation plays on from wherever the rising blade is.
    /// </summary>
    private void BringDown(HeavyProfile heavy, PlayerStamina? stamina)
    {
        _heavyShare = _press.Share;
        if (stamina != null)
        {
            _heavyShare = MathF.Min(_heavyShare, heavy.AffordableShare(stamina.Current));
            stamina.Drain(heavy.StaminaCostAt(_heavyShare));
        }
        _sword.BeginHeavy();
        Player.ReleaseSwordCharge();
        PlaySwoosh();
        _landed = false;
    }

    /// <summary>
    /// A scythe's swing (<see cref="ReapSwing"/>, <see cref="SwordSwing.ScytheReap"/>): a press, or the button held
    /// once the last swing is over, starts the sweep; at its impact, halfway through the sweep, the mobs it reaches are
    /// struck like a sword's cut and the grass, ferns and webs round the block under the crosshair (else ahead of the
    /// feet) are reaped (<see cref="Interaction.Players.PlayerActions.ReapFor"/>; a client asks the server with a
    /// <see cref="NetIntentKind.Reap"/> intent), unless the scythe has no sweep. The hotbar is
    /// locked meanwhile (<see cref="LeftClickAction.IsBlowInFlight"/>).
    /// </summary>
    private void UpdateScythe(Item blade, bool isHolding, PlayerContext player)
    {
        const SwordSwing swing = SwordSwing.ScytheReap;
        switch (_reap.Update(isHolding, Player.IsSwordSwinging, Player.SwordProgress))
        {
            case ReapStep.Start:
                Player.StartSword(swing);
                PlaySwoosh();
                break;
            case ReapStep.Land:
                LandSword(blade, swing, player);
                if (blade.Sweep == null) break;
                var center = ScytheSweep.Center(leftClick.HasSelectedBlock ? leftClick.SelectedBlockPosition : null, player.Eye,
                    player.ViewDirection);
                world.Actions.ReapFor(player, center);
                world.Intents.RaiseIntent(WorldIntent.Reap(player.Eye, player.ViewDirection, center));
                break;
        }
    }

    private void StartSlice(Item blade)
    {
        Player.StartSlice(_slice.Direction, Combat.SliceSeconds(blade));
        PlaySwoosh();
        _landed = false;
    }

    private void StartSword(Item blade)
    {
        Player.StartSword(_sword.Swing, Combat.SwordPace(blade));
        PlaySwoosh();
        _landed = false;
    }

    // The charge share is a heavy blow's; every other swing has none
    private void LandSword(Item blade, SwordSwing swing, PlayerContext player, float charge = 0f) =>
        leftClick.LandSwing(player, NetAttacks.OfSword(swing),
            Combat.SwordDamage(blade, swing, DamageFactor(player), charge), SwordSwings.MaxTargets(swing),
            SwordSwings.IsCone(swing), MobConfig.SlimePunchShoveSpeed * SwordSwings.ShoveFactor(swing, charge),
            SwordSwings.HitStopWeight(swing, charge), charge);

    private void PlaySwoosh() => world.Sounds.Play(SfxLibrary.SwooshGroup);

    // The damage multiplier of the gear the player wears
    private static float DamageFactor(PlayerContext player) => player.Inventory.Equipment.Stats.DamageFactor;

    private void DropPress()
    {
        if (!_press.Pending) return;
        _press.Reset();
        Camera.ChargingHeavy = false;
        LowerBlade();
    }

    // A raised blade comes down unstruck
    private void LowerBlade()
    {
        if (Player.IsChargingSword) RaiseHeavyCharge(lowered: true);
        Player.CancelSwordCharge();
    }

    // A connected client tells the server the blade went up or came down unstruck: the others see it, and the server
    // times the charge from it
    private void RaiseHeavyCharge(bool lowered)
    {
        if (clientMode)
            world.Intents.RaiseIntent(WorldIntent.HeavyCharge(Camera.AimEye, Camera.LastAimDirection, lowered));
    }
}
