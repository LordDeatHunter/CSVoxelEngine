using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Effects.Tower;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Dummies;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Graphics;
using VoxelEngine.Networking.Client;
using VoxelEngine.Magic.Beams;
using VoxelEngine.Particles;
using VoxelEngine.Particles.Footprints;
using VoxelEngine.Particles.LavaBubbles;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Signs;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The billboard draws of the entity pass: the five-heart healthbars over the mobs, the floating
/// damage numbers, the writing on signs, the goblins' notice pips, the falling-leaf, fire and bubble particles and the
/// blade slice trails. Holds no GL resource and issues no GL call of its own: the renderers
/// stay owned by
/// <see cref="RenderManager"/> (their creation is not one contiguous run) and, like the frame's
/// light and the texture units, are read live through it. Render thread only.
/// </summary>
internal sealed class BillboardPasses
{
    private readonly RenderManager _owner;

    private FrameLighting Lighting => _owner.Lighting;
    private TextureUnits Units => _owner.Units;

    internal BillboardPasses(RenderManager owner)
    {
        _owner = owner;
    }

    private readonly List<Mob> _healthbarMobs = [];

    /// <summary>
    /// Draws the five-heart healthbar above every live mob (see
    /// <see cref="EntityHealthbarRenderer"/>), right after the bodies so the row tracks them. The mount this player
    /// rides (either seat) has none: its health is on the HUD's mount card, and the row would hang in the rider's view.
    /// Neither has the boss whose bar is up (<see cref="BossSelection.Shown"/>).
    /// </summary>
    internal void RenderEntityHealthbars(Camera camera, IReadOnlyList<Mob> mobs)
    {
        if (camera == null || mobs.Count == 0 || _owner.Healthbars == null) return;

        // A boss hidden under the ground shows no bar (its bar would hang in the sand), and one whose boss bar is up
        // needs no hearts beside it
        _healthbarMobs.Clear();
        var ridden = camera.Ride?.Mount;
        var barred = BossSelection.Shown(mobs, camera.Position);
        for (var i = 0; i < mobs.Count; i++)
            if (mobs[i].ShowsHealthbar && !mobs[i].IsAmbient && mobs[i] != ridden && mobs[i] != barred)
                _healthbarMobs.Add(mobs[i]);
        if (_healthbarMobs.Count == 0) return;

        _owner.Healthbars.Render(_healthbarMobs, camera.GetViewProjection(), camera.RenderEye, camera.ViewDirection,
            Lighting.FogColor, Lighting.FogNear, Lighting.FogFar);
        // The healthbar renderer binds its own heart sprites to unit 0.
        Units.InvalidateTextureUnits();
    }

    /// <summary>
    /// Draws the floating damage numbers over struck mobs (see <see cref="DamageNumberRenderer"/>),
    /// right after the healthbars they rise from and with the same depth and fog rules.
    /// </summary>
    internal void RenderDamageNumbers(Camera camera, DamageNumberPool numbers)
    {
        if (camera == null || numbers.Count == 0 || _owner.DamageNumbers == null) return;

        _owner.DamageNumbers.Render(numbers, camera.GetViewProjection(), camera.RenderEye, camera.ViewDirection,
            Lighting.FogColor, Lighting.FogNear, Lighting.FogFar);
        // The number renderer binds the font atlas to unit 0.
        Units.InvalidateTextureUnits();
    }

    /// <summary>Draws the other players' names over their heads (see <see cref="NameTagRenderer"/>), with the damage
    /// numbers' depth and fog rules.</summary>
    internal void RenderNameTags(Camera camera, List<RemotePlayer> players)
    {
        if (camera == null || players.Count == 0 || _owner.NameTags == null) return;

        _owner.NameTags.Render(players, camera.GetViewProjection(), camera.RenderEye, camera.ViewDirection,
            Lighting.FogColor, Lighting.FogNear, Lighting.FogFar);
        // The tag renderer binds the font atlas to unit 0.
        Units.InvalidateTextureUnits();
    }

    /// <summary>Draws the writing on the signs near the eye (see <see cref="SignTextRenderer"/>).</summary>
    internal void RenderSignTexts(Camera camera, SignManager signs, ChunkManager chunks)
    {
        if (camera == null || signs.Texts.Count == 0 || _owner.SignTexts == null) return;

        _owner.SignTexts.Render(signs, chunks, camera.GetViewProjection(), camera.RenderEye,
            Lighting.FogColor, Lighting.FogNear, Lighting.FogFar);
        // The text batch binds the font atlas to unit 0.
        Units.InvalidateTextureUnits();
    }

    /// <summary>Writes the museum pedestals' plates near the eye (see <see cref="PedestalPlateRenderer"/>).</summary>
    internal void RenderPedestalPlates(Camera camera, IReadOnlyList<Simulation.Museum.Pedestal> pedestals)
    {
        if (camera == null || pedestals.Count == 0 || _owner.PedestalPlates == null) return;

        _owner.PedestalPlates.Render(pedestals, camera.GetViewProjection(), camera.RenderEye,
            Lighting.FogColor, Lighting.FogNear, Lighting.FogFar);
        // The text batch binds the font atlas to unit 0.
        Units.InvalidateTextureUnits();
    }

    /// <summary>Writes the training dummies' numbers on their signs (see <see cref="DummySignRenderer"/>).</summary>
    internal void RenderDummySigns(Camera camera, IReadOnlyList<TrainingDummy> dummies)
    {
        if (camera == null || dummies.Count == 0 || _owner.DummySigns == null) return;

        _owner.DummySigns.Render(dummies, _owner.Mobs, camera.GetViewProjection(), camera.RenderEye,
            Lighting.FogColor, Lighting.FogNear, Lighting.FogFar);
        // The text batch binds the font atlas to unit 0.
        Units.InvalidateTextureUnits();
    }

    /// <summary>
    /// Draws the "!" over every goblin that just noticed a player (see <see cref="NoticePipRenderer"/>),
    /// with the damage numbers' depth and fog rules.
    /// </summary>
    internal void RenderNoticePips(Camera camera, IReadOnlyList<Goblin> goblins)
    {
        if (camera == null || goblins.Count == 0 || _owner.NoticePips == null) return;

        _owner.NoticePips.Render(goblins, camera.GetViewProjection(), camera.RenderEye, camera.ViewDirection,
            Lighting.FogColor, Lighting.FogNear, Lighting.FogFar);
        // The pip renderer binds the font atlas to unit 0.
        Units.InvalidateTextureUnits();
    }

    /// <summary>
    /// Draws every live falling leaf in one batched billboard draw. Leaves are too small to
    /// cast shadows, so they skip the shadow pass; their own shader carries the frame light
    /// and fog, which is final by the time the entity pass runs.
    /// </summary>
    internal void RenderLeafParticles(Camera camera, IReadOnlyList<LeafParticle> leaves)
    {
        if (camera == null || leaves.Count == 0 || _owner.Leaves == null) return;

        _owner.Leaves.Render(leaves, camera.GetViewProjection(), camera.RenderEye, camera.ViewDirection,
            _owner.AtlasTexture, TextureAtlas.TileWidth, Lighting.SunDir, Lighting.SunColor, Lighting.SunIntensity,
            Lighting.Ambient, Lighting.FogColor, Lighting.FogNear, Lighting.FogFar);
        // LeafParticleRenderer binds unit 0 itself. It happens to be the same atlas today, but
        // the renderer does not promise that.
        Units.InvalidateTextureUnits();
    }

    internal void RenderFireParticles(Camera camera, FireParticleSystem fire)
    {
        if (camera == null || _owner.Fire == null) return;

        _owner.Fire.Render(fire, camera.GetViewProjection(), camera.RenderEye, camera.ViewDirection,
            Lighting.FogColor, Lighting.FogNear, Lighting.FogFar);
    }

    /// <summary>Draws the blocks on fire: the char on their faces and the flames off them
    /// (<see cref="BlockFireRenderer"/>), one batch for all of them.</summary>
    internal void RenderBlockFires(Camera camera, Simulation.Fire.BlockFireManager fires, Chunks.ChunkManager chunks)
    {
        if (camera == null || _owner.BlockFire == null || fires.Count == 0) return;

        _owner.BlockFire.Render(fires, chunks, camera.GetViewProjection(), camera.RenderEye, _owner.AtlasTexture,
            Lighting.FogColor, Lighting.FogNear, Lighting.FogFar);
        // The fire batch binds the block atlas to unit 0 itself
        Units.InvalidateTextureUnits();
    }

    /// <summary>Draws the bubbles on the lava with their rings and drops (<see cref="LavaBubbleRenderer"/>): opaque pixels
    /// that write depth, after the translucent pass drew the lava they stand in.</summary>
    internal void RenderLavaBubbles(Camera camera, LavaBubbleSystem? lava)
    {
        if (camera == null || lava == null || _owner.LavaBubbles == null) return;
        if (lava.Bubbles.Count == 0 && lava.Drops.Count == 0) return;

        _owner.LavaBubbles.Render(lava, Lighting.Time, camera.GetViewProjection(), camera.RenderEye, Lighting.FogColor,
            Lighting.FogNear, Lighting.FogFar);
        // It binds its skin to unit 0
        Units.InvalidateTextureUnits();
    }

    internal void RenderFootprints(Camera camera, IReadOnlyList<Footprint> prints)
    {
        if (camera == null || prints.Count == 0 || _owner.Footprints == null) return;

        _owner.Footprints.Render(prints, camera.GetViewProjection(), camera.RenderEye, Lighting.FogColor,
            Lighting.FogNear, Lighting.FogFar);
        // FootprintRenderer binds its own sprite to unit 0.
        Units.InvalidateTextureUnits();
    }

    internal void RenderBubbleParticles(Camera camera, IReadOnlyList<BubbleParticle> bubbles)
    {
        if (camera == null || bubbles.Count == 0 || _owner.Bubbles == null) return;

        _owner.Bubbles.Render(bubbles, camera.GetViewProjection(), camera.RenderEye, camera.ViewDirection,
            Lighting.FogColor, Lighting.FogNear, Lighting.FogFar);
        // BubbleParticleRenderer binds its own sprite to unit 0.
        Units.InvalidateTextureUnits();
    }

    /// <summary>
    /// Draws every active blade slice trail (see <see cref="SliceTrailRenderer"/>) as an additive
    /// ribbon, faded with the world fog distances.
    /// </summary>
    internal void RenderSliceTrails(Camera camera, IReadOnlyList<SliceTrail> trails, double now)
    {
        if (camera == null || trails.Count == 0 || _owner.SliceTrails == null) return;

        var viewProj = camera.GetViewProjection();
        for (var i = 0; i < trails.Count; i++)
            _owner.SliceTrails.Render(trails[i], now, viewProj, camera.RenderEye, Lighting.FogNear, Lighting.FogFar);
        // The slice trail renderer binds no texture unit, so the unit cache stays valid.
    }

    /// <summary>Draws the circles' spell sprites (<see cref="Magic.Sprites.SpellSpriteRenderer"/>): the solid strips
    /// when <paramref name="additive"/> is false, the light ones (which glow) when it is true; over whatever stands in
    /// front when <paramref name="throughWalls"/>.</summary>
    internal void RenderSpellSprites(Camera camera, IReadOnlyList<Magic.Sprites.SpellSprite> sprites, bool additive,
        bool throughWalls = false) => RenderSprites(_owner.SpellSprites, camera, sprites, additive, throughWalls);

    /// <summary>Draws the sprite particles (<see cref="Particles.Sprites.SpriteParticleSystem"/>) with the same renderer over
    /// their own strips: matter when <paramref name="additive"/> is false, light (which glows) when it is true.</summary>
    internal void RenderSpriteParticles(Camera camera, IReadOnlyList<Magic.Sprites.SpellSprite> sprites, bool additive) =>
        RenderSprites(_owner.SpriteParticles, camera, sprites, additive, throughWalls: false);

    private void RenderSprites(Magic.Sprites.SpellSpriteRenderer? renderer, Camera camera,
        IReadOnlyList<Magic.Sprites.SpellSprite> sprites, bool additive, bool throughWalls)
    {
        if (camera == null || sprites.Count == 0 || renderer == null) return;
        renderer.Render(sprites, additive, camera.GetViewProjection(), camera.RenderEye, camera.ViewDirection,
            Lighting.FogColor, Lighting.FogNear, Lighting.FogFar, throughWalls);
        // The sprite renderer binds its own array to unit 0
        Units.InvalidateTextureUnits();
    }

    /// <summary>Draws the spell beams' lasers (the flashed ones and the held channels') and the staffs' flares
    /// (<see cref="SpellBeamRenderer"/>), faded out with the fog like the trails; it binds no texture unit either.</summary>
    internal void RenderSpellBeams(Camera camera, IReadOnlyList<SpellBeam> flashed, IReadOnlyList<SpellBeam> held,
        IReadOnlyList<SpellFlare> flares, double now)
    {
        if (camera == null || _owner.SpellBeams == null) return;
        _owner.SpellBeams.Render(flashed, held, flares, camera.GetViewProjection(), camera.RenderEye, (float)now,
            Lighting.FogNear, Lighting.FogFar);
    }

    /// <summary>Draws the light of the towers whose altar dissolves its forcefield (<see cref="TowerBeamRenderer"/>), faded
    /// out with the fog; it binds no texture unit either.</summary>
    internal void RenderTowerBeams(Camera camera, IReadOnlyList<TowerShow>? showing, double now)
    {
        if (camera == null || showing == null || _owner.TowerBeams == null) return;
        _owner.TowerBeams.Render(showing, camera.GetViewProjection(), camera.RenderEye, (float)now, Lighting.FogNear,
            Lighting.FogFar);
    }
}
