using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Oracles.Tools.AssetBuilder;

/// <summary>
/// Direct, self-contained enemy catalog: reads enemyData/extraEnemyData,
/// objectGfxHeaders, enemyAnimations and enemyCodeTable from oracles-disasm.
/// No ooa-godot pack or PowerShell importer is required.
/// </summary>
public static class EnemyCatalog
{
    private static readonly Regex CodeRegex = new(
        @"\.dw\s+[A-Za-z0-9_.]*enemyCode(?<id>[0-9a-fA-F]{2})\s*;\s*0x(?<opcode>[0-9a-fA-F]{2})",
        RegexOptions.Compiled);
    private static readonly Regex NameRegex = new(
        @"\.define\s+ENEMY_(?<name>[A-Z0-9_]+)\s+\$(?<id>[0-9a-fA-F]{2})",
        RegexOptions.Compiled);

    public static int Build(OracleRepo repo, string mapsOutDir)
    {
        var handlers = ReadHandlers(Path.Combine(repo.Root, "data", "enemyCodeTable.s"));
        var names = ReadNames(Path.Combine(repo.Root, "constants", "common", "enemies.s"));
        var sprites = new InteractionSprites(repo);
        var stats = new EnemyStatsTable(repo);

        var path = Path.Combine(mapsOutDir, "Audit", $"oracle_{repo.Game}_enemy_catalog.tsv");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var builder = new StringBuilder();
        builder.Append("id\tsubid\thandler\tclassification\thealth\tdamage_quarters\t")
            .Append("radius_y\tradius_x\ttile_base\tpalette\tsprite\tanimation_count\t")
            .Append("definition_source\tregistry_source\n");

        var rows = 0;
        for (var id = 0; id <= 0x7f; id++)
        {
            var subidCount = stats.SubidCount(id);
            for (var subid = 0; subid < subidCount; subid++)
            {
                if (!stats.TryGet(id, subid, out var stat) ||
                    !sprites.TryGetEnemyGraphicsInfo(id, subid, out var graphics, out var sprite))
                    continue;
                var classification = id <= 0x07 || id >= 0x68 ? "boss" : "enemy";
                var handler = handlers.TryGetValue(id, out var code) ? code : $"enemyCode{id:x2}";
                var animationCount = sprites.EnemyAnimationCount(id);
                if (animationCount == 0)
                    continue;
                builder.Append($"0x{id:x2}\t0x{subid:x2}\t{handler}\t{classification}\t")
                    .Append($"{stat.Health}\t{stat.Damage}\t{stat.RadiusY}\t{stat.RadiusX}\t")
                    .Append($"{graphics.TileBase}\t{graphics.Palette}\t{sprite}\t{animationCount}\t")
                    .Append($"data/{repo.Game}/enemyData.s\tdata/enemyCodeTable.s\n");
                rows++;
            }
        }

        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
        var manifest = new
        {
            tool = "OracleAssetBuilder",
            format = 1,
            entry = "enemy_catalog",
            game = repo.Game,
            rows,
            inputs = new[]
            {
                Hash(repo, Path.Combine(repo.DataDir, "enemyData.s")),
                Hash(repo, Path.Combine(repo.Root, "data", "enemyCodeTable.s")),
                Hash(repo, Path.Combine(repo.DataDir, "objectGfxHeaders.s")),
                Hash(repo, Path.Combine(repo.DataDir, "enemyAnimations.s")),
            },
            outputs = new[] { Hash(repo, path) },
        };
        File.WriteAllText(Path.ChangeExtension(path, ".manifest.json"),
            JsonSerializer.Serialize(manifest,
                new JsonSerializerOptions { WriteIndented = true }) + "\n", new UTF8Encoding(false));
        return rows;
    }

    private static Dictionary<int, string> ReadHandlers(string path)
    {
        var result = new Dictionary<int, string>();
        foreach (var raw in File.ReadLines(path))
        {
            var match = CodeRegex.Match(raw.Trim());
            if (!match.Success)
                continue;
            var id = ParseHex(match.Groups["opcode"].Value);
            var handler = match.Value;
            var dot = handler.IndexOf("enemyCode", StringComparison.Ordinal);
            if (dot >= 0)
                handler = handler[dot..].Trim();
            var comment = handler.IndexOf(';');
            if (comment >= 0)
                handler = handler[..comment].Trim();
            result.TryAdd(id, handler);
        }
        if (result.Count == 0)
            throw new InvalidDataException($"{path}: no enemy code handlers found.");
        return result;
    }

    private static Dictionary<int, string> ReadNames(string path)
    {
        var result = new Dictionary<int, string>();
        foreach (var raw in File.ReadLines(path))
        {
            var match = NameRegex.Match(raw.Trim());
            if (!match.Success)
                continue;
            result.TryAdd(ParseHex(match.Groups["id"].Value), match.Groups["name"].Value);
        }
        return result;
    }

    private static int ParseHex(string value) =>
        int.Parse(value.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    private static object Hash(OracleRepo repo, string path) => new
    {
        path = Path.GetRelativePath(repo.Root, path).Replace('\\', '/'),
        sha256 = File.Exists(path) ? OracleRepo.Sha256(path) : "",
    };
}
