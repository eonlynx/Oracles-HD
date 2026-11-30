using System;
using Microsoft.Xna.Framework;
using ProjectZ.InGame.Map;
using ProjectZ.InGame.Things;

namespace ProjectZ.InGame.GameObjects.Things
{
    /// <summary>
    /// Generic ground chaser used by Gibdo, Sand Crab, Ambi Guard and the
    /// King Moblin minions. All distances/speeds come from the behavior TSV.
    /// </summary>
    internal sealed class OracleChaserBrain : IOracleActorBrain
    {
        private int _angle;
        private int _counter;

        public void Init(OracleActor actor)
        {
            _angle = OracleNativeRandom.NextCardinalAngle();
            actor.SetDirection(_angle >> 3);
            _counter = actor.Behavior.Param(1);
        }

        public void Update(OracleActor actor)
        {
            if (actor.LinkWithinDistance(actor.Behavior.Param(0)))
            {
                if ((_counter & 0x07) == 0)
                {
                    _angle = actor.AngleToLink() & 0x18;
                    actor.SetDirection(_angle >> 3);
                }
                actor.MoveAngle(_angle, actor.Behavior.Param(2));
                return;
            }
            if (--_counter <= 0)
            {
                _angle = OracleNativeRandom.NextCardinalAngle();
                actor.SetDirection(_angle >> 3);
                _counter = actor.Behavior.Param(1);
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

    /// <summary>Flying chaser used by Ghini, Bubble, Whisp and their children.</summary>
    internal sealed class OracleFlyerChaserBrain : IOracleActorBrain
    {
        private int _angle;
        private int _counter;

        public void Init(OracleActor actor)
        {
            actor.SetIgnoresZ(true);
            actor.SetAvoidHoles(false);
            actor.SetVisible(true);
            actor.SetAnimation(1);
            _angle = OracleNativeRandom.Next().Value & 0x1f;
            _counter = 0x20;
        }

        public void Update(OracleActor actor)
        {
            if (actor.LinkWithinDistance(actor.Behavior.Param(0)))
                _angle = actor.AngleToLink();
            else if (--_counter <= 0)
            {
                _angle = OracleNativeRandom.Next().Value & 0x1f;
                _counter = actor.Behavior.Param(1);
            }
            actor.MoveAngle(_angle, actor.Behavior.Speed);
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

    /// <summary>Stationary shooter used by Piranha, Goponga Flower and Deku Scrub.</summary>
    internal sealed class OracleStationaryShooterBrain : IOracleActorBrain
    {
        private int _counter;

        public void Init(OracleActor actor)
        {
            actor.SetImmovable(true);
            actor.SetIgnoresZ(false);
            actor.Body.VelocityTarget = Vector2.Zero;
            _counter = actor.Behavior.Param(0);
        }

        public void Update(OracleActor actor)
        {
            if (--_counter > 0)
                return;
            _counter = actor.Behavior.Param(0);
            if (!actor.LinkWithinDistance(actor.Behavior.Param(2)))
                return;
            var angle = actor.AngleToLink();
            actor.SetDirection((angle & 0x18) >> 3);
            actor.SpawnProjectile(actor.Behavior.Param(1), angle);
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision) { }
    }

    /// <summary>Moving shooter used by Arrow Darknut and Shrouded Stalfos.</summary>
    internal sealed class OracleShooterBrain : IOracleActorBrain
    {
        private int _angle;
        private int _counter;
        private int _fire;

        public void Init(OracleActor actor)
        {
            _angle = OracleNativeRandom.NextCardinalAngle();
            actor.SetDirection(_angle >> 3);
            _counter = actor.Behavior.Param(0);
            _fire = actor.Behavior.Param(0);
        }

        public void Update(OracleActor actor)
        {
            if (--_counter <= 0)
            {
                _angle = OracleNativeRandom.NextCardinalAngle();
                actor.SetDirection(_angle >> 3);
                _counter = actor.Behavior.Param(0);
            }
            if (actor.LinkWithinDistance(actor.Behavior.Param(2)))
            {
                if ((actor.AngleToLink() & 0x18) == _angle)
                {
                    if (--_fire <= 0)
                    {
                        _fire = actor.Behavior.Param(0);
                        actor.SpawnProjectile(actor.Behavior.Param(1), _angle);
                    }
                }
                else
                    _fire = actor.Behavior.Param(0);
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

    /// <summary>Water swimmer used by River Zora, Cheep Cheep and Bari.</summary>
    internal sealed class OracleWaterBrain : IOracleActorBrain
    {
        private int _angle;
        private int _counter;
        private int _fire;

        public void Init(OracleActor actor)
        {
            actor.SetIgnoresZ(true);
            actor.SetAvoidHoles(false);
            actor.SetVisible(true);
            _angle = OracleNativeRandom.Next().Value & 0x1f;
            _counter = actor.Behavior.Param(1);
            _fire = actor.Behavior.Param(1);
        }

        public void Update(OracleActor actor)
        {
            if (actor.LinkWithinDistance(actor.Behavior.Param(0)))
                _angle = actor.AngleToLink();
            else if (--_counter <= 0)
            {
                _angle = OracleNativeRandom.Next().Value & 0x1f;
                _counter = actor.Behavior.Param(1);
            }
            actor.MoveAngle(_angle, actor.Behavior.Speed);
            if (--_fire <= 0)
            {
                _fire = actor.Behavior.Param(1);
                if (actor.LinkWithinDistance(actor.Behavior.Param(0)))
                    actor.SpawnProjectile(actor.Behavior.Param(2), _angle);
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

    /// <summary>Burrower used by Spiny Beetle.</summary>
    internal sealed class OracleBurrowerBrain : IOracleActorBrain
    {
        private enum State { Hidden, Emerging, Moving, Sinking }
        private State _state;
        private int _counter;
        private int _angle;

        public void Init(OracleActor actor)
        {
            _state = State.Hidden;
            actor.SetVisible(false);
            actor.SetCollisionEnabled(false);
            _counter = actor.Behavior.Param(1);
        }

        public void Update(OracleActor actor)
        {
            switch (_state)
            {
                case State.Hidden:
                    if (!actor.LinkWithinDistance(actor.Behavior.Param(0)))
                        break;
                    actor.SetVisible(true);
                    actor.SetCollisionEnabled(true);
                    _angle = actor.AngleToLink() & 0x18;
                    actor.SetDirection(_angle >> 3);
                    _state = State.Moving;
                    _counter = actor.Behavior.Param(1);
                    break;

                case State.Moving:
                    actor.MoveAngle(_angle, actor.Behavior.Speed);
                    if (--_counter <= 0)
                    {
                        _state = State.Sinking;
                        actor.SetCollisionEnabled(false);
                        _counter = 0x18;
                    }
                    break;

                case State.Sinking:
                    if (--_counter > 0)
                        break;
                    actor.SetVisible(false);
                    _state = State.Hidden;
                    _counter = actor.Behavior.Param(2);
                    break;
            }
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (collision != Values.BodyCollision.None && _state == State.Moving)
            {
                _angle = OracleNativeRandom.NextCardinalAngle();
                actor.SetDirection(_angle >> 3);
            }
        }
    }

    /// <summary>Armos statue that wakes and charges when Link approaches.</summary>
    internal sealed class OracleArmosBrain : IOracleActorBrain
    {
        private enum State { Sleeping, Charging, Resting }
        private State _state;
        private int _angle;
        private int _counter;

        public void Init(OracleActor actor)
        {
            _state = State.Sleeping;
            actor.SetImmovable(true);
            actor.SetShielded(true);
            _angle = OracleNativeRandom.NextCardinalAngle();
            actor.SetDirection(_angle >> 3);
        }

        public void Update(OracleActor actor)
        {
            switch (_state)
            {
                case State.Sleeping:
                    if (!actor.LinkWithinDistance(actor.Behavior.Param(0)))
                        break;
                    _state = State.Charging;
                    actor.SetImmovable(false);
                    actor.SetShielded(false);
                    _angle = actor.AngleToLink() & 0x18;
                    actor.SetDirection(_angle >> 3);
                    _counter = actor.Behavior.Param(2);
                    actor.Log("wake");
                    break;

                case State.Charging:
                    actor.MoveAngle(_angle, actor.Behavior.Param(1));
                    if (--_counter <= 0)
                    {
                        _state = State.Resting;
                        _counter = actor.Behavior.Param(2);
                    }
                    break;

                case State.Resting:
                    if (--_counter <= 0)
                    {
                        _state = State.Charging;
                        _angle = actor.AngleToLink() & 0x18;
                        actor.SetDirection(_angle >> 3);
                        _counter = actor.Behavior.Param(2);
                    }
                    break;
            }
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (collision != Values.BodyCollision.None && _state == State.Charging)
            {
                _angle = OracleNativeRandom.NextCardinalAngle();
                actor.SetDirection(_angle >> 3);
            }
        }
    }

    /// <summary>Wallmaster: waits, drops, chases, returns.</summary>
    internal sealed class OracleWallmasterBrain : IOracleActorBrain
    {
        private enum State { Wait, Drop, Chase, Return }
        private State _state;
        private int _counter;
        private int _angle;
        private Vector2 _home;

        public void Init(OracleActor actor)
        {
            _home = actor.Position;
            actor.SetIgnoresZ(true);
            actor.SetAvoidHoles(false);
            actor.SetZ(32);
            actor.SetVisible(false);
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
                    actor.SetVisible(true);
                    _state = State.Drop;
                    break;

                case State.Drop:
                    if (actor.Z > 0)
                        actor.SetZ(actor.Z - 1);
                    else
                    {
                        _state = State.Chase;
                        _counter = actor.Behavior.Param(1);
                        _angle = actor.AngleToLink();
                    }
                    break;

                case State.Chase:
                    actor.MoveAngle(_angle, actor.Behavior.Speed);
                    if (--_counter <= 0)
                        _state = State.Return;
                    break;

                case State.Return:
                    var delta = _home - actor.Position;
                    if (delta.LengthSquared() < 16)
                    {
                        _state = State.Wait;
                        _counter = actor.Behavior.Param(0);
                        actor.SetVisible(false);
                        actor.SetZ(32);
                        break;
                    }
                    if (delta != Vector2.Zero)
                        delta.Normalize();
                    actor.SetPosition(actor.Position + delta * 0.75f);
                    break;
            }
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision) { }
    }

    /// <summary>Like Like: slow chase, holds Link on contact.</summary>
    internal sealed class OracleLikeLikeBrain : IOracleActorBrain
    {
        private int _angle;
        private int _counter;

        public void Init(OracleActor actor)
        {
            _angle = OracleNativeRandom.NextCardinalAngle();
            actor.SetDirection(_angle >> 3);
            _counter = actor.Behavior.Param(1);
        }

        public void Update(OracleActor actor)
        {
            if (actor.LinkWithinDistance(actor.Behavior.Param(0)))
            {
                if ((_counter & 0x07) == 0)
                {
                    _angle = actor.AngleToLink() & 0x18;
                    actor.SetDirection(_angle >> 3);
                }
                actor.MoveAngle(_angle, actor.Behavior.Param(2));
                return;
            }
            if (--_counter <= 0)
            {
                _angle = OracleNativeRandom.NextCardinalAngle();
                actor.SetDirection(_angle >> 3);
                _counter = actor.Behavior.Param(1);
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

    /// <summary>Lynel: charges and fires its native beam.</summary>
    internal sealed class OracleLynelBrain : IOracleActorBrain
    {
        private int _angle;
        private int _counter;
        private int _fire;

        public void Init(OracleActor actor)
        {
            _angle = OracleNativeRandom.NextCardinalAngle();
            actor.SetDirection(_angle >> 3);
            _counter = actor.Behavior.Param(0);
            _fire = actor.Behavior.Param(1);
        }

        public void Update(OracleActor actor)
        {
            if (actor.LinkWithinDistance(actor.Behavior.Param(0)))
                _angle = actor.AngleToLink() & 0x18;
            else if (--_counter <= 0)
            {
                _angle = OracleNativeRandom.NextCardinalAngle();
                _counter = actor.Behavior.Param(0);
            }
            actor.SetDirection(_angle >> 3);
            actor.MoveAngle(_angle, actor.Behavior.Speed);
            if (--_fire <= 0)
            {
                _fire = actor.Behavior.Param(1);
                if (actor.LinkWithinDistance(actor.Behavior.Param(0)))
                    actor.SpawnProjectile(actor.Behavior.Param(2), _angle);
            }
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (collision == Values.BodyCollision.None)
                return;
            _angle = OracleNativeRandom.NextCardinalAngle();
            actor.SetDirection(_angle >> 3);
        }
    }

    /// <summary>Candle: stationary flame that emits fire.</summary>
    internal sealed class OracleCandleBrain : IOracleActorBrain
    {
        private int _counter;

        public void Init(OracleActor actor)
        {
            actor.SetImmovable(true);
            actor.Body.VelocityTarget = Vector2.Zero;
            _counter = actor.Behavior.Param(0);
        }

        public void Update(OracleActor actor)
        {
            if (--_counter > 0)
                return;
            _counter = actor.Behavior.Param(0);
            actor.SpawnProjectile(actor.Behavior.Param(1),
                actor.AngleToLink());
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision) { }
    }

    /// <summary>Static contact hazard used by Buzz Blob.</summary>
    internal sealed class OracleStaticDamageBrain : IOracleActorBrain
    {
        public void Init(OracleActor actor)
        {
            actor.SetImmovable(true);
            actor.Body.VelocityTarget = Vector2.Zero;
            actor.SetVisible(true);
        }

        public void Update(OracleActor actor) { }
        public void OnCollision(OracleActor actor, Values.BodyCollision collision) { }
    }

    /// <summary>
    /// Common boss host. It owns the health bar, the two-phase transition and
    /// the native boss death hook; species-specific attack scripts override
    /// UpdatePhase in a dedicated boss brain.
    /// </summary>
    internal class OracleBossBrain : IOracleActorBrain
    {
        private int _angle;
        private int _counter;
        private int _fire;
        private bool _phase2;

        public virtual void Init(OracleActor actor)
        {
            actor.SetBoss(true);
            actor.SetIgnoresZ(true);
            actor.SetAvoidHoles(false);
            _angle = OracleNativeRandom.Next().Value & 0x1f;
            _counter = actor.Behavior.Param(1);
            _fire = actor.Behavior.Param(1);
            actor.SetDirection((_angle & 0x18) >> 3);
            actor.SetAnimation(0);
        }

        public virtual void Update(OracleActor actor)
        {
            if (!_phase2 && actor.Lives * 2 <= actor.MaxLives)
            {
                _phase2 = true;
                actor.Log("phase 2");
            }

            if (actor.LinkWithinDistance(actor.Behavior.Param(3)))
                _angle = actor.AngleToLink();
            else if (--_counter <= 0)
            {
                _angle = OracleNativeRandom.Next().Value & 0x1f;
                _counter = actor.Behavior.Param(1);
            }

            actor.SetDirection((_angle & 0x18) >> 3);
            actor.MoveAngle(_angle, _phase2 ? actor.Behavior.Speed + 4 : actor.Behavior.Speed);

            if (--_fire <= 0)
            {
                _fire = _phase2 ? actor.Behavior.Param(1) / 2 : actor.Behavior.Param(1);
                actor.SpawnProjectile(actor.Behavior.Param(2), _angle);
            }
        }

        public virtual void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (collision == Values.BodyCollision.None)
                return;
            if ((collision & Values.BodyCollision.Horizontal) != 0)
                _angle = (0x20 - _angle) & 0x1f;
            if ((collision & Values.BodyCollision.Vertical) != 0)
                _angle = (0x10 - _angle) & 0x1f;
        }

        public virtual void OnHit(OracleActor actor, bool lethal)
        {
            if (!lethal && !_phase2 && actor.Lives * 2 <= actor.MaxLives)
                actor.Log("phase transition");
        }
    }
}
