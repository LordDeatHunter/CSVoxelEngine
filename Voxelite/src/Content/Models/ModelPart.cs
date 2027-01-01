using System.Numerics;

namespace VoxelEngine.Content.Models;

/// <summary>How a moving part of a model moves (a model's <c>parts</c>).</summary>
public enum PartMotion : byte
{
    /// <summary>Turns on and on about its axis: a shaft, a saw blade, a cam shaft.</summary>
    Turn,

    /// <summary>Slides along its axis and back, by <see cref="ModelPart.Travel"/> sixteenths of a block.</summary>
    Slide,

    /// <summary>Rocks about its axis and back, by <see cref="ModelPart.Travel"/> degrees.</summary>
    Rock,

    /// <summary>Shrinks along its axis toward its origin and back, by <see cref="ModelPart.Travel"/> of its length.</summary>
    Squeeze,

    /// <summary>Stands at the share of its length its drive says, from its origin along its axis: nothing at 0, as
    /// authored at 1 (the cloth on a loom).</summary>
    Grow,
}

/// <summary>What sets the pace of a moving part.</summary>
public enum PartDrive : byte
{
    /// <summary>The turn of the block's power network at its cell: it moves whenever the network turns.</summary>
    Network,

    /// <summary>The machine's own work cycle (one stroke, one unit): it moves only while the machine works. A
    /// station turned by a hand or a shaft (a loom) goes one cycle a turn.</summary>
    Work,

    /// <summary>How much of a unit's material a spinning wheel or a loom holds, 0..1.</summary>
    Load,

    /// <summary>How far a spinning wheel or a loom has worked that unit, 0..1.</summary>
    Unit,
}

/// <summary>The shape of one cycle of a part that goes out and comes back (<see cref="PartPose.Curve"/>).</summary>
public enum PartCurve : byte
{
    /// <summary>A crank's throw, out and back evenly: 0 at the start, 1 half way.</summary>
    Crank,

    /// <summary>A crank's throw about the middle: 0 at the start, 1 a quarter in, -1 three quarters in.</summary>
    Sine,

    /// <summary>A trip hammer: a small rebound off the work, a slow lift, a short hang and a fall that lands as the
    /// cycle ends.</summary>
    Hammer,

    /// <summary>A stamp on a cam: an even lift, a free fall and a rest on the bed.</summary>
    Stamp,

    /// <summary>A bellows: a quick squeeze as the cycle starts and a slow refill.</summary>
    Puff,

    /// <summary>A press: a slam as the cycle starts, a dwell and an easy return.</summary>
    Press,
}

/// <summary>
/// One moving part of a model, compiled from the model's <c>parts</c> object: the elements that name it are left out of
/// the chunk mesh and drawn posed by the part pass (<c>PowerPartPasses</c>), every other element stands still in the
/// chunk. All of it is in the authored model's own space (the block facing north); <see cref="PartPose"/> turns it
/// into a matrix.
/// </summary>
/// <param name="Name">The name the elements refer to.</param>
/// <param name="Motion">How it moves.</param>
/// <param name="Axis">The model axis it moves about or along (0 x, 1 y, 2 z).</param>
/// <param name="Origin">The point its axis passes through (a turn, a rock) or it shrinks toward (a squeeze), in
/// blocks.</param>
/// <param name="Ratio">Turns for each turn of the cell, or cycles for each cycle of the drive.</param>
/// <param name="Travel">How far a slide, a rock or a squeeze goes at the top of its curve.</param>
/// <param name="Drive">What sets its pace.</param>
/// <param name="Curve">The shape of one cycle of a slide, a rock or a squeeze.</param>
/// <param name="Offset">How far ahead of its drive the part runs on its curve, 0..1, so parts that share a curve at
/// different offsets move in turn.</param>
/// <param name="Rest">The point of the drive's cycle, 0..1, at which the part stands as authored: 0, the start of the
/// cycle, unless the model is drawn mid-stroke (a trip hammer's raised helve). A part the network turns ignores it, and a
/// part that grows stands as authored at 1.</param>
public sealed record ModelPart(string Name, PartMotion Motion, int Axis, Vector3 Origin, float Ratio, float Travel,
    PartDrive Drive, PartCurve Curve, float Offset, float Rest)
{
    /// <summary>Whether it shows what a station holds or has done, so an empty one is without it.</summary>
    public bool ShowsLoad => Drive is PartDrive.Load or PartDrive.Unit;

    /// <summary>The share its drive stands at, of the three a block's cell has.</summary>
    public float DriveAt(float work, float load, float unit) => Drive switch
    {
        PartDrive.Load => load,
        PartDrive.Unit => unit,
        _ => work,
    };
}
