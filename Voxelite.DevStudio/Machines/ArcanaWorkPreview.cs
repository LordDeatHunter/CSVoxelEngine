using System;
using System.Collections.Generic;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Stations;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Rendering.Actors;
using VoxelEngine.Simulation.Arcana;

namespace VoxelEngine.DevStudio.Machines;

/// <summary>
/// What an arcana work of the MACHINES tab holds, GL-free: an alembic's gas, run through the game's own
/// <see cref="GasColumn"/>, <see cref="GasLayerEase"/> and <see cref="GasLayout.SwirlAngle"/>, or the orb an orb table
/// fills. The gases are the two parents of the first fusion the catalog has, so a stir always has something to fuse. A pure
/// function of the mode and the steps since <see cref="Restart"/>.
/// </summary>
public sealed class ArcanaWorkPreview
{
    /// <summary>An alembic smelts batch after batch into its glass; an orb table fills an orb.</summary>
    public const string RunMode = MachinePreviewState.RunMode;

    /// <summary>Two gases lie in the glass and a stir fuses them.</summary>
    public const string StirMode = "stir";

    /// <summary>Two gases lie in the glass, or a full orb in the cradle, and nothing is worked.</summary>
    public const string IdleMode = MachinePreviewState.IdleMode;

    // A run lands this many smelted batches of a quarter glass each, the first as it starts
    private const int Batches = 3;
    private const int BatchUnits = ArcanaWorksConfig.GlassCapacity / 4;
    // Seconds before the stir, and after its swirl has come to rest
    private const float StirLead = 1f;
    // Seconds a filled orb is shown before the run starts over
    private const float FilledSeconds = 1f;
    private const int OrbTier = 1;

    private static readonly string[] AlembicModes = [RunMode, StirMode, IdleMode];
    private static readonly string[] TableModes = [RunMode, IdleMode];

    private readonly bool _alembic;
    private readonly ArcanaAspect[] _gases = [];
    private readonly List<GasLayerEase.Layer> _target = [];
    private GasColumn _gas = new(ArcanaWorksConfig.GlassCapacity);
    private GasLayerEase _ease = new();
    private string _mode = RunMode;
    private int _landed;
    private bool _stirred;

    public ArcanaWorkPreview(ArcanaWorkKind kind)
    {
        _alembic = kind == ArcanaWorkKind.Alembic;
        foreach (var fused in ArcanaRegistry.Catalog.Fused)
        {
            if (fused.Parents is not var (first, second)) continue;
            _gases = [first, second];
            break;
        }
        Restart(RunMode);
    }

    public IReadOnlyList<string> Modes => _alembic ? AlembicModes : TableModes;

    /// <summary>Seconds since the restart: what the gas strips roll by.</summary>
    public float Seconds { get; private set; }

    /// <summary>The gas layers to draw, bottom first; none for an orb table.</summary>
    public IReadOnlyList<GasLayerEase.Layer> Layers => _ease.Layers;

    /// <summary>Units of gas in the glass.</summary>
    public int GasUnits => _gas.Total;

    /// <summary>How far a stir has turned the gas, radians.</summary>
    public float Angle => _stirred ? GasLayout.SwirlAngle(Seconds - StirLead) : 0f;

    /// <summary>The orb on an orb table: its tier, its gas (null for an empty one) and the units in it. Null for an
    /// alembic.</summary>
    public (int Tier, ArcanaAspect? Aspect, int Amount)? Orb
    {
        get
        {
            if (_alembic) return null;
            var capacity = OrbItem.Capacity(OrbTier);
            var transfers = (int)(Seconds / ArcanaWorksConfig.GasTransferSeconds);
            var amount = _mode == RunMode ? Math.Min(capacity, transfers * ArcanaWorksConfig.GasUnitsPerTransfer) : capacity;
            return amount > 0 && _gases.Length > 0 ? (OrbTier, _gases[0], amount) : (OrbTier, null, 0);
        }
    }

    /// <summary>Whether the shown mode has no start or end of its own: only the resting one.</summary>
    public bool IsContinuous => _mode == IdleMode;

    /// <summary>Seconds one play of the shown mode lasts.</summary>
    public float Duration => _mode switch
    {
        StirMode => StirLead + ArcanaWorksConfig.StirSwirlSeconds + StirLead,
        RunMode when _alembic => Batches * ArcanaWorksConfig.SmeltSeconds,
        RunMode => OrbItem.Capacity(OrbTier) / (float)ArcanaWorksConfig.GasUnitsPerTransfer
            * ArcanaWorksConfig.GasTransferSeconds + FilledSeconds,
        _ => ArcanaGasQuads.RollSeconds,
    };

    /// <summary>Starts <paramref name="mode"/> over: a run with its first batch lying in the glass, the others with
    /// two.</summary>
    public void Restart(string mode)
    {
        _mode = mode;
        Seconds = 0f;
        _landed = 0;
        _stirred = false;
        _gas = new GasColumn(ArcanaWorksConfig.GlassCapacity);
        _ease = new GasLayerEase();
        if (!_alembic) return;
        Land();
        if (mode != RunMode) Land();
        Ease(0f);
    }

    public void Update(float deltaTime)
    {
        Seconds += deltaTime;
        if (!_alembic) return;
        if (_mode == RunMode && _landed < Batches && Seconds >= _landed * ArcanaWorksConfig.SmeltSeconds) Land();
        if (_mode == StirMode && !_stirred && Seconds >= StirLead)
        {
            _gas.Stir(ArcanaRegistry.Catalog);
            _stirred = true;
        }
        Ease(deltaTime);
    }

    // The next smelted batch settles on top, the two gases in turn
    private void Land()
    {
        if (_gases.Length > 0) _gas.Add(new ArcanaOrb(_gases[_landed % _gases.Length], OrbTier), BatchUnits);
        _landed++;
    }

    private void Ease(float seconds)
    {
        ArcanaGasQuads.LayersOf(_gas, _target);
        _ease.Update(_target, seconds);
    }
}
