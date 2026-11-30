using System;
using Microsoft.Xna.Framework;
using ProjectZ.InGame.GameObjects.Base;
using ProjectZ.InGame.GameObjects.Base.CObjects;
using ProjectZ.InGame.GameObjects.Base.Components;
using ProjectZ.InGame.Map;
using ProjectZ.InGame.SaveLoad;
using ProjectZ.InGame.Things;

namespace ProjectZ.InGame.GameObjects.Things
{
    internal static class OracleDropSystem
    {
        public static void SpawnDeath(Map.Map map, Vector2 position, int enemyId,
            int subId, OracleEnemyBehavior behavior, bool pieceOfPower)
        {
            map.Objects.SpawnObject(new ObjOracleDeathPuff(map,
                position, enemyId, subId, behavior, pieceOfPower));
        }

        public static void SpawnDrop(Map.Map map, Vector2 position, int enemyId)
        {
            if (!OracleCombatCatalog.TryRollDrop(enemyId, out var subId))
            {
                OracleScriptRuntime.Trace(
                    $"oracle-drop enemy ${enemyId:x2}: no drop");
                return;
            }
            map.Objects.SpawnObject(new ObjOracleItemDrop(map,
                position.X, position.Y, subId));
            OracleScriptRuntime.Trace(
                $"oracle-drop enemy ${enemyId:x2}: PART_ITEM_DROP ${subId:x2}");
        }
    }

    /// <summary>
    /// PART_ENEMY_DESTROYED $02. It plays the native puff, then performs the
    /// native drop roll and replaces itself with PART_ITEM_DROP.
    /// </summary>
    internal class ObjOracleDeathPuff : GameObject
    {
        private readonly CSprite _sprite;
        private readonly DictAtlasEntry[] _frames;
        private readonly int[] _durations;
        private readonly int _loopStart;
        private readonly int _enemyId;
        private readonly int _subId;
        private readonly OracleEnemyBehavior _behavior;
        private readonly bool _pieceOfPower;
        private int _frame;
        private float _elapsed;
        private float _life = 500;

        public ObjOracleDeathPuff(Map.Map map, Vector2 position, int enemyId,
            int subId, OracleEnemyBehavior behavior, bool pieceOfPower) : base(map)
        {
            _enemyId = enemyId;
            _subId = subId;
            _behavior = behavior;
            _pieceOfPower = pieceOfPower;

            if (!OraclePropAnimationCatalog.TryGetPart(0x02, out var set))
            {
                OracleDropSystem.SpawnDrop(map, position, enemyId);
                IsDead = true;
                return;
            }

            var loaded = new System.Collections.Generic.List<DictAtlasEntry>();
            foreach (var frameId in set.FrameIds)
            {
                var frame = Resources.GetSprite(frameId);
                if (frame != null)
                    loaded.Add(frame);
            }
            if (loaded.Count == 0)
            {
                OracleDropSystem.SpawnDrop(map, position, enemyId);
                IsDead = true;
                return;
            }

            _frames = loaded.ToArray();
            _durations = set.Durations;
            _loopStart = Math.Clamp(set.LoopStart, 0, _frames.Length - 1);
            EntityPosition = new CPosition(position.X, position.Y, 0);
            _sprite = new CSprite(_frames[0], EntityPosition, set.Offset);
            EntitySize = new Rectangle(-16, -24, 32, 32);

            AddComponent(DrawComponent.Index,
                new DrawCSpriteComponent(_sprite, Values.LayerTop));
            AddComponent(UpdateComponent.Index, new UpdateComponent(Update));
        }

        private void Update()
        {
            _life -= Game1.DeltaTime;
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

            if (_life > 0)
                return;
            OracleDropSystem.SpawnDrop(Map, EntityPosition.Position, _enemyId);
            Map.Objects.DeleteObjects.Add(this);
        }
    }

    /// <summary>
    /// PART_ITEM_DROP $01. Native subid selects the animation and reward:
    /// fairy, heart, rupees, bombs, seeds, ore or the 100-rupee/enemy roll.
    /// </summary>
    internal class ObjOracleItemDrop : GameObject
    {
        private readonly CSprite _sprite;
        private readonly BodyComponent _body;
        private readonly DictAtlasEntry[] _frames;
        private readonly int[] _durations;
        private readonly int _loopStart;
        private readonly int _subId;
        private readonly CRectangle _collectionRectangle;
        private readonly CBox _box;
        private int _frame;
        private float _elapsed;
        private bool _collectable;
        private bool _collected;

        public ObjOracleItemDrop(Map.Map map, float posX, float posY, int subId) : base(map)
        {
            _subId = subId;
            if (!OraclePropAnimationCatalog.TryGetPartAnimation(0x01, subId, out var set) &&
                !OraclePropAnimationCatalog.TryGetPart(0x01, out set))
            {
                IsDead = true;
                return;
            }

            var loaded = new System.Collections.Generic.List<DictAtlasEntry>();
            foreach (var frameId in set.FrameIds)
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
            _durations = set.Durations;
            _loopStart = Math.Clamp(set.LoopStart, 0, _frames.Length - 1);
            EntityPosition = new CPosition(posX, posY, 8);
            _sprite = new CSprite(_frames[0], EntityPosition, set.Offset);

            _body = new BodyComponent(EntityPosition, -4, -8, 8, 8, 8)
            {
                RestAdditionalMovement = false,
                Gravity = -0.1f,
                Bounciness = 0.7f,
                IgnoreHeight = true,
                CollisionTypes = Values.CollisionTypes.Normal |
                                 Values.CollisionTypes.LadderTop,
                HoleAbsorb = OnHoleAbsorb,
                Velocity = new Vector3(0, 0, 1.5f),
            };
            _body.IsGrounded = false;

            _collectionRectangle = new CRectangle(EntityPosition, new Rectangle(-6, -10, 12, 10));
            _box = new CBox(EntityPosition, -5, -9, 0, 10, 10, 12);
            EntitySize = new Rectangle(-12, -20, 24, 24);

            AddComponent(BodyComponent.Index, _body);
            AddComponent(ObjectCollisionComponent.Index,
                new ObjectCollisionComponent(_collectionRectangle, OnCollision));
            AddComponent(HittableComponent.Index, new HittableComponent(_box, OnHit));
            AddComponent(DrawComponent.Index,
                new BodyDrawComponent(_body, _sprite, Values.LayerPlayer));
            AddComponent(DrawShadowComponent.Index,
                new DrawShadowCSpriteComponent(_sprite) { Height = 1.0f, Rotation = 0.1f });
            AddComponent(UpdateComponent.Index, new UpdateComponent(Update));
        }

        private void Update()
        {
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

            if (!_collectable && _body.IsGrounded)
                _collectable = true;
        }

        private void OnCollision(GameObject gameObject)
        {
            Collect();
        }

        private Values.HitCollision OnHit(GameObject gameObject, Vector2 direction,
            HitType damageType, int damage, bool pieceOfPower)
        {
            if ((damageType & HitType.Sword) != 0 &&
                (damageType & HitType.SwordHold) == 0)
                Collect();
            return Values.HitCollision.NoneBlocking;
        }

        private void OnHoleAbsorb()
        {
            Map.Objects.DeleteObjects.Add(this);
        }

        private void Collect()
        {
            if (_collected || !_collectable)
                return;
            _collected = true;
            _body.IsActive = false;
            GrantReward();
            Map.Objects.DeleteObjects.Add(this);
        }

        private void GrantReward()
        {
            var session = Game1.GameManager.OracleSession;
            var link = MapManager.ObjLink;
            switch (_subId)
            {
                case 0x00: // fairy: native TREASURE_HEART_REFILL $18
                    Game1.GameManager.CurrentHealth = Math.Min(
                        Game1.GameManager.MaxHearths * 4,
                        Game1.GameManager.CurrentHealth + 0x18);
                    Game1.GameManager.PlaySoundEffect("D370-06-06");
                    break;
                case 0x01:
                    link?.PickUpItem(new GameItemCollected("heart") { Count = 1 }, true);
                    break;
                case 0x02:
                    link?.PickUpItem(new GameItemCollected("ruby") { Count = 1 }, true);
                    break;
                case 0x03:
                    link?.PickUpItem(new GameItemCollected("ruby5") { Count = 5 }, true);
                    break;
                case 0x04:
                    link?.PickUpItem(new GameItemCollected("bomb_1") { Count = 4 }, true);
                    break;
                case 0x05:
                case 0x06:
                case 0x07:
                case 0x08:
                case 0x09:
                    session.SeedCounts[_subId - 0x05] += 5;
                    Game1.GameManager.PlaySoundEffect("D370-01-01");
                    break;
                case 0x0c:
                    session.OreChunks += 1;
                    link?.PickUpItem(new GameItemCollected("ruby") { Count = 1 }, true);
                    break;
                case 0x0d:
                    session.OreChunks += 10;
                    link?.PickUpItem(new GameItemCollected("ruby10") { Count = 10 }, true);
                    break;
                case 0x0e:
                    session.OreChunks += 50;
                    link?.PickUpItem(new GameItemCollected("ruby50") { Count = 50 }, true);
                    break;
                case 0x0f:
                    link?.PickUpItem(new GameItemCollected("ruby100") { Count = 100 }, true);
                    break;
            }
            OracleScriptRuntime.Trace(
                $"oracle-drop collected ${_subId:x2} at {EntityPosition.X:0},{EntityPosition.Y:0}");
        }
    }
}
