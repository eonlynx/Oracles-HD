using System;
using Microsoft.Xna.Framework;
using ProjectZ.Base;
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
    /// provides the shared spawn, wander, cardinal animation and damage skeleton.
    /// </summary>
    internal class ObjOracleEnemy : GameObject
    {
        // Native direction values are DIR_UP=0, DIR_RIGHT=1, DIR_DOWN=2,
        // DIR_LEFT=3 (oracles-disasm bank0 convertAngleToDirection). Engine
        // directions are left/up/right/down (AnimationHelper.DirectionOffset).
        private static readonly int[] DirectionToNativeAnimation = { 3, 0, 1, 2 };

        private readonly BodyComponent _body;
        private readonly AiComponent _ai;
        private readonly AiDamageState _damageState;
        private readonly CSprite _sprite;
        private readonly OracleEnemyAnimationCatalog.AnimationSet[] _animations;
        private readonly DictAtlasEntry[][] _framesByAnimation;
        private readonly int[][] _durationsByAnimation;
        private readonly int[] _loopByAnimation;
        private readonly int _id;
        private readonly int _subId;
        private readonly int _roomFlagMask;
        private readonly int _roomFlagValue;
        private readonly int _conditionMask;
        private readonly bool _random;

        private DictAtlasEntry[] _frames;
        private int[] _durations;
        private int _loopStart;
        private int _animation;
        private int _frame;
        private float _elapsed;
        private float _wanderTime;
        private int _direction;
        private int _lastLives;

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
            _random = random != 0;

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
            EntityPosition = new CPosition(posX + 8, posY + 8, 0);
            _sprite = new CSprite(_frames[0], EntityPosition, first.Offset);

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

            var minX = Math.Min((int)first.Offset.X, -bodyRadiusX);
            var minY = Math.Min((int)first.Offset.Y, -bodyRadiusY * 2 - 3);
            var maxX = Math.Max((int)first.Offset.X + _frames[0].SourceRectangle.Width,
                bodyRadiusX);
            var maxY = Math.Max((int)first.Offset.Y + _frames[0].SourceRectangle.Height, 1);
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

            if (_random && !PlaceRandom())
            {
                IsDead = true;
                return;
            }

            _direction = Game1.RandomNumber.Next(0, 4);
            SetAnimation(AnimationForDirection(_direction));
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

        private bool PlaceRandom()
        {
            // Native random enemies use a 256-draw RNG placement pass. Until
            // Block C ports that pass, choose the nearest walkable cell so a
            // random enemy never spawns inside a wall or solid tile.
            var origin = EntityPosition.Position;
            for (var radius = 0; radius <= 6; radius++)
                for (var dy = -radius; dy <= radius; dy++)
                    for (var dx = -radius; dx <= radius; dx++)
                    {
                        if (Math.Abs(dx) != radius && Math.Abs(dy) != radius)
                            continue;
                        var candidate = new Vector2(origin.X + dx * 16, origin.Y + dy * 16);
                        var box = new RectangleF(
                            candidate.X + _body.OffsetX,
                            candidate.Y + _body.OffsetY,
                            _body.Width, _body.Height);
                        if (Map.IsSolid(box))
                            continue;
                        EntityPosition.Set(candidate);
                        return true;
                    }
            return false;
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
            SetAnimation(AnimationForDirection(_direction));
            _body.VelocityTarget = AnimationHelper.DirectionOffset[_direction] * 0.35f;
        }

        private int AnimationForDirection(int direction)
        {
            if (_animations.Length >= 4)
                return DirectionToNativeAnimation[direction];
            return 0;
        }

        private void SetAnimation(int animation)
        {
            if (animation < 0 || animation >= _framesByAnimation.Length ||
                _framesByAnimation[animation] == null || _framesByAnimation[animation].Length == 0)
                animation = 0;
            _animation = animation;
            _frames = _framesByAnimation[animation];
            _durations = _durationsByAnimation[animation];
            _loopStart = _loopByAnimation[animation];
            _frame = 0;
            _elapsed = 0;
            _sprite.SetSprite(_frames[0]);
            _sprite.DrawOffset = _animations[animation].Offset;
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
