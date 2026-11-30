using System;
using Microsoft.Xna.Framework;
using ProjectZ.InGame.Map;
using ProjectZ.InGame.Things;

namespace ProjectZ.InGame.GameObjects.Things
{
    /// <summary>ENEMY_OCTOROK $09, octorok.s states 08-0b.</summary>
    internal sealed class OracleOctorokBrain : IOracleActorBrain
    {
        private enum State { Deciding = 8, Standing = 9, Walking = 10, Shooting = 11 }

        private State _state;
        private int _counter;
        private int _walkCounter;
        private int _angle;

        public void Init(OracleActor actor)
        {
            var initial = OracleNativeRandom.Next();
            _counter = actor.Behavior.Param(2 + (initial.Value & actor.Behavior.CounterMask));
            _walkCounter = actor.Behavior.Param(10 + (initial.Low & 0x03));
            _angle = initial.High & 0x18;
            _state = State.Walking;
            actor.SetDirection(_angle >> 3);
        }

        public void Update(OracleActor actor)
        {
            switch (_state)
            {
                case State.Deciding:
                    var decision = OracleNativeRandom.Next().Value & actor.Behavior.CounterMask;
                    if (decision == 0 && actor.LinkWithinDistance(240))
                    {
                        _state = State.Shooting;
                        _counter = actor.Behavior.Param(0);
                        actor.Log("shoot windup");
                        if (actor.SubId >= 2)
                        {
                            actor.FaceLinkCardinal();
                            _angle = actor.Direction << 3;
                        }
                    }
                    else
                    {
                        _state = State.Standing;
                        _counter = actor.Behavior.Param(2 + decision);
                    }
                    break;

                case State.Standing:
                    if (--_counter > 0)
                        break;
                    _state = State.Walking;
                    var next = OracleNativeRandom.Next();
                    _walkCounter = actor.Behavior.Param(10 + (next.Value & 0x03));
                    _angle = next.Low & 0x18;
                    if ((next.High & 0x03) == 0)
                        _angle = actor.AngleToLink() & 0x18;
                    actor.SetDirection(_angle >> 3);
                    break;

                case State.Walking:
                    if (--_walkCounter == 0)
                    {
                        _state = State.Deciding;
                        break;
                    }
                    if (actor.Body.LastVelocityCollision != Values.BodyCollision.None)
                    {
                        _angle = OracleNativeRandom.NextCardinalAngle();
                        actor.SetDirection(_angle >> 3);
                    }
                    actor.MoveAngle(_angle, actor.Behavior.Speed);
                    break;

                case State.Shooting:
                    if (--_counter > 0)
                        break;
                    actor.SpawnProjectile(0x18, _angle);
                    _counter = actor.Behavior.Param(1);
                    _state = State.Standing;
                    break;
            }
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (_state != State.Walking || collision == Values.BodyCollision.None)
                return;
            _angle = OracleNativeRandom.NextCardinalAngle();
            actor.SetDirection(_angle >> 3);
        }
    }

    /// <summary>ENEMY_BOOMERANG_MOBLIN $0a, boomerangMoblin.s states 08-0a.</summary>
    internal sealed class OracleBoomerangMoblinBrain : IOracleActorBrain
    {
        private enum State { Moving = 8, Deciding = 9, Waiting = 10 }

        private State _state;
        private int _counter;
        private int _angle;
        private int _wait;

        public void Init(OracleActor actor)
        {
            ChooseRoute(actor);
            actor.Log($"spawn at {actor.Position.X:0},{actor.Position.Y:0}");
        }

        public void Update(OracleActor actor)
        {
            switch (_state)
            {
                case State.Moving:
                    if (--_counter == 0 || actor.Body.LastVelocityCollision != Values.BodyCollision.None)
                    {
                        _state = State.Deciding;
                        break;
                    }
                    actor.MoveAngle(_angle, actor.Behavior.Speed);
                    break;

                case State.Deciding:
                    ChooseRoute(actor);
                    if ((actor.AngleToLink() & 0x18) == _angle)
                    {
                        actor.SpawnProjectile(0x21, _angle);
                        _state = State.Waiting;
                        _wait = 150;
                    }
                    break;

                case State.Waiting:
                    if (--_wait <= 0)
                        _state = State.Deciding;
                    break;
            }
        }

        private void ChooseRoute(OracleActor actor)
        {
            _counter = actor.Behavior.Param(OracleNativeRandom.Next().Value & 0x03);
            _angle = OracleNativeRandom.NextCardinalAngle();
            actor.SetDirection(_angle >> 3);
            _state = State.Moving;
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (collision != Values.BodyCollision.None)
                _state = State.Deciding;
        }
    }

    /// <summary>ENEMY_LEEVER $0b, leever.s states 08-0b.</summary>
    internal sealed class OracleLeeverBrain : IOracleActorBrain
    {
        private enum State { Underground = 8, Emerging = 9, Chasing = 10, Sinking = 11 }

        private State _state;
        private int _counter;
        private int _angle;
        private int _frame;
        private int _sinkCounter;
        private bool _spawned;

        public void Init(OracleActor actor)
        {
            _state = State.Underground;
            _counter = actor.Behavior.Param(OracleNativeRandom.Next().Value & 0x03);
            _angle = 0;
            actor.SetVisible(false);
            actor.SetCollisionEnabled(false);
            actor.SetAnimation(0);
        }

        public void Update(OracleActor actor)
        {
            _frame++;
            switch (_state)
            {
                case State.Underground:
                    if (--_counter > 0)
                        break;
                    _counter = 1;
                    if (!TryChooseSpawn(actor, out var spawn))
                        break;
                    actor.SetPosition(spawn + new Vector2(0, 8));
                    _state = State.Emerging;
                    _spawned = false;
                    actor.SetVisible(true);
                    actor.SetAnimation(0);
                    break;

                case State.Emerging:
                    if (!_spawned && actor.ConsumeAnimationWrap())
                    {
                        _spawned = true;
                        _state = State.Chasing;
                        actor.SetCollisionEnabled(true);
                        _angle = actor.AngleToLink() & 0x18;
                        actor.SetDirection(_angle >> 3);
                        _counter = (OracleNativeRandom.Next().Value &
                            actor.Behavior.Param(4)) + actor.Behavior.Param(5);
                        actor.Log($"emerged at {actor.Position.X:0},{actor.Position.Y:0}");
                    }
                    break;

                case State.Chasing:
                    if (--_counter == 0)
                    {
                        BeginSink(actor);
                        break;
                    }
                    if (actor.SubId == 1 && OracleNativeRandom.Next().Value < 0x14)
                    {
                        _angle = actor.AngleToLink() & 0x18;
                        actor.SetDirection(_angle >> 3);
                    }
                    if (actor.SubId != 2 &&
                        actor.Body.LastVelocityCollision != Values.BodyCollision.None)
                    {
                        BeginSink(actor);
                        break;
                    }
                    if (actor.SubId == 2 && (_frame & 0x07) == 0)
                    {
                        _angle = actor.AngleToLink() & 0x18;
                        actor.SetDirection(_angle >> 3);
                    }
                    actor.MoveAngle(_angle, actor.SubId == 2 ? 0x19 : 0x14);
                    break;

                case State.Sinking:
                    if (--_sinkCounter > 0)
                        break;
                    _state = State.Underground;
                    _counter = actor.Behavior.Param(OracleNativeRandom.Next().Value & 0x03);
                    actor.SetVisible(false);
                    actor.SetCollisionEnabled(false);
                    actor.SetAnimation(0);
                    break;
            }
        }

        private void BeginSink(OracleActor actor)
        {
            _state = State.Sinking;
            _sinkCounter = 15;
            actor.SetCollisionEnabled(false);
            actor.SetAnimation(2);
            actor.MoveAngle(_angle, actor.Behavior.Param(6));
        }

        private bool TryChooseSpawn(OracleActor actor, out Vector2 position)
        {
            position = Vector2.Zero;
            var info = actor.Owner.Map.OracleInfo;
            if (info == null)
                return false;
            var room = OracleRoomRuntime.ResolveRoom(info, actor.LinkPosition);
            var roomX = room & 0x0f;
            var roomY = room >> 4;
            var originX = roomX * info.RoomWidth * Values.TileSize;
            var originY = roomY * info.RoomHeight * Values.TileSize;

            int tileX;
            int tileY;
            if (actor.SubId == 2)
            {
                tileX = (int)(actor.Position.X - originX) / Values.TileSize;
                tileY = (int)(actor.Position.Y - originY) / Values.TileSize;
            }
            else if (actor.SubId == 1)
            {
                var packed = OracleNativeRandom.Next().Value & actor.Behavior.Param(7);
                tileX = packed & 0x0f;
                tileY = packed >> 4;
            }
            else
            {
                var linkTileX = (int)(actor.LinkPosition.X - originX) / Values.TileSize;
                var linkTileY = (int)(actor.LinkPosition.Y - originY) / Values.TileSize;
                var nativeDirection = LinkDirectionToNative(MapManager.ObjLink?.Direction ?? 1);
                var offset = actor.Behavior.Param(9 + nativeDirection * 4 + (_frame & 0x03));
                var packed = (byte)(((linkTileY & 0x0f) << 4 | (linkTileX & 0x0f)) + offset);
                tileY = packed >> 4;
                tileX = packed & 0x0f;
            }

            if (tileX < 0 || tileX >= info.RoomWidth ||
                tileY < 0 || tileY >= info.RoomHeight)
                return false;
            var worldX = originX + tileX * Values.TileSize + 8;
            var worldY = originY + tileY * Values.TileSize + 8;
            var mapTileX = worldX / Values.TileSize;
            var mapTileY = worldY / Values.TileSize;
            if (actor.Owner.Map.CollisionMap == null ||
                mapTileX < 0 || mapTileX >= actor.Owner.Map.CollisionMap.GetLength(0) ||
                mapTileY < 0 || mapTileY >= actor.Owner.Map.CollisionMap.GetLength(1) ||
                actor.Owner.Map.CollisionMap[mapTileX, mapTileY] != 0)
                return false;
            position = new Vector2(worldX, worldY);
            return true;
        }

        private static int LinkDirectionToNative(int direction) => direction switch
        {
            0 => 3,
            1 => 0,
            2 => 1,
            _ => 2,
        };

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (_state == State.Chasing && actor.SubId != 2 &&
                collision != Values.BodyCollision.None)
                BeginSink(actor);
        }
    }

    /// <summary>ENEMY_ARROW_MOBLIN $0c, moblinsAndShroudedStalfos.s states 08-09.</summary>
    internal sealed class OracleArrowMoblinBrain : IOracleActorBrain
    {
        private enum State { Moving = 8, Turning = 9 }

        private State _state;
        private int _counter;
        private int _angle;
        private int _moveCycles;

        public void Init(OracleActor actor)
        {
            _angle = OracleNativeRandom.NextCardinalAngle();
            _state = State.Moving;
            BeginMove(actor);
        }

        public void Update(OracleActor actor)
        {
            if (_state == State.Moving)
            {
                if (--_counter == 0 || actor.Body.LastVelocityCollision != Values.BodyCollision.None)
                {
                    _state = State.Turning;
                    _counter = actor.Behavior.Param(0);
                    return;
                }
                actor.MoveAngle(_angle, actor.Behavior.Speed);
                return;
            }

            if (--_counter > 0)
                return;
            if ((OracleNativeRandom.Next().Value & 0x03) == 0)
                _angle = actor.AngleToLink() & 0x18;
            else
                _angle = OracleNativeRandom.NextCardinalAngle();
            BeginMove(actor);
            _moveCycles++;
            if ((_moveCycles & 1) != 0 && _angle == (actor.AngleToLink() & 0x18))
                actor.SpawnProjectile(0x1a, _angle);
        }

        private void BeginMove(OracleActor actor)
        {
            _counter = actor.Behavior.Param(1) +
                (OracleNativeRandom.Next().Value & actor.Behavior.Param(2));
            actor.SetDirection(_angle >> 3);
            _state = State.Moving;
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (collision != Values.BodyCollision.None)
            {
                _state = State.Turning;
                _counter = actor.Behavior.Param(0);
            }
        }
    }

    /// <summary>ENEMY_TEKTITE $30, tektite.s states 08-0b.</summary>
    internal sealed class OracleTektiteBrain : IOracleActorBrain
    {
        private enum State { Waiting = 8, Crouching = 9, Ready = 10, Leaping = 11 }

        private State _state;
        private int _counter;
        private int _crouch;
        private int _angle;
        private int _minimumWait;
        private bool _airborne;

        public void Init(OracleActor actor)
        {
            _minimumWait = (actor.SubId & 1) == 0 ? actor.Behavior.Param(0) : actor.Behavior.Param(1);
            _counter = (OracleNativeRandom.Next().Value & 0x7f) + 1;
            _state = State.Waiting;
            actor.SetAnimation(0);
        }

        public void Update(OracleActor actor)
        {
            switch (_state)
            {
                case State.Waiting:
                    if (--_counter > 0)
                        break;
                    _counter = (OracleNativeRandom.Next().Value & actor.Behavior.Param(2)) +
                        _minimumWait;
                    _crouch = actor.Behavior.Param(3);
                    _state = State.Crouching;
                    actor.SetAnimation(1);
                    break;

                case State.Crouching:
                    if (--_crouch > 0)
                        break;
                    _state = State.Ready;
                    actor.SetAnimation(2);
                    break;

                case State.Ready:
                    var big = (OracleNativeRandom.Next().Value & 0x07) == 0;
                    var speedZ = big ? actor.Behavior.Param(6) : actor.Behavior.Param(4);
                    var gravity = big ? actor.Behavior.Param(7) : actor.Behavior.Param(5);
                    _angle = actor.AngleToLink();
                    actor.Jump(speedZ, gravity);
                    _airborne = true;
                    _state = State.Leaping;
                    break;

                case State.Leaping:
                    actor.MoveAngle(_angle, actor.Behavior.Speed);
                    if (_airborne && actor.Body.IsGrounded && actor.Body.Velocity.Z <= 0)
                    {
                        _airborne = false;
                        _counter = (OracleNativeRandom.Next().Value & actor.Behavior.Param(2)) +
                            _minimumWait;
                        _state = State.Waiting;
                        actor.SetAnimation(0);
                    }
                    break;
            }
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (_state != State.Leaping || collision == Values.BodyCollision.None)
                return;
            if ((collision & Values.BodyCollision.Horizontal) != 0)
                _angle = (0x20 - _angle) & 0x1f;
            if ((collision & Values.BodyCollision.Vertical) != 0)
                _angle = (0x10 - _angle) & 0x1f;
        }
    }

    /// <summary>ENEMY_PEAHAT $3e, peahat.s states 08-0b.</summary>
    internal sealed class OraclePeahatBrain : IOracleActorBrain
    {
        private enum State { Stationary = 8, Accelerating = 9, Flying = 10, Slowing = 11 }

        private State _state;
        private int _counter;
        private int _angle;
        private int _z;
        private bool _vulnerable = true;

        public void Init(OracleActor actor)
        {
            actor.Body.IgnoresZ = true;
            actor.SetAnimation(0);
            actor.SetVisible(true);
            _state = State.Stationary;
            _counter = 1;
            actor.SetCollisionEnabled(true);
        }

        public void Update(OracleActor actor)
        {
            switch (_state)
            {
                case State.Stationary:
                    if (--_counter > 0)
                        break;
                    _state = State.Accelerating;
                    _counter = actor.Behavior.Param(0);
                    _z = 0;
                    actor.SetAnimation(1);
                    break;

                case State.Accelerating:
                    if (--_counter == 0)
                    {
                        _state = State.Flying;
                        _counter = actor.Behavior.Param(1 + (OracleNativeRandom.Next().Value & 7));
                        _angle = OracleNativeRandom.Next().Value & 0x1f;
                        break;
                    }
                    UpdatePosition(actor);
                    break;

                case State.Flying:
                    if (--_counter == 0)
                    {
                        _state = State.Slowing;
                        _counter = 0;
                        break;
                    }
                    if ((_counter & 0x1f) == 0)
                        _angle = OracleNativeRandom.Next().Value & 0x1f;
                    Move(actor);
                    break;

                case State.Slowing:
                    _counter++;
                    if (_counter >= actor.Behavior.Param(9))
                    {
                        _state = State.Stationary;
                        _z = 0;
                        _counter = 0x80;
                        actor.SetAnimation(0);
                        SetVulnerable(actor, true);
                        break;
                    }
                    UpdatePosition(actor);
                    break;
            }
            actor.SetZ(_z);
        }

        private void UpdatePosition(OracleActor actor)
        {
            var value = (_counter - 1) & 0xff;
            if (value < 0x41)
            {
                var index = (value & 0x78) >> 3;
                _z = index < 6 ? index - 6 : 0;
                var speed = actor.Behavior.Param(10 + index);
                Move(actor, speed);
            }
            var mask = actor.Behavior.Param(19 + (_counter >> 4));
            if (mask == 0xff)
                actor.SetAnimation(1);
        }

        private void Move(OracleActor actor) => Move(actor, actor.Behavior.Speed);

        private void Move(OracleActor actor, int speed)
        {
            actor.MoveAngle(_angle, speed);
            SetVulnerable(actor, _z == 0);
        }

        private void SetVulnerable(OracleActor actor, bool vulnerable)
        {
            if (_vulnerable == vulnerable)
                return;
            _vulnerable = vulnerable;
            actor.SetCollisionEnabled(vulnerable);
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

    /// <summary>ENEMY_ZOL $34, zol.s subids 0/1.</summary>
    internal sealed class OracleZolBrain : IOracleActorBrain
    {
        private enum GreenState
        {
            Hidden = 8, Emerging = 9, Waiting = 10, Hopping = 11,
            Disappearing = 12, Gone = 13
        }

        private enum RedState
        {
            Waiting = 8, Sliding = 9, Shaking = 10, Hopping = 11,
            Splitting = 12, SplitDelay = 13
        }

        private GreenState _green;
        private RedState _red;
        private int _counter;
        private int _hops;
        private int _angle;
        private bool _hit;
        private bool _airborne;

        public void Init(OracleActor actor)
        {
            if (actor.SubId == 0)
            {
                _green = GreenState.Hidden;
                actor.SetVisible(false);
                actor.SetCollisionEnabled(false);
                actor.SetAnimation(0);
            }
            else
            {
                _red = RedState.Waiting;
                _counter = actor.Behavior.Param(3);
                actor.SetVisible(true);
                actor.SetCollisionEnabled(true);
                actor.SetAnimation(4);
            }
        }

        public void Update(OracleActor actor)
        {
            if (actor.SubId == 0)
                UpdateGreen(actor);
            else
                UpdateRed(actor);
        }

        private void UpdateGreen(OracleActor actor)
        {
            switch (_green)
            {
                case GreenState.Hidden:
                    if (!actor.LinkWithinDistance(0x28))
                        return;
                    _hops = actor.Behavior.Param(1);
                    actor.SetVisible(true);
                    actor.Jump(actor.Behavior.Param(13), actor.Behavior.Param(14));
                    _airborne = true;
                    _green = GreenState.Emerging;
                    break;

                case GreenState.Emerging:
                    if (!_airborne || !actor.Body.IsGrounded || actor.Body.Velocity.Z > 0)
                        return;
                    _airborne = false;
                    _green = GreenState.Waiting;
                    _counter = actor.Behavior.Param(0);
                    actor.SetCollisionEnabled(true);
                    actor.SetAnimation(1);
                    break;

                case GreenState.Waiting:
                    if (--_counter > 0)
                        return;
                    _green = GreenState.Hopping;
                    actor.Jump(actor.Behavior.Param(13), actor.Behavior.Param(14));
                    _airborne = true;
                    _angle = actor.AngleToLink();
                    actor.SetAnimation(2);
                    break;

                case GreenState.Hopping:
                    actor.MoveAngle(_angle, actor.Behavior.Param(9));
                    if (!_airborne || !actor.Body.IsGrounded || actor.Body.Velocity.Z > 0)
                        return;
                    _airborne = false;
                    _counter = actor.Behavior.Param(0);
                    _hops--;
                    if (_hops > 0)
                    {
                        _green = GreenState.Waiting;
                        actor.SetAnimation(1);
                    }
                    else
                    {
                        _green = GreenState.Disappearing;
                        actor.SetCollisionEnabled(false);
                        actor.SetAnimation(3);
                    }
                    break;

                case GreenState.Disappearing:
                    if (!actor.ConsumeAnimationWrap())
                        return;
                    _green = GreenState.Gone;
                    _counter = actor.Behavior.Param(2);
                    actor.SetVisible(false);
                    actor.SetAnimation(0);
                    break;

                case GreenState.Gone:
                    if (--_counter > 0)
                        return;
                    _green = GreenState.Hidden;
                    actor.SetAnimation(0);
                    break;
            }
        }

        private void UpdateRed(OracleActor actor)
        {
            switch (_red)
            {
                case RedState.Waiting:
                    if (_hit)
                    {
                        BeginSplit(actor);
                        return;
                    }
                    if (--_counter > 0)
                        return;
                    if ((OracleNativeRandom.Next().Value & 0x07) == 0)
                    {
                        _red = RedState.Shaking;
                        _counter = actor.Behavior.Param(6);
                        actor.SetAnimation(5);
                    }
                    else
                    {
                        _red = RedState.Sliding;
                        _counter = actor.Behavior.Param(4);
                        _angle = actor.AngleToLink();
                        actor.SetAnimation(4);
                    }
                    break;

                case RedState.Sliding:
                    actor.MoveAngle(_angle, actor.Behavior.Param(11));
                    if (--_counter > 0)
                        return;
                    _red = RedState.Waiting;
                    _counter = actor.Behavior.Param(5);
                    break;

                case RedState.Shaking:
                    if (--_counter > 0)
                        return;
                    _red = RedState.Hopping;
                    actor.Jump(actor.Behavior.Param(13), actor.Behavior.Param(14));
                    _airborne = true;
                    _angle = actor.AngleToLink();
                    actor.SetAnimation(2);
                    break;

                case RedState.Hopping:
                    actor.MoveAngle(_angle, actor.Behavior.Param(12));
                    if (!_airborne || !actor.Body.IsGrounded || actor.Body.Velocity.Z > 0)
                        return;
                    _airborne = false;
                    _red = RedState.Waiting;
                    _counter = actor.Behavior.Param(5);
                    actor.SetAnimation(4);
                    break;

                case RedState.Splitting:
                    _red = RedState.SplitDelay;
                    _counter = actor.Behavior.Param(8);
                    actor.SetCollisionEnabled(false);
                    actor.SetVisible(false);
                    break;

                case RedState.SplitDelay:
                    if (--_counter > 0)
                        return;
                    actor.SpawnEnemy(0x33, 0, actor.Position + new Vector2(-4, 0));
                    actor.SpawnEnemy(0x33, 0, actor.Position + new Vector2(4, 0));
                    actor.Owner.Map.Objects.DeleteObjects.Add(actor.Owner);
                    break;
            }
        }

        private void BeginSplit(OracleActor actor)
        {
            _hit = false;
            _red = RedState.Splitting;
        }

        public void OnHit(OracleActor actor, bool lethal)
        {
            if (actor.SubId == 1 && !lethal)
                _hit = true;
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (actor.SubId == 1 && _red == RedState.Sliding &&
                collision != Values.BodyCollision.None)
            {
                if ((collision & Values.BodyCollision.Horizontal) != 0)
                    _angle = (0x20 - _angle) & 0x1f;
                if ((collision & Values.BodyCollision.Vertical) != 0)
                    _angle = (0x10 - _angle) & 0x1f;
            }
        }
    }
}
