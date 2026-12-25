using System;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Magic.Book;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// The Codex Arcana held open, as the body shows it, GL-free: the book lies open in front of the chest, its pages turned
/// up to the reader's eyes and following the look, off to the side of the hand that carries it (<see cref="InLeftHand"/>),
/// its spine resting on that hand (<see cref="PalmPoint"/>, a two-bone solve); a scan raises it a little toward the thing
/// studied. It also keeps the book's own small motions: the
/// page that turns when something new was written (<see cref="TurnPage"/>), the burst when an aspect was learned
/// (<see cref="Flourish"/>) and the corner that lifts now and then while it is idle (<see cref="CornerLift"/>). The
/// book's space is its model's: texels, the spine at the origin, +X to the right page, +Y up the page and +Z out of
/// it toward the reader (<see cref="Frame"/> places it in the world). The local player, a remote one and DevStudio
/// drive it alike.
/// </summary>
internal sealed class BookPose
{
    /// <summary>Blocks per texel of the book in the hands.</summary>
    internal const float TexelSize = 1f / 210f;

    // The book's place from the eye: how far along the look, and how far under it (degrees), at rest and raised
    private const float Distance = 0.48f;
    private const float RaisedDistance = 0.45f;
    // How far it is held toward the hand that carries it, and how much closer once it is lifted overhead, where the arm
    // reaches less far: by degrees of the book's own pitch
    private const float SideShift = 0.15f;
    private const float OverheadPull = 0.1f;
    private const float OverheadFromDegrees = -10f;
    private const float HighestDegrees = 40f;
    private const float DropDegrees = 22f;
    private const float RaisedDropDegrees = 19f;
    // How far the page leans back from facing the eye squarely
    private const float TiltDegrees = 30f;
    private const float RaisedTiltDegrees = 20f;
    // How far under its place the book starts as it is taken in hand
    private const float DrawDrop = 0.3f;
    private const float BlendRate = 9f;
    // The corner of the right page: how high it lifts, in texels
    private const float CornerHeight = 3f;

    private float _turn = -1f;
    private float _burst = -1f;
    private float _clock;

    /// <summary>What the left page shows.</summary>
    internal BookPage Page { get; } = new();

    /// <summary>Whether the book is in a hand (set by the model's owner every frame).</summary>
    internal bool Holding { get; set; }

    /// <summary>Whether the left hand carries it, a book in the offhand slot; the pose is the right hand's, mirrored.</summary>
    internal bool InLeftHand { get; set; }

    /// <summary>Whether a scan is being held.</summary>
    internal bool Scanning { get; set; }

    /// <summary>How far the book is in hand, 0..1.</summary>
    internal float Held { get; private set; }

    /// <summary>How far the book is raised to study, 0..1.</summary>
    internal float Raise { get; private set; }

    /// <summary>The page turn's progress 0..1, or -1 when none plays.</summary>
    internal float Turn => _turn < 0f ? -1f : MathUtils.Clamp01(_turn / BookConfig.PageTurnSeconds);

    /// <summary>The learned burst's progress 0..1, or -1 when none plays.</summary>
    internal float Burst => _burst < 0f ? -1f : MathUtils.Clamp01(_burst / BookConfig.LearnedBurstSeconds);

    /// <summary>The burst's color (sRGB), the learned aspect's.</summary>
    internal Vector3 BurstColor { get; private set; } = Vector3.One;

    /// <summary>How far the idle corner of the right page is lifted, in texels: a slow lift and fall every
    /// <see cref="BookConfig.CornerLiftEverySeconds"/>, never during a scan or a turn.</summary>
    internal float CornerLift
    {
        get
        {
            if (Scanning || _turn >= 0f) return 0f;
            var phase = _clock % BookConfig.CornerLiftEverySeconds / BookConfig.CornerLiftSeconds;
            return phase >= 1f ? 0f : MathF.Sin(phase * MathF.PI) * CornerHeight;
        }
    }

    /// <summary>Starts a page turning from the right page to the left.</summary>
    internal void TurnPage() => _turn = 0f;

    /// <summary>Starts the learned burst in <paramref name="colorSrgb"/>.</summary>
    internal void Flourish(Vector3 colorSrgb)
    {
        BurstColor = colorSrgb;
        _burst = 0f;
    }

    /// <summary>Advances the blends and the page's motions.</summary>
    internal void Step(float deltaTime)
    {
        Held = MathUtils.Damp(Held, Holding ? 1f : 0f, BlendRate, deltaTime);
        Raise = MathUtils.Damp(Raise, Holding && Scanning ? 1f : 0f, BlendRate, deltaTime);
        _clock += deltaTime;
        if (_turn >= 0f && (_turn += deltaTime) >= BookConfig.PageTurnSeconds) _turn = -1f;
        if (_burst >= 0f && (_burst += deltaTime) >= BookConfig.LearnedBurstSeconds) _burst = -1f;
        if (Holding) return;
        _turn = -1f;
        _burst = -1f;
    }

    /// <summary>
    /// The book's space in the world for a reader's eye and look: texels to blocks, the page's top away from the
    /// reader and its face turned up to the eye.
    /// </summary>
    internal Matrix4x4 Frame(Vector3 eye, float yawDeg, float pitchDeg)
    {
        var raise = MathUtils.SmoothStep(Raise);
        var drop = MathUtils.Lerp(DropDegrees, RaisedDropDegrees, raise);
        var bookPitch = Math.Clamp(pitchDeg - drop, -72f, HighestDegrees);
        var forward = Vector3Utils.FromYawPitch(yawDeg, bookPitch);
        var right = Vector3.Normalize(Vector3.Cross(Vector3Utils.FromYawPitch(yawDeg, 0f), Vector3.UnitY));
        var up = Vector3.Cross(right, forward);
        var tilt = MathUtils.ToRadians(MathUtils.Lerp(TiltDegrees, RaisedTiltDegrees, raise));
        var pageUp = up * MathF.Cos(tilt) + forward * MathF.Sin(tilt);
        var normal = Vector3.Cross(right, pageUp);
        var overhead = MathUtils.Clamp01((bookPitch - OverheadFromDegrees) / (HighestDegrees - OverheadFromDegrees));
        var center = eye + forward * (MathUtils.Lerp(Distance, RaisedDistance, raise) - OverheadPull * overhead)
                     + right * (InLeftHand ? -SideShift : SideShift) - Vector3.UnitY * (DrawDrop * (1f - MathUtils.SmoothStep(Held)));
        return new Matrix4x4(
            right.X * TexelSize, right.Y * TexelSize, right.Z * TexelSize, 0f,
            pageUp.X * TexelSize, pageUp.Y * TexelSize, pageUp.Z * TexelSize, 0f,
            normal.X * TexelSize, normal.Y * TexelSize, normal.Z * TexelSize, 0f,
            center.X, center.Y, center.Z, 1f);
    }

    /// <summary>The matrix the book's item mesh (a held model, in the sprite's space) is drawn with in
    /// <paramref name="frame"/>.</summary>
    internal static Matrix4x4 MeshMatrix(in Matrix4x4 frame) => FromSprite * frame;

    // The held model's mesh is its Blockbench units over 16, turned into the sprite's space: undo both
    private static readonly Matrix4x4 FromSprite =
        (Matrix4x4.Invert(HeldModel.ToSpriteSpace, out var back) ? back : Matrix4x4.Identity) * Matrix4x4.CreateScale(16f);

    /// <summary>Where the hand carries the book, in its space: under the middle of the spine, far enough behind it
    /// that the hand lies against the cover and never comes through the pages.</summary>
    internal static readonly Vector3 PalmPoint = new(0f, 0f, -23.5f);
}
