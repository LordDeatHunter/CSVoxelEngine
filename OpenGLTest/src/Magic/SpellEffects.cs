using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Spells;
using VoxelEngine.Items;
using VoxelEngine.Magic.Tip;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Status;

namespace VoxelEngine.Magic;

/// <summary>
/// What an accepted cast does, owned by <see cref="World"/> and built only where the world is
/// authoritative (singleplayer and a server, never a client); main thread only. <see cref="Cast"/> is
/// the <see cref="SpellCaster.Effect"/> hook World installs: it starts a <see cref="SpellRun"/> and hands
/// its first stage to <see cref="SpellStages"/>, which delivers instant forms at once and gives bolts back
/// to be flown here each update and landed through <see cref="SpellStages.Land"/>. Bolts never hit players,
/// and are not saved; a non-server world shows them as a trail of sparks (<see cref="SpellSparks"/>), and a
/// server announces each to the players near it (<see cref="SpellFx"/>), whose clients fly a cosmetic copy
/// (the caster's own client predicted its first stage itself, <see cref="SpellBoltPreview"/>).
/// </summary>
internal sealed class SpellEffects
{
    private readonly World _world;
    private readonly ChunkManager _chunks;
    private readonly BlockDebrisSystem _debris;
    private readonly bool _serverMode;
    private readonly SpellStages _stages;
    private readonly List<SpellProjectile> _projectiles = [];

    internal SpellEffects(World world, ChunkManager chunks, StatusEffectBlockWriter writer, WorldItemUse itemUse,
        BlockDebrisSystem debris, bool serverMode)
    {
        _world = world;
        _chunks = chunks;
        _debris = debris;
        _serverMode = serverMode;
        _stages = new SpellStages(world, chunks, new SpellBlockImpact(chunks, writer, itemUse), world.SpellFx.Emit, serverMode, Launch);
    }

    /// <summary>The bolts in flight, oldest first.</summary>
    internal IReadOnlyList<SpellProjectile> Projectiles => _projectiles;

    /// <summary>The cast hook: runs <paramref name="cast"/>'s effect.</summary>
    internal void Cast(SpellCast cast) => Fire(cast.Caster, cast.Design, cast.Eye, cast.Direction, cast.Tip);

    /// <summary>
    /// Casts <paramref name="design"/> for <paramref name="caster"/>, aimed from <paramref name="eye"/> along
    /// <paramref name="direction"/> and leaving the staff's <paramref name="tip"/> (<see cref="SpellAim"/>; without
    /// one it leaves the eye): its first stage is delivered, and every later one where the stage before it lands.
    /// </summary>
    internal void Fire(PlayerContext caster, SpellDesign design, Vector3 eye, Vector3 direction, Vector3? tip = null)
    {
        var range = SpellImpactRules.RangeFor(design.Stages[0].Compile());
        var aim = SpellAim.Resolve(eye, direction, tip, range, _chunks, _world.Mobs);
        _stages.Deliver(new SpellRun(caster, design) { LeavesTip = aim.FromTip }, 0, aim.Origin, aim.Direction, null);
    }

    /// <summary>Flies every bolt and lands those that hit something; nothing while the world is not playing.</summary>
    internal void Update(float deltaTime)
    {
        if (_projectiles.Count == 0 || !_world.IsPlaying) return;
        var mobs = _world.Mobs;
        for (var i = _projectiles.Count - 1; i >= 0; i--)
        {
            var bolt = _projectiles[i];
            var flight = bolt.Update(deltaTime, _chunks, mobs);
            if (flight == SpellFlight.Flying)
            {
                if (!_serverMode) SpellSparks.Trail(_debris, bolt, deltaTime);
                continue;
            }

            // Removed before it lands: its payload stage may launch a bolt into this list
            _projectiles.RemoveAt(i);
            _stages.Land(bolt, flight);
            i = System.Math.Min(i, _projectiles.Count);
        }
    }

    /// <summary>
    /// Scenario seam: casts <paramref name="design"/> along the local player's aim without a staff or mana, like the
    /// <c>prime</c> op; it leaves the tip of a staff in hand, else the eye. False when the design is invalid.
    /// </summary>
    internal bool TestCast(SpellDesign design)
    {
        if (!design.Compile().IsValid) return false;
        var context = _world.LocalPlayer.LocalContext();
        Fire(context, design, context.Eye, context.Forward, _world.StaffTips.Local());
        return true;
    }

    // A bolt a stage launched: past the cap the oldest is dropped
    private void Launch(SpellProjectile bolt)
    {
        if (_projectiles.Count >= SpellConfig.MaxLiveProjectiles)
            _projectiles.RemoveAt(0);
        _projectiles.Add(bolt);
    }
}
