using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Power;
using VoxelEngine.Simulation.Smithing;

namespace VoxelEngine.DevStudio.Machines;

/// <summary>
/// The model of one tab of the MACHINES section (<see cref="MachineGroup"/>): every block whose model has moving parts
/// (<see cref="ModelPart"/>: the power blocks and the powered machines) with the arcana works, or every multiblock,
/// assembled. Moving parts are posed as the game's part pass poses them: the network turns at speed 1 and the working parts
/// follow the game's own rule (<see cref="MachineMotion.Step"/>), so what the timeline shows is what a machine at that point
/// of its cycle looks like in the world. The modes are what the block has to show: a machine's <see cref="RunMode"/>
/// (turning and working), <see cref="IdleMode"/> (turning with nothing to work: the stroke under way runs out and the
/// working parts rest) and <see cref="StoppedMode"/> (a still network: everything holds where it stood); a kiln's or a
/// bloomery's <see cref="LitMode"/> and <see cref="ColdMode"/>; an arcana work's own
/// (<see cref="ArcanaWorkPreview.Modes"/>). GL-free and tested.
/// </summary>
public sealed class MachinePreviewState : IPreviewDriver
{
    /// <summary>The network turns and the machine works.</summary>
    public const string RunMode = "run";

    /// <summary>The network turns and the machine has nothing to work.</summary>
    public const string IdleMode = "idle";

    /// <summary>The network stands still.</summary>
    public const string StoppedMode = "stopped";

    /// <summary>A fire burns in the hearth: its embers glow.</summary>
    public const string LitMode = "lit";

    /// <summary>The hearth is out.</summary>
    public const string ColdMode = "cold";

    /// <summary>The share of a play the idle and stopped modes start from, so there is a stroke under way to run out
    /// or to hold.</summary>
    public const float MidStroke = 0.45f;

    private static readonly string[] PartModes = [RunMode, IdleMode, StoppedMode];
    private static readonly string[] HearthModes = [LitMode, ColdMode];
    private static readonly string[] StillModes = [StoppedMode];
    private static readonly string[] ShapeNames =
        ["NORTH", "SOUTH", "WEST", "EAST", "UPRIGHT", "UPRIGHT 2", "UPRIGHT 3", "UPRIGHT 4"];

    private float _elapsed;

    /// <param name="group">Which blocks to list.</param>
    public MachinePreviewState(MachineGroup group)
    {
        var entries = new List<BlockType>();
        foreach (var type in BlockType.Types.Values)
            if (Lists(group, type))
                entries.Add(type);
        entries.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        Entries = entries;
        SelectedIndex = -1;
        Modes = [];
        Mode = "";
        Select(0);
    }

    private static bool Lists(MachineGroup group, BlockType type) => group == MachineGroup.Multiblocks
        ? type.Renderer == BlockRenderer.Multiblock
        // The flooded twin of a wheel is the same block with water in it, not a second machine
        : (type.BakedModel is { Parts.Length: > 0 } && !FloodedBlocks.IsFlooded(type.Id)) || type.ArcanaWork != null;

    /// <summary>The listed blocks, by name.</summary>
    public IReadOnlyList<BlockType> Entries { get; }

    public int SelectedIndex { get; private set; }

    public BlockType? Selected => SelectedIndex >= 0 ? Entries[SelectedIndex] : null;

    /// <summary>The selected block's modes, in dock order.</summary>
    public IReadOnlyList<string> Modes { get; private set; }

    public string Mode { get; private set; }

    /// <summary>What the selected block holds when it is an arcana work, else null.</summary>
    public ArcanaWorkPreview? Work { get; private set; }

    /// <summary>How many parts of the selected block's model move.</summary>
    public int PartCount => Selected?.BakedModel?.Parts.Length ?? 0;

    /// <summary>Which of the block's shapes is shown: 0..3 its facings, 4 and up stood upright.</summary>
    public int Shape { get; private set; }

    /// <summary>How many shapes the selected block has.</summary>
    public int ShapeCount => Selected?.RotatedModels?.Length ?? 1;

    /// <summary>The shown shape's name for the facing button.</summary>
    public string ShapeName => ShapeNames[Math.Min(Shape, ShapeNames.Length - 1)];

    /// <summary>How far the block's cell has turned, radians: what the part pass reads off the network.</summary>
    public float Turn { get; private set; }

    /// <summary>How far through its work cycle the machine is shown, 0..1.</summary>
    public float Cycle { get; private set; }

    /// <summary>The cells of the selected block as it is turned (2x2x2 for the stamp mill).</summary>
    public VolumeSize Size => Selected?.Multiblock?.SizeAt(Shape & 3) ?? VolumeSize.Cube(1);

    /// <summary>Where the selected block's own cell lies in that volume: its low corner, but for a structure with no block
    /// there.</summary>
    public Vector3 OwnCell => Selected?.Multiblock is { } pattern ? -pattern.OriginOf(Vector3.Zero, Shape & 3) : Vector3.Zero;

    /// <summary>Cells from its foot to its top: a two-cell block stands taller than it is wide, and a big wheel reaches a
    /// cell past its hub on every side.</summary>
    public int Height => IsWheel ? 3 : UpperModel != null ? 2 : Size.Y;

    /// <summary>Cells the block's own cell is raised by, so a big wheel stands on its rim.</summary>
    public int Lift => IsWheel ? 1 : 0;

    private bool IsWheel => Selected is { WheelRimId: not 0 };

    /// <summary>The part of the shown shape that stands still: what the chunk draws.</summary>
    public BakedModel? ShownModel => Selected is { } type ? ShapeOf(type) : null;

    /// <summary>The model of a two-cell block's upper half (the alembic's glass), or null.</summary>
    public BakedModel? UpperModel =>
        Selected is { UpperHalfId: not 0 } type && BlockType.ById[type.UpperHalfId] is { } upper ? ShapeOf(upper) : null;

    private BakedModel? ShapeOf(BlockType type) =>
        type.RotatedModels is { } shapes ? shapes[Math.Min(Shape, shapes.Length - 1)] : type.BakedModel;

    /// <summary>The ember beds of a lit hearth, where the game lays them; none while it is out.</summary>
    public IReadOnlyList<EmberBed> Embers
    {
        get
        {
            if (Mode != LitMode || Selected is not { } type) return [];
            var yaw = KilnRenderer.OpeningYaw(Shape);
            if (type.Kiln is { Layout: var layout })
                return [new EmberBed(layout.ToWorld(Vector3.Zero, Shape, layout.EmberLocal), layout.EmberSize, yaw, 1f)];
            if (type.CokeOven != null)
                return [new EmberBed(CokeOvenLayout.ToWorld(Vector3.Zero, Shape, CokeOvenLayout.EmberLocal), CokeOvenLayout.EmberSize, yaw, 1f)];
            // At full heat, as well-pumped bellows keep it
            var glow = BloomeryRules.GlowAlpha(1f);
            return
            [
                new EmberBed(BloomeryLayout.ToWorld(Vector3.Zero, Shape, BloomeryLayout.HearthEmberLocal),
                    BloomeryLayout.HearthEmberSize, yaw, glow),
                new EmberBed(BloomeryLayout.ToWorld(Vector3.Zero, Shape, BloomeryLayout.ThroatEmberLocal),
                    new Vector2(BloomeryLayout.ThroatEmberSize), yaw, glow),
            ];
        }
    }

    /// <summary>The matrix that poses part <paramref name="index"/> of the selected block's model in the block's own
    /// volume, as the part pass does in the world.</summary>
    public Matrix4x4 PartMatrix(int index)
    {
        var placement = PartPose.Placement(Selected!, Shape);
        var part = Selected.BakedModel!.Parts[index];
        // A spinning wheel or a loom is shown full of material and through its unit in one turn. Never quite nothing: a
        // part of no length has no normals
        var drive = part.DriveAt(Cycle, 1f, MathF.Max(Cycle, 0.01f));
        return PartPose.Local(part, Turn, drive, PartPose.Senses(placement)) * placement;
    }

    public void Select(int index)
    {
        if (index < 0 || index >= Entries.Count) return;
        SelectedIndex = index;
        Shape = 0;
        var type = Entries[index];
        Work = type.ArcanaWork is { } work ? new ArcanaWorkPreview(work.Kind) : null;
        Modes = Work != null ? Work.Modes
            : PartCount > 0 ? PartModes
            : type.Kiln != null || type.Bloomery != null || type.CokeOven != null ? HearthModes
            : StillModes;
        // The mode stays from one block to the next where both have it
        if (!Modes.Contains(Mode)) Mode = Modes[0];
        Restart();
    }

    /// <summary>Selects a block by its file name or display name.</summary>
    public bool SelectByName(string name)
    {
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
        foreach (var known in Modes)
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
    private float CycleSeconds => Selected?.HandStation != null ? QuernManager.FullRotationSeconds
        : Selected?.Power is { } profile && HasWorkParts ? MachineManager.CycleSeconds(profile) : 0f;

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

    /// <summary>One play of an arcana work's mode, one work cycle of a machine that works in cycles, else one turn of the
    /// block's cell.</summary>
    public float Duration => Work?.Duration ?? (CycleSeconds > 0f ? CycleSeconds : 1f / PowerConfig.RevolutionsPerSecond);

    public bool IsContinuous => Work?.IsContinuous ?? true;

    public bool Replay { get; set; }

    public void Restart()
    {
        Turn = 0f;
        Cycle = 0f;
        _elapsed = 0f;
        Work?.Restart(Mode);
        if (Mode == RunMode || PartCount == 0) return;
        // The other modes start from a machine caught mid-stroke
        for (var t = 0f; t < Duration * MidStroke; t += AnimationClock.Step)
            Advance(AnimationClock.Step, working: true);
    }

    public void Update(float deltaTime)
    {
        Work?.Update(deltaTime);
        if (Mode == StoppedMode || PartCount == 0) return;
        Advance(deltaTime, working: Mode == RunMode);
    }

    private void Advance(float deltaTime, bool working)
    {
        Turn += PowerConfig.RevolutionsPerSecond * MathF.Tau * deltaTime;
        var seconds = CycleSeconds;
        if (seconds <= 0f) return;
        _elapsed += deltaTime;
        var real = _elapsed / seconds;
        Cycle = MachineMotion.Step(Cycle, 1f / seconds, working ? real - MathF.Floor(real) : null, deltaTime);
    }
}
