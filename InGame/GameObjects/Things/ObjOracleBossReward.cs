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
    /// <summary>
    /// Native dungeon-boss reward: a heart container and/or one of the eight
    /// Essences of Time. The reward table is emitted from the boss catalog, so
    /// no room or object id branch lives here.
    /// </summary>
    internal class ObjOracleBossReward : GameObject
    {
        private readonly CSprite _sprite;
        private readonly DictAtlasEntry[] _frames;
        private readonly int[] _durations;
        private readonly int _loopStart;
        private readonly bool _heart;
        private readonly int _essence;
        private readonly int _bossIndex;
        private int _frame;
        private float _elapsed;
        private float _bob;

        public ObjOracleBossReward(Map.Map map, Vector2 position,
            OracleBossReward reward) : base(map)
        {
            _heart = reward.HeartContainer;
            _essence = reward.EssenceIndex;
            _bossIndex = reward.EssenceIndex >= 0 ? reward.EssenceIndex : -1;

            var itemId = _heart ? 0x2a : 0x40;
            if (!OraclePropAnimationCatalog.TryGetItem(itemId, out var set))
            {
                // TREASURE_ESSENCE $40 is the native INTERAC_ESSENCE $7f
                // sprite, not a treasureObjectData entry.
                var frame = !_heart
                    ? Resources.GetSprite("oracle_ages_interaction_7f_00_a00_00")
                    : null;
                if (frame != null)
                    set = new OraclePropAnimationCatalog.AnimationSet(
                        new[] { "oracle_ages_interaction_7f_00_a00_00" },
                        new[] { 1000 }, new Vector2(-8, -16), 0);
                else
                {
                    Grant();
                    IsDead = true;
                    return;
                }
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
                Grant();
                IsDead = true;
                return;
            }

            _frames = loaded.ToArray();
            _durations = set.Durations;
            _loopStart = Math.Clamp(set.LoopStart, 0, _frames.Length - 1);
            EntityPosition = new CPosition(position.X, position.Y, 0);
            _sprite = new CSprite(_frames[0], EntityPosition, set.Offset);
            EntitySize = new Rectangle(-12, -20, 24, 24);
            AddComponent(DrawComponent.Index,
                new DrawCSpriteComponent(_sprite, Values.LayerPlayer));
            AddComponent(UpdateComponent.Index, new UpdateComponent(Update));
        }

        private void Update()
        {
            _bob += Game1.DeltaTime;
            EntityPosition.Z = (int)(MathF.Sin(_bob / 180f) * 2f);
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

            var link = MapManager.ObjLink;
            if (link == null)
                return;
            var delta = EntityPosition.Position - link.EntityPosition.Position;
            if (delta.LengthSquared() > 20 * 20)
                return;
            Grant();
            Map.Objects.DeleteObjects.Add(this);
        }

        private void Grant()
        {
            var session = Game1.GameManager.OracleSession;
            if (_heart)
            {
                Game1.GameManager.MaxHearths++;
                Game1.GameManager.HealPlayer(99);
                Game1.GameManager.PlaySoundEffect("D360-0A-0A");
                OracleScriptRuntime.Trace("oracle-boss reward heart container");
            }
            if (_essence >= 0)
            {
                session.ObtainEssence(_essence);
                session.MarkBossDefeated(_essence);
                Game1.GameManager.PlaySoundEffect("D360-0A-0A");
                OracleScriptRuntime.Trace(
                    $"oracle-boss reward essence {_essence} obtained={session.EssencesObtained:x2}");
            }
            else if (_bossIndex >= 0)
                session.MarkBossDefeated(_bossIndex);
        }
    }
}
