using System;
using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Self;

/// <summary>
/// Mirror or bounce cast on yourself: a small pane held low at the target's offhand side, <see cref="SelfCastConfig.PaneDistance"/>
/// in front of its eye, that turns with its look while the <c>mirror_ward</c> effect lasts, returning every enemy arrow
/// and spell that comes within <see cref="SelfCastConfig.PaneCatchRadius"/> of it (<see cref="Forces.MissileGrip.ReturnWithin"/>). It never touches a mob. Its view sends its facing as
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

    // Cross(up, forward) points to the body's left, the offhand side
    private static Vector3 Stand(SelfCast self) =>
        self.Eye - Vector3.UnitY * SelfCastConfig.PaneDrop + self.FlatForward * SelfCastConfig.PaneDistance
        + Vector3.Cross(Vector3.UnitY, self.FlatForward) * SelfCastConfig.PaneSideOffset;

    public override bool Update(float deltaTime)
    {
        if (Age >= _seconds || !_self.Has(SelfEffects.MirrorWard) && Age > 0.5f) return false;
        _facing = _self.FlatForward;
        Position = Stand(_self);
        if (Cast.World.Missiles.ReturnWithin(_self.Target, Position, SelfCastConfig.PaneCatchRadius) > 0)
            Cast.World.Impact(Cast, Position, 0.8f);
        return true;
    }
}
