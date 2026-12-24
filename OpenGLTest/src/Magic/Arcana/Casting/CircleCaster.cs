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
/// seam a circle is cast through (<see cref="SpellCaster"/> hands it every cast of a slot that holds a circle): the
/// playing gate, <see cref="CircleCastRules"/>, the held channel, and then, only where the world is authoritative, the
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
    private readonly List<SpellBody> _launched = [];
    private bool _stepping;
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

    /// <summary>The cosmetic side, called for every accepted cast where frames are drawn (a client's as a prediction).</summary>
    internal Action<CircleCast>? Feedback { get; set; }

    /// <summary>Raised on the authoritative side when a cast was the caster's first of that spell, with the caster
    /// and the spell's reading: singleplayer shows the flourish, a server tells that one player.</summary>
    internal Action<PlayerContext, SpellReading>? Discovered { get; set; }

    /// <summary>Judges and runs a cast of <paramref name="slot"/> for <paramref name="player"/>.</summary>
    internal CastVerdict CastFor(PlayerContext player, int slot, CastPacing pacing, double now, double slackSeconds)
    {
        if (!_world.IsPlaying) return CastVerdict.NotPlaying;
        var verdict = CircleCastRules.TryCast(player, slot, pacing, now, slackSeconds, spend: !_clientMode, out var cast);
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
            _world.SpellFx.Emit(SpellFx.Cast(BurstPoint(cast), false, SpellLook.ColorOf(cast.Reading),
                player.PlayerId, player.PlayerId));
        return verdict;
    }

    /// <summary>Where a cast's burst shows: the staff's tip, else the launch point ahead of the eye.</summary>
    internal static Vector3 BurstPoint(in CircleCast cast) => cast.Tip ?? SpellSparks.BurstOrigin(cast.Eye, cast.Direction);

    /// <summary>Simulates the bodies in flight and posts what is left; nothing while the world is not playing.</summary>
    internal void Update(float deltaTime)
    {
        if (_forms == null || !_world.IsPlaying) return;
        _forms.Update(deltaTime);
        // A body may launch another as it steps (a split, an echo, a mote): those wait in _launched until the walk is
        // over, so the caps never take a body out from under it
        _stepping = true;
        for (var i = 0; i < _bodies.Count; i++)
        {
            if (_bodies[i].Step(deltaTime)) continue;
            _bodies.RemoveAt(i);
            i--;
        }
        _stepping = false;
        foreach (var body in _launched) Launch(body);
        _launched.Clear();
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
            Seconds = reading.Held ? SpellConfig.ChannelTickSeconds : 0f,
        };
    }

    // A body a form launched: past its caster's cap that caster's oldest ends, past the world's cap the oldest of all
    private void Launch(SpellBody body)
    {
        if (_stepping)
        {
            _launched.Add(body);
            return;
        }
        var own = 0;
        var oldest = -1;
        for (var i = 0; i < _bodies.Count; i++)
        {
            if (!ReferenceEquals(_bodies[i].Cast.Caster, body.Cast.Caster)) continue;
            own++;
            if (oldest < 0) oldest = i;
        }
        if (own >= FieldFormsConfig.MaxBodiesPerCaster) _bodies.RemoveAt(oldest);
        if (_bodies.Count >= CircleCastConfig.MaxBodies) _bodies.RemoveAt(0);
        body.Id = _nextBodyId++;
        _bodies.Add(body);
    }
}
