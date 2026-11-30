using System;
using Microsoft.Xna.Framework;
using ProjectZ.InGame.GameObjects.Base;
using ProjectZ.InGame.GameObjects.Base.CObjects;
using ProjectZ.InGame.GameObjects.Base.Components;
using ProjectZ.InGame.GameObjects.Base.Components.AI;
using ProjectZ.InGame.Map;
using ProjectZ.InGame.SaveLoad;
using ProjectZ.InGame.Things;

namespace ProjectZ.InGame.GameObjects.Things
{
    /// <summary>
    /// Generic Oracle enemy host. It consumes the Block A enemy and animation
    /// catalogs and wires every species to the native DX-HD body/draw/shadow/
    /// hittable/damage/pushable components. Species AI is Block C; this host
    /// provides the shared spawn, wander and damage skeleton.
    /// </summary>
    internal class ObjOracleEnemy : GameObject
    {
        private readonly BodyComponent _body;
        private readonly AiComponent _ai;
        private readonly AiDamageState _damageState;
        private readonly CSprite _sprite;
        private readonly DictAtlasEntry[] _frames;
        private readonly int[] _durations;
        private readonly int _loopStart;
        private readonly int _id;
        private readonly int _subId;
        private readonly int _roomFlagMask;
        private readonly int _roomFlagValue;
        private readonly int _conditionMask;

        private int _frame;
        private float _elapsed;
        private float _wanderTime;
        private int _direction;

        public ObjOracleEnemy(Map.Map map, int posX, int posY, int id, int subId,
            int health, int damage, int radiusY, int radiusX, int random,
            int conditionMask, int roomFlagMask, int roomFlagValue, int var03) : base(map)
        {
            Tags = Values.GameObjectTag.Enemy;
            _id = id;
            _subId = subId;
            _conditionMask = conditionMask;
            _roomFlagMask = roomFlagMask;
            _roomFlagValue = roomFlagValue;

            if (!OracleEnemyAnimationCatalog.TryGet(id, subId, out var animation))
            {
                IsDead = true;
                return;
            }

            var loaded = new System.Collections.Generic.List<DictAtlasEntry>();
            foreach (var frameId in animation.FrameIds)
            {
                var frame = Resources.GetSprite(frameId);
                if (frame != null)
                    loaded.Add(frame);
            }
            if (loaded.Count == 0)
            {
                IsDead = true;
                return;
            }
            _frames = loaded.ToArray();
            _durations = animation.Durations;
            _loopStart = Math.Clamp(animation.LoopStart, 0, _frames.Length - 1);

            EntityPosition = new CPosition(posX + 8, posY + 8, 0);
            _sprite = new CSprite(_frames[0], EntityPosition, animation.Offset);

            var bodyRadiusY = Math.Max(2, radiusY);
            var bodyRadiusX = Math.Max(2, radiusX);
            _body = new BodyComponent(EntityPosition, -bodyRadiusX, -bodyRadiusY * 2,
                bodyRadiusX * 2, bodyRadiusY * 2, 8)
            {
                AbsorbPercentage = 0.9f,
                CollisionTypes = Values.CollisionTypes.Normal |
                                 Values.CollisionTypes.Enemy |
                                 Values.CollisionTypes.Player,
                AvoidTypes = Values.CollisionTypes.Hole |
                             Values.CollisionTypes.NPCWall,
                Bounciness = 0.25f,
                Drag = 0.85f,
            };

            var minX = Math.Min((int)animation.Offset.X, -bodyRadiusX);
            var minY = Math.Min((int)animation.Offset.Y, -bodyRadiusY * 2 - 3);
            var maxX = Math.Max((int)animation.Offset.X + _frames[0].SourceRectangle.Width,
                bodyRadiusX);
            var maxY = Math.Max((int)animation.Offset.Y + _frames[0].SourceRectangle.Height, 1);
            EntitySize = new Rectangle(minX, minY, maxX - minX, maxY - minY);

            var idle = new AiState(UpdateBrain) { Init = InitBrain };
            _ai = new AiComponent();
            _ai.States.Add("idle", idle);
            new AiFallState(_ai, _body, null, null);
            _ai.ChangeState("idle");

            _damageState = new AiDamageState(this, _body, _ai, _sprite,
                Math.Max(1, health)) { MoveBody = false };
            _lastLives = _damageState.CurrentLives;

            var damageBox = new CBox(EntityPosition, -bodyRadiusX, -bodyRadiusY * 2,
                0, bodyRadiusX * 2, bodyRadiusY * 2, 4);
            var hittableBox = new CBox(EntityPosition, -bodyRadiusX, -bodyRadiusY * 2 - 3,
                0, bodyRadiusX * 2, bodyRadiusY * 2 + 3, 8);
            var pushableBox = new CBox(EntityPosition, -bodyRadiusX, -bodyRadiusY * 2,
                0, bodyRadiusX * 2, bodyRadiusY * 2, 4);

            AddComponent(DamageFieldComponent.Index,
                new DamageFieldComponent(damageBox, HitType.Enemy, Math.Max(1, damage)));
            AddComponent(HittableComponent.Index,
                new HittableComponent(hittableBox, OnHit));
            AddComponent(BodyComponent.Index, _body);
            AddComponent(AiComponent.Index, _ai);
            AddComponent(PushableComponent.Index,
                new PushableComponent(pushableBox, OnPush));
            AddComponent(DrawComponent.Index,
                new BodyDrawComponent(_body, _sprite, Values.LayerPlayer));
            AddComponent(DrawShadowComponent.Index,
                new DrawShadowCSpriteComponent(_sprite) { Height = 1.0f, Rotation = 0.1f });
            AddComponent(UpdateComponent.Index, new UpdateComponent(Update));
        }

        private int _lastLives;

        public override void Init()
        {
            base.Init();
            if (IsDead || !IsActive)
                return;

            if (!ConditionsPass())
            {
                IsDead = true;
                return;
            }

            _direction = Game1.RandomNumber.Next(0, 4);
            _wanderTime = Game1.RandomNumber.Next(400, 1200);
        }

        private bool ConditionsPass()
        {
            var info = Map.OracleInfo;
            if (info == null)
                return true;
            var room = OracleRoomRuntime.ResolveRoom(info, EntityPosition.Position);
            var session = Game1.GameManager.OracleSession;

            if (_roomFlagMask != 0)
            {
                var flags = session.GetRoomFlags(info.Group, room);
                if ((flags & _roomFlagMask) != _roomFlagValue)
                    return false;
            }
            if (_conditionMask != 0 && (session.RoomStateModifier & _conditionMask) == 0)
                return false;
            return true;
        }

        private void InitBrain()
        {
            _body.VelocityTarget = Vector2.Zero;
        }

        private void UpdateBrain()
        {
            _wanderTime -= Game1.DeltaTime;
            if (_wanderTime > 0)
                return;
            _wanderTime = Game1.RandomNumber.Next(600, 1600);
            _direction = Game1.RandomNumber.Next(0, 4);
            _body.VelocityTarget = AnimationHelper.DirectionOffset[_direction] * 0.35f;
        }

        private void Update()
        {
            if (_damageState.CurrentLives != _lastLives)
                _lastLives = _damageState.CurrentLives;

            if (_frames.Length > 1)
            {
                _elapsed += Game1.DeltaTime;
                while (_elapsed >= _durations[_frame])
                {
                    _elapsed -= _durations[_frame];
                    _frame++;
                    if (_frame >= _frames.Length)
                        _frame = _loopStart;
                    _sprite.SetSprite(_frames[_frame]);
                }
            }
        }

        private Values.HitCollision OnHit(GameObject gameObject, Vector2 direction,
            HitType damageType, int damage, bool pieceOfPower)
        {
            return _damageState.OnHit(gameObject, direction, damageType, damage, pieceOfPower);
        }

        private bool OnPush(Vector2 direction, PushableComponent.PushType type)
        {
            if (type == PushableComponent.PushType.Impact)
                _body.Velocity = new Vector3(direction.X * 1.5f,
                    direction.Y * 1.5f, _body.Velocity.Z);
            return true;
        }
    }
}
