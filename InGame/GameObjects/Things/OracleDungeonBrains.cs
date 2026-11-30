using System;
using Microsoft.Xna.Framework;
using ProjectZ.Base;
using ProjectZ.InGame.Map;
using ProjectZ.InGame.Things;

namespace ProjectZ.InGame.GameObjects.Things
{
    /// <summary>
    /// Shared helpers for the C.2 family brains. They contain no species or
    /// room rules; every constant comes from the behavior catalog.
    /// </summary>
    internal static class OracleBrainUtil
    {
        public static bool AxisAligned(Vector2 a, Vector2 b, int tolerance) =>
            Math.Abs(a.X - b.X) <= tolerance || Math.Abs(a.Y - b.Y) <= tolerance;

        public static bool WithinBox(Vector2 a, Vector2 b, int x, int y) =>
            Math.Abs(a.X - b.X) <= x && Math.Abs(a.Y - b.Y) <= y;

        public static bool WithinX(Vector2 a, Vector2 b, int distance) =>
            Math.Abs(a.X - b.X) <= distance;

        public static int CardinalFromVector(Vector2 value)
        {
            if (Math.Abs(value.X) > Math.Abs(value.Y))
                return value.X > 0 ? 1 : 3;
            return value.Y > 0 ? 2 : 0;
        }

        public static bool TryFindFreePosition(Map.Map map, Vector2 center,
            int radius, out Vector2 position)
        {
            for (var attempt = 0; attempt < 16; attempt++)
            {
                var angle = OracleNativeRandom.Next().Value & 0x1f;
                var distance = 16 + (OracleNativeRandom.Next().Value % Math.Max(1, radius));
                var candidate = center + OracleActor.AngleVector(angle) * distance;
                var box = new RectangleF(candidate.X - 8, candidate.Y - 8, 16, 16);
                if (!map.IsSolid(box))
                {
                    position = candidate;
                    return true;
                }
            }
            position = center;
            return false;
        }
    }

    /// <summary>ENEMY_ROPE $10, rope.s subids 0-3.</summary>
    internal sealed class OracleRopeBrain : IOracleActorBrain
    {
        private enum State { Move, Charge, Fall, Bounce }
        private State _state;
        private int _angle;
        private int _counter;
        private int _cooldown;
        private int _chargeFrames;
        private bool _hitWall;

        public void Init(OracleActor actor)
        {
            _angle = OracleNativeRandom.NextCardinalAngle();
            actor.SetDirection(_angle >> 3);
            actor.SetIgnoresZ(false);
            if (actor.SubId == 1)
            {
                _state = State.Fall;
                _counter = (OracleNativeRandom.Next().Value & actor.Behavior.Param(5)) + 1;
                actor.SetVisible(false);
                actor.SetCollisionEnabled(false);
                actor.SetZ(32);
                actor.Jump(0, actor.Behavior.Param(4));
            }
            else if (actor.SubId == 2)
            {
                _state = State.Charge;
                _chargeFrames = 8;
                _angle = actor.AngleToLink() & 0x18;
                actor.SetDirection(_angle >> 3);
            }
            else if (actor.SubId == 3)
            {
                _state = State.Bounce;
                _angle = actor.AngleToLink();
                actor.SetZ(24);
                actor.Jump(actor.Behavior.Param(3), actor.Behavior.Param(4));
            }
            else
            {
                _state = State.Move;
                _counter = 0x20 +
                    (OracleNativeRandom.Next().Value & actor.Behavior.Param(6));
            }
        }

        public void Update(OracleActor actor)
        {
            switch (_state)
            {
                case State.Fall:
                    if (actor.Body.IsGrounded && actor.Body.Velocity.Z <= 0)
                    {
                        actor.SetZ(0);
                        actor.SetVisible(true);
                        actor.SetCollisionEnabled(true);
                        BeginMove(actor);
                    }
                    break;

                case State.Bounce:
                    actor.MoveAngle(_angle, actor.Behavior.Param(7));
                    if (actor.Body.IsGrounded && actor.Body.Velocity.Z <= 0)
                        BeginMove(actor);
                    break;

                case State.Move:
                    if (_cooldown > 0)
                        _cooldown--;
                    if (--_counter <= 0)
                        ChooseDirection(actor);
                    if (_cooldown == 0 && actor.LinkWithinDistance(240) &&
                        OracleBrainUtil.AxisAligned(actor.Position, actor.LinkPosition,
                            actor.Behavior.Param(1)))
                    {
                        _angle = actor.AngleToLink() & 0x18;
                        actor.SetDirection(_angle >> 3);
                        _state = State.Charge;
                        _chargeFrames = 0;
                        _hitWall = false;
                        actor.Log("charge");
                        break;
                    }
                    actor.MoveAngle(_angle, actor.Behavior.Speed);
                    break;

                case State.Charge:
                    _chargeFrames++;
                    actor.MoveAngle(_angle, actor.Behavior.Param(0));
                    if (_hitWall || _chargeFrames > 120)
                        EndCharge(actor);
                    break;
            }
        }

        private void BeginMove(OracleActor actor)
        {
            _state = State.Move;
            _counter = 0x20 +
                (OracleNativeRandom.Next().Value & actor.Behavior.Param(6));
            ChooseDirection(actor);
        }

        private void ChooseDirection(OracleActor actor)
        {
            _angle = OracleNativeRandom.NextCardinalAngle();
            actor.SetDirection(_angle >> 3);
            _counter = 0x20 +
                (OracleNativeRandom.Next().Value & actor.Behavior.Param(6));
        }

        private void EndCharge(OracleActor actor)
        {
            _state = State.Move;
            _cooldown = actor.Behavior.Param(2);
            _hitWall = false;
            ChooseDirection(actor);
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (collision == Values.BodyCollision.None)
                return;
            if (_state == State.Charge)
            {
                _hitWall = true;
                return;
            }
            if (_state == State.Move || _state == State.Bounce)
                ChooseDirection(actor);
        }
    }

    /// <summary>ENEMY_STALFOS $31, stalfos.s states 08-10.</summary>
    internal sealed class OracleStalfosBrain : IOracleActorBrain
    {
        private enum State { Decide, Move, Shoot, Jump, StompFall, StompWait }
        private State _state;
        private int _angle;
        private int _counter;
        private bool _airborne;

        public void Init(OracleActor actor)
        {
            _state = State.Decide;
            actor.SetVisible(true);
            actor.SetCollisionEnabled(true);
            actor.SetIgnoresZ(false);
            actor.SetAnimation(0);
        }

        public void Update(OracleActor actor)
        {
            switch (_state)
            {
                case State.Decide:
                    if (actor.SubId == 3 && actor.LinkWithinDistance(
                            actor.Behavior.Param(6)))
                    {
                        BeginStomp(actor);
                        break;
                    }
                    if (actor.SubId == 2 &&
                        (OracleNativeRandom.Next().Value &
                            actor.Behavior.Param(8)) == 0)
                    {
                        _angle = actor.AngleToLink() & 0x18;
                        actor.SetDirection(_angle >> 3);
                        _state = State.Shoot;
                        break;
                    }
                    BeginMove(actor);
                    break;

                case State.Shoot:
                    actor.SpawnProjectile(actor.Behavior.Param(7), _angle);
                    BeginMove(actor);
                    break;

                case State.Move:
                    if (--_counter <= 0)
                    {
                        _state = State.Decide;
                        break;
                    }
                    actor.MoveAngle(_angle, actor.Behavior.Speed);
                    break;

                case State.Jump:
                    actor.MoveAngle(_angle, actor.Behavior.Param(10));
                    if (_airborne && actor.Body.IsGrounded &&
                        actor.Body.Velocity.Z <= 0)
                    {
                        _airborne = false;
                        BeginMove(actor);
                    }
                    break;

                case State.StompFall:
                    actor.MoveAngle(_angle, actor.Behavior.Param(10));
                    if (_airborne && actor.Body.IsGrounded &&
                        actor.Body.Velocity.Z <= 0)
                    {
                        _airborne = false;
                        _state = State.StompWait;
                        _counter = 30;
                        actor.SetAnimation(0);
                    }
                    break;

                case State.StompWait:
                    if (--_counter <= 0)
                        _state = State.Decide;
                    break;
            }
        }

        private void BeginMove(OracleActor actor)
        {
            _angle = (OracleNativeRandom.Next().Value & 0x0f) == 0
                ? actor.AngleToLink() & 0x18
                : OracleNativeRandom.NextCardinalAngle();
            actor.SetDirection(_angle >> 3);
            _counter = actor.Behavior.Param(0) +
                (OracleNativeRandom.Next().Value & actor.Behavior.Param(1));
            _state = State.Move;
            actor.SetAnimation(0);
        }

        private void BeginStomp(OracleActor actor)
        {
            _angle = actor.AngleToLink();
            actor.Jump(actor.Behavior.Param(4), actor.Behavior.Param(5));
            _airborne = true;
            _state = State.StompFall;
            actor.SetAnimation(1);
            actor.Log("stomp");
        }

        public void OnHit(OracleActor actor, bool lethal)
        {
            if (lethal || _state is State.Jump or State.StompFall)
                return;
            if ((OracleNativeRandom.Next().Value & 0x01) != 0)
                return;
            _angle = (actor.AngleToLink() + 0x10) & 0x1f;
            actor.SetDirection(_angle >> 3);
            actor.Jump(actor.Behavior.Param(2), actor.Behavior.Param(3));
            _airborne = true;
            _state = State.Jump;
            actor.SetAnimation(1);
            actor.Log("jump away");
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (collision == Values.BodyCollision.None)
                return;
            if (_state == State.Move)
                _state = State.Decide;
        }
    }

    /// <summary>ENEMY_SWORD_DARKNUT $48, swordEnemies.s enemyCode48.</summary>
    internal sealed class OracleDarknutBrain : IOracleActorBrain
    {
        private enum State { Patrol, Chase }
        private State _state;
        private int _angle;
        private int _counter;

        public void Init(OracleActor actor)
        {
            _angle = OracleNativeRandom.NextCardinalAngle();
            actor.SetDirection(_angle >> 3);
            actor.SetShielded(true);
            _counter = actor.Behavior.Param(2) +
                (OracleNativeRandom.Next().Value & 0x3f);
            _state = State.Patrol;
        }

        public void Update(OracleActor actor)
        {
            if (_state == State.Patrol)
            {
                if (OracleBrainUtil.WithinBox(actor.Position, actor.LinkPosition,
                        actor.Behavior.Param(1), actor.Behavior.Param(1)) &&
                    actor.LinkWithinDistance(0x50))
                {
                    _state = State.Chase;
                    _counter = actor.Behavior.Param(3);
                    _angle = actor.AngleToLink() & 0x18;
                    actor.SetDirection(_angle >> 3);
                    actor.Log("chase");
                    return;
                }
                if (--_counter <= 0)
                {
                    _angle = (OracleNativeRandom.Next().Value & 0x07) == 0
                        ? actor.AngleToLink() & 0x18
                        : OracleNativeRandom.NextCardinalAngle();
                    actor.SetDirection(_angle >> 3);
                    _counter = actor.Behavior.Param(2) +
                        (OracleNativeRandom.Next().Value & 0x3f);
                }
                actor.MoveAngle(_angle, actor.Behavior.Speed);
                return;
            }

            if (--_counter <= 0)
            {
                _state = State.Patrol;
                _counter = actor.Behavior.Param(2);
                return;
            }
            if ((_counter & 0x01) == 0)
            {
                _angle = actor.AngleToLink() & 0x18;
                actor.SetDirection(_angle >> 3);
            }
            actor.MoveAngle(_angle, actor.Behavior.Param(0));
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (collision == Values.BodyCollision.None)
                return;
            if (_state == State.Patrol)
            {
                _angle = OracleNativeRandom.NextCardinalAngle();
                actor.SetDirection(_angle >> 3);
            }
        }
    }

    /// <summary>ENEMY_KEESE $32, keese.s subids 0/1.</summary>
    internal sealed class OracleKeeseBrain : IOracleActorBrain
    {
        private enum State { Rest, Fly, Decelerate, WaitLink, Orbit }
        private State _state;
        private int _angle;
        private int _counter;
        private int _speed;
        private int _turn;
        private int _turns;

        public void Init(OracleActor actor)
        {
            actor.SetIgnoresZ(true);
            actor.SetAvoidHoles(false);
            actor.SetVisible(true);
            actor.SetAnimation(0);
            if (actor.SubId == 1)
            {
                _state = State.WaitLink;
                return;
            }
            _state = State.Rest;
            _counter = actor.Behavior.Param(0) +
                (OracleNativeRandom.Next().Value & actor.Behavior.Param(1));
        }

        public void Update(OracleActor actor)
        {
            switch (_state)
            {
                case State.Rest:
                    if (--_counter > 0)
                        break;
                    _angle = OracleNativeRandom.Next().Value & 0x1f;
                    _speed = actor.Behavior.Speed;
                    _counter = actor.Behavior.Param(2) +
                        (OracleNativeRandom.Next().Value & actor.Behavior.Param(3));
                    _state = State.Fly;
                    actor.SetAnimation(1);
                    break;

                case State.Fly:
                    actor.MoveAngle(_angle, _speed);
                    if ((OracleNativeRandom.Next().Value &
                            actor.Behavior.Param(4)) == 0)
                        _angle = OracleNativeRandom.Next().Value & 0x1f;
                    if (--_counter <= 0)
                        _state = State.Decelerate;
                    break;

                case State.Decelerate:
                    _speed = Math.Max(1, _speed - 1);
                    actor.MoveAngle(_angle, _speed);
                    if (--_counter <= -0x68)
                    {
                        _state = State.Rest;
                        _counter = actor.Behavior.Param(0) +
                            (OracleNativeRandom.Next().Value & actor.Behavior.Param(1));
                        actor.SetAnimation(0);
                    }
                    break;

                case State.WaitLink:
                    if (!actor.LinkWithinDistance(actor.Behavior.Param(5)))
                        break;
                    _angle = actor.AngleToLink();
                    _turn = (OracleNativeRandom.Next().Value & 0x01) == 0 ? -1 : 1;
                    _counter = actor.Behavior.Param(7);
                    _turns = actor.Behavior.Param(8);
                    _state = State.Orbit;
                    actor.SetAnimation(1);
                    break;

                case State.Orbit:
                    actor.MoveAngle(_angle, actor.Behavior.Param(6));
                    if (--_counter > 0)
                        break;
                    _counter = actor.Behavior.Param(7);
                    _angle = (_angle + _turn) & 0x1f;
                    if (--_turns <= 0)
                    {
                        _state = State.WaitLink;
                        actor.SetAnimation(0);
                    }
                    break;
            }
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (collision == Values.BodyCollision.None)
                return;
            if ((collision & Values.BodyCollision.Horizontal) != 0)
                _angle = (0x20 - _angle) & 0x1f;
            if ((collision & Values.BodyCollision.Vertical) != 0)
                _angle = (0x10 - _angle) & 0x1f;
        }
    }

    /// <summary>ENEMY_FIRE_KEESE $39, fireKeese.s subids 0/1.</summary>
    internal sealed class OracleFireKeeseBrain : IOracleActorBrain
    {
        private int _angle;
        private int _counter;
        private int _speed;
        private int _turn;

        public void Init(OracleActor actor)
        {
            actor.SetIgnoresZ(true);
            actor.SetAvoidHoles(false);
            actor.SetVisible(true);
            actor.SetAnimation(1);
            _angle = OracleNativeRandom.Next().Value & 0x1f;
            _speed = actor.Behavior.Param(1);
            _turn = (OracleNativeRandom.Next().Value & 0x01) == 0 ? -1 : 1;
            _counter = 0x80;
        }

        public void Update(OracleActor actor)
        {
            actor.MoveAngle(_angle, _speed);
            if ((OracleNativeRandom.Next().Value & actor.Behavior.Param(4)) == 0)
                _angle = (_angle + _turn) & 0x1f;
            if (--_counter <= 0)
            {
                _counter = 0x80;
                _angle = OracleNativeRandom.Next().Value & 0x1f;
            }
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (collision == Values.BodyCollision.None)
                return;
            if ((collision & Values.BodyCollision.Horizontal) != 0)
                _angle = (0x20 - _angle) & 0x1f;
            if ((collision & Values.BodyCollision.Vertical) != 0)
                _angle = (0x10 - _angle) & 0x1f;
        }
    }

    /// <summary>ENEMY_CROW $41, crows.s subids 0/1.</summary>
    internal sealed class OracleCrowBrain : IOracleActorBrain
    {
        private enum State { Perch, Windup, Charge, FlyAcross, Done }
        private State _state;
        private int _angle;
        private int _counter;

        public void Init(OracleActor actor)
        {
            actor.SetIgnoresZ(true);
            actor.SetAvoidHoles(false);
            if (actor.SubId == 0)
            {
                _state = State.Perch;
                actor.SetVisible(true);
            }
            else
            {
                _state = State.FlyAcross;
                _counter = (OracleNativeRandom.Next().Value & 0x01) == 0
                    ? actor.Behavior.Param(5)
                    : actor.Behavior.Param(6);
                actor.SetVisible(true);
                actor.SetZ(24);
            }
            actor.SetAnimation(0);
        }

        public void Update(OracleActor actor)
        {
            switch (_state)
            {
                case State.Perch:
                    actor.SetDirection(actor.AngleToLink() >> 3);
                    if (OracleBrainUtil.WithinBox(actor.Position, actor.LinkPosition,
                            actor.Behavior.Param(0), actor.Behavior.Param(1)))
                    {
                        _state = State.Windup;
                        _counter = actor.Behavior.Param(2);
                        actor.Log("windup");
                    }
                    break;

                case State.Windup:
                    if ((_counter & 0x03) == 0 && actor.Z > 0)
                        actor.SetZ(actor.Z - 1);
                    if (--_counter <= 0)
                    {
                        _angle = (actor.AngleToLink() +
                            ((OracleNativeRandom.Next().Value & 0x01) == 0
                                ? -actor.Behavior.Param(7)
                                : actor.Behavior.Param(7))) & 0x1f;
                        actor.SetDirection(_angle >> 3);
                        _state = State.Charge;
                        _counter = actor.Behavior.Param(4);
                        actor.Log("charge");
                    }
                    break;

                case State.Charge:
                    actor.MoveAngle(_angle, actor.Behavior.Param(3));
                    if ((_counter & 0x07) == 0)
                        _angle = actor.AngleToLink() & 0x1f;
                    if (--_counter <= 0)
                    {
                        _state = State.Done;
                        actor.Owner.Map.Objects.DeleteObjects.Add(actor.Owner);
                    }
                    break;

                case State.FlyAcross:
                    if (--_counter > 0)
                        break;
                    _angle = actor.AngleToLink() & 0x18;
                    actor.SetDirection(_angle >> 3);
                    _state = State.Charge;
                    _counter = actor.Behavior.Param(4);
                    break;
            }
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (collision != Values.BodyCollision.None && _state == State.Charge)
                _angle = (0x20 - _angle) & 0x1f;
        }
    }

    /// <summary>ENEMY_WIZZROBE $40, wizzrobe.s subids 0/1/2.</summary>
    internal sealed class OracleWizzrobeBrain : IOracleActorBrain
    {
        private enum State { Wait, PhaseIn, Stand, PhaseOut, Teleport }
        private State _state;
        private int _angle;
        private int _counter;
        private int _fireTimer;

        public void Init(OracleActor actor)
        {
            actor.SetIgnoresZ(true);
            actor.SetAvoidHoles(false);
            _angle = OracleNativeRandom.NextCardinalAngle();
            actor.SetDirection(_angle >> 3);
            if (actor.SubId == 2)
            {
                _state = State.Stand;
                _counter = 0x80 + (OracleNativeRandom.Next().Value & 0x7f);
                _fireTimer = actor.Behavior.Param(8);
                actor.SetVisible(true);
                actor.SetCollisionEnabled(true);
                return;
            }
            _state = State.Wait;
            _counter = actor.Behavior.Param(0);
            actor.SetVisible(false);
            actor.SetCollisionEnabled(false);
            actor.SetAnimation(0);
        }

        public void Update(OracleActor actor)
        {
            switch (_state)
            {
                case State.Wait:
                    if (--_counter > 0)
                        break;
                    if (actor.SubId == 1)
                        Teleport(actor);
                    _state = State.PhaseIn;
                    _counter = actor.SubId == 1
                        ? actor.Behavior.Param(6)
                        : actor.Behavior.Param(1);
                    actor.SetVisible(true);
                    break;

                case State.PhaseIn:
                    Flicker(actor);
                    if (--_counter > 0)
                        break;
                    _state = State.Stand;
                    _counter = actor.Behavior.Param(2);
                    _fireTimer = actor.Behavior.Param(3);
                    actor.SetVisible(true);
                    actor.SetCollisionEnabled(true);
                    _angle = actor.AngleToLink() & 0x18;
                    actor.SetDirection(_angle >> 3);
                    break;

                case State.Stand:
                    if (actor.SubId == 2)
                    {
                        actor.MoveAngle(_angle, actor.Behavior.Speed);
                        if (--_fireTimer <= 0)
                        {
                            _fireTimer = actor.Behavior.Param(8);
                            actor.SpawnProjectile(actor.Behavior.Param(7), _angle);
                        }
                        if ((_counter & 0x3f) == 0)
                        {
                            _angle = actor.AngleToLink() & 0x18;
                            actor.SetDirection(_angle >> 3);
                        }
                        if (--_counter > 0)
                            break;
                    }
                    else
                    {
                        if (_counter == actor.Behavior.Param(3))
                            actor.SpawnProjectile(actor.Behavior.Param(7), _angle);
                        if (--_counter > 0)
                            break;
                    }
                    _state = State.PhaseOut;
                    _counter = actor.SubId == 1
                        ? actor.Behavior.Param(5)
                        : actor.Behavior.Param(4);
                    actor.SetCollisionEnabled(false);
                    actor.SetAnimation(0);
                    break;

                case State.PhaseOut:
                    Flicker(actor);
                    if (--_counter > 0)
                        break;
                    _state = State.Wait;
                    _counter = actor.Behavior.Param(0);
                    actor.SetVisible(false);
                    actor.SetCollisionEnabled(false);
                    if (actor.SubId == 2)
                    {
                        _state = State.Teleport;
                        actor.SetVisible(false);
                    }
                    break;

                case State.Teleport:
                    Teleport(actor);
                    _state = State.PhaseIn;
                    _counter = actor.Behavior.Param(6);
                    actor.SetVisible(true);
                    break;
            }
        }

        private void Flicker(OracleActor actor)
        {
            if (_counter < 45)
                actor.SetVisible((_counter & 0x03) != 0);
        }

        private void Teleport(OracleActor actor)
        {
            if (OracleBrainUtil.TryFindFreePosition(actor.Owner.Map,
                    actor.LinkPosition, 64, out var position))
                actor.SetPosition(position);
            _angle = actor.AngleToLink() & 0x18;
            actor.SetDirection(_angle >> 3);
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision) { }
    }

    /// <summary>ENEMY_BLADE_TRAP $0e, bladeAndFlameTrap.s subids 0-5.</summary>
    internal sealed class OracleBladeTrapBrain : IOracleActorBrain
    {
        private enum State { Wait, Windup, Move, Retract, Cooldown, Circle }
        private State _state;
        private Vector2 _home;
        private int _angle;
        private int _counter;
        private int _travel;
        private int _circleAngle;
        private bool _hitWall;

        public void Init(OracleActor actor)
        {
            _home = actor.Position;
            _angle = actor.AngleToLink() & 0x18;
            actor.SetDirection(_angle >> 3);
            actor.SetImmovable(true);
            actor.SetRepelling(true);
            actor.SetIgnoresZ(false);
            if (actor.SubId is 3 or 4)
            {
                _state = State.Circle;
                _circleAngle = actor.SubId == 3 ? 0 : 0x10;
                actor.Body.CollisionTypes = Values.CollisionTypes.None;
                actor.Body.AvoidTypes = Values.CollisionTypes.None;
                actor.SetAnimation(0);
                return;
            }
            _state = State.Wait;
            actor.SetAnimation(0);
        }

        public void Update(OracleActor actor)
        {
            switch (_state)
            {
                case State.Circle:
                    _circleAngle = (_circleAngle + (actor.SubId == 3 ? 1 : -1)) & 0x1f;
                    var offset = OracleActor.AngleVector(_circleAngle) *
                        actor.Behavior.Param(6);
                    actor.SetPosition(_home + offset);
                    actor.SetAngle(_circleAngle);
                    break;

                case State.Wait:
                    if (actor.LinkWithinDistance(240) &&
                        OracleBrainUtil.AxisAligned(actor.Position,
                            actor.LinkPosition, actor.Behavior.Param(0)))
                    {
                        _state = State.Windup;
                        _counter = actor.Behavior.Param(5);
                        actor.SetAnimation(1);
                        actor.Log("trigger");
                    }
                    break;

                case State.Windup:
                    if (--_counter > 0)
                        break;
                    _angle = actor.AngleToLink() & 0x18;
                    actor.SetDirection(_angle >> 3);
                    _travel = 0;
                    _hitWall = false;
                    _state = State.Move;
                    actor.SetAnimation(2);
                    break;

                case State.Move:
                    var speed = actor.SubId switch
                    {
                        1 => actor.Behavior.Param(2),
                        2 or 5 => actor.Behavior.Param(3),
                        _ => actor.Behavior.Param(1),
                    };
                    actor.MoveAngle(_angle, speed);
                    _travel += Math.Max(1, speed / 40);
                    var limit = actor.SubId == 5 ? 0x400 : 0x78;
                    if (_hitWall || _travel >= limit)
                    {
                        _angle ^= 0x10;
                        _hitWall = false;
                        _state = State.Retract;
                        actor.SetAnimation(1);
                    }
                    break;

                case State.Retract:
                    actor.MoveAngle(_angle, actor.Behavior.Param(1));
                    if (_hitWall || Vector2.DistanceSquared(actor.Position, _home) < 16)
                    {
                        _state = State.Cooldown;
                        _counter = actor.Behavior.Param(4);
                        _hitWall = false;
                    }
                    break;

                case State.Cooldown:
                    if (--_counter <= 0)
                    {
                        _state = State.Wait;
                        actor.SetAnimation(0);
                    }
                    break;
            }
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (collision != Values.BodyCollision.None)
                _hitWall = true;
        }
    }

    /// <summary>ENEMY_GIANT_BLADE_TRAP $2a, giantBladeTrap.s subids 0-3.</summary>
    internal sealed class OracleGiantBladeTrapBrain : IOracleActorBrain
    {
        private enum State { Idle, Move, Wait }
        private State _state;
        private int _angle;
        private int _counter;
        private bool _reverse;

        public void Init(OracleActor actor)
        {
            actor.SetImmovable(true);
            actor.SetRepelling(true);
            actor.SetIgnoresZ(false);
            if (actor.SubId == 0)
            {
                _state = State.Idle;
                actor.SetAnimation(0);
                return;
            }
            _state = State.Move;
            _angle = actor.SubId switch
            {
                1 => 0,
                2 => 0x08,
                _ => 0x10,
            };
            actor.SetDirection(_angle >> 3);
            actor.SetAngle(_angle);
        }

        public void Update(OracleActor actor)
        {
            if (_state == State.Idle)
                return;

            if (_state == State.Move)
            {
                actor.MoveAngle(_angle, actor.Behavior.Speed);
                return;
            }

            if (--_counter > 0)
                return;

            _angle = actor.SubId == 1
                ? (_angle + actor.Behavior.Param(2)) & 0x18
                : (_angle + (actor.SubId == 2
                    ? actor.Behavior.Param(2)
                    : -actor.Behavior.Param(2))) & 0x1f;
            if (_reverse)
                _angle ^= 0x10;
            _reverse = false;
            actor.SetDirection(_angle >> 3);
            actor.SetAngle(_angle);
            _state = State.Move;
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (collision == Values.BodyCollision.None || _state != State.Move)
                return;
            _state = State.Wait;
            _counter = actor.SubId == 1
                ? actor.Behavior.Param(0)
                : actor.Behavior.Param(1);
            _reverse = !_reverse;
        }
    }

    /// <summary>ENEMY_BEAMOS $16, beamos.s states 8/9.</summary>
    internal sealed class OracleBeamosBrain : IOracleActorBrain
    {
        private enum State { Idle, Fire }
        private State _state;
        private int _angle;
        private int _rotate;
        private int _fire;

        public void Init(OracleActor actor)
        {
            actor.SetImmovable(true);
            actor.SetRepelling(true);
            actor.SetIgnoresZ(true);
            actor.Body.VelocityTarget = Vector2.Zero;
            _angle = OracleNativeRandom.Next().Value & 0x1f;
            _rotate = actor.Behavior.Param(0);
            _fire = actor.Behavior.Param(1);
            _state = State.Idle;
            actor.SetAngle(_angle);
            actor.SetAnimation((_angle / 4) & 0x07);
        }

        public void Update(OracleActor actor)
        {
            if (_state == State.Fire)
            {
                actor.SpawnProjectile(actor.Behavior.Param(3), _angle);
                if (--_fire <= 0)
                {
                    _state = State.Idle;
                    _fire = actor.Behavior.Param(1);
                }
                return;
            }

            if (--_rotate <= 0)
            {
                _rotate = actor.Behavior.Param(0);
                _angle = (_angle + 1) & 0x1f;
                actor.SetAngle(_angle);
                actor.SetAnimation((_angle / 4) & 0x07);
            }

            if (--_fire > 0)
                return;
            var difference = (actor.AngleToLink() - _angle + 0x20) & 0x1f;
            if (difference > 0x10)
                difference = 0x20 - difference;
            if (difference > 1)
            {
                _fire = 1;
                return;
            }
            _state = State.Fire;
            _fire = actor.Behavior.Param(2);
            actor.Log("beam");
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision) { }
    }

    /// <summary>ENEMY_SPARK $13, spark.s states 8-10.</summary>
    internal sealed class OracleSparkBrain : IOracleActorBrain
    {
        private int _angle;

        public void Init(OracleActor actor)
        {
            actor.SetImmovable(true);
            actor.SetRepelling(true);
            actor.SetIgnoresZ(false);
            _angle = ChooseWallAngle(actor);
            actor.SetDirection(_angle >> 3);
            actor.SetAngle(_angle);
            actor.SetAnimation(0);
        }

        public void Update(OracleActor actor)
        {
            actor.MoveAngle(_angle, actor.Behavior.Speed);
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (collision == Values.BodyCollision.None)
                return;
            _angle = (_angle + actor.Behavior.Param(1)) & 0x18;
            actor.SetDirection(_angle >> 3);
            actor.SetAngle(_angle);
        }

        private static int ChooseWallAngle(OracleActor actor)
        {
            var map = actor.Owner.Map;
            for (var direction = 0; direction < 4; direction++)
            {
                var angle = direction * 8;
                var probe = actor.Position + OracleActor.AngleVector(angle) * 16;
                if (map.IsSolid(new RectangleF(probe.X - 4, probe.Y - 4, 8, 8)))
                    return (angle + 8) & 0x18;
            }
            return OracleNativeRandom.NextCardinalAngle();
        }
    }

    /// <summary>ENEMY_THWOMP $2f, thwomp.s states 8-B.</summary>
    internal sealed class OracleThwompBrain : IOracleActorBrain
    {
        private enum State { Wait, Fall, Rest, Rise, Cooldown }
        private State _state;
        private int _counter;

        public void Init(OracleActor actor)
        {
            actor.SetIgnoresZ(true);
            actor.Body.VelocityTarget = Vector2.Zero;
            actor.SetZ(actor.Behavior.Param(3));
            actor.SetDamageActive(false);
            _state = State.Wait;
        }

        public void Update(OracleActor actor)
        {
            switch (_state)
            {
                case State.Wait:
                    if (OracleBrainUtil.WithinX(actor.Position, actor.LinkPosition,
                            actor.Behavior.Param(1)))
                    {
                        _state = State.Fall;
                        actor.SetDamageActive(true);
                    }
                    break;

                case State.Fall:
                    if (actor.Z > 0)
                        actor.SetZ(Math.Max(0, actor.Z - actor.Behavior.Param(2)));
                    else
                    {
                        _state = State.Rest;
                        _counter = actor.Behavior.Param(4);
                        actor.SetDamageActive(false);
                    }
                    break;

                case State.Rest:
                    if (--_counter <= 0)
                        _state = State.Rise;
                    break;

                case State.Rise:
                    if (actor.Z < actor.Behavior.Param(3))
                        actor.SetZ(Math.Min(actor.Behavior.Param(3),
                            actor.Z + actor.Behavior.Param(5)));
                    else
                    {
                        _state = State.Cooldown;
                        _counter = actor.Behavior.Param(6);
                    }
                    break;

                case State.Cooldown:
                    if (--_counter <= 0)
                        _state = State.Wait;
                    break;
            }
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision) { }
    }

    /// <summary>ENEMY_THWIMP $2e, thwimp.s states 8-C.</summary>
    internal sealed class OracleThwimpBrain : IOracleActorBrain
    {
        private enum State { Wait, Fall, Rest, Rise, Cooldown }
        private State _state;
        private int _counter;

        public void Init(OracleActor actor)
        {
            actor.SetIgnoresZ(true);
            actor.Body.VelocityTarget = Vector2.Zero;
            actor.SetZ(actor.Behavior.Param(3));
            actor.SetDamageActive(false);
            _state = State.Wait;
            _counter = 1;
        }

        public void Update(OracleActor actor)
        {
            switch (_state)
            {
                case State.Wait:
                    if (--_counter > 0)
                        break;
                    if (OracleBrainUtil.WithinX(actor.Position, actor.LinkPosition,
                            actor.Behavior.Param(0)))
                    {
                        _state = State.Fall;
                        actor.SetDamageActive(true);
                    }
                    break;

                case State.Fall:
                    if (actor.Z > 0)
                        actor.SetZ(Math.Max(0, actor.Z - actor.Behavior.Param(2)));
                    else
                    {
                        _state = State.Rest;
                        _counter = actor.Behavior.Param(4);
                        actor.SetDamageActive(false);
                    }
                    break;

                case State.Rest:
                    if (--_counter <= 0)
                        _state = State.Rise;
                    break;

                case State.Rise:
                    if (actor.Z < actor.Behavior.Param(3))
                        actor.SetZ(Math.Min(actor.Behavior.Param(3),
                            actor.Z + actor.Behavior.Param(5)));
                    else
                    {
                        _state = State.Cooldown;
                        _counter = actor.Behavior.Param(6);
                    }
                    break;

                case State.Cooldown:
                    if (--_counter <= 0)
                    {
                        _state = State.Wait;
                        _counter = 1;
                    }
                    break;
            }
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision) { }
    }

    /// <summary>ENEMY_PODOBOO $29, podoboo.s states 8-B.</summary>
    internal sealed class OraclePodobooBrain : IOracleActorBrain
    {
        private enum State { Wait, Leap }
        private State _state;
        private int _counter;
        private bool _airborne;

        public void Init(OracleActor actor)
        {
            actor.SetIgnoresZ(false);
            actor.SetVisible(false);
            actor.SetCollisionEnabled(false);
            actor.SetDamageActive(false);
            actor.SetZ(0);
            _state = State.Wait;
            _counter = 1;
        }

        public void Update(OracleActor actor)
        {
            switch (_state)
            {
                case State.Wait:
                    if (--_counter > 0)
                        break;
                    if (!OracleBrainUtil.WithinX(actor.Position, actor.LinkPosition,
                            actor.Behavior.Param(0)))
                    {
                        _counter = 8;
                        break;
                    }
                    actor.SetVisible(true);
                    actor.SetCollisionEnabled(true);
                    actor.SetDamageActive(true);
                    actor.Jump(actor.Behavior.Param(1), actor.Behavior.Param(2));
                    _airborne = true;
                    _state = State.Leap;
                    break;

                case State.Leap:
                    if (!_airborne || !actor.Body.IsGrounded ||
                        actor.Body.Velocity.Z > 0)
                        break;
                    _airborne = false;
                    actor.SetVisible(false);
                    actor.SetCollisionEnabled(false);
                    actor.SetDamageActive(false);
                    _counter = (OracleNativeRandom.Next().Value & 0x03) == 0
                        ? actor.Behavior.Param(3)
                        : actor.Behavior.Param(4);
                    _state = State.Wait;
                    break;
            }
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision) { }
    }

    /// <summary>ENEMY_PODOBOO_TOWER $2d, podobooTower.s states 8-D.</summary>
    internal sealed class OraclePodobooTowerBrain : IOracleActorBrain
    {
        private enum State { Wait, Rise, Stand, Sink }
        private State _state;
        private int _counter;
        private int _fire;

        public void Init(OracleActor actor)
        {
            actor.SetIgnoresZ(true);
            actor.SetVisible(false);
            actor.SetDamageActive(false);
            actor.SetZ(-16);
            _state = State.Wait;
            _counter = actor.Behavior.Param(0);
        }

        public void Update(OracleActor actor)
        {
            switch (_state)
            {
                case State.Wait:
                    if (--_counter > 0)
                        break;
                    _state = State.Rise;
                    actor.SetVisible(true);
                    break;

                case State.Rise:
                    if (actor.Z < 0)
                    {
                        actor.SetZ(Math.Min(0, actor.Z + 1));
                        break;
                    }
                    _state = State.Stand;
                    _counter = actor.Behavior.Param(1);
                    _fire = actor.Behavior.Param(5);
                    actor.SetDamageActive(true);
                    break;

                case State.Stand:
                    if (--_counter <= 0)
                    {
                        _state = State.Sink;
                        actor.SetDamageActive(false);
                        break;
                    }
                    if (--_fire <= 0)
                    {
                        _fire = actor.Behavior.Param(5);
                        if (OracleNativeRandom.Next().Value < 0xb4)
                            actor.SpawnProjectile(actor.Behavior.Param(4),
                                actor.AngleToLink());
                    }
                    break;

                case State.Sink:
                    if (actor.Z > -16)
                        actor.SetZ(Math.Max(-16, actor.Z - 1));
                    else
                    {
                        _state = State.Wait;
                        _counter = actor.Behavior.Param(3);
                        actor.SetVisible(false);
                    }
                    break;
            }
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision) { }
    }

    /// <summary>
    /// Shared directional-shield ground family for Spiked Beetle $14,
    /// Iron Mask $1c and Hardhat Beetle $5f. The native collision mode still
    /// owns the actual item response; the brain only supplies facing/motion.
    /// </summary>
    internal sealed class OracleShieldBeetleBrain : IOracleActorBrain
    {
        private int _angle;
        private int _counter;

        public void Init(OracleActor actor)
        {
            actor.SetShielded(true);
            actor.SetIgnoresZ(false);
            _angle = OracleNativeRandom.NextCardinalAngle();
            actor.SetDirection(_angle >> 3);
            _counter = actor.Behavior.Param(2);
        }

        public void Update(OracleActor actor)
        {
            if (actor.LinkWithinDistance(actor.Behavior.Param(3)))
            {
                _angle = actor.AngleToLink() & 0x18;
                actor.SetDirection(_angle >> 3);
                actor.MoveAngle(_angle, actor.Behavior.Param(1));
                return;
            }
            if (--_counter <= 0)
            {
                _angle = OracleNativeRandom.NextCardinalAngle();
                actor.SetDirection(_angle >> 3);
                _counter = actor.Behavior.Param(2);
            }
            actor.MoveAngle(_angle, actor.Behavior.Speed);
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (collision == Values.BodyCollision.None)
                return;
            _angle = OracleNativeRandom.NextCardinalAngle();
            actor.SetDirection(_angle >> 3);
        }
    }
}
