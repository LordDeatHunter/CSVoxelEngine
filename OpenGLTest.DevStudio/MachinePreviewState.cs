using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.DevStudio;

/// <summary>
/// The MACHINES tab's model: every block whose model has moving parts (<see cref="ModelPart"/>: the power blocks and
/// the powered machines), posed as the game's part pass poses it. The network turns at speed 1 and the working parts
/// follow the game's own rule (<see cref="MachineMotion.Step"/>), so what the timeline shows is what a machine at
/// that point of its cycle looks like in the world. Three modes: <see cref="RunMode"/> (turning and working),
/// <see cref="IdleMode"/> (turning with nothing to work: the stroke under way runs out and the working parts rest)
/// and <see cref="StoppedMode"/> (a still network: everything holds where it stood). GL-free and tested.
/// </summary>
public sealed class MachinePreviewState : IPreviewDriver
{
    /// <summary>The network turns and the machine works.</summary>
    public const string RunMode = "run";

    /// <summary>The network turns and the machine has nothing to work.</summary>
    public const string IdleMode = "idle";

    /// <summary>The network stands still.</summary>
    public const string StoppedMode = "stopped";

    /// <summary>Prefix that pins a name lookup to this tab (<c>machine/sawmill</c>): a machine is an item too.</summary>
    public const string NamePrefix = "machine/";

    /// <summary>The share of a play the idle and stopped modes start from, so there is a stroke under way to run out
    /// or to hold.</summary>
    public const float MidStroke = 0.45f;

    private static readonly string[] AllModes = [RunMode, IdleMode, StoppedMode];
    private static readonly string[] ShapeNames =
        ["NORTH", "SOUTH", "WEST", "EAST", "UPRIGHT", "UPRIGHT 2", "UPRIGHT 3", "UPRIGHT 4"];

    private float _elapsed;

    public MachinePreviewState()
    {
        var entries = new List<BlockType>();
        foreach (var type in BlockType.Types.Values)
            if (type.BakedModel is { Parts.Length: > 0 })
                entries.Add(type);
        entries.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        Entries = entries;
        SelectedIndex = entries.Count > 0 ? 0 : -1;
    }

    /// <summary>The blocks with moving parts, by name.</summary>
    public IReadOnlyList<BlockType> Entries { get; }

    public int SelectedIndex { get; private set; }

    public BlockType? Selected => SelectedIndex >= 0 ? Entries[SelectedIndex] : null;

    /// <summary>The modes, in dock order.</summary>
    public IReadOnlyList<string> Modes => AllModes;

    public string Mode { get; private set; } = RunMode;

    /// <summary>Which of the block's shapes is shown: 0..3 its facings, 4 and up stood upright.</summary>
    public int Shape { get; private set; }

    /// <summary>How many shapes the selected block has.</summary>
    public int ShapeCount => Selected?.RotatedModels?.Length ?? 1;

    /// <summary>The shown shape's name for the facing button.</summary>
    public string ShapeName => ShapeNames[Math.Min(Shape, ShapeNames.Length - 1)];

    /// <summary>How far the block's cell has turned, radians: what the part pass reads off the network.</summary>
    public float Turn { get; private set; }

    /// <summary>How far through its work cycle the machine is shown, 0..1.</summary>
    public float Work { get; private set; }

    /// <summary>Cells along one side of the selected block (2 for the stamp mill).</summary>
    public int Size => Math.Max(1, Selected?.MultiblockSize ?? 1);

    /// <summary>The part of the shown shape that stands still: what the chunk draws.</summary>
    public BakedModel? ShownModel =>
        Selected is not { } type ? null : type.RotatedModels is { } shapes ? shapes[Shape] : type.BakedModel;

    /// <summary>The matrix that poses part <paramref name="index"/> of the selected block's model in the block's own
    /// volume, as the part pass does in the world.</summary>
    public Matrix4x4 PartMatrix(int index)
    {
        var placement = PartPose.Placement(Shape, Size);
        return PartPose.Local(Selected!.BakedModel!.Parts[index], Turn, Work, PartPose.Senses(placement)) * placement;
    }

    public void Select(int index)
    {
        if (index < 0 || index >= Entries.Count) return;
        SelectedIndex = index;
        Shape = 0;
        Restart();
    }

    /// <summary>Selects a block by its file name or display name, with or without <see cref="NamePrefix"/>.</summary>
    public bool SelectByName(string name)
    {
        if (name.StartsWith(NamePrefix, StringComparison.OrdinalIgnoreCase)) name = name[NamePrefix.Length..];
        for (var i = 0; i < Entries.Count; i++)
        {
            if (!string.Equals(Entries[i].Name, name, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(Entries[i].DisplayName, name, StringComparison.OrdinalIgnoreCase))
                continue;
            Select(i);
            return true;
        }
        return false;
    }

    public bool SetMode(string mode)
    {
        foreach (var known in AllModes)
        {
            if (!string.Equals(known, mode, StringComparison.OrdinalIgnoreCase)) continue;
            Mode = known;
            Restart();
            return true;
        }
        return false;
    }

    /// <summary>Shows shape <paramref name="shape"/> of the selected block, wrapped into its range.</summary>
    public void SetShape(int shape)
    {
        var count = ShapeCount;
        Shape = (shape % count + count) % count;
    }

    // The seconds one work cycle takes at speed 1, or 0 for a block that only turns
    private float CycleSeconds =>
        Selected?.Power is { } profile && HasWorkParts ? MachineManager.CycleSeconds(profile) : 0f;

    private bool HasWorkParts
    {
        get
        {
            if (Selected?.BakedModel is not { } model) return false;
            foreach (var part in model.Parts)
                if (part.Drive == PartDrive.Work)
                    return true;
            return false;
        }
    }

    /// <summary>One work cycle of a machine that works in cycles, else one turn of the block's cell.</summary>
    public float Duration => CycleSeconds > 0f ? CycleSeconds : 1f / PowerConfig.RevolutionsPerSecond;

    public bool IsContinuous => true;

    public bool Replay { get; set; }

    public void Restart()
    {
        Turn = 0f;
        Work = 0f;
        _elapsed = 0f;
        if (Mode == RunMode) return;
        // The other modes start from a machine caught mid-stroke
        for (var t = 0f; t < Duration * MidStroke; t += AnimationClock.Step)
            Advance(AnimationClock.Step, working: true);
    }

    public void Update(float deltaTime)
    {
        if (Mode == StoppedMode) return;
        Advance(deltaTime, working: Mode == RunMode);
    }

    private void Advance(float deltaTime, bool working)
    {
        Turn += PowerConfig.RevolutionsPerSecond * MathF.Tau * deltaTime;
        var seconds = CycleSeconds;
        if (seconds <= 0f) return;
        _elapsed += deltaTime;
        var real = _elapsed / seconds;
        Work = MachineMotion.Step(Work, 1f / seconds, working ? real - MathF.Floor(real) : null, deltaTime);
    }
}
