using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Networking;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The end of a battle tower on a loopback server: those at the tower are taken to the scene and nothing hurts them there,
/// each may leave it alone, the forcefield's blocks are gone for everybody once it is over, and only then does the tower
/// collapse. A client that joins in the middle finds the show where it is.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class TowerSceneServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    // Only the dome of the tower is built, over the flat world; the player stands on its ground floor
    private (TowerRecord Record, List<(int X, int Y, int Z)> Dome) DomeOver(Vector3 player)
    {
        var (x, _, z) = player.BlockCell();
        var site = TowerSiteFixture.SiteAt(x, z, _server.FloorY, WorldGenerationConfig.TowerMinRadius, 3, 0);
        var chunks = _server.World.GetChunkManager();
        var cells = new List<(int X, int Y, int Z)>();
        for (var y = TowerDome.BaseY(site); y <= TowerDome.TopY(site); y++)
        for (var dx = -site.Radius; dx <= site.Radius; dx++)
        for (var dz = -site.Radius; dz <= site.Radius; dz++)
            if (TowerDome.Holds(site, dx, y, dz)) cells.Add((x + dx, y, z + dz));
        _server.TickUntil(() => cells.TrueForAll(c => chunks.ChunkAt(c.X, c.Y, c.Z) != null), "the air over the player never loaded");
        foreach (var (cx, cy, cz) in cells) _server.SetCell(cx, cy, cz, TowerPalette.ForcefieldBlock);
        return (_server.World.Towers.Track(TowerRecord.FromSite(site)), cells);
    }

    [Fact]
    public void ThoseAtTheTowerWatchUnharmedAndTheCollapseWaitsForThem()
    {
        var (patientClient, patient) = _server.SurvivalMage("Patient");
        var (hastyClient, hasty) = _server.SurvivalMage("Hasty");
        hasty.Teleport(patient.Position);
        var (record, dome) = DomeOver(patient.Position);
        Assert.True(_server.World.DefeatTower(patient.Position));
        _server.TickUntil(() => patient.InScene && hasty.InScene, "no scene began");

        var health = patient.Status.Health;
        Assert.False(patient.TakeHit(6, HitKind.Melee, Vector3.UnitX, 5f, 3f));
        patient.Status.TakeDamage(6);
        Assert.Equal(health, patient.Status.Health);

        _server.Send(hastyClient, WorldIntent.SceneSkip(hasty.Position, Vector3.UnitX));
        _server.TickUntil(() => !hasty.InScene, "the skip was not taken");
        Assert.True(patient.InScene);

        _server.TickUntil(() => record.DomeSeconds > TowerSceneConfig.HitSeconds, "the altar never fired");
        var (lateClient, _) = _server.Mage("Late");
        _server.TickUntil(() =>
        {
            Assert.True(record.Collapse == null || !patient.InScene, "the tower collapsed on its viewers");
            return record.Collapse != null;
        }, "the tower never began to collapse");

        var chunks = _server.World.GetChunkManager();
        Assert.All(dome, c => Assert.Equal(BlockType.Air, chunks.GetBlockGlobal(c.X, c.Y, c.Z)));
        _server.TickUntil(() => _server.InboxOf(patientClient).Scenes.Count == 2, "the client was never given back");
        Assert.Equal(new[] { true, false }, _server.InboxOf(patientClient).Scenes);
        Assert.Equal(new[] { true, false }, _server.InboxOf(hastyClient).Scenes);
        // One who comes in the middle is not pulled into the scene
        Assert.Empty(_server.InboxOf(lateClient).Scenes);
    }

    [Fact]
    public void EveryShotStandsOutsideInTheOpenWithTheDomeInView()
    {
        var (_, player) = _server.Mage("Viewer");
        var (record, _) = DomeOver(player.Position);
        var chunks = _server.World.GetChunkManager();
        var shape = TowerDomeShape.Of(record);

        void AssertGood(IReadOnlyList<VoxelEngine.Player.Scenes.SceneShot> shots)
        {
            // The show and its scene end together
            Assert.Equal(TowerSceneConfig.ShowSeconds, shots.Sum(s => s.Seconds) + SceneConfig.CutSeconds, 3);
            foreach (var eye in shots.SelectMany(s => new[] { s.From, s.To }))
            {
                Assert.False(record.Contains((int)MathF.Floor(eye.X), (int)MathF.Floor(eye.Z)));
                Assert.True(VoxelEngine.Player.Scenes.CameraSight.Sees(eye, shape.Hit, chunks, TowerPalette.ForcefieldBlock));
            }
        }

        var open = TowerSceneShots.Of(record, chunks);
        AssertGood(open);

        // A wall goes up right where the first camera stood: it finds another place
        var (ex, ey, ez) = open[0].From.BlockCell();
        for (var y = _server.FloorY + 1; y < ey + 6; y++)
        for (var dx = -2; dx <= 2; dx++)
        for (var dz = -2; dz <= 2; dz++)
            _server.SetCell(ex + dx, y, ez + dz, CastingServer.Stone);
        AssertGood(TowerSceneShots.Of(record, chunks));
    }
}
