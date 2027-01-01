using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Player.Scenes;
using F = VoxelEngine.Config.PharaohFightConfig;

namespace VoxelEngine.Simulation.Pyramids;

/// <summary>The shots of the pharaoh's rise: from the hall back at the doorway as its slab comes down, a slow push along the
/// hall toward the dark throne, and from low before the dais as it stands. The hall is the same in every pyramid and nothing
/// can be built in it, so the camera's places are clear by design.</summary>
internal static class PharaohSceneShots
{
    internal static IReadOnlyList<SceneShot> Of(BurialChamber chamber, Vector3 throneFeet)
    {
        var doorway = chamber.Doorway;
        var throne = chamber.ThroneIn;
        var above = throneFeet.Y - chamber.PointAt(0f, 0f, 0f).Y;
        return
        [
            new SceneShot(chamber.PointAt(F.DoorShotIn, F.DoorShotUp, F.DoorShotSide),
                chamber.PointAt(F.DoorShotIn + F.DoorShotBack, F.DoorShotUp, F.DoorShotSide), doorway, F.DoorShotFov,
                F.DoorShotSeconds),
            new SceneShot(chamber.PointAt(F.HallShotIn, F.HallShotUp, 0f),
                chamber.PointAt(F.HallShotIn + F.HallShotPush, F.HallShotUp, 0f),
                chamber.PointAt(throne, above + F.RiseLookHigh, 0f), F.HallShotFov, F.HallShotSeconds),
            new SceneShot(chamber.PointAt(throne - F.RiseShotOut, F.RiseShotUp, -F.RiseShotSide),
                chamber.PointAt(throne - F.RiseShotOut + F.RiseShotPush, F.RiseShotUp, -F.RiseShotSide),
                chamber.PointAt(throne, above + F.RiseLookLow, 0f), F.RiseShotFov, F.RiseShotSeconds,
                chamber.PointAt(throne, above + F.RiseLookHigh, 0f)),
        ];
    }
}
