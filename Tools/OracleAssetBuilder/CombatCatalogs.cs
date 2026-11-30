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
