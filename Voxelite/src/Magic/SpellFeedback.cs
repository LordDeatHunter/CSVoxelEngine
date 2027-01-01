using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Charging;
using VoxelEngine.Magic.Arcana.Casting.Shapes;
using VoxelEngine.Magic.Beams;
using VoxelEngine.Magic.Channels;
using VoxelEngine.Magic.Sprites;
using VoxelEngine.Magic.Tip;
using VoxelEngine.Particles;
using VoxelEngine.Player;

namespace VoxelEngine.Magic;

/// <summary>
/// The cosmetic side of a cast, a <see cref="World"/> component built only where frames are drawn
/// (singleplayer and a client, never a headless server); main thread only. <see cref="OnCircleCast"/> is the
/// <see cref="CircleCaster.Feedback"/> hook: for the local player's own cast it plays the cast sound and bursts sparks
/// in the spell's color at the staff. Everything else a spell shows, and other players' whole spells, arrives as
/// <see cref="SpellFx"/> and is drawn by <see cref="Play"/>.
/// Held channels are drawn from each caster's channel state every frame (<see cref="Channels"/>,
/// <see cref="Streams"/>), every staff with a spell ready glows at its tip (<see cref="TipGlows"/>), and the circles'
/// spells show through their sprites (<see cref="Sprites"/>: bodies in flight, streams, landings).
/// Nothing here touches gameplay.
/// </summary>
internal sealed class SpellFeedback
{
    private readonly World _world;
    private readonly ChunkManager _chunks;
    private readonly BlockDebrisSystem _debris;
    private readonly List<SpellFlare> _flares = [];
    private readonly TipGlows _tipGlows;

    /// <summary>The flashed beams' lasers on screen, for the render pass.</summary>
    internal SpellBeams Beams { get; } = new();

    /// <summary>The held channels' lasers, one per caster, followed every frame.</summary>
    internal ChannelBeams Channels { get; }

    /// <summary>The held channels drawn as streams of puffs (a spray), one per caster.</summary>
    internal ChannelStreams Streams { get; }

    /// <summary>The landing sprites of the circles' spells.</summary>
    internal SpellImpacts Impacts { get; } = new();

    /// <summary>The self casts' wraps around the players' bodies.</summary>
    internal SelfWraps Wraps { get; } = new();

    /// <summary>The marks of the viewer's own echo ping, drawn through stone.</summary>
    internal EchoPings Pings { get; } = new();

    private readonly List<SpellSprite> _throughWalls = [];

    /// <summary>The held channels drawn as one bent ribbon (a jet), one per caster.</summary>
    internal ChannelJets Jets { get; }

    private readonly SpellShapes _shapes = new();
    private readonly GustSweep _gustSweep;
    private readonly ChargeOrbs _chargeOrbs;
    private readonly List<SpellSprite> _sprites = [];
    private float _bodyTrail;

    internal SpellFeedback(World world, ChunkManager chunks, BlockDebrisSystem debris)
    {
        _world = world;
        _chunks = chunks;
        _gustSweep = new GustSweep(chunks, debris);
        _debris = debris;
        _tipGlows = new TipGlows(world);
        Channels = new ChannelBeams(world, chunks, debris);
        Streams = new ChannelStreams(world, chunks);
        Jets = new ChannelJets(world, chunks);
        _chargeOrbs = new ChargeOrbs(world);
        Wraps.Locate = Locate;
    }

    // Where a player's feet are drawn here: the viewer's own (first person unless the shoulder view is mostly in), or
    // a remote player's
    private (Vector3 Feet, Vector3? Facing)? Locate(int playerId)
    {
        if (playerId == _world.Angling.LocalAnglerId)
            return (_world.Camera.Position - Vector3.UnitY * Camera.EyeHeight,
                _world.Camera.ShoulderBlend < 0.5f ? _world.Camera.Forward : null);
        foreach (var remote in _world.Others.Players)
            if (remote.Id == playerId)
                return (remote.Eye - Vector3.UnitY * Camera.EyeHeight, null);
        return null;
    }

    /// <summary>This frame's sprites drawn through stone: the marks of the viewer's echo ping.</summary>
    internal IReadOnlyList<SpellSprite> ThroughWalls()
    {
        _throughWalls.Clear();
        Pings.AppendTo(_throughWalls);
        return _throughWalls;
    }

    /// <summary>This frame's spell sprites, for the render pass: the bodies in flight, the streams' puffs and the
    /// landings.</summary>
    internal IReadOnlyList<SpellSprite> Sprites()
    {
        _sprites.Clear();
        var bodies = _world.Circles.Board.Views;
        foreach (var body in bodies)
            if (body.Shape == SpellBodyShape.Sprite)
                _sprites.Add(new SpellSprite(body.Position, body.Radius * 2f, body.Sprite, false, (float)_world.Clock.Now,
                    SpellLook.TintOf(body.Sprite, body.ColorSrgb), 1f));
        _shapes.AppendTo(bodies, (float)_world.Clock.Now, _world.Camera.Position, _sprites);
        Streams.AppendTo(_sprites);
        Jets.AppendTo(_sprites);
        _chargeOrbs.AppendTo(_sprites);
        Impacts.AppendTo(_sprites);
        Wraps.AppendTo(_sprites);
        return _sprites;
    }

    /// <summary>This frame's flares, for the render pass: every staff's tip glow and every held channel's two ends,
    /// read off the bodies as they are posed right now.</summary>
    internal IReadOnlyList<SpellFlare> Flares()
    {
        _flares.Clear();
        _tipGlows.AppendFlares(_flares);
        Channels.AppendFlares(_flares);
        return _flares;
    }

    /// <summary>
    /// Draws one spell effect: this world's own (singleplayer) or one a
    /// server sent. A line, a ring and a landing are sparks at once, a beam a laser (<see cref="Beams"/>).
    /// </summary>
    internal void Play(SpellFx fx)
    {
        switch (fx.Kind)
        {
            case SpellFxKind.Line:
                SpellSparks.Line(_debris, fx.From, fx.To, fx.ColorSrgb);
                break;
            case SpellFxKind.Beam:
                Beams.Add(fx.From, fx.To, fx.ColorSrgb, fx.Size);
                break;
            case SpellFxKind.Ring:
                SpellSparks.Ring(_debris, fx.From, fx.Size, fx.ColorSrgb);
                break;
            case SpellFxKind.Wrap:
                Wraps.Add(fx.CasterId, fx.From, fx.Sprite, SpellLook.TintOf(fx.Sprite, fx.ColorSrgb), (int)fx.Size);
                _world.Sounds.PlayAt(SfxLibrary.SpellCastGroup, fx.From + Vector3.UnitY);
                break;
            case SpellFxKind.Ping:
                SpellSparks.Ring(_debris, fx.From, MathF.Min(fx.Size, 6f), fx.ColorSrgb);
                if (fx.CasterId == _world.Angling.LocalAnglerId)
                    Pings.Start(fx.From, fx.Size, fx.Sprite, fx.ColorSrgb, _chunks, _world.Mobs);
                break;
            case SpellFxKind.Cast:
                var staff = DrawnTip(fx) ?? fx.From;
                SpellSparks.Burst(_debris, staff, fx.ColorSrgb);
                _world.Sounds.PlayAt(SfxLibrary.SpellCastGroup, staff);
                break;
            default:
                SpellSparks.Impact(_debris, fx.From, fx.ColorSrgb);
                Impacts.Add(fx.From, fx.Sprite, fx.Size, SpellLook.TintOf(fx.Sprite, fx.ColorSrgb));
                break;
        }
    }

    /// <summary>
    /// The feedback of one accepted cast of a spell circle (<see cref="CircleCaster.Feedback"/>), for the local
    /// player's own casts only: the cast sound and the burst at the staff's tip in the spell's color, once per cast
    /// (a held form's further ticks show nothing more; its stream or beam is drawn from the held channel).
    /// </summary>
    internal void OnCircleCast(CircleCast cast)
    {
        if (cast.Caster.Camera == null || cast.Continuing) return;
        // A cast on yourself shows as its wrap, which the authoritative side sends to everyone; here only its sound
        if (cast.OnSelf)
        {
            _world.Sounds.Play(SfxLibrary.SpellCastGroup);
            return;
        }
        _world.Sounds.Play(SfxLibrary.SpellCastGroup);
        SpellSparks.Burst(_debris, CircleCaster.BurstPoint(cast), SpellLook.ColorOf(cast.Reading));
    }

    // The tip of the staff the effect's caster is drawn with here; null when it names none or the caster is not in view
    private Vector3? DrawnTip(SpellFx fx) => fx.CasterId == 0 ? null : _world.StaffTips.OfRemote(fx.CasterId);

    // Every spell body in flight sheds a spark of its color now and then
    private void TrailBodies(float deltaTime)
    {
        _bodyTrail -= deltaTime;
        if (_bodyTrail > 0f) return;
        _bodyTrail = CircleCastConfig.BodyTrailSeconds;
        foreach (var body in _world.Circles.Board.Views)
            // Only what flies sheds: a spike or a patch that stands where it is does not
            if (body.Velocity.LengthSquared() > 1f && SpellShapes.Trails(body.Shape))
                _debris.Spark(body.Position, body.ColorSrgb, MathF.Min(body.Radius, 0.6f) * 0.5f, 1, SpellConfig.BoltSparkSpeed,
                    SpellConfig.BoltSparkSize);
    }

    /// <summary>Ages everything on screen and sheds what flies its sparks.</summary>
    internal void Update(float deltaTime)
    {
        Beams.Update(deltaTime);
        Channels.Update(deltaTime);
        Streams.Update(deltaTime);
        _chargeOrbs.Update(deltaTime);
        Impacts.Update(deltaTime);
        Wraps.Update(deltaTime);
        Pings.Update(deltaTime);
        _world.Circles.Flourish.Update(deltaTime);
        if (!_world.IsPlaying) return;
        TrailBodies(deltaTime);
        _gustSweep.Update(deltaTime, _world.Circles.Board.Views);
    }
}
