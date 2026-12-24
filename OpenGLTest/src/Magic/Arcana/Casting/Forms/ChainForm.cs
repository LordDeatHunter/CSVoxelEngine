using System;
using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Storm's form: a bolt that is there at once. It strikes the first mob or cell on the line from the staff's tip
/// within the reading's reach and jumps on from target to target (<see cref="ChainJumps"/>),
/// <see cref="FormFlightConfig.ChainBaseJumps"/> times plus one per point of the spell's <c>chain</c> trait, further
/// through water, wet mobs and metal. A bolt that lands in water jumps on from there as from a mob. The caster's own
/// shock for casting it while standing in water is the <c>chain</c> trait's, which storm's heart always carries.
/// </summary>
internal sealed class ChainForm : ISpellForm
{
    /// <summary>The trait whose strength adds jumps.</summary>
    public const string ChainTraitId = "chain";

    public string Id => "chain";

    /// <summary>How many times the bolt of <paramref name="reading"/> jumps on.</summary>
    public static int JumpsOf(SpellReading reading) => FormFlightConfig.ChainBaseJumps
                                                       + FormFlightConfig.ChainJumpsPerStrength * reading.StrengthOf(ChainTraitId);

    /// <summary>How far one jump of <paramref name="reading"/> reaches, before anything conducts it.</summary>
    public static float JumpReachOf(SpellReading reading) =>
        MathF.Max(FormFlightConfig.ChainMinJumpBlocks, reading.Reach * FormFlightConfig.ChainJumpReachShare);

    public void Cast(FormCast cast)
    {
        cast = cast.Turned(FormSight.DirectionOf(cast));
        var world = cast.World;
        var end = FormSight.Land(cast.Origin, cast.Direction, cast.Reading.Reach, world.Chunks, world.Mobs, out var mob,
            out var cell);
        world.Launch(new ArcBody(cast, cast.Origin, end));
        var jumps = JumpsOf(cast.Reading);
        var reach = JumpReachOf(cast.Reading);
        if (mob != null)
        {
            ChainJumps.Run(cast, mob.SightOrigin, mob, ChainJumps.Conducts(world, mob), jumps, reach, cast.Damage,
                () => world.Hit(cast, mob, cast.Damage, cast.Origin, cast.Direction));
            world.Land(cast, end, 1f, struck: true);
            return;
        }
        if (cell is not { } landed) return;
        world.Touch(cast, landed);
        world.Land(cast, end, 1f, struck: false);
        // Water carries it on to whatever stands in reach of where it landed
        if (world.InWater(landed + new Vector3(0.5f)))
            ChainJumps.Run(cast, end, null, conducts: true, jumps, reach, cast.Damage);
    }
}
