using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Commands;
using VoxelEngine.Player;

namespace VoxelEngine.Tests.Support;

/// <summary>A command target that records what commands did to it, for the headless command tests. It may be
/// creative unless <see cref="MayBeCreative"/> says otherwise.</summary>
public sealed class RecordingCommandPlayer(string name, Vector3 feet) : ICommandPlayer
{
    public string Name { get; } = name;

    public Vector3 Feet { get; private set; } = feet;

    /// <summary>The eye, <see cref="Camera.EyeHeight"/> over the feet.</summary>
    public Vector3 Eye => Feet + new Vector3(0f, Camera.EyeHeight, 0f);

    /// <summary>Where the player looks; along +X unless a test turns it.</summary>
    public Vector3 Look { get; set; } = Vector3.UnitX;

    public bool IsCreative { get; private set; }

    public bool IsFlying { get; private set; }

    public bool IsDead { get; private set; }

    public bool MayBeCreative { get; init; } = true;

    /// <summary>Every grant, in order.</summary>
    public List<(ushort Id, int Count)> Given { get; } = [];

    /// <summary>Why it may not be teleported now; empty when it may.</summary>
    public string TeleportRefusal { get; set; } = "";

    public void Teleport(Vector3 feet) => Feet = feet;

    public bool TryTeleport(Vector3 feet, out string refusal)
    {
        refusal = TeleportRefusal;
        if (refusal.Length > 0) return false;
        Teleport(feet);
        return true;
    }

    public int Give(ushort id, int count)
    {
        Given.Add((id, count));
        return count;
    }

    public bool TrySetModes(bool creative, bool flying, out string refusal)
    {
        if (creative && !MayBeCreative)
        {
            refusal = $"{Name} may not be creative";
            return false;
        }
        IsCreative = creative;
        IsFlying = creative && flying;
        refusal = "";
        return true;
    }

    public bool Kill()
    {
        if (IsDead) return false;
        IsDead = true;
        return true;
    }
}
