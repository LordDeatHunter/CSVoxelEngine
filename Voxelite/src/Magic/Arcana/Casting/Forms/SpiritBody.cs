using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting.Forces;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// A soul spirit. It flies out along the aim for <see cref="FieldFormsConfig.SpiritLaunchSeconds"/>, then every
/// <see cref="FieldFormsConfig.SpiritPickSeconds"/> picks the nearest hostile mob within the reading's reach of its
/// caster that it can see (any it can reach with phase), darts at it and strikes it for the cast's damage and traits,
/// bouncing back and waiting <see cref="FieldFormsConfig.SpiritStrikeGapSeconds"/> before the next strike. With nothing
/// to strike it hovers beside its caster's head. When the reading's duration is over it flies home and ends at its
/// caster with a landing. A spirit passes through blocks; a seeking one sees further. It never strikes a player or a
/// mob a player keeps.
/// </summary>
internal sealed class SpiritBody : SpellBody
{
    private readonly float _duration;
    private readonly float _reach;
    private Mob? _target;
    private float _pickIn;
    private float _strikeIn;
    private int _strikes;

    public SpiritBody(FormCast cast)
        : base(cast, cast.Origin, cast.Direction * FieldFormsConfig.SpiritSpeed,
            MathF.Max(0.25f, cast.Reading.Size * FieldFormsConfig.SpiritRadiusPerSize))
    {
        _duration = MathF.Max(2f, cast.Reading.Duration);
        _reach = MathF.Max(6f, cast.Reading.Reach);
    }

    public override SpellBodyShape Shape => SpellBodyShape.Spirit;

    public override float MaxLifeSeconds => _duration + FieldFormsConfig.SpiritReturnSeconds + 0.5f;

    /// <summary>How many strikes it has landed.</summary>
    public int Strikes => _strikes;

    public override bool Update(float deltaTime)
    {
        var world = Cast.World;
        if (Age >= _duration) return GoHome(deltaTime);
        if (Cast.Traits.Tuning.Bounces > 0) world.Missiles.ReturnWithin(Cast.Caster, Position, Radius * 3f);
        if (Age < FieldFormsConfig.SpiritLaunchSeconds)
        {
            Position += Velocity * deltaTime;
            return true;
        }

        _pickIn -= deltaTime;
        _strikeIn -= deltaTime;
        if (_pickIn <= 0f || _target is not { } held || !SpellGrip.CanTouch(held))
        {
            _pickIn = FieldFormsConfig.SpiritPickSeconds;
            _target = Pick();
        }

        if (_target is { } prey && _strikeIn <= 0f) Dart(prey, deltaTime);
        else Hover(deltaTime);
        Position += Velocity * deltaTime;
        return true;
    }

    // The nearest hostile mob near the caster it can see
    private Mob? Pick()
    {
        var world = Cast.World;
        var reach = _reach * (1f + 0.25f * Cast.Traits.Tuning.Seek);
        var prey = Seeking.Nearest(world.Mobs, Cast.Caster.Eye, reach, hostileOnly: true);
        if (prey == null) return null;
        return Cast.Traits.Tuning.Phase > 0 || world.ClearWay(Position, prey.Position + Vector3.UnitY * 0.3f) ? prey : null;
    }

    private void Dart(Mob prey, float deltaTime)
    {
        var world = Cast.World;
        var aim = prey.Position + Vector3.UnitY * (prey.BodyHalfHeight * 0.3f);
        var to = aim - Position;
        Velocity = Seeking.Turn(Velocity, to, 8f * deltaTime) * FieldFormsConfig.SpiritDartSpeed;
        if (!prey.OverlapsBox(Position, Radius + 0.15f)) return;
        var way = to.LengthSquared() > 1e-4f ? Vector3.Normalize(to) : Vector3.UnitY;
        if (world.Hit(Cast, prey, Cast.Damage, Position - way, way)) _strikes++;
        world.Impact(Cast, Position, 0.9f);
        _strikeIn = FieldFormsConfig.SpiritStrikeGapSeconds;
        Velocity = -way * FieldFormsConfig.SpiritRecoilSpeed + Vector3.UnitY * 2f;
    }

    /// <summary>Where a spirit hovers beside <paramref name="player"/>'s head, bobbing a little with
    /// <paramref name="age"/>; a self cast's helper spirit waits there too.</summary>
    internal static Vector3 HoverGoal(Player.PlayerContext player, float age)
    {
        var forward = player.Forward with { Y = 0f };
        forward = forward.LengthSquared() > 1e-4f ? Vector3.Normalize(forward) : -Vector3.UnitZ;
        var side = Vector3.Cross(forward, Vector3.UnitY);
        return player.Eye + side * FieldFormsConfig.SpiritHoverSide
               + Vector3.UnitY * (FieldFormsConfig.SpiritHoverUp + 0.15f * MathF.Sin(age * 3f));
    }

    // Beside the caster's head, bobbing a little
    private void Hover(float deltaTime)
    {
        var to = HoverGoal(Cast.Caster, Age) - Position;
        var speed = MathF.Min(FieldFormsConfig.SpiritSpeed, to.Length() * 3f);
        var wanted = to.LengthSquared() > 1e-4f ? Vector3.Normalize(to) * speed : Vector3.Zero;
        Velocity = Vector3.Lerp(Velocity, wanted, Math.Clamp(deltaTime * 6f, 0f, 1f));
    }

    private bool GoHome(float deltaTime)
    {
        var world = Cast.World;
        var to = Cast.Caster.Eye - Vector3.UnitY * 0.3f - Position;
        if (to.LengthSquared() < 0.5f || Age >= _duration + FieldFormsConfig.SpiritReturnSeconds)
        {
            world.Land(Cast, Position, Radius * 2f, _strikes > 0);
            return false;
        }
        Velocity = Seeking.Turn(Velocity, to, 6f * deltaTime) * FieldFormsConfig.SpiritDartSpeed;
        Position += Velocity * deltaTime;
        return true;
    }
}
