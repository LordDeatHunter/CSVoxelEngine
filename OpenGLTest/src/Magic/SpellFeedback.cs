using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Spells;
using VoxelEngine.Magic.Beams;
using VoxelEngine.Particles;
using VoxelEngine.Player;

namespace VoxelEngine.Magic;

/// <summary>
/// The cosmetic side of a cast, a <see cref="World"/> component built only where frames are drawn
/// (singleplayer and a client, never a headless server); main thread only. <see cref="OnCast"/> is the
/// <see cref="SpellCaster.Feedback"/> hook: for the local player's own cast it plays the cast (or fizzle)
/// sound and bursts sparks in the element's color at the staff, and on a client it shows a cosmetic
/// preview of the first stage (a <see cref="SpellBoltPreview"/> bolt, a beam's line, an aura's ring), since
/// the server leaves that out for the caster; everything else a spell shows, the caster's later stages and
/// other players' whole spells, arrives as <see cref="SpellFx"/> and is drawn by <see cref="Play"/>.
/// <see cref="Update"/> (a client's frame) flies those previews; a remote player's cast arrives as a
/// <see cref="SpellFxKind.Cast"/> (its burst in the element's color and its cast or fizzle sound). Nothing here
/// touches gameplay.
/// </summary>
internal sealed class SpellFeedback
{
    private readonly World _world;
    private readonly ChunkManager _chunks;
    private readonly BlockDebrisSystem _debris;
    private readonly bool _clientMode;
    private readonly SpellBoltPreview _preview = new();
    private readonly SpellBoltPreview _announced = new();
    private readonly List<Vector3> _landings = [];

    /// <summary>The beams' lasers on screen, for the render pass.</summary>
    internal SpellBeams Beams { get; } = new();

    internal SpellFeedback(World world, ChunkManager chunks, BlockDebrisSystem debris, bool clientMode)
    {
        _world = world;
        _chunks = chunks;
        _debris = debris;
        _clientMode = clientMode;
    }

    /// <summary>A client's cosmetic preview bolts in flight, oldest first (empty in singleplayer).</summary>
    internal IReadOnlyList<SpellProjectile> PreviewBolts => _preview.Bolts;

    /// <summary>
    /// Draws one spell effect: this world's own (singleplayer, where the stages emit straight here) or one a
    /// server sent. A line, a ring and a landing are sparks at once, a beam a laser (<see cref="Beams"/>); an announced bolt is flown as a cosmetic
    /// copy until it stops.
    /// </summary>
    internal void Play(SpellFx fx)
    {
        switch (fx.Kind)
        {
            case SpellFxKind.Bolt:
                _announced.Launch(fx.From, fx.To, fx.Speed, fx.Size, fx.ColorSrgb);
                break;
            case SpellFxKind.Line:
                SpellSparks.Line(_debris, fx.From, fx.To, fx.ColorSrgb);
                break;
            case SpellFxKind.Beam:
                Beams.Add(fx.From, fx.To, fx.ColorSrgb, fx.Size);
                break;
            case SpellFxKind.Ring:
                SpellSparks.Ring(_debris, fx.From, fx.Size, fx.ColorSrgb);
                break;
            case SpellFxKind.Cast:
                SpellSparks.Burst(_debris, fx.From, fx.ColorSrgb);
                _world.Sounds.PlayAt(fx.Fizzled ? SfxLibrary.SpellFizzleGroup : SfxLibrary.SpellCastGroup, fx.From);
                break;
            default:
                SpellSparks.Impact(_debris, fx.From, fx.ColorSrgb);
                break;
        }
    }

    /// <summary>
    /// The feedback of one accepted cast, <paramref name="fizzled"/> or not; only the local player's own
    /// casts (a context with a camera) show anything.
    /// </summary>
    internal void OnCast(SpellCast cast, bool fizzled)
    {
        if (cast.Caster.Camera == null) return;
        // A held channel sounds once, when it starts; its further deliveries only draw
        if (!cast.Continuing)
            _world.Sounds.Play(fizzled ? SfxLibrary.SpellFizzleGroup : SfxLibrary.SpellCastGroup);

        var first = cast.Design.Stages[0];
        var element = first.First(SpellPartKind.Element);
        var color = SpellCaster.CastColor(cast.Design, fizzled);
        SpellSparks.Burst(_debris, SpellSparks.BurstOrigin(cast.Eye, cast.Direction), color);

        // Singleplayer delivers the real stage (SpellEffects); a client predicts one the server never sends
        if (!_clientMode || fizzled || element == null || first.First(SpellPartKind.Shape) is not { } shape) return;
        switch (shape.Delivery)
        {
            case SpellDelivery.Projectile:
                _preview.Launch(cast.Caster, element, cast.Stats, cast.Eye, cast.Direction, color);
                break;
            case SpellDelivery.Beam:
                PreviewBeam(cast, element, color);
                break;
            case SpellDelivery.Aura:
                SpellSparks.Ring(_debris, cast.Eye - new Vector3(0f, Camera.EyeHeight * 0.5f, 0f),
                    SpellImpactRules.RadiusFor(shape, cast.Stats), color);
                break;
        }
    }

    // The same bolt the server resolves, flown to its end here for its line and landing only
    private void PreviewBeam(SpellCast cast, SpellPart element, Vector3 color)
    {
        var beam = new SpellProjectile(cast.Caster, element, cast.Stats, cast.Eye, cast.Direction);
        var flight = beam.Resolve(_chunks, _world.Mobs);
        Beams.Add(cast.Eye, beam.Position, color, element.Glow);
        if (flight == SpellFlight.Spent) return;
        SpellSparks.Impact(_debris, beam.Position, color);
        _world.Sounds.PlayAt(SfxLibrary.SpellImpactGroup, beam.Position);
    }

    /// <summary>Ages the beams' lasers and flies the preview bolts (the impact sound where one lands, at most once an
    /// update).</summary>
    internal void Update(float deltaTime)
    {
        Beams.Update(deltaTime);
        if (!_world.IsPlaying) return;

        _landings.Clear();
        _preview.Update(deltaTime, _chunks, _world.Mobs, _debris, _landings);
        _announced.Update(deltaTime, _chunks, _world.Mobs, _debris, null);
        if (_landings.Count > 0)
            _world.Sounds.PlayAt(SfxLibrary.SpellImpactGroup, _landings[0]);
    }
}
