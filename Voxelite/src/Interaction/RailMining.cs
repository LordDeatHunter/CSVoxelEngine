using System;
using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.Juice;
using VoxelEngine.Networking;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Railway;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.Interaction;

/// <summary>
/// The local player's left click on laid track: while the button is held a pickaxe lands a blow on the rails aimed at
/// every swing until the section breaks (<see cref="RailwaySystem.HitTrack"/>); any other tool swings at them and deals
/// nothing. The section aimed at (<see cref="Mark"/>) is what the renderer lights up, with its cracks. A connected client
/// counts the blows for its own progress and sends each one; the server cuts the track. Owned by
/// <see cref="LeftClickAction"/>; main thread only.
/// </summary>
internal sealed class RailMining(World world, BlockDebrisSystem debris, HitMarker hitMarker, bool clientMode)
{
    // How far the aim may drift along the span before the blows move on to another section, in blocks
    private const float HoldBlocks = 1f;
    private const float PopSeconds = 0.15f;
    private static readonly Vector3 SparkColor = new(1f, 0.82f, 0.5f);

    private (int SpanId, float Along)? _aim;
    private (int SpanId, float Along)? _mined;
    private float _sinceBlow = float.PositiveInfinity;

    /// <summary>Whether a section is being hit now.</summary>
    public bool IsMining => _mined != null;

    /// <summary>How far the section being hit is broken, 0..1.</summary>
    public float Progress => _mined is { } at ? world.Railway.ProgressOn(world.LocalPlayer.LocalContext(), at.SpanId, at.Along) : 0f;

    /// <summary>Whether the player aims at laid track nearer than the block behind it.</summary>
    public bool IsAimed => _aim != null;

    /// <summary>The section to light up: the one being hit, or the one aimed at with a pickaxe or rails in hand.</summary>
    public TrackMark? Mark
    {
        get
        {
            var held = world.Inventory.HeldItem;
            if ((_mined ?? _aim) is not { } at || world.Railway.Graph.Span(at.SpanId) is not { } span) return null;
            if (held?.Rail != RailRole.Track && !TrackMining.CanMine(held)) return null;
            return new TrackMark(at.SpanId, TrackSection.At(span.Length, at.Along), Progress,
                _mined == null ? 0f : MathUtils.Pulse(_sinceBlow / PopSeconds));
        }
    }

    /// <summary>Whether the player could take track up with <paramref name="held"/> in hand.</summary>
    public bool CanMine(Item? held) => world.Camera.IsCreative || TrackMining.CanMine(held);

    /// <summary>Reads the track under the crosshair, once a frame with the block selection.</summary>
    public void UpdateAim()
    {
        _aim = null;
        if (world.Camera.Seat != null) return;
        if (world.Railway.Clicks.TrackAt(world.LocalPlayer.LocalContext(), World.InteractionReach) is not { } at) return;
        _aim = (at.Span.Id, at.Along);
    }

    /// <summary>Runs the pace on; every frame, whether or not the button is held.</summary>
    public void Tick(float deltaTime) => _sinceBlow += deltaTime;

    /// <summary>The button came up, or something else took the swing.</summary>
    public void Stop() => _mined = null;

    /// <summary>
    /// The held left click's share of the track: true when rails are aimed at, so the block behind them is not mined.
    /// <paramref name="broke"/> says this blow broke the section.
    /// </summary>
    public bool Update(PlayerContext player, out bool broke)
    {
        broke = false;
        if (_aim is not { } aim)
        {
            Stop();
            return false;
        }
        if (_mined is not { } at || at.SpanId != aim.SpanId || MathF.Abs(at.Along - aim.Along) > HoldBlocks)
            _mined = at = aim;
        if (_sinceBlow < TrackMining.GapSeconds(player)) return true;

        if (world.Railway.Graph.Span(at.SpanId) is not { } span) return true;
        var point = span.Curve.PointAt(at.Along);
        var blow = world.Railway.HitTrack(player, at.SpanId, at.Along);
        if (blow == TrackBlow.None) return true;
        _sinceBlow = 0f;
        world.LocalPlayer.PunchSwing();
        if (blow == TrackBlow.Refused)
        {
            hitMarker.Show();
            return true;
        }
        if (clientMode)
            world.Intents.RaiseIntent(WorldIntent.TrackStrike(player.Eye, player.ViewDirection, at.SpanId, at.Along));
        broke = blow == TrackBlow.Broke;
        debris.Spark(point + new Vector3(0f, 0.15f, 0f), SparkColor, 0.3f, broke ? 10 : 4, 2.5f, 0.05f);
        world.Camera.AddHitKick(Vector3.Zero, BreakKick.Strength(RailConfig.TrackHardness, broke));
        if (broke) Stop();
        return true;
    }
}
