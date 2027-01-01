using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Simulation.Fishing;

namespace VoxelEngine.Audio.Ambient;

/// <summary>
/// The sounds of every line out near this side: the cast as a lure appears, its plop as it meets the water, the strike of a
/// fish, and the reel winding while the fish is on and for a moment as the line comes in. Read off the lures each side shows
/// (<see cref="FishingView.Lures"/>), so everybody hears everybody's with nothing sent. Never built on a headless server. Main
/// thread only.
/// </summary>
internal sealed class FishingSounds(World world)
{
    private sealed class Line
    {
        public bool InWater;
        public bool Bitten;
        public bool Seen;
        public float ReelFor;
    }

    private readonly Dictionary<int, Line> _lines = [];
    private readonly List<int> _done = [];

    /// <summary>One frame of every line.</summary>
    internal void Tick(float deltaTime)
    {
        foreach (var line in _lines.Values) line.Seen = false;
        foreach (var lure in world.Angling.Lures) Follow(lure);
        _done.Clear();
        foreach (var (owner, line) in _lines)
        {
            if (!line.Seen)
            {
                line.ReelFor -= deltaTime;
                if (line.ReelFor <= 0f || HandOf(owner) == null)
                {
                    _done.Add(owner);
                    continue;
                }
            }
            if ((line.Bitten || !line.Seen) && HandOf(owner) is { } hand)
                world.Sounds.Hold(SfxLibrary.FishingReelGroup, hand, range: AudioConfig.ReelRangeBlocks,
                    pitch: line.Seen ? 1f : AudioConfig.FishingReelInPitch);
        }
        foreach (var owner in _done) _lines.Remove(owner);
    }

    private void Follow(FishingLure lure)
    {
        if (!_lines.TryGetValue(lure.OwnerId, out var line) || !line.Seen && line.ReelFor < AudioConfig.FishingReelInSeconds)
        {
            // A line first seen lying in the water (somebody walked up to) was not cast just now
            _lines[lure.OwnerId] = line = new Line { InWater = lure.InWater, Bitten = lure.IsBitten };
            if (!lure.InWater && HandOf(lure.OwnerId) is { } hand) world.Sounds.PlayAt(SfxLibrary.FishingCastGroup, hand);
        }
        if (lure.InWater && !line.InWater) world.Sounds.PlayAt(SfxLibrary.PlopGroup, lure.Position);
        if (lure.IsBitten && !line.Bitten) world.Sounds.PlayAt(SfxLibrary.FishingBiteGroup, lure.Position);
        line.InWater = lure.InWater;
        line.Bitten = lure.IsBitten;
        line.Seen = true;
        line.ReelFor = AudioConfig.FishingReelInSeconds;
    }

    private Vector3? HandOf(int owner)
    {
        if (owner == world.Angling.LocalAnglerId) return world.Camera.Position;
        foreach (var remote in world.Others.Players)
            if (remote.Id == owner) return remote.Eye;
        return null;
    }
}
