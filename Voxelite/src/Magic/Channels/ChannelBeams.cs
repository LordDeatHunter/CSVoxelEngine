using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Magic.Beams;
using VoxelEngine.Magic.Tip;
using VoxelEngine.Particles;

namespace VoxelEngine.Magic.Channels;

/// <summary>
/// The held channels drawn as lasers, a <see cref="World"/> component built only where frames are drawn; main thread
/// only and purely cosmetic. There is one beam per caster who holds a <see cref="ChannelForm.Beam"/> channel (the
/// local player's own <see cref="HeldChannel"/>, a remote player's as the server lists it), and it is followed every
/// frame, not on the channel's ticks: it leaves the caster's drawn staff tip, runs to where that caster's crosshair
/// lands (<see cref="SpellAim"/>, the rule the authoritative deliveries use), and its far end trails the aim by
/// <see cref="SpellConfig.ChannelFollowSeconds"/>. When the channel ends (the button, the mana, the slot, a death, a
/// player gone) the beam thins out over <see cref="SpellConfig.ChannelTailSeconds"/> where it last pointed. What the
/// channel does stays on the tick, on the authoritative side.
/// </summary>
internal sealed class ChannelBeams
{
    // The local player's key among the casters; a remote player's is its id, which is never negative
    private const int LocalKey = -1;

    private sealed class Track
    {
        public readonly SpellBeam Beam = new() { Held = true, Strength = 0f };
        public float SparkTimer;
        public bool Followed;
    }

    private readonly World _world;
    private readonly ChunkManager _chunks;
    private readonly BlockDebrisSystem _debris;
    private readonly Dictionary<int, Track> _tracks = [];
    private readonly List<int> _ended = [];
    private readonly List<SpellBeam> _active = [];

    internal ChannelBeams(World world, ChunkManager chunks, BlockDebrisSystem debris)
    {
        _world = world;
        _chunks = chunks;
        _debris = debris;
    }

    /// <summary>The channel lasers on screen, those in their tail included.</summary>
    internal IReadOnlyList<SpellBeam> Active => _active;

    /// <summary><see cref="Active"/> after <see cref="Anchor"/>: what the render pass draws.</summary>
    internal IReadOnlyList<SpellBeam> Anchored()
    {
        Anchor();
        return _active;
    }

    /// <summary>
    /// One frame: ends the local player's channel if it can no longer be held (<see cref="HeldChannel.Tick"/>), poses
    /// its body for a held one, then follows every held beam and thins out the ended ones.
    /// </summary>
    internal void Update(float deltaTime)
    {
        foreach (var track in _tracks.Values)
            track.Followed = false;

        var local = _world.LocalPlayer.LocalContext();
        local.Channel.Tick(_world.Inventory, local.Health?.IsDead ?? false, _world.Clock.Now);
        _world.Player.Channeling = local.Channel.IsHeld;
        _world.Player.ChargingSpell = local.Charge.IsHeld;
        if (local.Channel.Look.Form == ChannelForm.Beam && _world.StaffTips.Local() is { } localTip)
            Follow(LocalKey, local.Channel.Look, local.Eye, local.Forward, localTip, deltaTime);
        foreach (var remote in _world.Others.Players)
            if (remote.Staff.Channel.Form == ChannelForm.Beam && StaffTips.Of(remote) is { } remoteTip)
                Follow(remote.Id, remote.Staff.Channel, remote.Eye, Vector3Utils.FromYawPitch(remote.Yaw, remote.Pitch),
                    remoteTip, deltaTime);

        _ended.Clear();
        _active.Clear();
        foreach (var (key, track) in _tracks)
        {
            if (!track.Followed)
                track.Beam.Strength -= deltaTime / SpellConfig.ChannelTailSeconds;
            if (track.Beam.Strength <= 0f) _ended.Add(key);
            else _active.Add(track.Beam);
        }
        foreach (var key in _ended)
            _tracks.Remove(key);
    }

    /// <summary>
    /// Puts every beam's start on its caster's staff tip as it is posed right now. Called as the frame is drawn, after
    /// the camera and the bodies have moved, so the laser leaves the drawn staff and not where it was an update ago.
    /// </summary>
    internal void Anchor()
    {
        foreach (var (key, track) in _tracks)
            if ((key == LocalKey ? _world.StaffTips.Local() : _world.StaffTips.OfRemote(key)) is { } tip)
                track.Beam.From = tip;
    }

    /// <summary>Adds the flare each channel leaves its staff through and the one where it lands.</summary>
    internal void AppendFlares(List<SpellFlare> flares)
    {
        foreach (var beam in _active)
        {
            flares.Add(new SpellFlare(beam.From, beam.ColorSrgb, SpellConfig.ChannelTipRadiusBlocks, beam.Strength,
                beam.Glow, SpellFlareKind.Tip));
            if (beam.Landed)
                flares.Add(new SpellFlare(beam.To, beam.ColorSrgb, SpellConfig.ChannelContactRadiusBlocks, beam.Strength,
                    beam.Glow, SpellFlareKind.Contact));
        }
    }

    // One held beam for this frame: aimed like a delivery, flown to its end at once, the far end eased toward it
    private void Follow(int key, ChannelLook look, Vector3 eye, Vector3 forward, Vector3 tip, float deltaTime)
    {
        var aim = SpellAim.Resolve(eye, forward, tip, look.Range, _chunks, _world.Mobs);
        var bolt = new SpellProjectile(aim.Origin, aim.Direction, SpellConfig.ProjectileSpeed, look.Range);
        var flight = bolt.Resolve(_chunks, _world.Mobs);

        var started = !_tracks.TryGetValue(key, out var track);
        if (started)
            _tracks[key] = track = new Track();
        var beam = track!.Beam;
        beam.From = tip;
        beam.To = started ? bolt.Position : Vector3.Lerp(beam.To, bolt.Position, FollowShare(deltaTime));
        beam.ColorSrgb = look.ColorSrgb;
        beam.Glow = look.Glow;
        beam.Landed = flight is SpellFlight.HitCell or SpellFlight.HitMob;
        beam.Strength = MathF.Min(1f, beam.Strength + deltaTime / SpellConfig.ChannelRiseSeconds);
        track.Followed = true;

        if (!beam.Landed) return;
        track.SparkTimer -= deltaTime;
        if (track.SparkTimer > 0f) return;
        track.SparkTimer = SpellConfig.ChannelContactSparkSeconds;
        _debris.Spark(beam.To, look.ColorSrgb, SpellConfig.ProjectileHalfExtent, 1, SpellConfig.ImpactSparkSpeed,
            SpellConfig.BoltSparkSize);
    }

    /// <summary>The share of the way to the aim a beam's far end closes in <paramref name="deltaTime"/> seconds: it
    /// trails by <see cref="SpellConfig.ChannelFollowSeconds"/>, whatever the frame rate.</summary>
    internal static float FollowShare(float deltaTime) =>
        1f - MathF.Exp(-MathF.Max(0f, deltaTime) / SpellConfig.ChannelFollowSeconds);
}
