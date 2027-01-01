namespace VoxelEngine.Entities.Sandworms;

/// <summary>What the worm is doing; the brain moves between these.</summary>
public enum SandwormPhase
{
    /// <summary>Summoned: rumbling in place, underground, before it starts to hunt.</summary>
    Thump,

    /// <summary>Burrowed and hunting: tunnels toward the target and locks a point to surface at.</summary>
    Dig,

    /// <summary>Erupting from the sand, head first, upward.</summary>
    Breach,

    /// <summary>Airborne, steering toward the target; at the apex it picks a dive or a slide.</summary>
    Air,

    /// <summary>Sliding along the surface, half in the sand, charging the target with a slow turn.</summary>
    Dash,

    /// <summary>Sinking away for good; <see cref="SandwormBrain.IsFinished"/> once it is under.</summary>
    Retreat,

    /// <summary>Head up over the sand at range, lobbing sand blasts at the target (<see cref="SandwormBrain.TakeSpit"/>).</summary>
    Spit,

    /// <summary>Burrowed, driving a ridge of sand along the ground at its target (<see cref="SandRidge"/>) and swimming
    /// under its front.</summary>
    Ridge,

    /// <summary>Its tail rises over a target by the body after a dash or a dive, then slams down
    /// (<see cref="SandwormBrain.TakeTailSlam"/>). The phase number is what a client is sent, so a new phase goes
    /// last.</summary>
    TailSlam,

    /// <summary>Enraged, circling its target under the sand before the ring.</summary>
    Circle,

    /// <summary>Still circling under the sand while a ring of eruptions with one gap closes in on where its target
    /// stood (<see cref="SandRing"/>).</summary>
    Ring,

    /// <summary>Reared up out of the sand, drumming and roaring, while giant scarabs dig themselves out of the mounds round
    /// its target (<see cref="ScarabMounds"/>).</summary>
    Call,

    /// <summary>Its head drawn up, then its whole body thrown in one arc at the marked spot its target runs to, where it goes
    /// back under.</summary>
    Leap,

    /// <summary>Its head up, swelling, then heaving a glob that turns the sand it lands on soft
    /// (<see cref="QuicksandPool"/>).</summary>
    Quicksand,

    /// <summary>On the sand, its body a wall round its target that goes round and draws in.</summary>
    Coil,

    // --- The stand: one phase a beat, so its clock tells a client's mirror everything ---

    /// <summary>Under its marked spot, the sand churning, then shooting up out of it as a column.</summary>
    Rise,

    /// <summary>Standing in the sand, swaying after its target, its plates open: the pause before and after each of the
    /// stand's attacks.</summary>
    Stand,

    /// <summary>Rearing back and swelling, then pouring a stream of venom that follows its target slowly.</summary>
    Spew,

    /// <summary>Its mouth to the sky, lobbing globs of venom at marked spots far off.</summary>
    Lob,

    /// <summary>Gulping, then retching giant scarabs onto the sand before it (<see cref="ScarabMounds.BroodSpot"/>).</summary>
    Brood,

    /// <summary>Rearing to its full height over a marked strip, then coming down along it.</summary>
    Bow,

    /// <summary>Lying along the strip it came down on, dazed.</summary>
    Dazed,

    /// <summary>Hurt too much in one stand: thrown back, then hanging its head.</summary>
    Reel,

    /// <summary>The end of a stand: a shudder, then it draws in under the sand.</summary>
    Sink,
}
