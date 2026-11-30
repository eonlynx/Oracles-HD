using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ProjectZ.InGame.GameObjects.Base;
using ProjectZ.InGame.GameObjects.Base.CObjects;
using ProjectZ.InGame.GameObjects.Base.Components;
using ProjectZ.InGame.Things;

namespace ProjectZ.InGame.GameObjects.Things
{
    /// <summary>
    /// Minimal native boss health bar. It follows the actor and is removed with
    /// it; the boss brain owns phase changes and rewards.
    /// </summary>
    internal class ObjOracleBossBar : GameObject
    {
        private readonly ObjOracleEnemy _owner;

        public ObjOracleBossBar(Map.Map map, ObjOracleEnemy owner) : base(map)
        {
            _owner = owner;
            EntityPosition = new CPosition(owner.EntityPosition.X,
                owner.EntityPosition.Y, 0);
            EntitySize = new Rectangle(-24, -40, 48, 12);
            AddComponent(DrawComponent.Index,
                new DrawComponent(Draw, Values.LayerTop, EntityPosition));
            AddComponent(UpdateComponent.Index, new UpdateComponent(Update));
        }

        private void Update()
        {
            EntityPosition.Set(_owner.EntityPosition.Position);
            if (_owner.IsDead)
                Map.Objects.DeleteObjects.Add(this);
        }

        private void Draw(SpriteBatch spriteBatch)
        {
            if (_owner.IsDead || _owner.MaxLives <= 0)
                return;
            var width = 32;
            var height = 3;
            var x = (int)EntityPosition.X - width / 2;
            var y = (int)EntityPosition.Y - 32;
            var fill = (int)(width * (_owner.Lives / (float)_owner.MaxLives));
            spriteBatch.Draw(Resources.SprWhite,
                new Rectangle(x - 1, y - 1, width + 2, height + 2), Color.Black);
            spriteBatch.Draw(Resources.SprWhite,
                new Rectangle(x, y, width, height), new Color(48, 48, 48));
            spriteBatch.Draw(Resources.SprWhite,
                new Rectangle(x, y, fill, height), new Color(220, 32, 32));
        }
    }
}
