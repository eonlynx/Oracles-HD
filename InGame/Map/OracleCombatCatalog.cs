using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Xna.Framework;
using ProjectZ.InGame.Things;

namespace ProjectZ.InGame.Map
{
    /// <summary>
    /// Native 16-bit LFSR from bank0.s:getRandomNumber. The whole game shares
    /// one stream, exactly like the Oracle engine. The reset values are the
    /// native boot constants (hRng1=$37, hRng2=$0d).
    /// </summary>
    internal static class OracleNativeRandom
    {
        public readonly record struct Result(byte Value, byte High, byte Low);

        private static byte _rng1 = 0x37;
        private static byte _rng2 = 0x0d;

        public static void Reset(byte rng1 = 0x37, byte rng2 = 0x0d)
        {
            _rng1 = rng1;
            _rng2 = rng2;
        }

        public static Result Next()
        {
            var original = (_rng2 << 8) | _rng1;
            var multiplied = (original * 3) & 0xffff;
            var high = (byte)(multiplied >> 8);
            var low = (byte)multiplied;
            _rng2 = high;
            _rng1 = (byte)(high + _rng1);
            return new Result(_rng1, high, low);
        }

        public static int NextCardinalAngle() => Next().Value & 0x18;
        public static int NextCardinalDirection() => NextCardinalAngle() >> 3;
    }

    internal sealed record OracleEnemyBehavior(
        int Id, int SubId, string Family, int CollisionMode,
        int Speed, int CounterMask, int DropByte, int[] Params, string Source)
    {
        public int Param(int index) => index >= 0 && index < Params.Length ? Params[index] : 0;
    }

    internal sealed record OraclePartInfo(
        int Id, int RadiusY, int RadiusX, int Damage, int Speed, int Lifetime,
        string Source);

    internal sealed record OracleEnemyInfo(
        int Id, int SubId, int Health, int Damage, int RadiusY, int RadiusX);

    internal sealed record OraclePartBehavior(
        int Id, string WallMode, string AnimationMode, bool Shadow,
        int Lifetime, int Speed, int Damage, string Source);

    internal sealed record OracleBossReward(
        int Id, bool HeartContainer, int EssenceIndex, string Source);

    /// <summary>
    /// Runtime view of the Block C combat catalogs. It owns no species rules:
    /// collision effects, drop rolls and spawn-tile rules are read verbatim
    /// from the source-cited TSV files emitted by OracleAssetBuilder.
    /// </summary>
    internal static class OracleCombatCatalog
    {
        private static Dictionary<(int Id, int SubId), OracleEnemyBehavior>? _behaviors;
        private static Dictionary<int, int>? _enemyDrops;
        private static int[][]? _probabilities;
        private static int[][]? _dropSets;
        private static byte[,]? _collisionEffects;
        private static HashSet<int>[]? _spawnTiles;
        private static Dictionary<int, OraclePartInfo>? _parts;
        private static Dictionary<int, OraclePartBehavior>? _partBehaviors;
        private static Dictionary<int, OracleBossReward>? _bossRewards;
        private static Dictionary<(int Id, int SubId), OracleEnemyInfo>? _enemies;
        private static bool _loaded;

        public static bool TryGetBehavior(int id, int subId, out OracleEnemyBehavior behavior)
        {
            EnsureLoaded();
            if (_behaviors != null && _behaviors.TryGetValue((id, subId), out behavior!))
                return true;
            if (_behaviors != null && _behaviors.TryGetValue((id, 0), out behavior!))
                return true;
            behavior = null!;
            return false;
        }

        public static bool TryGetPart(int id, out OraclePartInfo part)
        {
            EnsureLoaded();
            if (_parts != null && _parts.TryGetValue(id, out part!))
                return true;
            part = null!;
            return false;
        }

        public static bool TryGetPartBehavior(int id, out OraclePartBehavior behavior)
        {
            EnsureLoaded();
            if (_partBehaviors != null && _partBehaviors.TryGetValue(id, out behavior!))
                return true;
            behavior = null!;
            return false;
        }

        public static bool TryGetBossReward(int id, out OracleBossReward reward)
        {
            EnsureLoaded();
            if (_bossRewards != null && _bossRewards.TryGetValue(id, out reward!))
                return true;
            reward = null!;
            return false;
        }

        public static bool TryGetEnemy(int id, int subId, out OracleEnemyInfo enemy)
        {
            EnsureLoaded();
            if (_enemies != null && _enemies.TryGetValue((id, subId), out enemy!))
                return true;
            if (_enemies != null && _enemies.TryGetValue((id, 0), out enemy!))
                return true;
            enemy = null!;
            return false;
        }

        public static int CollisionEffect(int mode, int itemCollision)
        {
            EnsureLoaded();
            if (_collisionEffects == null || mode < 0 || mode >= _collisionEffects.GetLength(0) ||
                itemCollision < 0 || itemCollision >= _collisionEffects.GetLength(1))
                return 0;
            return _collisionEffects[mode, itemCollision];
        }

        public static int NativeItemCollision(HitType hitType)
        {
            if ((hitType & HitType.SwordSpin) != 0)
                return 0x08;
            if ((hitType & HitType.SwordHold) != 0)
                return 0x09;
            if ((hitType & HitType.PegasusBootsSword) != 0)
                return 0x04;
            if ((hitType & HitType.Sword) != 0)
                return 0x04;
            if ((hitType & HitType.Boomerang) != 0)
                return 0x17;
            if ((hitType & HitType.Bomb) != 0)
                return 0x18;
            if ((hitType & HitType.Hookshot) != 0)
                return 0x0d;
            if ((hitType & HitType.MagicPowder) != 0 || (hitType & HitType.MagicRod) != 0)
                return 0x27;
            if ((hitType & HitType.ThrownObject) != 0)
                return 0x16;
            if ((hitType & HitType.SwordShot) != 0)
                return 0x19;
            if ((hitType & HitType.Bow) != 0)
                return 0x19;
            return 0x00;
        }

        public static bool IsSpawnTileBlocked(int mode, int tile)
        {
            EnsureLoaded();
            if (_spawnTiles == null || mode < 0 || mode >= _spawnTiles.Length)
                return false;
            return _spawnTiles[mode].Contains(tile);
        }

        public static bool TryRollDrop(int enemyId, out int dropSubId)
        {
            EnsureLoaded();
            dropSubId = -1;
            if (_enemyDrops == null || !_enemyDrops.TryGetValue(enemyId, out var dropByte) ||
                dropByte == 0xff)
                return false;

            var probability = _probabilities?[(dropByte >> 5) & 0x07];
            if (probability == null || probability.Length < 8)
                return false;

            var bit = OracleNativeRandom.Next().Value & 0x3f;
            if ((probability[bit >> 3] & (1 << (bit & 7))) == 0)
                return false;

            var setIndex = dropByte & 0x1f;
            if (_dropSets == null || setIndex >= _dropSets.Length ||
                _dropSets[setIndex] == null || _dropSets[setIndex].Length < 32)
                return false;

            var index = OracleNativeRandom.Next().Value & 0x1f;
            dropSubId = _dropSets[setIndex][index];
            return dropSubId != 0xff;
        }

        private static void EnsureLoaded()
        {
            if (_loaded)
                return;
            _loaded = true;
            var audit = Path.Combine(Values.PathMapsFolder, "Audit");

            _behaviors = new Dictionary<(int, int), OracleEnemyBehavior>();
            LoadBehavior(Path.Combine(audit, "oracle_ages_enemy_behaviors.tsv"));

            _enemyDrops = new Dictionary<int, int>();
            _probabilities = new int[8][];
            _dropSets = new int[16][];
            LoadDrops(Path.Combine(audit, "oracle_ages_drop_tables.tsv"));

            _collisionEffects = new byte[0x60, 0x20];
            LoadCollisions(Path.Combine(audit, "oracle_ages_collision_table.tsv"));

            _spawnTiles = new HashSet<int>[6];
            for (var i = 0; i < _spawnTiles.Length; i++)
                _spawnTiles[i] = new HashSet<int>();
            LoadSpawnTiles(Path.Combine(audit, "oracle_ages_spawn_tiles.tsv"));

            _parts = new Dictionary<int, OraclePartInfo>();
            _partBehaviors = new Dictionary<int, OraclePartBehavior>();
            _bossRewards = new Dictionary<int, OracleBossReward>();
            _enemies = new Dictionary<(int, int), OracleEnemyInfo>();
            LoadBossRewards(Path.Combine(audit, "oracle_ages_boss_rewards.tsv"));
            LoadParts(Path.Combine(Values.PathMapsFolder, "..", "Map Objects",
                "oracle_ages_part_stats.tsv"));
            LoadPartBehaviors(Path.Combine(audit, "oracle_ages_part_behaviors.tsv"));
            LoadEnemies(Path.Combine(Values.PathMapsFolder, "..", "Map Objects",
                "oracle_ages_enemy_stats.tsv"));
        }

        private static void LoadBehavior(string path)
        {
            if (!File.Exists(path))
                return;
            var lines = File.ReadAllLines(path);
            for (var i = 1; i < lines.Length; i++)
            {
                var cells = lines[i].Split('\t');
                if (cells.Length < 8)
                    continue;
                var id = ParseHex(cells[0]);
                var subId = ParseHex(cells[1]);
                var family = cells[2];
                var collision = int.Parse(cells[3], CultureInfo.InvariantCulture);
                var speed = int.Parse(cells[4], CultureInfo.InvariantCulture);
                var mask = int.Parse(cells[5], CultureInfo.InvariantCulture);
                var drop = ParseHex(cells[6]);
                var parameters = cells[7].Length == 0
                    ? Array.Empty<int>()
                    : Array.ConvertAll(cells[7].Split(','), value =>
                        int.Parse(value, CultureInfo.InvariantCulture));
                var source = cells.Length > 8 ? cells[8] : "";
                _behaviors![(id, subId)] = new OracleEnemyBehavior(
                    id, subId, family, collision, speed, mask, drop, parameters, source);
            }
        }

        private static void LoadDrops(string path)
        {
            if (!File.Exists(path))
                return;
            var lines = File.ReadAllLines(path);
            for (var i = 1; i < lines.Length; i++)
            {
                var cells = lines[i].Split('\t');
                if (cells.Length < 3)
                    continue;
                var kind = cells[0];
                var index = ParseHex(cells[1]);
                if (kind == "enemy")
                {
                    _enemyDrops![index] = ParseHex(cells[2]);
                    continue;
                }
                var values = Array.ConvertAll(cells[2].Split(','), value =>
                    int.Parse(value, CultureInfo.InvariantCulture));
                if (kind == "probability" && index >= 0 && index < 8)
                    _probabilities![index] = values;
                else if (kind == "set" && index >= 0 && index < 16)
                    _dropSets![index] = values;
            }
        }

        private static void LoadCollisions(string path)
        {
            if (!File.Exists(path))
                return;
            var lines = File.ReadAllLines(path);
            for (var i = 1; i < lines.Length; i++)
            {
                var cells = lines[i].Split('\t');
                if (cells.Length < 3)
                    continue;
                var mode = int.Parse(cells[0], CultureInfo.InvariantCulture);
                var item = int.Parse(cells[1], CultureInfo.InvariantCulture);
                if (mode >= 0 && mode < 0x60 && item >= 0 && item < 0x20)
                    _collisionEffects![mode, item] = (byte)ParseHex(cells[2]);
            }
        }

        private static void LoadSpawnTiles(string path)
        {
            if (!File.Exists(path))
                return;
            var lines = File.ReadAllLines(path);
            for (var i = 1; i < lines.Length; i++)
            {
                var cells = lines[i].Split('\t');
                if (cells.Length < 2)
                    continue;
                var mode = int.Parse(cells[0], CultureInfo.InvariantCulture);
                if (mode >= 0 && mode < _spawnTiles!.Length)
                    _spawnTiles[mode].Add(ParseHex(cells[1]));
            }
        }

        private static void LoadParts(string path)
        {
            if (!File.Exists(path))
                return;
            var lines = File.ReadAllLines(path);
            for (var i = 1; i < lines.Length; i++)
            {
                var cells = lines[i].Split('\t');
                if (cells.Length < 9)
                    continue;
                var id = ParseHex(cells[0]);
                _parts![id] = new OraclePartInfo(
                    id,
                    int.Parse(cells[2], CultureInfo.InvariantCulture),
                    int.Parse(cells[3], CultureInfo.InvariantCulture),
                    int.Parse(cells[4], CultureInfo.InvariantCulture),
                    int.Parse(cells[7], CultureInfo.InvariantCulture),
                    int.Parse(cells[8], CultureInfo.InvariantCulture),
                    cells.Length > 9 ? cells[9] : "");
            }
        }

        private static void LoadPartBehaviors(string path)
        {
            if (!File.Exists(path))
                return;
            var lines = File.ReadAllLines(path);
            for (var i = 1; i < lines.Length; i++)
            {
                var cells = lines[i].Split('\t');
                if (cells.Length < 7)
                    continue;
                var id = ParseHex(cells[0]);
                _partBehaviors![id] = new OraclePartBehavior(
                    id, cells[1], cells[2], cells[3] != "0",
                    int.Parse(cells[4], CultureInfo.InvariantCulture),
                    int.Parse(cells[5], CultureInfo.InvariantCulture),
                    int.Parse(cells[6], CultureInfo.InvariantCulture),
                    cells.Length > 7 ? cells[7] : "");
            }
        }

        private static void LoadBossRewards(string path)
        {
            if (!File.Exists(path))
                return;
            var lines = File.ReadAllLines(path);
            for (var i = 1; i < lines.Length; i++)
            {
                var cells = lines[i].Split('\t');
                if (cells.Length < 3)
                    continue;
                var id = ParseHex(cells[0]);
                var kind = cells[1];
                var essence = int.Parse(cells[2], CultureInfo.InvariantCulture);
                _bossRewards![id] = new OracleBossReward(
                    id, kind.Contains("heart", StringComparison.Ordinal),
                    essence, cells.Length > 3 ? cells[3] : "");
            }
        }

        private static void LoadEnemies(string path)
        {
            if (!File.Exists(path))
                return;
            var lines = File.ReadAllLines(path);
            for (var i = 1; i < lines.Length; i++)
            {
                var cells = lines[i].Split('\t');
                if (cells.Length < 8)
                    continue;
                var id = ParseHex(cells[0]);
                var subId = ParseHex(cells[1]);
                _enemies![(id, subId)] = new OracleEnemyInfo(
                    id, subId,
                    int.Parse(cells[5], CultureInfo.InvariantCulture),
                    int.Parse(cells[4], CultureInfo.InvariantCulture),
                    int.Parse(cells[2], CultureInfo.InvariantCulture),
                    int.Parse(cells[3], CultureInfo.InvariantCulture));
            }
        }

        private static int ParseHex(string value)
        {
            value = value.Trim();
            if (value.StartsWith("$", StringComparison.Ordinal))
                value = value[1..];
            else if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                value = value[2..];
            return int.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }
    }
}
