using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using ProjectZ.Base;
using ProjectZ.InGame.Things;

namespace ProjectZ.InGame.Map
{
    /// <summary>
    /// Native random-enemy placement: a 256-byte permutation per room,
    /// 0x40 attempts, reserved cells, boundary rules and the source
    /// enemyUnspawnableTiles list. This replaces the provisional
    /// nearest-walkable fallback.
    /// </summary>
    internal static class OracleEnemyPlacement
    {
        private sealed class RoomState
        {
            public byte[] Buffer = Array.Empty<byte>();
            public int Index;
            public readonly HashSet<int> Reservations = new();
        }

        private static readonly Dictionary<int, RoomState> Rooms = new();
        private static Map? _map;

        public static void BeginMap(Map map)
        {
            if (ReferenceEquals(_map, map))
                return;
            _map = map;
            Rooms.Clear();
        }

        public static bool TryPlace(Map map, int room, int flags,
            int bodyRadiusX, int bodyRadiusY, out Vector2 position)
        {
            BeginMap(map);
            position = Vector2.Zero;
            var info = map.OracleInfo;
            if (info == null)
                return false;

            if (!Rooms.TryGetValue(room, out var state))
            {
                state = new RoomState { Buffer = BuildPermutation() };
                Rooms[room] = state;
            }

            var roomWidth = Math.Max(1, info.RoomWidth);
            var roomHeight = Math.Max(1, info.RoomHeight);
            var roomX = room & 0x0f;
            var roomY = room >> 4;
            // Stitched maps place each room at its grid origin. Single-room
            // dungeon/interior maps already start at world 0; applying the
            // room-grid origin there pushes every candidate outside the map.
            var stitched = map.MapWidth > roomWidth || map.MapHeight > roomHeight;
            var originX = stitched ? roomX * roomWidth * Values.TileSize : 0;
            var originY = stitched ? roomY * roomHeight * Values.TileSize : 0;
            var attempts = 0x40;

            while (attempts-- > 0)
            {
                int packed;
                int tileX;
                int tileY;
                do
                {
                    packed = NextPlacementValue(state);
                    tileY = packed >> 4;
                    tileX = packed & 0x0f;
                    if (info.Group < 4)
                    {
                        if (tileY >= roomHeight || tileX >= roomWidth)
                            continue;
                    }
                    else if (tileY == 0 || tileY >= roomHeight - 1 ||
                             tileX == 0 || tileX >= roomWidth - 1)
                    {
                        continue;
                    }
                    if (state.Reservations.Contains(packed))
                        continue;
                    break;
                } while (true);

                var worldX = originX + tileX * Values.TileSize + 8;
                var worldY = originY + tileY * Values.TileSize + 8;
                if (!IsValidTile(map, info, worldX, worldY, flags,
                        bodyRadiusX, bodyRadiusY))
                    continue;

                position = new Vector2(worldX, worldY);
                state.Reservations.Add(packed);
                return true;
            }

            OracleScriptRuntime.Trace(
                $"oracle-enemy: random placement failed room {info.Group:x}:{room:x2}");
            return false;
        }

        private static bool IsValidTile(Map map, OracleMapInfo info,
            int worldX, int worldY, int flags, int bodyRadiusX, int bodyRadiusY)
        {
            var tileX = worldX / Values.TileSize;
            var tileY = worldY / Values.TileSize;
            if (map.CollisionMap == null ||
                tileX < 0 || tileX >= map.CollisionMap.GetLength(0) ||
                tileY < 0 || tileY >= map.CollisionMap.GetLength(1))
                return false;
            if (map.CollisionMap[tileX, tileY] != 0)
                return false;
            // Native random placement only tests the candidate tile. Our map
            // also has collision objects (trees, rocks, NPC walls) that are not
            // in the tile byte, so test the enemy's full body footprint too.
            // Oracle object positions are cell centres; the body is centred on
            // that point (ooa-godot EnemyCharacter.CollisionBounds).
            var bodyBox = new RectangleF(worldX - bodyRadiusX,
                worldY - bodyRadiusY, bodyRadiusX * 2, bodyRadiusY * 2);
            if (map.IsSolid(bodyBox))
                return false;
            if ((flags & 0x04) != 0)
                return true;

            var mode = info.Kind switch
            {
                "overworld" => 0,
                "interior" => 1,
                "dungeon" => 2,
                _ => 5,
            };
            if (map.TileMap.ArrayTileMap != null &&
                tileX < map.TileMap.ArrayTileMap.GetLength(0) &&
                tileY < map.TileMap.ArrayTileMap.GetLength(1))
            {
                var tile = map.TileMap.ArrayTileMap[tileX, tileY, 0];
                if (tile >= 0 && OracleCombatCatalog.IsSpawnTileBlocked(mode, tile))
                    return false;
            }
            return true;
        }

        private static byte[] BuildPermutation()
        {
            var permutation = new byte[256];
            for (var i = 0; i < permutation.Length; i++)
                permutation[i] = (byte)i;

            Swap(permutation, 0xff, OracleNativeRandom.Next().Value);
            for (var current = 0xff; current > 0; current--)
            {
                var randomIndex = (OracleNativeRandom.Next().Value * current) >> 8;
                Swap(permutation, current, randomIndex);
            }
            return permutation;
        }

        private static int NextPlacementValue(RoomState state)
        {
            state.Index = (state.Index + 1) & 0xff;
            return state.Buffer[state.Index];
        }

        private static void Swap(byte[] values, int first, int second) =>
            (values[first], values[second]) = (values[second], values[first]);
    }
}
