using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Statues;

namespace VoxelEngine.DevStudio;

/// <summary>
/// The STATUES tab's model: a Lost Garden statue on its plinth, one entry a carved sign, whose head, arms and last tremor
/// the sliders set and whose hands hold any of the gifts the holding puzzle asks for. It hands the renderer the same
/// <see cref="StatueLook"/> the game draws. GL-free and tested.
/// </summary>
public sealed class StatuePreviewState
{
    /// <summary>Prefix that opens this tab by name (<c>statue/moon</c>).</summary>
    public const string NamePrefix = "statue/";

    // The gift shown: 0 for none, else one past its index in the offerings
    private int _gift;

    /// <summary>The signs a plinth may carry, in grid order.</summary>
    public IReadOnlyList<StatueSign> Entries { get; } = Enum.GetValues<StatueSign>();

    public int SelectedIndex { get; private set; }

    /// <summary>The block that draws the shown plinth.</summary>
    public ushort Block => GardenPalette.StatueOf(Entries[SelectedIndex]);

    /// <summary>Degrees the head is turned from the body, as far as a neck goes.</summary>
    public float HeadYaw
    {
        get;
        set => field = Within(value, StatueBody.MaxHeadYaw);
    }

    /// <summary>Degrees the head is lifted, as far as a neck goes.</summary>
    public float HeadPitch
    {
        get;
        set => field = Within(value, StatueBody.MaxHeadPitch);
    }

    /// <summary>0 for hanging arms, 1 for arms held out.</summary>
    public float Arms
    {
        get;
        set => field = MathUtils.Clamp01(value);
    } = 1f;

    /// <summary>How far through its last tremor it is, 0..1.</summary>
    public float Tremor
    {
        get;
        set => field = MathUtils.Clamp01(value);
    }

    /// <summary>The item in its hands, 0 for none.</summary>
    public ushort HeldId => _gift > 0 && SaveNames.TryResolve(HoldingStatues.Offerings[_gift - 1], out var id) ? id : (ushort)0;

    /// <summary>The item in its hands, for the button.</summary>
    public string GiftName => _gift == 0 ? "NOTHING"
        : HoldingStatues.Offerings[_gift - 1].Split('/')[^1].Replace('_', ' ').ToUpperInvariant();

    public void Select(int index)
    {
        if (index >= 0 && index < Entries.Count) SelectedIndex = index;
    }

    /// <summary>Selects by the sign's name, with or without <see cref="NamePrefix"/>.</summary>
    public bool SelectByName(string name)
    {
        if (name.StartsWith(NamePrefix, StringComparison.OrdinalIgnoreCase)) name = name[NamePrefix.Length..];
        if (!Enum.TryParse<StatueSign>(name, ignoreCase: true, out var sign) || !Enum.IsDefined(sign)) return false;
        Select((int)sign);
        return true;
    }

    /// <summary>Lays the next gift into the hands, and after the last none.</summary>
    public void NextGift() => _gift = (_gift + 1) % (HoldingStatues.Offerings.Count + 1);

    /// <summary>What to draw at <paramref name="time"/>, standing on the origin.</summary>
    public StatueLook LookAt(float time) => new(Vector3.Zero, 0f,
        new StatuePose(MathUtils.ToRadians(HeadYaw), MathUtils.ToRadians(HeadPitch), Arms), Tremor, time);

    private static float Within(float degrees, float most) =>
        MathUtils.Clamp(degrees, -MathUtils.ToDegrees(most), MathUtils.ToDegrees(most));
}
