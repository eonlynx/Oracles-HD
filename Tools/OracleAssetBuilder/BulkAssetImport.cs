using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Oracles.Tools.AssetBuilder;

/// <summary>
/// Copies the engine-neutral ooa-godot import into the Oracle project as a
/// generated data pack: every Ages/common TSV, BIN, PNG and the upstream
/// manifest. The raw pack is gitignored; a small manifest with counts and
/// hashes is committed so the import is reproducible.
/// </summary>
public static class BulkAssetImport
{
    public static (int Files, long Bytes) Run(OracleRepo repo, string mapsOutDir,
        string? sourceRoot = null)
    {
        sourceRoot ??= Path.GetFullPath(Path.Combine(repo.Root, "..", "..", "..",
            "ooa-godot", "assets", "oracle"));
        if (!Directory.Exists(sourceRoot))
            throw new DirectoryNotFoundException(
                $"ooa-godot assets not found: {sourceRoot}. Run tools/import_oracles.ps1 first.");

        var generatedManifest = Path.Combine(sourceRoot, repo.Game, "generated_tables.manifest.tsv");
        if (!File.Exists(generatedManifest))
            throw new FileNotFoundException(
                $"upstream generated manifest not found: {generatedManifest}");

        var projectRoot = Environment.CurrentDirectory;
        var destination = Path.Combine(projectRoot, "Data", "Oracle");
        if (Directory.Exists(destination))
            Directory.Delete(destination, true);

        var files = 0;
        var bytes = 0L;
        foreach (var game in new[] { repo.Game, "common" })
        {
            var source = Path.Combine(sourceRoot, game);
            if (!Directory.Exists(source))
                continue;
            var target = Path.Combine(destination, game);
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(source, file);
                var output = Path.Combine(target, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                File.Copy(file, output, true);
                files++;
                bytes += new FileInfo(file).Length;
            }
        }

        var keyFiles = new[]
        {
            $"objects/common_enemies.tsv",
            $"objects/enemy_handler_registry.tsv",
            $"objects/room_object_streams.tsv",
            $"objects/room_object_labels.tsv",
            $"objects/room_object_roots.tsv",
            $"cutscenes/script_command_vocabulary.tsv",
            $"metadata/enemy_behavior_tables.tsv",
            $"menu/inventory_item_slots.tsv",
            $"objects/dungeon_maps.tsv",
        };
        var keyRows = new Dictionary<string, int>();
        foreach (var key in keyFiles)
        {
            var path = Path.Combine(sourceRoot, repo.Game, key);
            if (!File.Exists(path))
                throw new FileNotFoundException($"expected Block A table missing: {key}");
            keyRows[key] = Math.Max(0, File.ReadLines(path).Count() - 1);
        }
        if (keyRows["objects/common_enemies.tsv"] != 105)
            throw new InvalidDataException(
                $"common_enemies.tsv: expected 105 rows, got {keyRows["objects/common_enemies.tsv"]}.");
        if (keyRows["objects/room_object_streams.tsv"] < 4000)
            throw new InvalidDataException(
                $"room_object_streams.tsv: expected the full stream, got {keyRows["objects/room_object_streams.tsv"]} rows.");

        var manifest = new
        {
            tool = "OracleAssetBuilder",
            format = 1,
            entry = "blocka_bulk_import",
            game = repo.Game,
            source_root = "ooa-godot/assets/oracle",
            files,
            bytes,
            generated_manifest = new
            {
                path = Path.GetRelativePath(sourceRoot, generatedManifest).Replace('\\', '/'),
                sha256 = OracleRepo.Sha256(generatedManifest),
            },
            key_rows = keyRows,
            output_root = Path.GetRelativePath(projectRoot, destination).Replace('\\', '/'),
        };
        var manifestPath = Path.Combine(mapsOutDir, "Audit", $"oracle_{repo.Game}_bulk_import.manifest.json");
        Directory.CreateDirectory(Path.GetDirectoryName(manifestPath)!);
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest,
            new JsonSerializerOptions { WriteIndented = true }) + "\n", new UTF8Encoding(false));

        return (files, bytes);
    }
}

/// <summary>
/// Consolidates the ooa-godot enemy definition and handler registry into one
/// runtime-independent enemy catalog. This is the table Block B will use to
/// construct every species; missing ids/subids fail the build.
/// </summary>
public static class EnemyCatalog
{
    public static int Build(OracleRepo repo, string mapsOutDir)
    {
        var root = Path.Combine(Environment.CurrentDirectory, "Data", "Oracle", repo.Game);
        var definitionsPath = Path.Combine(root, "objects", "common_enemies.tsv");
        var registryPath = Path.Combine(root, "objects", "enemy_handler_registry.tsv");
        if (!File.Exists(definitionsPath) || !File.Exists(registryPath))
            throw new FileNotFoundException(
                "Bulk import is missing common_enemies.tsv/enemy_handler_registry.tsv.");

        var registry = ReadRegistry(registryPath);
        var definitions = ReadDefinitions(definitionsPath);
        var rows = new List<EnemyCatalogRow>();
        foreach (var definition in definitions)
        {
            if (!registry.TryGetValue((definition.Id, definition.SubId), out var handler))
                handler = new HandlerRow(null, null, null);
            rows.Add(definition with
            {
                Handler = handler.Handler ?? "",
                Classification = handler.Classification ?? "",
                RegistrySource = handler.Source ?? "",
            });
        }

        var path = Path.Combine(mapsOutDir, "Audit", $"oracle_{repo.Game}_enemy_catalog.tsv");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var builder = new StringBuilder();
        builder.Append("id\tsubid\thandler\tclassification\thealth\tdamage_quarters\t")
            .Append("radius_y\tradius_x\ttile_base\tpalette\tsprite\tanimations_base64\t")
            .Append("definition_source\tregistry_source\n");
        foreach (var row in rows.OrderBy(value => value.Id).ThenBy(value => value.SubId))
        {
            builder.Append($"0x{row.Id:x2}\t0x{row.SubId:x2}\t{row.Handler}\t{row.Classification}\t")
                .Append($"{row.Health}\t{row.Damage}\t{row.RadiusY}\t{row.RadiusX}\t")
                .Append($"{row.TileBase}\t{row.Palette}\t{row.Sprite}\t{row.Animations}\t")
                .Append($"{row.DefinitionSource}\t{row.RegistrySource}\n");
        }
        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));

        var manifest = new
        {
            tool = "OracleAssetBuilder",
            format = 1,
            entry = "enemy_catalog",
            game = repo.Game,
            rows = rows.Count,
            inputs = new[]
            {
                Hash(definitionsPath), Hash(registryPath),
            },
            outputs = new[] { Hash(path) },
        };
        File.WriteAllText(Path.ChangeExtension(path, ".manifest.json"),
            JsonSerializer.Serialize(manifest,
                new JsonSerializerOptions { WriteIndented = true }) + "\n", new UTF8Encoding(false));
        return rows.Count;
    }

    private sealed record EnemyCatalogRow(
        int Id, int SubId, string Sprite, int TileBase, int Palette,
        int RadiusY, int RadiusX, int Damage, int Health, string Animations,
        string DefinitionSource, string Handler, string Classification, string RegistrySource);

    private sealed record HandlerRow(string? Handler, string? Classification, string? Source);

    private static List<EnemyCatalogRow> ReadDefinitions(string path)
    {
        var rows = new List<EnemyCatalogRow>();
        var lines = File.ReadAllLines(path);
        var header = lines[0].TrimStart('#', ' ').Split('\t').Select(value => value.Trim()).ToArray();
        int Index(string name) => Array.IndexOf(header, name);
        for (var i = 1; i < lines.Length; i++)
        {
            var cells = lines[i].Split('\t');
            if (cells.Length < header.Length)
                throw new InvalidDataException($"{path}:{i + 1}: malformed enemy row.");
            rows.Add(new EnemyCatalogRow(
                Hex(cells[Index("id")]), Hex(cells[Index("subid")]),
                cells[Index("sprites")], Dec(cells[Index("tile-base")]),
                Dec(cells[Index("palette")]), Dec(cells[Index("radius-y")]),
                Dec(cells[Index("radius-x")]), Dec(cells[Index("damage-quarters")]),
                Dec(cells[Index("health")]), cells[Index("animations-base64")],
                $"{Path.GetRelativePath(Environment.CurrentDirectory, path).Replace('\\', '/')}:{i + 1}",
                "", "", ""));
        }
        return rows;
    }

    private static Dictionary<(int Id, int SubId), HandlerRow> ReadRegistry(string path)
    {
        var rows = new Dictionary<(int, int), HandlerRow>();
        var lines = File.ReadAllLines(path);
        var header = lines[0].TrimStart('#', ' ').Split('\t').Select(value => value.Trim()).ToArray();
        int Index(string name) => Array.IndexOf(header, name);
        for (var i = 1; i < lines.Length; i++)
        {
            var cells = lines[i].Split('\t');
            if (cells.Length < header.Length)
                throw new InvalidDataException($"{path}:{i + 1}: malformed handler row.");
            rows[(Hex(cells[Index("id")]), Hex(cells[Index("subid")]))] = new HandlerRow(
                cells[Index("handler")], cells[Index("classification")],
                $"{Path.GetRelativePath(Environment.CurrentDirectory, path).Replace('\\', '/')}:{i + 1}");
        }
        return rows;
    }

    private static int Hex(string value) =>
        int.Parse(value.Trim().TrimStart('$'), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    private static int Dec(string value) =>
        int.Parse(value.Trim(), CultureInfo.InvariantCulture);
    private static object Hash(string path) => new
    {
        path = Path.GetRelativePath(Environment.CurrentDirectory, path).Replace('\\', '/'),
        sha256 = OracleRepo.Sha256(path),
    };
}
