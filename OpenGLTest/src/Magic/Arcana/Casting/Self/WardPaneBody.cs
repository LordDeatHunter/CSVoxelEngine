using System;
using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Self;

/// <summary>
/// Mirror or bounce cast on yourself: a pane that stands <see cref="SelfCastConfig.PaneDistance"/> in front of the
/// target's eye and turns with its look while the <c>mirror_ward</c> effect lasts, returning every enemy arrow and spell
/// that reaches it (<see cref="Forces.MissileGrip.ReturnWithin"/>). It never touches a mob. Its view sends its facing as
/// its velocity, so every side draws it standing where the target looks.
/// </summary>
internal sealed class WardPaneBody : SpellBody
{
    private readonly SelfCast _self;
    private readonly float _seconds;
    private Vector3 _facing;

    public WardPaneBody(SelfCast self, float seconds)
        : base(self.Form, Stand(self), Vector3.Zero, SelfCastConfig.PaneHalfWidth)
    {
        _self = self;
        _seconds = seconds;
        _facing = self.FlatForward;
        foreach (var body in self.World.Bodies)
            if (body is WardPaneBody old && ReferenceEquals(old._self.Target, self.Target)) old.Expire();
    }

    public override SpellBodyShape Shape => SpellBodyShape.Pane;

    protected override Vector3 ShownVelocity => _facing;

    public override float MaxLifeSeconds => _seconds + 0.5f;

    private static Vector3 Stand(SelfCast self) =>
        self.Eye - Vector3.UnitY * 0.35f + self.FlatForward * SelfCastConfig.PaneDistance;

    public override bool Update(float deltaTime)
    {
        if (Age >= _seconds || !_self.Has(SelfEffects.MirrorWard) && Age > 0.5f) return false;
        _facing = _self.FlatForward;
        Position = Stand(_self);
        if (Cast.World.Missiles.ReturnWithin(_self.Target, Position, Radius) > 0)
            Cast.World.Impact(Cast, Position, 0.8f);
        return true;
    }
}
