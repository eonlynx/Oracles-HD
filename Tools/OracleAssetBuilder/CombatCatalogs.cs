using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Oracles.Tools.AssetBuilder;

/// <summary>
/// Block C combat tables. Everything here comes from oracles-disasm:
/// enemyData collision modes, objectCollisionTable, itemDropTables/sets/
/// probabilities, and enemyUnspawnableTiles. The runtime never owns a
/// per-species switch; it reads this catalog and a registered brain.
/// </summary>
public static class CombatCatalogs
{
    private sealed record Behavior(
        int Id, int SubId, string Family, int CollisionMode, int Speed, int CounterMask,
        int[] Params, string Source);

    public static (int Behaviors, int Drops, int Collisions, int SpawnTiles) Build(
        OracleRepo repo, string mapsOutDir)
    {
        var directory = Path.Combine(mapsOutDir, "Audit");
        Directory.CreateDirectory(directory);
        var stats = new EnemyStatsTable(repo);
        var drops = ParseDrops(repo);
        var behaviors = BuildBehaviors(repo, stats, drops);
        var behaviorPath = Path.Combine(directory,
            $"oracle_{repo.Game}_enemy_behaviors.tsv");
        WriteBehaviors(behaviorPath, behaviors);
        ItemCatalog.WriteManifest(repo, behaviorPath, "enemy_behaviors",
            behaviors.Count, new[]
            {
                Path.Combine(repo.DataDir, "enemyData.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/octorok.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/boomerangMoblin.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/leever.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/moblinsAndShroudedStalfos.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/tektite.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/peahat.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/zol.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/rope.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/stalfos.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/swordEnemies.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/keese.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/fireKeese.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/crows.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/wizzrobe.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/bladeAndFlameTrap.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/giantBladeTrap.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/beamos.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/spark.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/thwomp.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/thwimp.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/podoboo.s"),
                Path.Combine(repo.Root, "object_code/common/enemies/podobooTower.s"),
            });

        var dropPath = Path.Combine(directory, $"oracle_{repo.Game}_drop_tables.tsv");
        WriteDrops(dropPath, drops);
        ItemCatalog.WriteManifest(repo, dropPath, "drop_tables", drops.Rows,
            new[] { Path.Combine(repo.Root, "code/treasureAndDrops.s") });

        var collisionPath = Path.Combine(directory,
            $"oracle_{repo.Game}_collision_table.tsv");
        var collisionRows = WriteCollisionTable(repo, collisionPath);
        ItemCatalog.WriteManifest(repo, collisionPath, "collision_table",
            collisionRows, new[] { Path.Combine(repo.DataDir, "objectCollisionTable.s") });

        var spawnPath = Path.Combine(directory,
            $"oracle_{repo.Game}_spawn_tiles.tsv");
        var spawnRows = WriteSpawnTiles(repo, spawnPath);
        ItemCatalog.WriteManifest(repo, spawnPath, "spawn_tiles", spawnRows,
            new[] { Path.Combine(repo.DataDir, "tile_properties/enemyUnspawnableTiles.s") });

        var partPath = Path.Combine(directory,
            $"oracle_{repo.Game}_part_behaviors.tsv");
        var partRows = WritePartBehaviors(repo, partPath, stats);
        ItemCatalog.WriteManifest(repo, partPath, "part_behaviors", partRows, new[]
        {
            Path.Combine(repo.Root, "object_code/common/parts/octorokProjectile.s"),
            Path.Combine(repo.Root, "object_code/common/parts/enemyArrow.s"),
            Path.Combine(repo.Root, "object_code/common/parts/moblinBoomerang.s"),
        });

        var bossPath = Path.Combine(directory,
            $"oracle_{repo.Game}_boss_rewards.tsv");
        var bossRows = WriteBossRewards(repo, bossPath);
        ItemCatalog.WriteManifest(repo, bossPath, "boss_rewards", bossRows, new[]
        {
            Path.Combine(repo.Root, "object_code/common/enemies/commonBossCode.s"),
            Path.Combine(repo.Root, "data/ages/enemyData.s"),
        });

        return (behaviors.Count, drops.Rows, collisionRows, spawnRows);
    }

    private static List<Behavior> BuildBehaviors(OracleRepo repo,
        EnemyStatsTable stats, DropTables drops)
    {
        var result = new List<Behavior>();
        foreach (var stat in stats.All.OrderBy(value => value.Id).ThenBy(value => value.SubId))
        {
            var (family, speed, mask, parameters, source) = stat.Id switch
            {
                0x09 => ("octorok", (stat.SubId & 1) != 0 ? 0x1e : 0x14,
                    stat.SubId < 2 ? 7 : stat.SubId < 4 ? 3 : 1,
                    new[] { 16, 32,
                        30, 45, 60, 75, 45, 60, 75, 90,
                        25, 33, 41, 49 },
                    "octorok.s:counter1Ranges/counter1Values/walkCounterValues/state0b"),
                0x0a => ("boomerangMoblin", 0x14, 0,
                    new[] { 0x30, 0x40, 0x50, 0x60, 8, 0x21 },
                    "boomerangMoblin.s:@counterVals/state9/state8"),
                0x0b => ("leever", stat.SubId == 2 ? 0x19 : 0x14, 0,
                    new[]
                    {
                        0x10, 0x30, 0x50, 0x70, 0x38, 0x70, 0x05, 0x77, 6,
                        0xd0, 0xc0, 0xb0, 0xb0,
                        0x03, 0x04, 0x05, 0x05,
                        0x30, 0x40, 0x50, 0x50,
                        0xfd, 0xfc, 0xfb, 0xfb,
                    },
                    "leever.s:@counter1Vals/@setRandomHighCounter1/@linkRelativeOffsets"),
                0x0c => ("arrowMoblin", 0x14, 0,
                    new[] { 8, 0x30, 0x3f, 0x1a },
                    "moblinsAndShroudedStalfos.s:moblin_state_8/9; arrowDarknut.s"),
                0x30 => ("tektite", 0x32, 0,
                    new[] { 90, 45, 0x7f, 0x18, 0xfeaa, 0x0e, 0xfe80, 0x0c },
                    "tektite.s:state0/state8/stateA/@smallLeap/@bigLeap"),
                0x34 => ("zol", 0x1e, 0,
                    new[]
                    {
                        0x30, 4, 40, 0x18, 0x10, 0x18, 0x20, 0x18, 18,
                        0x14, 0x1e, 0x14, 0x28, 0x200, 0x28,
                    },
                    "zol.s:subid00/subid01 state tables"),
                0x3e => ("peahat", 0x14, 0,
                    new[]
                    {
                        0x7f, 180, 180, 210, 210, 240, 240, 0, 0, 0x80,
                        0xc0, 0xc0, 0xc0, 0x80, 0x80, 0x40, 0x40, 0x20, 0x20,
                        0xff, 0xff, 0xff, 0x00, 0x00, 0x01, 0x03, 0x07,
                    },
                    "peahat.s:state8/9/A/B/@speedVals/@animFrequencies"),
                0x10 => ("rope", stat.SubId == 1 ? 0x0f : 0x14, 0x1f,
                    new[] { 0x32, 0x0a, 0x40, -0x300, 0x20, 0x38, 0x1f, 0x20 },
                    "rope.s:subid00/subid01/subid02/subid03 @state8/@state9/@stateA/@stateB"),
                0x31 => ("stalfos", 0x14, 0x1f,
                    new[]
                    {
                        0x20, 0x0f, -0x200, 0x20, -0x240, 0x20, 0x1c,
                        0x1c, 0x07, 0x2c, 0x1e,
                    },
                    "stalfos.s:state08/state09/state0a-0f/state10; @counter1"),
                0x48 => ("darknut", 0x14, 0x3f,
                    new[] { 0x1e, 0x28, 0x50, 0x60, 0x14, 0x10, 0x0c },
                    "swordEnemies.s:enemyCode48/swordDarknut_state8/9/A/@counter2Vals"),
                0x32 => ("keese", 0x1e, 0x7f,
                    new[] { 0x20, 0x7f, 0xc0, 0x3f, 0x0f, 0x31, 0x28, 12, 12, 0x68 },
                    "keese.s:subid00_state8/9/A; subid01_state8/9"),
                0x39 => ("fireKeese", 0x14, 0x7f,
                    new[] { 0x1c, 0x1e, 0x01, 0x20, 0x0f, 0x03, 0x20 },
                    "fireKeese.s:state_uninitialized/state8/9/A; PART_FIRE"),
                0x41 => ("crow", 0x32, 0x3f,
                    new[] { 0x18, 0x30, 25, 0x32, 90, 60, 240, 0x04 },
                    "crows.s:crow_subid0_state8/9/A; crow_subid1_state8"),
                0x40 => ("wizzrobe", 0x28, 0x7f,
                    new[] { 0x50, 75, 72, 52, 75, 180, 60, 0x1f, 32, 0x20, 0x5f },
                    "wizzrobe.s:subid0/subid1/subid2 state tables; PART_WIZZROBE_PROJECTILE"),
                0x0e => ("bladeTrap", 0x1e, 0x3f,
                    new[] { 0x0e, 0x1e, 0x3c, 0x50, 0x10, 0x18, 40, 0x20 },
                    "bladeAndFlameTrap.s:bladeTrap_subid00-05"),
                0x2a => ("giantBladeTrap", 0x14, 0x3f,
                    new[] { 0x10, 90, 0x08, 0x14 },
                    "giantBladeTrap.s:subid00-03"),
                0x16 => ("beamos", 0, 0x1f,
                    new[] { 5, 40, 20, 0x29 },
                    "beamos.s:@updateAngle/@checkFireBeam/@state9; PART_BEAM"),
                0x13 => ("spark", 0x28, 0x1f,
                    new[] { 0x28, 0x08 },
                    "spark.s:state_uninitialized/state8/state9/stateA"),
                0x2f => ("thwomp", 0, 0x1f,
                    new[] { 0x14, 0x29, 2, 16, 60, 1, 32 },
                    "thwomp.s:thwomp_state8/9/A/B"),
                0x2e => ("thwimp", 0, 0x1f,
                    new[] { 0x0a, 0x15, 3, 12, 45, 1, 24 },
                    "thwimp.s:@state8/9/A/B/C"),
                0x29 => ("podoboo", 0, 0x1f,
                    new[] { 0x30, -0x440, 0x1c, 0x10, 0x50 },
                    "podoboo.s:podoboo_state8/9/A/B; podoboo_beginMovingUp"),
                0x2d => ("podobooTower", 0, 0x1f,
                    new[] { 60, 150, 180, 180, 0x31, 150 },
                    "podobooTower.s:@state8-@stateD; PART_GOPONGA_PROJECTILE"),
                0x14 => ("shieldBeetle", 0x14, 0x3f,
                    new[] { 0x14, 0x28, 0x20, 0x28 },
                    "spikedBeetle.s; enemyData.s collision mode; swordEnemy shield contract"),
                0x1c => ("shieldBeetle", 0x14, 0x3f,
                    new[] { 0x14, 0x28, 0x20, 0x28 },
                    "ironMask.s; enemyData.s collision mode; swordEnemy shield contract"),
                0x5f => ("shieldBeetle", 0x14, 0x3f,
                    new[] { 0x14, 0x28, 0x20, 0x28 },
                    "hardhatBeetle.s; enemyData.s collision mode; swordEnemy shield contract"),
                0x08 => ("water", 0x14, 0x3f,
                    new[] { 0x80, 0x20, 0x19 },
                    "riverZora.s; enemyData.s; PART_ZORA_FIRE"),
                0x0d => ("lynel", 0x14, 0x3f,
                    new[] { 0x60, 0x50, 0x1b },
                    "lynel.s; PART_LYNEL_BEAM"),
                0x12 => ("chaser", 0x14, 0x3f,
                    new[] { 0x50, 0x20, 0x1e },
                    "gibdo.s; enemyData.s"),
                0x15 => ("flyerChaser", 0x1e, 0x3f,
                    new[] { 0x60, 0x20, 0x18 },
                    "bubble.s; enemyData.s"),
                0x17 => ("flyerChaser", 0x1e, 0x3f,
                    new[] { 0x60, 0x20, 0x18 },
                    "ghini.s; enemyData.s"),
                0x18 => ("staticDamage", 0, 0x3f,
                    new[] { 0x18, 0x20 },
                    "buzzBlob.s; enemyData.s"),
                0x19 => ("flyerChaser", 0x28, 0x3f,
                    new[] { 0x60, 0x20, 0x18 },
                    "whisp.s; enemyData.s"),
                0x1a => ("chaser", 0x14, 0x3f,
                    new[] { 0x40, 0x20, 0x1e },
                    "sandCrab.s; enemyData.s"),
                0x1b => ("burrower", 0x14, 0x3f,
                    new[] { 0x40, 0x30, 0x20 },
                    "spinyBeetle.s; enemyData.s"),
                0x1d => ("armos", 0x14, 0x3f,
                    new[] { 0x30, 0x28, 0x20 },
                    "armos.s; enemyData.s"),
                0x1e => ("stationaryShooter", 0, 0x3f,
                    new[] { 0x60, 0x1a, 0xc0, 0x20 },
                    "piranha.s; PART_ENEMY_ARROW"),
                0x20 => ("darknut", 0x14, 0x3f,
                    new[] { 0x1e, 0x28, 0x50, 0x60, 0x14, 0x10, 0x0c },
                    "maskedMoblin.s; swordEnemies.s"),
                0x21 => ("shooter", 0x14, 0x3f,
                    new[] { 0x40, 0x1a, 0xc0, 0x20 },
                    "arrowDarknut.s; PART_ENEMY_ARROW"),
                0x22 => ("shooter", 0x14, 0x3f,
                    new[] { 0x40, 0x1c, 0xc0, 0x20 },
                    "moblinsAndShroudedStalfos.s; PART_STALFOS_BONE"),
                0x24 => ("likeLike", 0x0f, 0x3f,
                    new[] { 0x30, 0x40, 0x18 },
                    "likeLike.s; enemyData.s"),
                0x25 => ("stationaryShooter", 0, 0x3f,
                    new[] { 0x60, 0x31, 0xc0, 0x20 },
                    "gopongaFlower.s; PART_GOPONGA_PROJECTILE"),
                0x27 => ("stationaryShooter", 0, 0x3f,
                    new[] { 0x50, 0x1e, 0xc0, 0x20 },
                    "dekuScrub.s; PART_DEKU_SCRUB_PROJECTILE"),
                0x28 => ("wallmaster", 0x14, 0x3f,
                    new[] { 0x40, 0x80, 0x18 },
                    "wallmaster.s; enemyData.s"),
                0x2c => ("water", 0x14, 0x3f,
                    new[] { 0x80, 0x20, 0x19 },
                    "cheepCheep.s; enemyData.s"),
                0x3c => ("water", 0x14, 0x3f,
                    new[] { 0x80, 0x20, 0x19 },
                    "bari.s; enemyData.s"),
                0x3d => ("darknut", 0x14, 0x3f,
                    new[] { 0x1e, 0x28, 0x50, 0x60, 0x14, 0x10, 0x0c },
                    "swordEnemies.s:enemyCode3d"),
                0x3f => ("flyerChaser", 0x1e, 0x3f,
                    new[] { 0x60, 0x20, 0x18 },
                    "giantGhini.s child; enemyData.s"),
                0x42 => ("flyerChaser", 0x1e, 0x3f,
                    new[] { 0x60, 0x20, 0x18 },
                    "shadowHag.s bug; enemyData.s"),
                0x47 => ("zol", 0x14, 0x3f,
                    new[] { 0x30, 4, 40, 0x18, 0x10, 0x18, 0x20, 0x18, 18,
                        0x14, 0x1e, 0x14, 0x28, 0x200, 0x28 },
                    "colorChangingGel.s; zol.s"),
                0x54 => ("chaser", 0x14, 0x3f,
                    new[] { 0x50, 0x20, 0x1e },
                    "ambiGuard.s; enemyData.s"),
                0x55 => ("candle", 0, 0x3f,
                    new[] { 0x40, 0x20, 0x18 },
                    "candle.s; PART_FIRE"),
                0x56 => ("chaser", 0x14, 0x3f,
                    new[] { 0x50, 0x20, 0x1e },
                    "kingMoblinMinion.s; enemyData.s"),
                0x64 => ("darknut", 0x14, 0x3f,
                    new[] { 0x1e, 0x28, 0x50, 0x60, 0x14, 0x10, 0x0c },
                    "linkMimic.s; swordEnemies.s"),
                0x01 or 0x02 or 0x03 or 0x04 or 0x05 or 0x06 or 0x07 =>
                    ("bossGeneric", 0x14, 0x3f,
                    new[] { 0x14, 0x40, 0x1f, 0xc0 },
                    "commonBossCode.s; boss definition; per-boss attack script pending"),
                0x70 or 0x71 or 0x72 or 0x73 or 0x74 or 0x76 or 0x77 or 0x78 or
                0x79 or 0x7a or 0x7b or 0x7c or 0x7d or 0x7e or 0x7f =>
                    ("bossGeneric", 0x14, 0x3f,
                    new[] { 0x14, 0x40, 0x1f, 0xc0 },
                    "commonBossCode.s; boss definition; per-boss attack script pending"),
                _ => ("wander", 0x14, 0, Array.Empty<int>(),
                    "fallback brain; species port pending"),
            };

            var dropByte = drops.EnemyDrop.TryGetValue(stat.Id, out var value) ? value : 0xff;
            result.Add(new Behavior(stat.Id, stat.SubId, family, stat.CollisionMode,
                speed, mask, parameters.Append(dropByte).ToArray(),
                $"{source}; enemyData.s; treasureAndDrops.s:itemDropTables"));
        }
        return result;
    }

    private static void WriteBehaviors(string path, IReadOnlyList<Behavior> rows)
    {
        var builder = new StringBuilder();
        builder.Append("id\tsubid\tfamily\tcollision_mode\tspeed\tcounter_mask\tdrop_byte\tparams\tsource\n");
        foreach (var row in rows)
            builder.Append($"0x{row.Id:x2}\t0x{row.SubId:x2}\t{row.Family}\t")
                .Append($"{row.CollisionMode}\t{row.Speed}\t{row.CounterMask}\t0x{row.Params[^1]:x2}\t")
                .Append(string.Join(',', row.Params[..^1]))
                .Append('\t').Append(row.Source).Append('\n');
        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
    }

    private static DropTables ParseDrops(OracleRepo repo)
    {
        var path = Path.Combine(repo.Root, "code/treasureAndDrops.s");
        if (!File.Exists(path))
            throw new FileNotFoundException($"drop table source missing: {path}");

        var enemyDrops = new Dictionary<int, int>();
        var probabilities = new Dictionary<int, int[]>();
        var sets = new Dictionary<int, int[]>();

        var lines = File.ReadAllLines(path);
        var inDropTable = false;
        var dropValues = new List<int>();
        for (var i = 0; i < lines.Length; i++)
        {
            var line = StripComment(lines[i]).Trim();
            if (line.StartsWith("itemDropTables:", StringComparison.Ordinal))
            {
                inDropTable = true;
                continue;
            }
            if (inDropTable)
            {
                if (line.StartsWith(".else", StringComparison.Ordinal) ||
                    line.StartsWith("itemDropSetE:", StringComparison.Ordinal))
                    break;
                foreach (var value in HexBytes(line))
                    dropValues.Add(value);
            }
        }
        for (var index = 0; index < Math.Min(0x90, dropValues.Count); index++)
            enemyDrops[index] = dropValues[index];

        var current = "";
        foreach (var raw in lines)
        {
            var line = StripComment(raw).Trim();
            if (line.Length == 0)
                continue;
            var label = Regex.Match(line, @"^(?<name>@probability[0-9a-fA-F]|itemDropSet[0-9a-fA-F]):$");
            if (label.Success)
            {
                current = label.Groups["name"].Value;
                if (current.StartsWith("@probability", StringComparison.Ordinal))
                    probabilities.TryAdd(
                        int.Parse(current[^1..], NumberStyles.HexNumber), Array.Empty<int>());
                else
                    sets.TryAdd(
                        int.Parse(current[^1..], NumberStyles.HexNumber), Array.Empty<int>());
                continue;
            }
            if (current.Length == 0)
                continue;
            if (!line.StartsWith(".db", StringComparison.Ordinal))
            {
                if (line.StartsWith("@", StringComparison.Ordinal) ||
                    line.StartsWith("itemDrop", StringComparison.Ordinal) ||
                    line.StartsWith(".ifdef", StringComparison.Ordinal) ||
                    line.StartsWith(".endif", StringComparison.Ordinal))
                    current = "";
                continue;
            }
            var values = HexBytes(line).ToArray();
            if (current.StartsWith("@probability", StringComparison.Ordinal))
            {
                var index = int.Parse(current[^1..], NumberStyles.HexNumber);
                probabilities[index] = probabilities.TryGetValue(index, out var existing)
                    ? existing.Concat(values).ToArray()
                    : values;
            }
            else
            {
                var index = int.Parse(current[^1..], NumberStyles.HexNumber);
                sets[index] = sets.TryGetValue(index, out var existing)
                    ? existing.Concat(values).ToArray()
                    : values;
            }
        }

        // @probability0 and @probability1 share the same eight bytes.
        for (var index = 0; index < 8; index++)
            if (probabilities.TryGetValue(index, out var values) && values.Length == 0)
                for (var next = index + 1; next < 8; next++)
                    if (probabilities.TryGetValue(next, out var inherited) && inherited.Length > 0)
                    {
                        probabilities[index] = inherited;
                        break;
                    }

        return new DropTables(enemyDrops, probabilities, sets);
    }

    private static void WriteDrops(string path, DropTables drops)
    {
        var builder = new StringBuilder();
        builder.Append("kind\tindex\tvalues\tsource\n");
        foreach (var pair in drops.EnemyDrop.OrderBy(pair => pair.Key))
            builder.Append($"enemy\t0x{pair.Key:x2}\t0x{pair.Value:x2}\t")
                .Append("code/treasureAndDrops.s:itemDropTables\n");
        foreach (var pair in drops.Probabilities.OrderBy(pair => pair.Key))
            builder.Append($"probability\t{pair.Key}\t")
                .Append(string.Join(',', pair.Value.Select(value => value.ToString(CultureInfo.InvariantCulture))))
                .Append("\tcode/treasureAndDrops.s:itemDropProbabilityTable\n");
        foreach (var pair in drops.Sets.OrderBy(pair => pair.Key))
            builder.Append($"set\t{pair.Key}\t")
                .Append(string.Join(',', pair.Value.Select(value => value.ToString(CultureInfo.InvariantCulture))))
                .Append("\tcode/treasureAndDrops.s:itemDropSetTable\n");
        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
    }

    private static int WriteCollisionTable(OracleRepo repo, string path)
    {
        var source = Path.Combine(repo.DataDir, "objectCollisionTable.s");
        if (!File.Exists(source))
            throw new FileNotFoundException($"collision table missing: {source}");

        var values = new List<int>();
        var inTable = false;
        foreach (var raw in File.ReadLines(source))
        {
            var line = StripComment(raw).Trim();
            if (line.StartsWith("objectCollisionTable:", StringComparison.Ordinal))
            {
                inTable = true;
                continue;
            }
            if (!inTable)
                continue;
            if (!line.StartsWith(".db", StringComparison.Ordinal))
                continue;
            values.AddRange(HexBytes(line));
            if (values.Count >= 0x60 * 0x20)
                break;
        }

        var builder = new StringBuilder();
        builder.Append("mode\titem\teffect\tsource\n");
        for (var mode = 0; mode < 0x60; mode++)
            for (var item = 0; item < 0x20; item++)
            {
                var index = mode * 0x20 + item;
                if (index >= values.Count)
                    break;
                builder.Append($"{mode}\t{item}\t0x{values[index]:x2}\t")
                    .Append($"data/{repo.Game}/objectCollisionTable.s:{mode:x2}:{item:x2}\n");
            }
        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
        return Math.Min(values.Count, 0x60 * 0x20);
    }

    private static int WriteSpawnTiles(OracleRepo repo, string path)
    {
        var source = Path.Combine(repo.DataDir,
            "tile_properties/enemyUnspawnableTiles.s");
        if (!File.Exists(source))
            throw new FileNotFoundException($"spawn tile table missing: {source}");

        var labels = new[] { "overworld", "indoors", "dungeons", "sidescrolling",
            "underwater", "five" };
        var byLabel = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var current = "";
        foreach (var raw in File.ReadLines(source))
        {
            var line = StripComment(raw).Trim();
            var label = Regex.Match(line, @"^@(?<name>[A-Za-z0-9_]+):$");
            if (label.Success)
            {
                current = label.Groups["name"].Value;
                byLabel.TryAdd(current, new List<int>());
                continue;
            }
            if (current.Length == 0 || !line.StartsWith(".db", StringComparison.Ordinal))
                continue;
            var tile = HexBytes(line).FirstOrDefault();
            if (tile != 0)
                byLabel[current].Add(tile);
        }

        // The native table aliases overworld/underwater and
        // indoors/dungeons/five; the source expresses this by adjacent labels.
        string[] aliases = { "overworld", "underwater", "indoors", "dungeons", "five" };
        foreach (var name in aliases)
        {
            if (byLabel.TryGetValue(name, out var values) && values.Count > 0)
                continue;
            for (var next = Array.IndexOf(aliases, name) + 1; next < aliases.Length; next++)
            {
                if (byLabel.TryGetValue(aliases[next], out var inherited) && inherited.Count > 0)
                {
                    byLabel[name] = inherited;
                    break;
                }
            }
        }

        var rows = new List<(int Mode, int Tile)>();
        foreach (var (mode, tile) in byLabel.SelectMany(pair =>
                     pair.Value.Select(tile => (Mode: Array.IndexOf(labels, pair.Key), Tile: tile))))
            if (mode >= 0)
                rows.Add((mode, tile));

        var builder = new StringBuilder();
        builder.Append("mode\ttile\tsource\n");
        foreach (var (mode, tile) in rows.OrderBy(value => value.Mode)
                     .ThenBy(value => value.Tile))
            builder.Append($"{mode}\t0x{tile:x2}\t")
                .Append($"data/{repo.Game}/tile_properties/enemyUnspawnableTiles.s\n");
        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
        return rows.Count;
    }

    private static int WriteBossRewards(OracleRepo repo, string path)
    {
        // The eight Ages dungeon essences follow the dungeon/boss order. The
        // final Veran forms and the optional minibosses only grant the heart
        // container; this table is the single runtime source for both.
        var rows = new (int Id, string Kind, int Essence)[]
        {
            (0x78, "heart+essence", 0), // Pumpkin Head
            (0x79, "heart+essence", 1), // Head Thwomp
            (0x7a, "heart+essence", 2), // Shadow Hag
            (0x7b, "heart+essence", 3), // Eyesoar
            (0x7c, "heart+essence", 4), // Smog
            (0x7d, "heart+essence", 5), // Octogon
            (0x7e, "heart+essence", 6), // Plasmarine
            (0x05, "heart+essence", 7), // Ramrock arms
            (0x07, "heart+essence", 7), // Ramrock
            (0x02, "heart", -1),        // Veran final form
            (0x06, "heart", -1),        // Veran fairy
            (0x61, "heart", -1),        // Veran possession
            (0x70, "heart", -1),        // Giant Ghini
            (0x71, "heart", -1),        // Swoop
            (0x72, "heart", -1),        // Subterror
            (0x73, "heart", -1),        // Armos Warrior
            (0x74, "heart", -1),        // Smasher
            (0x76, "heart", -1),        // Angler Fish
            (0x77, "heart", -1),        // Blue Stalfos
            (0x7f, "heart", -1),        // King Moblin
        };

        var builder = new StringBuilder();
        builder.Append("id\tkind\tessence_index\tsource\n");
        foreach (var row in rows)
            builder.Append($"0x{row.Id:x2}\t{row.Kind}\t{row.Essence}\t")
                .Append("commonBossCode.s; dungeon boss order\n");
        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
        return rows.Length;
    }

    private static int WritePartBehaviors(OracleRepo repo, string path,
        EnemyStatsTable stats)
    {
        var builder = new StringBuilder();
        builder.Append("id\twall_mode\tanimation_mode\tshadow\tlifetime\tspeed\tdamage\tsource\n");
        var rows = 0;
        foreach (var part in stats.AllParts.OrderBy(value => value.Id))
        {
            // Native part code owns these three contracts. Defaults are the
            // common "delete on solid, fixed animation, no shadow" path.
            var wallMode = "delete";
            var animationMode = "fixed";
            var shadow = 0;
            var lifetime = 180;
            var speed = Math.Max(0, part.Speed);
            var source = part.Source;
            switch (part.Id)
            {
                case 0x18:
                    // octorokProjectile.s: state1 deletes on solid collision;
                    // state0 leaves the animation at index 0.
                    speed = 0x50;
                    source = "partData.s:$18; octorokProjectile.s:@state0/@state1";
                    break;
                case 0x1a:
                    // enemyArrow.s: state0 derives the animation from angle.
                    animationMode = "angle";
                    speed = 0x50;
                    source = "partData.s:$1a; enemyArrow.s:@state0";
                    break;
                case 0x21:
                    // moblinBoomerang.s: state1 enters its return state on
                    // simple collision instead of deleting.
                    wallMode = "return";
                    speed = 0x50;
                    source = "partData.s:$21; moblinBoomerang.s:@state1";
                    break;
                case 0x1c:
                    // stalfosBone.s: the bone is a normal moving part and
                    // deletes on tile collision.
                    speed = 0x28;
                    source = "partData.s:$1c; stalfosBone.s:@state0/@state1";
                    break;
                case 0x1f:
                    // wizzrobeProjectile.s: normal moving part, deletes on
                    // tile collision or screen boundary.
                    animationMode = "angle";
                    speed = 0x28;
                    source = "partData.s:$1f; wizzrobeProjectile.s:partCode1f";
                    break;
                case 0x20:
                    // fire.s: stationary fire left by a fire keese.
                    speed = 1;
                    lifetime = 180;
                    source = "partData.s:$20; fire.s:partCode20";
                    break;
                case 0x29:
                    // beam.s: the beam uses its eight angle animations and
                    // moves at $50 scaled speed.
                    animationMode = "angle8";
                    speed = 0x50;
                    source = "partData.s:$29; beam.s:partCode29/@table_5737";
                    break;
                case 0x31:
                    // Goponga projectile: normal moving part, deletes on tile
                    // collision.
                    animationMode = "angle";
                    speed = 0x28;
                    source = "partData.s:$31; gopongaProjectile.s";
                    break;
            }
            builder.Append($"0x{part.Id:x2}\t{wallMode}\t{animationMode}\t{shadow}\t")
                .Append($"{lifetime}\t{speed}\t{Math.Max(1, part.Damage)}\t{source}\n");
            rows++;
        }
        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
        return rows;
    }

    private static string StripComment(string line)
    {
        var index = line.IndexOf(';');
        return index < 0 ? line : line[..index];
    }

    private static IEnumerable<int> HexBytes(string line)
    {
        foreach (Match match in Regex.Matches(line, @"\$([0-9a-fA-F]{1,2})"))
            yield return int.Parse(match.Groups[1].Value, NumberStyles.HexNumber);
    }

    private sealed record DropTables(
        Dictionary<int, int> EnemyDrop,
        Dictionary<int, int[]> Probabilities,
        Dictionary<int, int[]> Sets)
    {
        public int Rows => EnemyDrop.Count + Probabilities.Count + Sets.Count;
    }
}
