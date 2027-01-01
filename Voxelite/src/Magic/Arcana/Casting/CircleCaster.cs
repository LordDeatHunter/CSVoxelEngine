using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Magic.Tip;
using VoxelEngine.Player;
using VoxelEngine.Status;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// The runtime of the spell circles, owned by <see cref="World"/>; main thread only. <see cref="CastFor"/> is the one
/// seam a spell is cast through (behind <see cref="CircleCaster.CastFor"/>): the playing gate, <see cref="CircleCastRules"/>, the held channel, and then, only where the world is authoritative, the
/// spell's <see cref="ISpellForm"/> with its traits, aimed by the one aim rule (<see cref="SpellAim"/>) so that it
/// leaves the staff's tip. The first cast of a spell writes it into the caster's study
/// (<see cref="ArcanaStudy.Discover"/>) and reports it through <see cref="Discovered"/>. A client only predicts: it
/// checks and paces, holds the channel and shows its own cast, and never runs a form. The bodies forms launch are
/// simulated here (<see cref="Update"/>) and posted on the <see cref="Board"/> for every side to draw.
/// </summary>
internal sealed class CircleCaster
{
    private readonly World _world;
    private readonly ChunkManager _chunks;
    private readonly bool _clientMode;
    private readonly FormWorld? _forms;
    private readonly List<SpellBody> _bodies = [];
    private int _nextBodyId = 1;

    /// <summary>A caster for <paramref name="world"/>; <paramref name="blocks"/> is null on a client, which runs no form.</summary>
    internal CircleCaster(World world, ChunkManager chunks, StatusEffectBlockWriter? blocks, bool clientMode)
    {
        _world = world;
        _chunks = chunks;
        _clientMode = clientMode;
        _forms = blocks == null ? null : new FormWorld(world, chunks, blocks, Launch, () => _bodies);
    }

    /// <summary>The spell bodies to draw: this world's own, or on a client the server's.</summary>
    internal SpellBodyBoard Board { get; } = new();

    /// <summary>The local player's "spell discovered" flourish.</summary>
    internal SpellDiscoveries Flourish { get; } = new();

    /// <summary>The live bodies, oldest first (empty on a client).</summary>
    internal IReadOnlyList<SpellBody> Bodies => _bodies;

    /// <summary>What the forms and traits act on the world through; null where nothing is simulated (a client).</summary>
    internal FormWorld? Forms => _forms;

    /// <summary>The local player's cast pace; a server paces each of its players itself.</summary>
    internal CastPacing LocalPacing { get; } = new();

    /// <summary>The cosmetic side, called for every accepted cast where frames are drawn (a client's as a prediction).</summary>
    internal Action<CircleCast>? Feedback { get; set; }

    /// <summary>Raised on the authoritative side when a cast was the caster's first of that spell, with the caster
    /// and the spell's reading: singleplayer shows the flourish, a server tells that one player.</summary>
    internal Action<PlayerContext, SpellReading>? Discovered { get; set; }

    /// <summary>Judges and runs a cast of <paramref name="slot"/> for <paramref name="player"/>, released at
    /// <paramref name="charge"/> of a full charge (0 for a tap); <paramref name="onSelf"/> casts it on the caster
    /// (sneak + right-click), by the same price, pace and discovery (<see cref="CastSelf"/>).</summary>
    internal CastVerdict CastFor(PlayerContext player, int slot, CastPacing pacing, double now, double slackSeconds,
        float charge = 0f, bool onSelf = false)
    {
        if (!_world.IsPlaying) return CastVerdict.NotPlaying;
        // Any cast, accepted or not, is what a held charge was for
        player.Charge.Drop();
        var verdict = CircleCastRules.TryCast(player, slot, pacing, now, slackSeconds, spend: !_clientMode, out var cast,
            charge, onSelf);
        if (verdict == CastVerdict.Cast && onSelf) return CastSelf(player, cast);
        if (verdict != CastVerdict.Cast)
        {
            // A tick that came too soon is the held form's own pace; any other refusal (the mana ran out) ends it
            if (verdict != CastVerdict.Cooldown) player.Channel.Stop();
            return verdict;
        }
        cast = cast with { Tip = _world.StaffTips.Of(player, cast.Staff) };
        var form = SpellForms.Of(cast.Reading.Form.Form);
        var look = form.Channel(cast.Reading);
        if (look.IsHeld)
            player.Channel.Hold(look, player.Inventory.SelectedToolInstance, slot, now);
        else
            player.Channel.Stop();

        if (_forms != null)
        {
            var aimed = Aimed(cast, _forms);
            form.Cast(aimed);
            aimed.Traits.Cast(aimed);
            if (player.Inventory.Arcana.Discover(cast.Reading)) Discovered?.Invoke(player, cast.Reading);
        }
        Feedback?.Invoke(cast);
        // Where no frame draws the cast (a server), the others see its burst at the caster's staff and hear it; the
        // caster's own client predicted both at the click
        if (Feedback == null && !cast.Continuing)
            _world.SpellFx.Emit(SpellFx.Cast(BurstPoint(cast), SpellLook.ColorOf(cast.Reading),
                player.PlayerId, player.PlayerId));
        return verdict;
    }

    // An accepted cast on the caster itself: no channel is held (a held heart on yourself is one cast), the heart and
    // the ring's traits act on the caster (Self/SelfDelivery), the first one discovers the spell like any cast
    private CastVerdict CastSelf(PlayerContext player, CircleCast cast)
    {
        player.Channel.Stop();
        cast = cast with { Tip = _world.StaffTips.Of(player, cast.Staff) };
        if (_forms != null)
        {
            var form = Aimed(cast, _forms);
            Self.SelfDelivery.Deliver(new Self.SelfCast
            {
                Caster = player,
                Target = player,
                Reading = cast.Reading,
                Self = Self.SelfReading.Of(cast.Reading),
                Form = form,
            });
            if (player.Inventory.Arcana.Discover(cast.Reading)) Discovered?.Invoke(player, cast.Reading);
            player.Quests?.OnSelfCast();
        }
        Feedback?.Invoke(cast);
        // Where no frame draws the cast (a server), the others see the burst at the caster's staff and hear it
        if (Feedback == null)
            _world.SpellFx.Emit(SpellFx.Cast(BurstPoint(cast), SpellLook.ColorOf(cast.Reading),
                player.PlayerId, player.PlayerId));
        return CastVerdict.Cast;
    }

    /// <summary>Where a cast's burst shows: the staff's tip, else the launch point ahead of the eye.</summary>
    internal static Vector3 BurstPoint(in CircleCast cast) => cast.Tip ?? SpellSparks.BurstOrigin(cast.Eye, cast.Direction);

    /// <summary>Simulates the bodies in flight and posts what is left; nothing while the world is not playing.</summary>
    internal void Update(float deltaTime)
    {
        if (_forms == null || !_world.IsPlaying) return;
        _forms.Update(deltaTime);
        for (var i = 0; i < _bodies.Count; i++)
        {
            if (_bodies[i].Step(deltaTime)) continue;
            _bodies.RemoveAt(i);
            i--;
        }
        Board.Post(_bodies);
    }

    // The cast as its form receives it: aimed from the eye, leaving the tip
    private FormCast Aimed(in CircleCast cast, FormWorld forms)
    {
        var reading = cast.Reading;
        var range = MathF.Max(reading.Reach, CircleCastConfig.MinAimBlocks);
        var aim = SpellAim.Resolve(cast.Eye, cast.Direction, cast.Tip, range, _chunks, _world.Mobs);
        return new FormCast
        {
            Caster = cast.Caster,
            Reading = reading,
            Traits = SpellTraits.Of(reading),
            World = forms,
            Origin = aim.Origin,
            Direction = aim.Direction,
            Target = aim.Target,
            FromTip = aim.FromTip,
            Continuing = cast.Continuing,
            Seconds = reading.Held && !cast.OnSelf ? SpellConfig.ChannelTickSeconds : 0f,
            Charge = cast.Charge,
        };
    }

    // A body a form launched: past the caster's own cap its oldest ends, past the cap of all the oldest of all
    private void Launch(SpellBody body)
    {
        // A body may launch another while the bodies are stepped, so the one over the cap is not taken out here: it
        // ends at its next step
        var (own, all) = (0, 0);
        SpellBody? ownOldest = null;
        SpellBody? oldest = null;
        foreach (var live in _bodies)
        {
            if (live.Expired) continue;
            all++;
            oldest ??= live;
            if (!ReferenceEquals(live.Cast.Caster, body.Cast.Caster)) continue;
            own++;
            ownOldest ??= live;
        }
        if (own >= FormFlightConfig.MaxBodiesPerCaster) ownOldest!.Expire();
        else if (all >= CircleCastConfig.MaxBodies) oldest!.Expire();
        body.Id = _nextBodyId++;
        _bodies.Add(body);
    }
}
