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
    /// Presentation host for imported Oracle parts and items. Block B only
    /// needs the native draw/shadow/animation path; pickup, collision and
    /// combat behaviour are added by their owning blocks.
    /// </summary>
    internal class ObjOracleProp : GameObject
    {
        private readonly CSprite _sprite;
        private readonly DictAtlasEntry[] _frames;
        private readonly int[] _durations;
        private readonly int _loopStart;
        private int _frame;
        private float _elapsed;

        public ObjOracleProp(Map.Map map, int posX, int posY, int kind, int id) : base(map)
        {
            var set = kind == 0
                ? OraclePropAnimationCatalog.TryGetPart(id, out var part) ? part : null
                : OraclePropAnimationCatalog.TryGetItem(id, out var item) ? item : null;
            if (set == null)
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

            EntityPosition = new CPosition(posX, posY, 0);
            _sprite = new CSprite(_frames[0], EntityPosition, set.Offset);
            var width = _frames[0].SourceRectangle.Width;
            var height = _frames[0].SourceRectangle.Height;
            var minX = Math.Min((int)set.Offset.X, 0);
            var minY = Math.Min((int)set.Offset.Y, 0);
            var maxX = Math.Max((int)set.Offset.X + width, 1);
            var maxY = Math.Max((int)set.Offset.Y + height, 1);
            EntitySize = new Rectangle(minX, minY, maxX - minX, maxY - minY);

            AddComponent(DrawComponent.Index, new DrawCSpriteComponent(_sprite, Values.LayerPlayer));
            AddComponent(DrawShadowComponent.Index,
                new DrawShadowCSpriteComponent(_sprite) { Height = 1.0f, Rotation = 0.1f });
            if (_frames.Length > 1)
                AddComponent(UpdateComponent.Index, new UpdateComponent(Update));
        }

        private void Update()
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
}
