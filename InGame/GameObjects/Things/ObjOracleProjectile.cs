using System;
using Microsoft.Xna.Framework;
using ProjectZ.Base;
using ProjectZ.InGame.GameObjects.Base;
using ProjectZ.InGame.GameObjects.Base.CObjects;
using ProjectZ.InGame.GameObjects.Base.Components;
using ProjectZ.InGame.Map;
using ProjectZ.InGame.SaveLoad;
using ProjectZ.InGame.Things;

namespace ProjectZ.InGame.GameObjects.Things
{
    /// <summary>
    /// Generic native part/projectile host. It follows the Oracle part contract:
    /// move by angle/speed, probe the tile ahead, apply the part's wall response,
    /// and use the shared Link damage/shield path. No species or part-id branch
    /// lives here; the caller supplies the native part id and angle.
    /// </summary>
    internal class ObjOracleProjectile : GameObject
    {
        private readonly CSprite _sprite;
        private readonly DictAtlasEntry[] _frames;
        private readonly int[] _durations;
        private readonly int _loopStart;
        private readonly int _damage;
        private readonly string _wallMode;
        private readonly int _partId;
        private readonly int _radiusX;
        private readonly int _radiusY;
        private readonly float _lifetime;
        private readonly DamageFieldComponent _damageField;
        private int _angle;
        private int _speed;
        private int _frame;
        private float _elapsed;
        private float _life;
        private bool _deleted;

        public ObjOracleProjectile(Map.Map map, float posX, float posY,
            int partId, int angle) : base(map)
        {
            _partId = partId;
            _angle = angle & 0x1f;

            var behavior = OracleCombatCatalog.TryGetPartBehavior(partId, out var known)
                ? known
                : new OraclePartBehavior(partId, "delete", "fixed", false,
                    180, 0x50, 1, "fallback");
            _speed = Math.Max(1, behavior.Speed);
            _damage = Math.Max(1, behavior.Damage);
            _lifetime = Math.Max(1, behavior.Lifetime) * 1000f / 60f;
            _life = _lifetime;
            _wallMode = behavior.WallMode;
            var animation = behavior.AnimationMode switch
            {
                "angle" => _angle >> 3,
                "angle8" => (_angle & 0x0f) / 2,
                _ => 0,
            };

            OracleScriptRuntime.Trace(
                $"oracle-projectile part ${partId:x2} anim {animation} at {posX:0},{posY:0} angle {_angle}");

            if (!OraclePropAnimationCatalog.TryGetPartAnimation(partId, animation, out var set))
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

            OracleCombatCatalog.TryGetPart(partId, out var part);
            _radiusX = Math.Max(2, part?.RadiusX ?? 4);
            _radiusY = Math.Max(2, part?.RadiusY ?? 4);

            // ecom_spawnProjectile copies the owner's XYZ; a ground actor is at
            // Z=0. Keeping the projectile at Z=8 drew it one tile above the
            // Octorok even though its world position was correct.
            EntityPosition = new CPosition(posX, posY, 0);
            // Enemy/interaction atlases convert native top-left OAM offsets to
            // this engine's centre-based CPosition by subtracting (8,16).
            // Parts must use the same conversion so a projectile shares the
            // owner's sprite centre instead of drifting to its side.
            _sprite = new CSprite(_frames[0], EntityPosition,
                set.Offset - new Vector2(8, 16));
            EntitySize = new Rectangle(-_radiusX - 8, -_radiusY - 8,
                _radiusX * 2 + 16, _radiusY * 2 + 16);

            // Link's DamageCollider occupies Z=10..18; a part at ground level
            // must overlap that volume to apply its native contact damage.
            var damageBox = new CBox(EntityPosition, -_radiusX, -_radiusY,
                10, _radiusX * 2, _radiusY * 2, 8);
            var hittableBox = new CBox(EntityPosition, -_radiusX - 2, -_radiusY - 2,
                0, _radiusX * 2 + 4, _radiusY * 2 + 4, 10);

            _damageField = new DamageFieldComponent(damageBox, HitType.Enemy, _damage);
            _damageField.OnDamage = OnDamagePlayer;
            AddComponent(DamageFieldComponent.Index, _damageField);
            AddComponent(HittableComponent.Index, new HittableComponent(hittableBox, OnHit));
            AddComponent(DrawComponent.Index,
                new DrawCSpriteComponent(_sprite, Values.LayerPlayer));
            AddComponent(UpdateComponent.Index, new UpdateComponent(Update));
        }

        private void Update()
        {
            if (_deleted)
                return;

            if (_life == _lifetime)
                OracleScriptRuntime.Trace(
                    $"oracle-projectile live ${_partId:x2} at {EntityPosition.X:0},{EntityPosition.Y:0}");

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

            _life -= Game1.DeltaTime;
            if (_life <= 0)
            {
                Delete("lifetime");
                return;
            }

            var step = OracleActor.AngleVector(_angle) * (_speed / 40f);
            var next = EntityPosition.Position + step;
            if (next.X < -16 || next.Y < -16 ||
                next.X > Map.MapWidth * Values.TileSize + 16 ||
                next.Y > Map.MapHeight * Values.TileSize + 16)
            {
                Delete("bounds");
                return;
            }

            // Native parts probe the tile in front of the projectile, not the
            // tile they currently occupy. This is what lets a rock leave an
            // actor that is standing next to a wall.
            var probe = new RectangleF(next.X - _radiusX, next.Y - _radiusY,
                _radiusX * 2, _radiusY * 2);
            if (Map.IsSolid(probe))
            {
                switch (_wallMode)
                {
                    case "bounce":
                        if (Math.Abs(step.X) > Math.Abs(step.Y))
                            _angle = (0x20 - _angle) & 0x1f;
                        else
                            _angle = (0x10 - _angle) & 0x1f;
                        step = OracleActor.AngleVector(_angle) * (_speed / 40f);
                        next = EntityPosition.Position + step;
                        break;
                    case "return":
                        _angle = (_angle + 0x10) & 0x1f;
                        step = OracleActor.AngleVector(_angle) * (_speed / 40f);
                        next = EntityPosition.Position + step;
                        break;
                    default:
                        Delete("wall");
                        return;
                }
            }

            EntityPosition.Set(next);

            var link = MapManager.ObjLink;
            if (link != null && _damageField.IsActive &&
                _damageField.CollisionBox.Box.Intersects(link.DamageCollider.Box))
                OnDamagePlayer();
        }

        private bool OnDamagePlayer()
        {
            if (_deleted)
                return false;
            var link = MapManager.ObjLink;
            if (link == null)
                return false;

            var delta = EntityPosition.Position - link.EntityPosition.Position;
            if (delta == Vector2.Zero)
                delta = OracleActor.AngleVector(_angle);
            delta.Normalize();
            var hit = link.HitPlayer(delta, HitType.Enemy, _damage, true);
            OracleScriptRuntime.Trace(
                $"oracle-projectile contact ${_partId:x2} hit={hit} state={link.CurrentState}");
            if (hit || link.CurrentState == ObjLink.State.Blocking)
            {
                Game1.GameManager.PlaySoundEffect(hit ? "D370-03-03" : "D360-07-07");
                Delete(hit ? "hit-link" : "shield");
            }
            return hit;
        }

        private Values.HitCollision OnHit(GameObject gameObject, Vector2 direction,
            HitType damageType, int damage, bool pieceOfPower)
        {
            Game1.GameManager.PlaySoundEffect("D360-07-07");
            Delete("weapon");
            return Values.HitCollision.Enemy;
        }

        private void Delete(string reason)
        {
            if (_deleted)
                return;
            _deleted = true;
            OracleScriptRuntime.Trace(
                $"oracle-projectile delete ${_partId:x2} {reason} at {EntityPosition.X:0},{EntityPosition.Y:0}");
            Map.Objects.DeleteObjects.Add(this);
        }
    }
}
