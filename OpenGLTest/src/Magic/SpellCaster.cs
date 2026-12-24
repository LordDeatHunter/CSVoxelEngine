using System;
using System.Numerics;
using VoxelEngine.Config;
using VoxelEngine.Content.Spells;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Channels;
using VoxelEngine.Player;

namespace VoxelEngine.Magic;

/// <summary>
/// The one seam every cast passes, owned by <see cref="World"/>; main thread only. A slot that holds a spell circle
/// goes on to <see cref="CircleCaster"/>; for an old spell it adds the
/// playing gate to <see cref="CastRules"/> and fires the <see cref="Effect"/> hook for an accepted
/// cast (or backfires a fizzle), then the cosmetic <see cref="Feedback"/> hook. A client only predicts:
/// it checks and paces, never spends mana and never fires the effect, so a client never edits a cell or
/// damages a mob; its server replays the cast and bills it. The client's feedback still runs, as a
/// prediction that never fizzles (the roll is the server's).
/// </summary>
internal sealed class SpellCaster
{
    private readonly World _world;
    private readonly bool _clientMode;

    internal SpellCaster(World world, bool clientMode)
    {
        _world = world;
        _clientMode = clientMode;
    }

    /// <summary>The local player's cast cooldown, in singleplayer and on a client.</summary>
    internal CastPacing LocalPacing { get; } = new();

    /// <summary>
    /// The effect seam: fired once per accepted cast in singleplayer and on a server, never on a
    /// client. <see cref="World"/> installs <see cref="SpellEffects.Cast"/> where it is authoritative.
    /// </summary>
    internal Action<SpellCast>? Effect { get; set; }

    /// <summary>
    /// The cosmetic side: called with the cast and whether it fizzled, for every accepted cast. On a client
    /// it is called as a prediction, never fizzled. <see cref="World"/> installs
    /// <see cref="SpellFeedback.OnCast"/> only where frames are drawn, so a headless server has none.
    /// </summary>
    internal Action<SpellCast, bool>? Feedback { get; set; }

    /// <summary>
    /// Judges and runs a cast of <paramref name="slot"/> for <paramref name="player"/> (see
    /// <see cref="CastRules.TryCast"/>): <see cref="CastVerdict.NotPlaying"/> unless the world is
    /// playing; on <see cref="CastVerdict.Cast"/> outside client mode the mana is billed and the
    /// effect fires (or the fizzle backfires); the <see cref="Feedback"/> hook follows any accepted cast.
    /// </summary>
    internal CastVerdict CastFor(PlayerContext player, int slot, CastPacing pacing, double now, double slackSeconds,
        float charge = 0f, bool onSelf = false)
    {
        if (!_world.IsPlaying) return CastVerdict.NotPlaying;
        // A slot that holds a spell circle is the circle caster's; the pace is shared. Only a circle is charged or
        // cast on its caster (an old spell's self shape is its own)
        if (CircleCastRules.HoldsCircle(player.Inventory, slot))
            return _world.Circles.CastFor(player, slot, pacing, now, slackSeconds, charge, onSelf);
        var verdict = CastRules.TryCast(player, slot, pacing, now, slackSeconds, spend: !_clientMode, out var cast);
        if (verdict != CastVerdict.Cast)
        {
            // A delivery that came too soon is the channel's own pace; any other refusal (the mana ran out) ends it
            if (verdict != CastVerdict.Cooldown) player.Channel.Stop();
            return verdict;
        }
        cast = cast with { Tip = _world.StaffTips.Of(player, cast.Staff) };
        if (_clientMode)
        {
            Hold(cast, now);
            Feedback?.Invoke(cast, false);
            return verdict;
        }
        // A fizzle still counts as a cast (the mana is gone, the gesture plays) but fires no effect; a held
        // channel rolls once, when it starts
        var fizzled = !cast.Continuing && CastRisk.Fizzles(cast.Stats, FizzleRoll());
        if (fizzled)
        {
            player.Channel.Stop();
            Backfire(cast);
        }
        else
        {
            // Held before the effect runs, which leaves a held channel's laser to the channel
            Hold(cast, now);
            Effect?.Invoke(cast);
        }
        Feedback?.Invoke(cast, fizzled);
        // Where no frame draws the cast (a server), the others see its burst in its element's color at the caster's
        // staff and hear it; the caster's own client predicted both at the click
        if (Feedback == null && !cast.Continuing)
            _world.SpellFx.Emit(SpellFx.Cast(BurstPoint(cast), fizzled, CastColor(cast.Design, fizzled),
                cast.Caster.PlayerId, cast.Caster.PlayerId));
        return verdict;
    }

    /// <summary>Where a cast's burst shows: the staff's tip, else the launch point ahead of the eye.</summary>
    internal static Vector3 BurstPoint(SpellCast cast) =>
        cast.Tip ?? SpellSparks.BurstOrigin(cast.Eye, cast.Direction);

    // A channeled cast starts or renews the caster's held channel; any other cast ends one
    private static void Hold(SpellCast cast, double now)
    {
        var look = ChannelLook.Of(cast);
        if (look.IsHeld)
            cast.Caster.Channel.Hold(look, cast.Caster.Inventory.SelectedToolInstance, cast.Slot, now);
        else
            cast.Caster.Channel.Stop();
    }

    /// <summary>The sRGB color of a cast's burst at the staff: the fizzle's, else its first stage's element's, else
    /// the default bolt color.</summary>
    internal static Vector3 CastColor(SpellDesign design, bool fizzled) =>
        fizzled ? SpellConfig.FizzleSparkColor
        : design.Stages[0].First(SpellPartKind.Element) is { } element ? SpellSparks.ColorOf(element)
        : SpellConfig.BoltDefaultColor;

    /// <summary>The fizzle roll in 0..1 (a test seam).</summary>
    internal Func<float> FizzleRoll { get; set; } = static () => Random.Shared.NextSingle();

    // A fizzle hurts the caster as a magic blow; a server tells the client
    private void Backfire(SpellCast cast)
    {
        var health = cast.Caster.Health;
        if (health == null) return;
        var damage = CastRisk.BackfireDamage(cast.Stats, PlayerHealth.MaxHealth, cast.Caster.IsCreative);
        if (damage <= 0) return;
        health.TakeDamage(damage, DamageSource.Magic, SpellConfig.BackfireDeathMessage);
        var players = _world.ServerPlayers;
        for (var i = 0; i < players.Count; i++)
            if (ReferenceEquals(players[i].Context, cast.Caster)) players[i].StatusDirty = true;
    }
}
