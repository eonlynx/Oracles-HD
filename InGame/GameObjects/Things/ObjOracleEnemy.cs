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
    /// Generic Oracle enemy host. It owns the native DX-HD body/draw/shadow/
    /// hittable/damage/pushable components and delegates all species behaviour
    /// to a brain registered by (game, enemy id). No species branch lives here.
    /// </summary>
    internal class ObjOracleEnemy : GameObject
    {
        private readonly BodyComponent _body;
        private readonly AiComponent _ai;
        private readonly AiDamageState _damageState;
        private readonly CSprite _sprite;
        private readonly DrawShadowCSpriteComponent _shadow;
        private readonly HittableComponent _hittable;
        private readonly DamageFieldComponent _damageField;
        private readonly OracleEnemyAnimationCatalog.AnimationSet[] _animations;
        private readonly DictAtlasEntry[][] _framesByAnimation;
        private readonly int[][] _durationsByAnimation;
        private readonly int[] _loopByAnimation;
        private readonly int _id;
        private readonly int _subId;
        private readonly int _roomFlagMask;
        private readonly int _roomFlagValue;
        private readonly int _conditionMask;
        private readonly int _spawnFlags;
        private readonly int _bodyRadiusX;
        private readonly int _bodyRadiusY;
        private readonly bool _random;
        private readonly OracleEnemyBehavior _behavior;
        private readonly OracleActor _actor;
        private readonly IOracleActorBrain _brain;

        private DictAtlasEntry[] _frames;
        private int[] _durations;
        private int _loopStart;
        private int _frame;
        private float _elapsed;
        private int _lastLives;
        private bool _animationWrapped;
        private bool _collisionEnabled = true;

        public ObjOracleEnemy(Map.Map map, int posX, int posY, int id, int subId,
            int health, int damage, int radiusY, int radiusX, int random,
            int conditionMask, int roomFlagMask, int roomFlagValue, int var03,
            int spawnFlags = 0) : base(map)
        {
            Tags = Values.GameObjectTag.Enemy;
            _id = id;
            _subId = subId;
            _conditionMask = conditionMask;
            _roomFlagMask = roomFlagMask;
            _roomFlagValue = roomFlagValue;
            _spawnFlags = spawnFlags;
            _random = random != 0;

            if (!OracleCombatCatalog.TryGetBehavior(id, subId, out var behavior))
                behavior = new OracleEnemyBehavior(id, subId, "wander", 0, 0x14, 0, 0xff,
                    Array.Empty<int>(), "fallback");
            _behavior = behavior;

            if (!OracleEnemyAnimationCatalog.TryGet(id, subId, out var animations))
            {
                IsDead = true;
                return;
            }
            _animations = animations;
            _framesByAnimation = new DictAtlasEntry[animations.Length][];
            _durationsByAnimation = new int[animations.Length][];
            _loopByAnimation = new int[animations.Length];
            for (var i = 0; i < animations.Length; i++)
            {
                var set = animations[i];
                if (set == null)
                    continue;
                var loaded = new System.Collections.Generic.List<DictAtlasEntry>();
                foreach (var frameId in set.FrameIds)
                {
                    var frame = Resources.GetSprite(frameId);
                    if (frame != null)
                        loaded.Add(frame);
                }
                if (loaded.Count == 0)
                    continue;
                _framesByAnimation[i] = loaded.ToArray();
                _durationsByAnimation[i] = set.Durations;
                _loopByAnimation[i] = Math.Clamp(set.LoopStart, 0, loaded.Count - 1);
            }
            if (_framesByAnimation.Length == 0 || _framesByAnimation[0] == null)
            {
                IsDead = true;
                return;
            }
            _frames = _framesByAnimation[0];
            _durations = _durationsByAnimation[0];
            _loopStart = _loopByAnimation[0];

            var first = _animations[0];
            // DX-HD enemies anchor EntityPosition at the feet and draw the OAM
            // canvas above it. Oracle's 16x16 source cell therefore ends at
            // posY+16; the centre-based atlas offset is shifted up by half a
            // tile to keep the imported sprite over that foot anchor.
            EntityPosition = new CPosition(posX + 8, posY + 16, 0);
            _sprite = new CSprite(_frames[0], EntityPosition,
                first.Offset - new Vector2(0, 8));

            var bodyRadiusY = Math.Max(2, radiusY);
            var bodyRadiusX = Math.Max(2, radiusX);
            _bodyRadiusY = bodyRadiusY;
            _bodyRadiusX = bodyRadiusX;
            _body = new BodyComponent(EntityPosition, -bodyRadiusX, -bodyRadiusY * 2,
                bodyRadiusX * 2, bodyRadiusY * 2, 8)
            {
                MoveCollision = OnBodyCollision,
                AbsorbPercentage = 0.9f,
                CollisionTypes = Values.CollisionTypes.Normal |
                                 Values.CollisionTypes.Enemy |
                                 Values.CollisionTypes.Player,
                AvoidTypes = Values.CollisionTypes.Hole |
                             Values.CollisionTypes.NPCWall,
                FieldRectangle = map.GetField(posX, posY),
                Bounciness = 0.25f,
                Drag = 0.85f,
            };

            var drawOffset = first.Offset - new Vector2(0, 8);
            var minX = Math.Min((int)drawOffset.X, -bodyRadiusX);
            var minY = Math.Min((int)drawOffset.Y, -bodyRadiusY * 2 - 3);
            var maxX = Math.Max((int)drawOffset.X + _frames[0].SourceRectangle.Width,
                bodyRadiusX);
            var maxY = Math.Max((int)drawOffset.Y + _frames[0].SourceRectangle.Height, 1);
            EntitySize = new Rectangle(minX, minY, maxX - minX, maxY - minY);

            var idle = new AiState(UpdateBrain) { Init = InitBrain };
            _ai = new AiComponent();
            _ai.States.Add("idle", idle);
            new AiFallState(_ai, _body, OnHoleAbsorb, OnHoleDeath);
            _ai.ChangeState("idle");

            _damageState = new AiDamageState(this, _body, _ai, _sprite,
                Math.Max(1, health))
            {
                MoveBody = true,
                HitMultiplierX = 1.75f,
                HitMultiplierY = 1.75f,
                DeathAnimation = false,
                SpawnItems = false,
            };
            _damageState.OnDeath = OnDeath;
            _lastLives = _damageState.CurrentLives;

            var damageBox = new CBox(EntityPosition, -bodyRadiusX, -bodyRadiusY * 2,
                0, bodyRadiusX * 2, bodyRadiusY * 2, 4);
            var hittableBox = new CBox(EntityPosition, -bodyRadiusX - 1,
                -bodyRadiusY * 2 - 3, 0, bodyRadiusX * 2 + 2,
                bodyRadiusY * 2 + 3, 8);
            var pushableBox = new CBox(EntityPosition, -bodyRadiusX, -bodyRadiusY * 2,
                0, bodyRadiusX * 2, bodyRadiusY * 2, 4);

            _damageField = new DamageFieldComponent(damageBox, HitType.Enemy,
                Math.Max(1, damage));
            _hittable = new HittableComponent(hittableBox, OnHit);
            AddComponent(DamageFieldComponent.Index, _damageField);
            AddComponent(HittableComponent.Index, _hittable);
            AddComponent(BodyComponent.Index, _body);
            AddComponent(AiComponent.Index, _ai);
            AddComponent(PushableComponent.Index,
                new PushableComponent(pushableBox, OnPush));
            AddComponent(DrawComponent.Index,
                new BodyDrawComponent(_body, _sprite, Values.LayerPlayer));
            _shadow = new DrawShadowCSpriteComponent(_sprite)
            {
                Height = 1.0f,
                Rotation = 0.1f,
            };
            AddComponent(DrawShadowComponent.Index, _shadow);
            AddComponent(UpdateComponent.Index, new UpdateComponent(Update));

            _actor = new OracleActor(this);
            _brain = OracleEnemyBrainRegistry.Create("ages", id);
        }

        public BodyComponent Body => _body;
        public OracleEnemyBehavior Behavior => _behavior;
        public int AnimationFrame => _frame;
        public int AnimationLength => _frames.Length;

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

            if (_random)
            {
                var info = Map.OracleInfo;
                if (info == null)
                {
                    IsDead = true;
                    return;
                }
                var room = OracleRoomRuntime.ResolveRoom(info, EntityPosition.Position);
                if (!OracleEnemyPlacement.TryPlace(Map, room, _spawnFlags,
                        _bodyRadiusX, _bodyRadiusY, out var position))
                {
                    IsDead = true;
                    return;
                }
                EntityPosition.Set(new Vector2(position.X, position.Y + 8));
            }

            _brain.Init(_actor);
            _actor.Log($"spawn {_id:x2}:{_subId:x2} at {EntityPosition.X:0},{EntityPosition.Y:0}");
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

        public bool PlayerInCurrentRoom()
        {
            var info = Map.OracleInfo;
            if (info == null)
                return true;
            var room = OracleRoomRuntime.ResolveRoom(info, EntityPosition.Position);
            var playerRoom = Game1.GameManager.OracleSession.Room;
            return playerRoom < 0 || room == playerRoom;
        }

        private void InitBrain()
        {
            _body.VelocityTarget = Vector2.Zero;
        }

        private void UpdateBrain()
        {
            if (IsDead)
                return;
            if (Game1.OracleFreezeEnemies)
            {
                _body.VelocityTarget = Vector2.Zero;
                return;
            }
            _brain.Update(_actor);
        }

        public void SetAnimation(int animation)
        {
            if (animation < 0 || animation >= _framesByAnimation.Length ||
                _framesByAnimation[animation] == null || _framesByAnimation[animation].Length == 0)
                animation = 0;
            _frames = _framesByAnimation[animation];
            _durations = _durationsByAnimation[animation];
            _loopStart = _loopByAnimation[animation];
            _frame = 0;
            _elapsed = 0;
            _animationWrapped = false;
            _sprite.SetSprite(_frames[0]);
            _sprite.DrawOffset = _animations[animation].Offset - new Vector2(0, 8);
        }

        public bool ConsumeAnimationWrap()
        {
            var wrapped = _animationWrapped;
            _animationWrapped = false;
            return wrapped;
        }

        public void SetCollisionEnabled(bool enabled)
        {
            _collisionEnabled = enabled;
            _hittable.IsActive = enabled;
            _damageField.IsActive = enabled;
        }

        public void SetVisible(bool visible)
        {
            _sprite.IsVisible = visible;
            _shadow.IsActive = visible;
        }

        public void SpawnProjectile(int partId, int angle)
        {
            Map.Objects.SpawnObject(new ObjOracleProjectile(Map,
                EntityPosition.X, EntityPosition.Y - 8, partId, angle));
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
                    {
                        _frame = _loopStart;
                        _animationWrapped = true;
                    }
                    _sprite.SetSprite(_frames[_frame]);
                }
            }
        }

        private Values.HitCollision OnHit(GameObject gameObject, Vector2 direction,
            HitType damageType, int damage, bool pieceOfPower)
        {
            var itemCollision = OracleCombatCatalog.NativeItemCollision(damageType);
            var effect = OracleCombatCatalog.CollisionEffect(_behavior.CollisionMode,
                itemCollision);
            var lethal = _damageState.CurrentLives - Math.Max(1, damage) <= 0;
            _brain.OnHit(_actor, lethal);
            _actor.Log($"hit {damageType} native-item ${itemCollision:x2} effect ${effect:x2} lives {_damageState.CurrentLives}");

            if (!IsDamageEffect(effect))
            {
                if (effect is 0x0c or 0x0d or 0x0e or 0x15 or 0x16 or 0x17 or
                    0x18 or 0x19 or 0x22 or 0x27)
                {
                    Game1.GameManager.PlaySoundEffect("D360-07-07");
                    return Values.HitCollision.Enemy;
                }
                return Values.HitCollision.None;
            }

            _damageState.HitMultiplierX = effect == 0x08 ? 1.25f :
                effect == 0x0a ? 2.75f : 1.75f;
            _damageState.HitMultiplierY = _damageState.HitMultiplierX;
            var result = _damageState.OnHit(gameObject, direction, damageType,
                damage, pieceOfPower);
            if (effect == 0x0b)
                _body.Velocity = Vector3.Zero;
            return result;
        }

        private static bool IsDamageEffect(int effect) =>
            effect is 0x08 or 0x09 or 0x0a or 0x0b or 0x15 or 0x16 or 0x17 or
                0x18 or 0x19 or 0x1b or 0x1d or 0x21 or 0x2c or 0x34;

        private bool OnPush(Vector2 direction, PushableComponent.PushType type)
        {
            if (type == PushableComponent.PushType.Impact)
                _body.Velocity = new Vector3(direction.X * 1.5f,
                    direction.Y * 1.5f, _body.Velocity.Z);
            return true;
        }

        private void OnBodyCollision(Values.BodyCollision collision)
        {
            if (collision == Values.BodyCollision.None)
                return;
            if (_damageState.IsInDamageState())
                _actor.Log($"knockback collision {collision} at {EntityPosition.X:0},{EntityPosition.Y:0}");
            _brain.OnCollision(_actor, collision);
        }

        private void OnHoleAbsorb()
        {
            _body.VelocityTarget = Vector2.Zero;
            _actor.Log("hole absorb");
        }

        private void OnHoleDeath()
        {
            IsDead = true;
        }

        private void OnDeath(bool pieceOfPower)
        {
            if (Map == null)
                return;
            _actor.Log($"died at {EntityPosition.X:0},{EntityPosition.Y:0}");
            Map.Objects.DeleteObjects.Add(this);
            OracleDropSystem.SpawnDeath(Map,
                EntityPosition.Position + new Vector2(0, -8),
                _id, _subId, _behavior, pieceOfPower);
        }
    }
}
