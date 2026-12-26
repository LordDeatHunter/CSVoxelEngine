using System;
using System.Numerics;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// Keeps the player's own open neck out of their first-person view, GL-free. The head is not drawn there, so a look down
/// would land on the top of the torso under the eye. The rule asks the posed torso and the view that draws it, whatever
/// the pose: how far must the body stand back for no corner of the torso's top to rise over the frame's bottom edge
/// (<see cref="Shift"/>). Only the torso and the legs move (<see cref="Apply"/>): the arms and what they hold stay where
/// the pose puts them. It grows from nothing as the neck nears the frame, so nothing jumps, and a view from outside (the
/// shoulder camera, the mirror, the shadow) never asks for it.
/// </summary>
internal static class NeckClearance
{
    // What a worn tunic adds round the torso's top and over it (the thickest collar's, in blocks)
    private const float CollarDepth = 0.09f;
    private const float CollarHeight = 0.04f;
    // How far under the frame's edge the neck is kept, in blocks
    private const float Margin = 0.02f;
    // No pose needs more: the end of it for a view the body is not under (lying dead)
    private const float MaxShift = 1.2f;
    // The least the frame's edge gives way per block of shift, so a view along it asks for no endless one
    private const float LeastGain = 0.2f;

    /// <summary>
    /// The world vector the torso and the legs are moved by, on top of the pose drawn with <paramref name="backOffset"/>
    /// (<see cref="PlayerModel.GetPartMatrix"/>), in the first-person view <paramref name="viewProj"/>: straight back from
    /// the look, at least to where the body stands with nothing that brings the shoulders forward (a book, a lantern).
    /// </summary>
    internal static Vector3 Shift(PlayerModel player, in Matrix4x4 viewProj, Vector3 eyePos, float yawDeg, float pitchDeg,
        float backOffset)
    {
        var back = -Vector3Utils.FromYawPitch(yawDeg, 0f);
        var least = MathF.Max(0f, PlayerModel.FirstPersonBodyBack - backOffset);

        // The frame's bottom plane, its inside positive (clip y >= -w)
        var normal = new Vector3(viewProj.M12 + viewProj.M14, viewProj.M22 + viewProj.M24, viewProj.M32 + viewProj.M34);
        var length = normal.Length();
        if (length < 1e-6f) return back * least;
        var offset = (viewProj.M42 + viewProj.M44) / length;
        normal /= length;

        var torso = player.GetPartMatrix("Torso", eyePos, yawDeg, pitchDeg, backOffset);
        var highest = float.NegativeInfinity;
        Span<Vector3> corners = stackalloc Vector3[NeckCorners];
        Neck(player.Rig, corners);
        foreach (var corner in corners)
            highest = MathF.Max(highest, Vector3.Dot(normal, Vector3.Transform(corner, torso)) + offset);

        var needed = MathF.Max(0f, highest + Margin) / MathF.Max(-Vector3.Dot(normal, back), LeastGain);
        return back * Math.Clamp(needed, least, MaxShift);
    }

    /// <summary>A part's matrix with the <paramref name="shift"/> applied: the torso's and the legs', no arm's.</summary>
    internal static Matrix4x4 Apply(string part, Matrix4x4 model, Vector3 shift)
    {
        if (part is "Torso" or "ThighL" or "ThighR" or "ShinL" or "ShinR" or SkirtDrape.Part) model.Translation += shift;
        return model;
    }

    /// <summary>How many corners <see cref="Neck"/> fills.</summary>
    internal const int NeckCorners = 8;

    /// <summary>The corners of the torso's top, bare and with a collar round and over it, in the torso's own space.</summary>
    internal static void Neck(PlayerRig rig, Span<Vector3> corners)
    {
        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        foreach (var cube in rig.Parts["Torso"].Cubes)
        {
            min = Vector3.Min(min, cube.Min);
            max = Vector3.Max(max, cube.Max);
        }
        for (var i = 0; i < NeckCorners; i++)
            corners[i] = new Vector3((i & 1) == 0 ? min.X - CollarDepth : max.X + CollarDepth,
                (i & 2) == 0 ? max.Y : max.Y + CollarHeight,
                (i & 4) == 0 ? min.Z - CollarDepth : max.Z + CollarDepth);
    }
}
