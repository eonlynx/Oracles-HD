using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using ProjectZ.InGame.GameObjects.Base.CObjects;
using ProjectZ.InGame.GameObjects.Base.Components;
using ProjectZ.InGame.GameObjects.Base.Components.AI;
using ProjectZ.InGame.GameObjects.Things;
using ProjectZ.InGame.Map;
using ProjectZ.InGame.Things;

namespace ProjectZ.InGame.GameObjects.Things
{
    /// <summary>
    /// One registered species brain. The host owns presentation/components;
    /// the brain owns only the native state machine and talks through this
    /// actor facade.
    /// </summary>
    internal interface IOracleActorBrain
    {
        void Init(OracleActor actor);
        void Update(OracleActor actor);
        void OnCollision(OracleActor actor, Values.BodyCollision collision);
        void OnHit(OracleActor actor, bool lethal) { }
    }

    /// <summary>
    /// Species facade exposed to brains. It deliberately exposes no room or
    /// object-id switches: all constants come from the behavior catalog.
    /// </summary>
    internal sealed class OracleActor
    {
        private readonly ObjOracleEnemy _owner;

        public OracleActor(ObjOracleEnemy owner)
        {
            _owner = owner;
        }

        public ObjOracleEnemy Owner => _owner;
        public BodyComponent Body => _owner.Body;
        public OracleEnemyBehavior Behavior => _owner.Behavior;
        public int Id => Behavior.Id;
        public int SubId => Behavior.SubId;
        public string Family => Behavior.Family;
        public int Direction { get; private set; }
        public int Angle { get; private set; }
        public int Frame => _owner.AnimationFrame;
        public int AnimationLength => _owner.AnimationLength;
        public int Z => (int)_owner.EntityPosition.Z;
        public int Lives => _owner.Lives;
        public int MaxLives => _owner.MaxLives;
        // Brains operate in native Oracle object coordinates: the source
        // position is the centre of the 16x16 cell. The host's EntityPosition
        // is the DX-HD feet anchor, eight pixels below that centre.
        public Vector2 Position => _owner.EntityPosition.Position -
            new Vector2(0, _owner.FeetOffset);
        public Vector2 LinkPosition => MapManager.ObjLink == null
            ? Position
            : MapManager.ObjLink.EntityPosition.Position - new Vector2(0, 8);
        public bool PlayerInRoom => _owner.PlayerInCurrentRoom();
        public bool LinkWithinDistance(int pixels) =>
            Vector2.DistanceSquared(Position, LinkPosition) <= pixels * pixels;

        public void SetDirection(int direction)
        {
            Direction = direction & 0x03;
            _owner.SetAnimation(Direction);
        }

        public void SetAngle(int angle)
        {
            Angle = angle & 0x1f;
        }

        public void SetBoss(bool value) => _owner.SetBoss(value);
        public void SetImmovable(bool value) => _owner.SetImmovable(value);
        public void SetShielded(bool value) => _owner.SetShielded(value);
        public void SetRepelling(bool value) => _owner.SetRepelling(value);
        public void SetDamageActive(bool value) => _owner.SetDamageActive(value);
        public void SetIgnoresZ(bool value) => Body.IgnoresZ = value;
        public void SetAvoidHoles(bool value) =>
            Body.AvoidTypes = value
                ? Values.CollisionTypes.Hole | Values.CollisionTypes.NPCWall
                : Values.CollisionTypes.None;

        public void SetAnimation(int animation) => _owner.SetAnimation(animation);
        public bool ConsumeAnimationWrap() => _owner.ConsumeAnimationWrap();
        public void MoveAngle(int angle, int speedRaw) =>
            Body.VelocityTarget = AngleVector(angle) * (speedRaw / 40f);
        public void MoveCardinal(int direction, int speedRaw) =>
            MoveAngle((direction & 0x03) * 8, speedRaw);
        public void Stop() => Body.VelocityTarget = Vector2.Zero;
        public void SetVelocity(Vector2 velocity) => Body.Velocity = new Vector3(velocity.X, velocity.Y, Body.Velocity.Z);

        public void Jump(int speedZRaw, int gravityRaw)
        {
            Body.IgnoresZ = false;
            Body.Gravity = -Math.Abs(gravityRaw) / 256f;
            Body.Velocity.Z = -Signed16(speedZRaw) / 256f;
        }

        public void SetZ(int z) => _owner.EntityPosition.Z = z;
        public void SetCollisionEnabled(bool enabled) => _owner.SetCollisionEnabled(enabled);
        public void SetVisible(bool visible) => _owner.SetVisible(visible);
        public void SetPosition(Vector2 position) =>
            _owner.EntityPosition.Set(position + new Vector2(0, _owner.FeetOffset));

        public void SpawnEnemy(int id, int subId, Vector2 position)
        {
            if (!OracleCombatCatalog.TryGetEnemy(id, subId, out var info))
                return;
            _owner.Map.Objects.SpawnObject(new ObjOracleEnemy(_owner.Map,
                (int)position.X, (int)position.Y, id, subId,
                Math.Max(1, info.Health), Math.Max(1, info.Damage),
                info.RadiusY, info.RadiusX, 0, 0, 0, 0, 0, 0));
        }
        public void FaceLinkCardinal() => SetDirection(AngleToLink() >> 3);

        public int AngleToLink() => AngleTo(LinkPosition);
        public int AngleTo(Vector2 target)
        {
            var delta = target - Position;
            var radians = MathF.Atan2(delta.X, -delta.Y);
            var angle = (int)MathF.Round(radians / (MathF.PI * 2f) * 32f) & 0x1f;
            return angle;
        }

        public void SpawnProjectile(int partId, int angle)
        {
            _owner.SpawnProjectile(partId, angle);
        }

        public void Log(string message) => OracleScriptRuntime.Trace(
            $"oracle-brain ${Id:x2}:{SubId:x2} {Family} {message}");

        public static Vector2 AngleVector(int angle)
        {
            var radians = angle * MathF.PI / 16f;
            return new Vector2(MathF.Sin(radians), -MathF.Cos(radians));
        }

        private static int Signed16(int value) =>
            value >= 0x8000 ? value - 0x10000 : value;
    }

    /// <summary>
    /// Typed brain factory keyed by (game, enemy id). Adding a species means
    /// registering a brain here or in its family file, never editing the host.
    /// </summary>
    internal static class OracleEnemyBrainRegistry
    {
        private static readonly Dictionary<(string Game, string Family), Func<IOracleActorBrain>> Factories = new();

        static OracleEnemyBrainRegistry()
        {
            Register("ages", "octorok", () => new OracleOctorokBrain());
            Register("ages", "boomerangMoblin", () => new OracleBoomerangMoblinBrain());
            Register("ages", "leever", () => new OracleLeeverBrain());
            Register("ages", "arrowMoblin", () => new OracleArrowMoblinBrain());
            Register("ages", "tektite", () => new OracleTektiteBrain());
            Register("ages", "zol", () => new OracleZolBrain());
            Register("ages", "peahat", () => new OraclePeahatBrain());

            Register("ages", "rope", () => new OracleRopeBrain());
            Register("ages", "stalfos", () => new OracleStalfosBrain());
            Register("ages", "darknut", () => new OracleDarknutBrain());
            Register("ages", "keese", () => new OracleKeeseBrain());
            Register("ages", "fireKeese", () => new OracleFireKeeseBrain());
            Register("ages", "crow", () => new OracleCrowBrain());
            Register("ages", "wizzrobe", () => new OracleWizzrobeBrain());
            Register("ages", "bladeTrap", () => new OracleBladeTrapBrain());
            Register("ages", "giantBladeTrap", () => new OracleGiantBladeTrapBrain());
            Register("ages", "beamos", () => new OracleBeamosBrain());
            Register("ages", "spark", () => new OracleSparkBrain());
            Register("ages", "thwomp", () => new OracleThwompBrain());
            Register("ages", "thwimp", () => new OracleThwimpBrain());
            Register("ages", "podoboo", () => new OraclePodobooBrain());
            Register("ages", "podobooTower", () => new OraclePodobooTowerBrain());
            Register("ages", "shieldBeetle", () => new OracleShieldBeetleBrain());

            Register("ages", "chaser", () => new OracleChaserBrain());
            Register("ages", "flyerChaser", () => new OracleFlyerChaserBrain());
            Register("ages", "stationaryShooter", () => new OracleStationaryShooterBrain());
            Register("ages", "shooter", () => new OracleShooterBrain());
            Register("ages", "water", () => new OracleWaterBrain());
            Register("ages", "burrower", () => new OracleBurrowerBrain());
            Register("ages", "armos", () => new OracleArmosBrain());
            Register("ages", "wallmaster", () => new OracleWallmasterBrain());
            Register("ages", "likeLike", () => new OracleLikeLikeBrain());
            Register("ages", "lynel", () => new OracleLynelBrain());
            Register("ages", "candle", () => new OracleCandleBrain());
            Register("ages", "staticDamage", () => new OracleStaticDamageBrain());
            Register("ages", "bossGeneric", () => new OracleBossBrain());
        }

        public static void Register(string game, string family, Func<IOracleActorBrain> factory) =>
            Factories[(game, family)] = factory;

        public static IOracleActorBrain Create(string game, string family) =>
            Factories.TryGetValue((game, family), out var factory)
                ? factory()
                : new OracleWanderBrain();
    }

    /// <summary>
    /// Explicit fallback for species whose brain is not ported yet. It is a
    /// normal registered-style brain, so the host never branches on id.
    /// </summary>
    internal sealed class OracleWanderBrain : IOracleActorBrain
    {
        private int _counter;

        public void Init(OracleActor actor)
        {
            actor.SetDirection(OracleNativeRandom.NextCardinalDirection());
            _counter = 30 + (OracleNativeRandom.Next().Value & 0x3f);
        }

        public void Update(OracleActor actor)
        {
            if (--_counter > 0)
            {
                actor.MoveCardinal(actor.Direction, Math.Max(1, actor.Behavior.Speed));
                return;
            }
            actor.SetDirection(OracleNativeRandom.NextCardinalDirection());
            _counter = 30 + (OracleNativeRandom.Next().Value & 0x3f);
        }

        public void OnCollision(OracleActor actor, Values.BodyCollision collision)
        {
            if (collision != Values.BodyCollision.None)
                actor.SetDirection(OracleNativeRandom.NextCardinalDirection());
        }
    }
}
