using System;
using System.Numerics;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Statues;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// One statue of a Lost Garden in the world: how it was carved (<see cref="Spot"/>) and what has changed since. Changed only
/// through <see cref="GardenStatues"/>. Main thread only.
/// </summary>
public sealed class GardenStatue
{
    internal GardenStatue(GardenStatueSpot spot, (int X, int Y, int Z) cell, float bodyYaw)
    {
        Spot = spot;
        Cell = cell;
        BodyYaw = bodyYaw;
        Block = GardenPalette.StatueOf(spot.Sign);
        HeadYaw = ShownHeadYaw = spot.HeadYaw;
        HeadPitch = ShownHeadPitch = spot.HeadPitch;
    }

    /// <summary>How it was carved; its column and yaw are in the garden's own frame.</summary>
    public GardenStatueSpot Spot { get; }

    /// <summary>The world cell of its plinth; its upper half fills the one over it.</summary>
    public (int X, int Y, int Z) Cell { get; }

    /// <summary>The block that cell holds while it stands.</summary>
    public ushort Block { get; }

    /// <summary>The way its body faces in the world, radians, 0 along -z.</summary>
    public float BodyYaw { get; }

    /// <summary>The item in its hands, 0 for none.</summary>
    public ushort HeldId { get; internal set; }

    /// <summary>Seconds since <see cref="HeldId"/> last changed, for the gift's small motion.</summary>
    public float HeldFor { get; internal set; } = float.MaxValue;

    /// <summary>Whether its hands have closed for good: nothing is given or taken any more.</summary>
    public bool Sealed { get; internal set; }

    /// <summary>Where its head is turned to, from its body; the head it shows (<see cref="ShownHeadYaw"/>) follows.</summary>
    public float HeadYaw { get; internal set; }
    public float HeadPitch { get; internal set; }

    /// <summary>Where its head is now.</summary>
    public float ShownHeadYaw { get; private set; }
    public float ShownHeadPitch { get; private set; }

    /// <summary>Seconds until it breaks, null while its garden keeps it.</summary>
    public float? CrumbleIn { get; internal set; }

    /// <summary>The middle of the floor it stands on.</summary>
    public Vector3 Floor => new(Cell.X + 0.5f, Cell.Y, Cell.Z + 0.5f);

    /// <summary>The middle of its body, where it is lit and heard.</summary>
    public Vector3 Middle => Floor + Vector3.UnitY;

    /// <summary>How far through its last tremor it is, 0 while it stands safely, 1 as it breaks.</summary>
    public float Tremor => CrumbleIn is { } left ? 1f - MathUtils.Clamp01(left / GardenStatueConfig.TremorSeconds) : 0f;

    /// <summary>Whether anything differs from how it was carved.</summary>
    internal bool IsChanged => HeldId != 0 || Sealed || CrumbleIn != null || HeadYaw != Spot.HeadYaw || HeadPitch != Spot.HeadPitch;

    internal StatueChange Change => new(Cell, HeldId, Sealed, HeadYaw, HeadPitch, CrumbleIn);

    /// <summary>Takes a change over whole. With <paramref name="snap"/> its head is there at once (it was turned before
    /// anyone looked).</summary>
    internal void Apply(in StatueChange change, bool snap)
    {
        if (change.HeldId != HeldId) HeldFor = snap ? float.MaxValue : 0f;
        HeldId = change.HeldId;
        Sealed = change.Sealed;
        HeadYaw = change.HeadYaw;
        HeadPitch = change.HeadPitch;
        CrumbleIn = change.CrumbleIn;
        if (!snap) return;
        ShownHeadYaw = HeadYaw;
        ShownHeadPitch = HeadPitch;
    }

    /// <summary>Puts it back as it was carved.</summary>
    internal void Reset() => Apply(new StatueChange(Cell, 0, false, Spot.HeadYaw, Spot.HeadPitch), snap: false);

    /// <summary>One frame of its head, its gift and its last seconds.</summary>
    internal void Advance(float deltaTime)
    {
        HeldFor += deltaTime;
        var turn = GardenStatueConfig.HeadTurnRate * deltaTime;
        ShownHeadYaw += MathUtils.ClampStep(HeadYaw - ShownHeadYaw, turn);
        ShownHeadPitch += MathUtils.ClampStep(HeadPitch - ShownHeadPitch, turn);
        if (CrumbleIn is { } left) CrumbleIn = MathF.Max(0f, left - deltaTime);
    }
}
