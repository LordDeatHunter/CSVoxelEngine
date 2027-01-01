using System;
using System.Numerics;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// The shape of the bandage a <see cref="WrapPose"/> leaves on the forearm, GL-free: thin plates on the forearm's four
/// faces, laid in the order the winding hand passes them and climbing toward the elbow with every turn, each later turn
/// a layer over the one before, plus the loose end that runs to the hand. A plate is a unit cube's matrix, laid out in
/// the forearm's own space (the bone down its -Y, the elbow at the origin). The game's players and DevStudio draw it
/// from here (<see cref="Pieces"/>).
/// </summary>
internal static class WrapStrip
{
    /// <summary>The most plates a whole strip is made of.</summary>
    internal const int MaxPlates = WrapPose.Turns * 5;

    /// <summary>How many shades a strip is drawn in (<see cref="WrapPalette"/>).</summary>
    internal const int Shades = 3;

    // Blocks: a plate's thickness, the strip's width along the arm, how far a turn climbs, how far each later layer
    // stands off the one under it, and where along the forearm (a share of its length) the first turn is centered
    private const float Thickness = 0.014f;
    private const float Width = 0.07f;
    private const float Climb = 0.055f;
    private const float LayerStep = 0.004f;
    private const float FirstTurnAt = 0.68f;
    // How far off the forearm the first layer lies: bare, and over a glove or a vambrace
    private const float BareGap = 0.006f;
    private const float ArmoredGap = 0.04f;
    // How far above the winding fist the loose end is held
    private const float HandHold = 0.06f;

    /// <summary>One plate: the matrix its unit cube is drawn with and which shade it takes.</summary>
    internal readonly record struct Plate(Matrix4x4 Model, int Shade);

    /// <summary>The most pieces a drawn strip has: its plates and the loose end.</summary>
    internal const int MaxPieces = MaxPlates + 1;

    /// <summary>
    /// Fills <paramref name="pieces"/> (<see cref="MaxPieces"/> long) with everything <paramref name="player"/>'s wrap
    /// shows in the world, for the pose arguments the body is drawn with, and returns how many there are (0 with no
    /// strip): the plates on the wrapped forearm, outside its armor when <paramref name="armored"/>, and while the hand
    /// still winds the loose end running to it.
    /// </summary>
    internal static int Pieces(PlayerModel player, bool armored, Vector3 eye, float yawDeg, float pitchDeg,
        float backOffset, Span<Plate> pieces)
    {
        var wrap = player.Wrap;
        if (wrap.Wound <= 0f) return 0;
        var right = wrap.OnRightArm;
        var forearm = player.GetPartMatrix(right ? "ForearmR" : "ForearmL", eye, yawDeg, pitchDeg, backOffset);
        var half = player.ForearmHalfWidth() + Gap(armored);
        var depth = player.HandDepth();
        var count = Plates(0f, wrap.Wound, half, depth, right, pieces);
        for (var i = 0; i < count; i++)
            pieces[i] = pieces[i] with { Model = pieces[i].Model * forearm };
        if (!wrap.StrandOut || count >= pieces.Length) return count;
        // The hand that winds is the other arm's
        var hand = right ? player.GetOffhandAnchorMatrix(eye, yawDeg, backOffset, pitchDeg)
            : player.GetHandAnchorMatrix(eye, yawDeg, backOffset, pitchDeg);
        var from = Vector3.Transform(LooseEnd(wrap.Wound, half, depth, right), forearm);
        var to = Vector3.Transform(new Vector3(0f, HandHold, 0f), hand);
        pieces[count++] = new Plate(Ribbon(from, to, Vector3.TransformNormal(Vector3.UnitY, forearm)), 1);
        return count;
    }

    /// <summary>The middle of the wrapped stretch of <paramref name="player"/>'s forearm in the world, for the pose
    /// arguments the body is drawn with: where the heal burst comes off and the windings are heard.</summary>
    internal static Vector3 Center(PlayerModel player, Vector3 eye, float yawDeg, float pitchDeg, float backOffset)
    {
        var forearm = player.GetPartMatrix(player.Wrap.OnRightArm ? "ForearmR" : "ForearmL", eye, yawDeg, pitchDeg,
            backOffset);
        return Vector3.Transform(new Vector3(0f, HeightAt(WrapPose.Turns * 0.5f, player.HandDepth()), 0f), forearm);
    }

    /// <summary>How far down the forearm (negative, from the elbow) the strip is after <paramref name="turns"/>, for a
    /// fist <paramref name="handDepth"/> below the elbow.</summary>
    internal static float HeightAt(float turns, float handDepth) => handDepth * FirstTurnAt + Climb * turns;

    /// <summary>How far off the forearm's faces the strip lies; farther when the forearm wears armor.</summary>
    internal static float Gap(bool armored) => armored ? ArmoredGap : BareGap;

    /// <summary>
    /// Fills <paramref name="plates"/> (<see cref="MaxPlates"/> long) with the strip between the turns
    /// <paramref name="from"/> and <paramref name="to"/> and returns how many there are. <paramref name="half"/> is the
    /// distance from the forearm's axis to the first layer, <paramref name="mirrored"/> whether the forearm is the
    /// right one (the pose's space mirrored across the body).
    /// </summary>
    internal static int Plates(float from, float to, float half, float handDepth, bool mirrored, Span<Plate> plates)
    {
        var count = 0;
        const float quarter = MathF.PI / 2f;
        for (var turn = (int)MathF.Floor(from); turn < WrapPose.Turns && turn < to; turn++)
        {
            var begin = WrapPose.StartAngle + MathF.Tau * MathF.Max(from, turn);
            var end = WrapPose.StartAngle + MathF.Tau * MathF.Min(to, turn + 1);
            var layer = half + turn * LayerStep;
            for (var face = (int)MathF.Floor((begin + quarter / 2f) / quarter); count < plates.Length; face++)
            {
                var center = face * quarter;
                var low = MathF.Max(begin, center - quarter / 2f);
                var high = MathF.Min(end, center + quarter / 2f);
                if (low >= end) break;
                if (high - low < 1e-4f) continue;
                // Across the face from one corner to the other, a little past it so the corners close
                var start = layer * MathF.Tan(low - center) - (low > begin ? Thickness : 0f);
                var stop = layer * MathF.Tan(high - center) + (high < end ? Thickness : 0f);
                var normal = new Vector3(MathF.Round(MathF.Cos(center)), 0f, MathF.Round(MathF.Sin(center)));
                var tangent = new Vector3(-normal.Z, 0f, normal.X);
                var turnsIn = ((low + high) * 0.5f - WrapPose.StartAngle) / MathF.Tau;
                var at = normal * (layer + Thickness * 0.5f) + tangent * ((start + stop) * 0.5f)
                         + new Vector3(0f, HeightAt(turnsIn, handDepth), 0f);
                if (mirrored) at.X = -at.X;
                var across = stop - start;
                var size = normal.X != 0f ? new Vector3(Thickness, Width, across) : new Vector3(across, Width, Thickness);
                plates[count++] = new Plate(Matrix4x4.CreateScale(size) * Matrix4x4.CreateTranslation(at),
                    ShadeOf(turn, normal));
            }
        }
        return count;
    }

    // The face under the arm (toward the elbow's bend) takes the darkest shade, the turns alternate the other two
    private static int ShadeOf(int turn, Vector3 normal) => normal.Z > 0f ? 2 : turn % 2;

    /// <summary>Where the strip leaves the arm after <paramref name="turns"/>, in the forearm's space.</summary>
    internal static Vector3 LooseEnd(float turns, float half, float handDepth, bool mirrored)
    {
        var angle = WrapPose.StartAngle + MathF.Tau * turns;
        var cos = MathF.Cos(angle);
        var sin = MathF.Sin(angle);
        // On the square the plates make, not the circle the hand goes round
        var reach = half / MathF.Max(MathF.Abs(cos), MathF.Abs(sin));
        return new Vector3((mirrored ? -1f : 1f) * cos * reach, HeightAt(turns, handDepth), sin * reach);
    }

    /// <summary>
    /// The loose end's matrix: a unit cube stretched into a flat ribbon from <paramref name="from"/> to
    /// <paramref name="to"/>, as wide as the strip along <paramref name="along"/> (the forearm's length).
    /// </summary>
    internal static Matrix4x4 Ribbon(Vector3 from, Vector3 to, Vector3 along)
    {
        var run = to - from;
        var length = run.Length();
        if (length < 1e-5f) return Matrix4x4.CreateScale(0f) * Matrix4x4.CreateTranslation(from);
        var forward = run / length;
        var wide = along - forward * Vector3.Dot(along, forward);
        wide = wide.LengthSquared() > 1e-8f ? Vector3.Normalize(wide)
            : Vector3.Normalize(Vector3.Cross(forward, MathF.Abs(forward.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY));
        var thin = Vector3.Cross(forward, wide);
        var center = (from + to) * 0.5f;
        return new Matrix4x4(
            thin.X * Thickness, thin.Y * Thickness, thin.Z * Thickness, 0f,
            wide.X * Width, wide.Y * Width, wide.Z * Width, 0f,
            forward.X * length, forward.Y * length, forward.Z * length, 0f,
            center.X, center.Y, center.Z, 1f);
    }
}
