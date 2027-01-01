namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>A moment of a <see cref="Pharaoh"/>'s clips the show answers (<see cref="Pharaoh.TryTakeCue"/>), raised on both
/// sides from the clip's own events.</summary>
public enum PharaohCue
{
    /// <summary>The khopesh goes over, a cut or an ending.</summary>
    Swing,

    /// <summary>The crook is up and calls the dead.</summary>
    Summon,

    /// <summary>Something leaves his hand: a curse, or the khopesh.</summary>
    Release,

    /// <summary>The khopesh is back in his hand.</summary>
    Catch,

    /// <summary>He falls apart into sand.</summary>
    Dissolve,

    /// <summary>He rises out of the sand.</summary>
    Form,

    /// <summary>The spectral crook is cast.</summary>
    Cast,

    /// <summary>The crook strikes the floor or sweeps over it: the obelisks, the scarabs.</summary>
    Strike,

    /// <summary>The storm answers his raised arms.</summary>
    Storm,

    /// <summary>The ward goes up.</summary>
    Ward,

    /// <summary>The mask splits.</summary>
    Crack,

    /// <summary>He screams, his rage begun.</summary>
    Scream,
}
