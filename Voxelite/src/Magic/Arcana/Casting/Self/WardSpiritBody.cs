using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting.Forces;
using VoxelEngine.Magic.Arcana.Casting.Forms;

namespace VoxelEngine.Magic.Arcana.Casting.Self;

/// <summary>
/// Soul or seek cast on yourself: a small helper spirit that hovers beside the target's head while the
/// <c>spirit_bond</c> effect lasts and, when a mob's blow lands on the target (<see cref="SelfWards.WasStruck"/>),
/// darts at the nearest hostile mob within <see cref="SelfCastConfig.SpiritReach"/>, strikes it for the spell's damage
/// and traits and comes back. It never strikes first, never a player or a mob a player keeps. A new spirit of the same
/// caster sends the old one home.
/// </summary>
internal sealed class WardSpiritBody : SpellBody
{
    private readonly SelfCast _self;
    private readonly float _seconds;
    private Mob? _prey;

    public WardSpiritBody(SelfCast self, float seconds)
        : base(self.Form, SpiritBody.HoverGoal(self.Target, 0f), Vector3.Zero, 0.3f)
    {
        _self = self;
        _seconds = seconds;
        foreach (var body in self.World.Bodies)
            if (body is WardSpiritBody old && ReferenceEquals(old._self.Target, self.Target)) old.Expire();
    }

    public override SpellBodyShape Shape => SpellBodyShape.Spirit;

    public override float MaxLifeSeconds => _seconds + 0.5f;

    public override bool Update(float deltaTime)
    {
        var world = Cast.World;
        if (Age >= _seconds || !_self.Has(SelfEffects.SpiritBond) && Age > 0.5f) return false;
        if (_prey == null && world.Wards.WasStruck(_self.Target))
            _prey = Seeking.Nearest(world.Mobs, _self.Eye, SelfCastConfig.SpiritReach, hostileOnly: true);
        if (_prey is { } prey && SpellGrip.CanTouch(prey)) Dart(prey, deltaTime);
        else
        {
            _prey = null;
            var to = SpiritBody.HoverGoal(_self.Target, Age) - Position;
            Velocity = Vector3.Lerp(Velocity, to * 6f, Math.Clamp(deltaTime * 8f, 0f, 1f));
        }
        Position += Velocity * deltaTime;
        return true;
    }

    private void Dart(Mob prey, float deltaTime)
    {
        var aim = prey.Position + Vector3.UnitY * (prey.BodyHalfHeight * 0.3f);
        var to = aim - Position;
        Velocity = Seeking.Turn(Velocity, to, 10f * deltaTime) * FieldFormsConfig.SpiritDartSpeed;
        if (!prey.OverlapsBox(Position, Radius + 0.2f)) return;
        var way = to.LengthSquared() > 1e-4f ? Vector3.Normalize(to) : Vector3.UnitY;
        Cast.World.Hit(Cast, prey, MathF.Max(1f, Cast.Reading.Power * 0.6f), Position - way, way);
        Cast.World.Impact(Cast, Position, 0.8f);
        Velocity = -way * FieldFormsConfig.SpiritRecoilSpeed + Vector3.UnitY * 2f;
        _prey = null;
    }
}
