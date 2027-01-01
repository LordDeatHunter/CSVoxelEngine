using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The bats, two species of one erratic flight (a new point to make for every
/// <see cref="WildlifeConfig.BatJinkMinSeconds"/>..<c>Max</c>), critters of one hit point
/// (<see cref="FlyingCritter"/>) that never land: the <b>bat</b> of the surface nights, and the <b>cave bat</b>, which
/// comes in clusters and <b>roosts</b>: after <see cref="WildlifeConfig.BatFlightMinSeconds"/>..<c>Max</c> on the wing
/// it looks for a dark ceiling over it (<see cref="FindRoost"/>), flies up under it and hangs there, head down, in
/// its <see cref="HangClip"/>. Whoever a hit could hurt coming within <see cref="WildlifeConfig.BatWakeRangeBlocks"/>,
/// a light reaching it (block light of <see cref="WildlifeConfig.BatWakeBlockLight"/>) or a blow bursts it into
/// flight again. Hanging is bit 2 of its <see cref="Posture"/>, so a client's mirror hangs with it. Main thread only.
/// </summary>
public sealed class Bat(EntityType type, Vector3 position, WildlifeKind kind, bool spawnIn = true)
    : FlyingCritter(type, position, Tuning, spawnIn)
{
    /// <summary>The entity file names (<c>assets/data/entities/&lt;name&gt;.json</c>).</summary>
    public const string BatName = "bat";

    /// <inheritdoc cref="BatName" />
    public const string CaveBatName = "cave_bat";

    /// <summary>The looping clip a roosting bat hangs in.</summary>
    public const string HangClip = "hang";

    private const byte HangingBit = 4;

    /// <summary>How a bat flies.</summary>
    public static readonly FlightTuning Tuning = new(
        WildlifeConfig.BatCruiseSpeed, WildlifeConfig.BatVerticalSpeed, WildlifeConfig.BatAcceleration,
        WildlifeConfig.BatHoverMinBlocks, WildlifeConfig.BatHoverMaxBlocks, WildlifeConfig.BatMinClearanceBlocks,
        WildlifeConfig.BatBobBlocks, WildlifeConfig.BatBobHz);

    private Vector3 _jink;
    private float _jinkIn;
    private float _flightLeft = Roll(WildlifeConfig.BatFlightMinSeconds, WildlifeConfig.BatFlightMaxSeconds);
    private float _roostCheckIn;
    private Vector3? _roost;
    private bool _hanging;

    /// <summary>Whether <paramref name="kind"/> roosts under ceilings (the cave bat).</summary>
    public static bool Roosts(WildlifeKind kind) => kind == WildlifeKind.CaveBat;

    /// <inheritdoc />
    public override WildlifeKind Kind => kind;

    /// <summary>Whether it hangs under a ceiling right now.</summary>
    public bool IsHanging => _hanging;

    /// <summary>Where it hangs or is flying to hang, or null while it only flies about.</summary>
    public Vector3? Roost => _roost;

    /// <inheritdoc />
    protected override float DrawnHeight => WildlifeConfig.BatHeight;

    /// <inheritdoc />
    protected override float DrawnHalfWidth => WildlifeConfig.BatHalfExtent;

    /// <inheritdoc />
    protected override bool Perches => false;

    /// <inheritdoc />
    protected override (string Idle, string Move) AirClips(bool chasing) =>
        _hanging ? (HangClip, HangClip) : base.AirClips(chasing);

    /// <inheritdoc />
    public override byte Posture => (byte)(base.Posture | (_hanging ? HangingBit : 0));

    /// <inheritdoc />
    public override void MirrorPosture(byte posture)
    {
        base.MirrorPosture((byte)(posture & ~HangingBit));
        SetHanging((posture & HangingBit) != 0);
    }

    /// <summary>Throws, naming the model file, unless the model is a flyer's rig with idle, fly and hang clips.</summary>
    public static void ValidateContent(EntityType type)
    {
        ValidateFlyer(type, "Bat");
        EntityContract.RequireClip(type, "Bat", HangClip);
    }

    // Only a hanging bat minds anybody: whoever comes near enough wakes it (Decide)
    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets) =>
        _hanging && NearestThreatSquared(targets) <= WildlifeConfig.BatWakeRangeBlocks * WildlifeConfig.BatWakeRangeBlocks;

    /// <inheritdoc />
    public override bool Ignores(IMobTarget target) => !_hanging || target.IsImmune;

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        Wake();
        return Vector3.Zero;
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount > 0) Wake();
    }

    /// <summary>Bursts a hanging bat into flight; nothing for one already on the wing.</summary>
    public void Wake()
    {
        if (!_hanging) return;
        _roost = null;
        _flightLeft = Roll(WildlifeConfig.BatFlightMinSeconds, WildlifeConfig.BatFlightMaxSeconds);
        SetHanging(false);
    }

    private void SetHanging(bool hanging)
    {
        if (hanging == _hanging) return;
        _hanging = hanging;
        RefreshGait();
    }

    // To its roost it flies straight (no hover band over the ground holds it down); jinking, like any critter
    /// <inheritdoc />
    protected override void FlyToward(IMobTarget? target, Vector3? wander, float deltaTime, ChunkManager chunks)
    {
        var aim = Aim(deltaTime, chunks);
        if (!_hanging || IsDying)
        {
            Fly(aim, chasing: _roost != null, MoveFactor, deltaTime, chunks);
            return;
        }

        // Hanging it does not fly: it draws itself up to the ceiling (a flyer keeps its distance from one) and holds
        Position = Vector3.Lerp(Position, aim, MathF.Min(1f, WildlifeConfig.BatRoostSettleRate * deltaTime));
        SetVelocity(Vector3.Zero);
        Animation.Update(deltaTime, 0f);
    }

    // Hanging it holds its roost (and a light wakes it); on the wing it jinks about, and a roosting species, its
    // flight over, makes for a ceiling
    private Vector3 Aim(float deltaTime, ChunkManager chunks)
    {
        if (_hanging)
        {
            _roostCheckIn -= deltaTime;
            if (_roostCheckIn <= 0f)
            {
                _roostCheckIn = WildlifeConfig.BatRoostCheckSeconds;
                if (!IsDark(chunks, Position)) Wake();
            }
            return _roost ?? Position;
        }

        if (Roosts(kind) && !IsDying)
        {
            _flightLeft -= deltaTime;
            if (_flightLeft <= 0f && _roost == null)
            {
                _flightLeft = WildlifeConfig.BatRoostRetrySeconds;
                _roost = FindRoost(chunks, Position, BodyHeight);
            }
            if (_roost is { } roost)
            {
                var flat = new Vector2(roost.X - Position.X, roost.Z - Position.Z).LengthSquared();
                if (flat <= WildlifeConfig.BatRoostReach * WildlifeConfig.BatRoostReach
                    && MathF.Abs(roost.Y - Position.Y) <= WildlifeConfig.BatRoostSettleBlocks)
                    SetHanging(true);
                return roost;
            }
        }

        _jinkIn -= deltaTime;
        if (_jinkIn <= 0f)
        {
            _jinkIn = Roll(WildlifeConfig.BatJinkMinSeconds, WildlifeConfig.BatJinkMaxSeconds);
            _jink = Position + new Vector3(Jink(), Jink() * 0.35f, Jink());
        }
        return _jink;
    }

    private static float Jink() => (Random.Shared.NextSingle() * 2f - 1f) * WildlifeConfig.BatJinkBlocks;

    /// <summary>
    /// Where a bat <paramref name="bodyHeight"/> tall at <paramref name="from"/> would hang: just under the first
    /// solid cell within <see cref="WildlifeConfig.BatRoostScanBlocks"/> straight above it, when the air under that
    /// ceiling is dark enough to sleep in (<see cref="IsDark"/>). Null with open sky, or only a lit ceiling, above.
    /// </summary>
    public static Vector3? FindRoost(ChunkManager chunks, Vector3 from, float bodyHeight)
    {
        var (x, y, z) = from.BlockCell();
        for (var up = 1; up <= WildlifeConfig.BatRoostScanBlocks; up++)
        {
            if (!chunks.TryGetCell(x, y + up, z, out var id, out _)) return null;
            if (!BlockType.IsSolid(id)) continue;
            var roost = new Vector3(x + 0.5f, y + up - bodyHeight * 0.5f - WildlifeConfig.BatRoostGapBlocks, z + 0.5f);
            return IsDark(chunks, roost) ? roost : null;
        }
        return null;
    }

    /// <summary>Whether no light to speak of reaches <paramref name="at"/>: block light under
    /// <see cref="WildlifeConfig.BatWakeBlockLight"/>.</summary>
    public static bool IsDark(ChunkManager chunks, Vector3 at) =>
        MathF.Round(EntityLight.Sample(chunks, at).Block * 15f) < WildlifeConfig.BatWakeBlockLight;
}
