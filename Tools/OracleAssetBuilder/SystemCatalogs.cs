using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Oracles.Tools.AssetBuilder;

/// <summary>
/// Direct system catalogs that are small enough to extract from
/// oracles-disasm without an intermediate pack: item definitions and the
/// seed-tree refill locations. Larger systems (rings, harp, save) get their
/// own direct extractors when their blocks start.
/// </summary>
public static class ItemCatalog
{
    private static readonly Regex RowRegex = new(
        @"^\.db\s+\$(?<gfx>[0-9a-fA-F]{2})\s+\$(?<tile>[0-9a-fA-F]{2})\s+" +
        @"\$(?<flags>[0-9a-fA-F]{2})\s*;\s*\$(?<id>[0-9a-fA-F]{2})\s*:\s*(?<name>\S+)",
        RegexOptions.Compiled);
    private static readonly Regex NameRegex = new(
        @"\.define\s+ITEM_(?<name>[A-Z0-9_]+)\s+\$(?<id>[0-9a-fA-F]{2})",
        RegexOptions.Compiled);

    public static (string Path, int Rows) Build(OracleRepo repo, string mapsOutDir)
    {
        var path = Path.Combine(repo.DataDir, "itemData.s");
        if (!File.Exists(path))
            throw new FileNotFoundException($"itemData.s not found: {path}");
        var names = new Dictionary<int, string>();
        var namesPath = Path.Combine(repo.Root, "constants", "common", "items.s");
        if (File.Exists(namesPath))
            foreach (var raw in File.ReadLines(namesPath))
            {
                var match = NameRegex.Match(raw.Trim());
                if (match.Success)
                    names.TryAdd(ParseHex(match.Groups["id"].Value),
                        match.Groups["name"].Value);
            }

        var directory = Path.Combine(mapsOutDir, "Items");
        Directory.CreateDirectory(directory);
        var output = Path.Combine(directory, $"oracle_{repo.Game}_items.tsv");
        var builder = new StringBuilder();
        builder.Append("id\tgfx\ttile_base\tpalette\tname\tsource\n");
        var rows = 0;
        var lineNumber = 0;
        foreach (var raw in File.ReadLines(path))
        {
            lineNumber++;
            var match = RowRegex.Match(raw.Trim());
            if (!match.Success)
                continue;
            var id = ParseHex(match.Groups["id"].Value);
            var name = names.TryGetValue(id, out var known) ? known : match.Groups["name"].Value;
            builder.Append($"0x{id:x2}\t0x{ParseHex(match.Groups["gfx"].Value):x2}\t")
                .Append($"{ParseHex(match.Groups["tile"].Value)}\t")
                .Append($"{ParseHex(match.Groups["flags"].Value) & 0x07}\t{name}\t")
                .Append($"data/{repo.Game}/itemData.s:{lineNumber}\n");
            rows++;
        }
        File.WriteAllText(output, builder.ToString(), new UTF8Encoding(false));
        WriteManifest(repo, output, "items", rows, new[] { path });
        return (output, rows);
    }

    private static int ParseHex(string value) =>
        int.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    internal static void WriteManifest(OracleRepo repo, string output, string entry,
        int rows, IReadOnlyList<string> inputs)
    {
        var manifest = new
        {
            tool = "OracleAssetBuilder",
            format = 1,
            entry,
            game = repo.Game,
            rows,
            inputs = inputs.Select(path => new
            {
                path = Path.GetRelativePath(repo.Root, path).Replace('\\', '/'),
                sha256 = OracleRepo.Sha256(path),
            }).ToArray(),
            outputs = new[] { new
            {
                path = Path.GetRelativePath(Environment.CurrentDirectory, output).Replace('\\', '/'),
                sha256 = OracleRepo.Sha256(output),
            }},
        };
        File.WriteAllText(Path.ChangeExtension(output, ".manifest.json"),
            JsonSerializer.Serialize(manifest,
                new JsonSerializerOptions { WriteIndented = true }) + "\n", new UTF8Encoding(false));
    }
}

public static class SeedCatalog
{
    private static readonly Regex RowRegex = new(
        @"m_TreeRefillData\s+\$(?<room>[0-9a-fA-F]{3})", RegexOptions.Compiled);

    public static (string Path, int Rows) Build(OracleRepo repo, string mapsOutDir)
    {
        var path = Path.Combine(repo.DataDir, "seedTreeRefillData.s");
        if (!File.Exists(path))
            throw new FileNotFoundException($"seedTreeRefillData.s not found: {path}");
        var directory = Path.Combine(mapsOutDir, "Systems");
        Directory.CreateDirectory(directory);
        var output = Path.Combine(directory, $"oracle_{repo.Game}_seed_trees.tsv");
        var builder = new StringBuilder();
        builder.Append("group\troom\tsource\n");
        var rows = 0;
        var lineNumber = 0;
        foreach (var raw in File.ReadLines(path))
        {
            lineNumber++;
            var match = RowRegex.Match(raw.Trim());
            if (!match.Success)
                continue;
            var value = int.Parse(match.Groups["room"].Value,
                NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            builder.Append($"{value >> 8}\t0x{value & 0xff:x2}\t")
                .Append($"data/{repo.Game}/seedTreeRefillData.s:{lineNumber}\n");
            rows++;
        }
        File.WriteAllText(output, builder.ToString(), new UTF8Encoding(false));
        ItemCatalog.WriteManifest(repo, output, "seed_trees", rows, new[] { path });
        return (output, rows);
    }
}
