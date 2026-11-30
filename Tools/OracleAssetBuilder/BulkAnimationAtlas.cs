using System.Text;
using System.Text.Json;

namespace Oracles.Tools.AssetBuilder;

/// <summary>
/// Composes every animation for every enemy, part, item and interaction into
/// deterministic atlases and source-cited catalogs. This is the Block A sprite
/// import; the runtime consumes the catalogs in Block B. No .ani files are
/// emitted.
/// </summary>
public static class BulkAnimationAtlas
{
    public static (int Enemies, int Parts, int Items, int Interactions) Build(
        OracleRepo repo, string mapsOutDir)
    {
        var sprites = new InteractionSprites(repo);
        var stats = new EnemyStatsTable(repo);
        var directory = Path.Combine(mapsOutDir, "Audit");
        Directory.CreateDirectory(directory);
        var atlasDirectory = EntityAtlas.ResolveMapObjectsDir(mapsOutDir);
        Directory.CreateDirectory(atlasDirectory);

        var counts = new (string Kind, int Entries, string Catalog, string Atlas)[4];
        counts[0] = BuildEnemies(repo, sprites, directory, atlasDirectory);
        counts[1] = BuildParts(repo, sprites, stats, directory, atlasDirectory);
        counts[2] = BuildItems(repo, sprites, directory, atlasDirectory);
        counts[3] = BuildInteractions(repo, sprites, directory, atlasDirectory);

        foreach (var entry in counts)
        {
            if (entry.Entries == 0)
                throw new InvalidDataException($"Block A animation import produced no {entry.Kind} frames.");
        }
        return (counts[0].Entries, counts[1].Entries, counts[2].Entries, counts[3].Entries);
    }

    private static (string Kind, int Entries, string Catalog, string Atlas) BuildEnemies(
        OracleRepo repo, InteractionSprites sprites, string catalogDir, string atlasDir)
    {
        var atlas = new SpriteAtlasWriter();
        var catalog = new StringBuilder();
        catalog.Append("id\tsubid\tanimation\tframes\tdurations\toffset_x\toffset_y\tloop\tsource\n");
        var rows = 0;
        var implemented = ReadImplementedEnemies(
            Path.Combine(catalogDir, $"oracle_{repo.Game}_enemy_catalog.tsv"));
        for (var id = 0; id <= 0x7f; id++)
        {
            var animationCount = sprites.EnemyAnimationCount(id);
            if (animationCount == 0)
                continue;
            var subidCount = sprites.EnemySubidCount(id);
            for (var subid = 0; subid < subidCount; subid++)
            {
                if (!implemented.Contains((id, subid)) ||
                    !sprites.EnemyHasGraphics(id, subid))
                    continue;
                for (var animation = 0; animation < animationCount; animation++)
                {
                    if (!sprites.TryComposeEnemyAnimation(id, subid, animation,
                            out var frames, out var durations, out var loopStart))
                        throw new InvalidDataException(
                            $"enemy ${id:x2}:{subid:x2} animation {animation} could not be composed: {sprites.LastCompositionFailure}.");
                    var prefix = $"oracle_{repo.Game}_enemy_{id:x2}_{subid:x2}_a{animation:x2}";
                    catalog.Append($"0x{id:x2}\t0x{subid:x2}\t{animation}\t")
                        .Append(AddFrames(atlas, prefix, frames))
                        .Append('\t').Append(string.Join(',', durations))
                        .Append($"\t{frames[0].OffsetX - 8}\t{frames[0].OffsetY - 16}\t{loopStart}")
                        .Append("\tdata/enemyAnimations.s\n");
                    rows++;
                }
            }
        }
        return Write(repo, "enemy", rows, catalog, atlas, catalogDir, atlasDir,
            Path.Combine(repo.DataDir, "enemyAnimations.s"),
            Path.Combine(repo.DataDir, "enemyOamData.s"),
            Path.Combine(repo.DataDir, "enemyData.s"));
    }

    private static HashSet<(int Id, int SubId)> ReadImplementedEnemies(string path)
    {
        var result = new HashSet<(int, int)>();
        if (!File.Exists(path))
            throw new FileNotFoundException($"enemy catalog missing: {path}");
        var lines = File.ReadAllLines(path);
        var header = lines[0].Split('\t');
        var idColumn = Array.IndexOf(header, "id");
        var subidColumn = Array.IndexOf(header, "subid");
        var handlerColumn = Array.IndexOf(header, "handler");
        for (var i = 1; i < lines.Length; i++)
        {
            var cells = lines[i].Split('\t');
            if (cells.Length <= Math.Max(idColumn, Math.Max(subidColumn, handlerColumn)))
                continue;
            if (string.IsNullOrWhiteSpace(cells[handlerColumn]))
                continue;
            result.Add((ParseHex(cells[idColumn]), ParseHex(cells[subidColumn])));
        }
        if (result.Count == 0)
            throw new InvalidDataException($"{path}: no implemented enemy handler rows.");
        return result;
    }

    private static int ParseHex(string value)
    {
        value = value.Trim();
        if (value.StartsWith("$", StringComparison.Ordinal))
            value = value[1..];
        else if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            value = value[2..];
        return int.Parse(value, System.Globalization.NumberStyles.HexNumber,
            System.Globalization.CultureInfo.InvariantCulture);
    }

    private static (string Kind, int Entries, string Catalog, string Atlas) BuildParts(
        OracleRepo repo, InteractionSprites sprites, EnemyStatsTable stats,
        string catalogDir, string atlasDir)
    {
        var atlas = new SpriteAtlasWriter();
        var catalog = new StringBuilder();
        catalog.Append("id\tanimation\tframes\tdurations\toffset_x\toffset_y\tloop\tsource\n");
        var rows = 0;
        for (var id = 0; id <= 0x5a; id++)
        {
            if (!stats.TryGetPart(id, out var part) || part.GfxHeader == 0 ||
                sprites.PartAnimationCount(id) == 0)
                continue;
            var animationCount = sprites.PartAnimationCount(id);
            for (var animation = 0; animation < animationCount; animation++)
            {
                if (!sprites.TryComposePartAnimation(id, part.GfxHeader,
                        part.TileBase, part.Palette, animation,
                        out var frames, out var durations, out var loopStart))
                    throw new InvalidDataException(
                        $"part ${id:x2} animation {animation} could not be composed: {sprites.LastCompositionFailure}.");
                var prefix = $"oracle_{repo.Game}_part_{id:x2}_a{animation:x2}";
                catalog.Append($"0x{id:x2}\t{animation}\t")
                    .Append(AddFrames(atlas, prefix, frames))
                    .Append('\t').Append(string.Join(',', durations))
                    .Append($"\t{frames[0].OffsetX}\t{frames[0].OffsetY}\t{loopStart}")
                    .Append("\tdata/partAnimations.s\n");
                rows++;
            }
        }
        return Write(repo, "part", rows, catalog, atlas, catalogDir, atlasDir,
            Path.Combine(repo.DataDir, "partAnimations.s"),
            Path.Combine(repo.DataDir, "partOamData.s"),
            Path.Combine(repo.DataDir, "partData.s"));
    }

    private static (string Kind, int Entries, string Catalog, string Atlas) BuildItems(
        OracleRepo repo, InteractionSprites sprites, string catalogDir, string atlasDir)
    {
        var atlas = new SpriteAtlasWriter();
        var catalog = new StringBuilder();
        catalog.Append("id\tanimation\tframes\tdurations\toffset_x\toffset_y\tloop\tsource\n");
        var rows = 0;
        foreach (var id in sprites.ItemIds.OrderBy(value => value))
        {
            if (!sprites.ItemHasGraphics(id))
                continue;
            var animationCount = sprites.ItemAnimationCount(id);
            for (var animation = 0; animation < animationCount; animation++)
            {
                if (!sprites.TryComposeItemAnimation(id, animation,
                        out var frames, out var durations, out var loopStart))
                    throw new InvalidDataException(
                        $"item ${id:x2} animation {animation} could not be composed: {sprites.LastCompositionFailure}.");
                var prefix = $"oracle_{repo.Game}_item_{id:x2}_a{animation:x2}";
                catalog.Append($"0x{id:x2}\t{animation}\t")
                    .Append(AddFrames(atlas, prefix, frames))
                    .Append('\t').Append(string.Join(',', durations))
                    .Append($"\t{frames[0].OffsetX}\t{frames[0].OffsetY}\t{loopStart}")
                    .Append("\tdata/itemAnimations.s\n");
                rows++;
            }
        }
        return Write(repo, "item", rows, catalog, atlas, catalogDir, atlasDir,
            Path.Combine(repo.Root, "data", "itemAnimations.s"),
            Path.Combine(repo.Root, "data", "itemOamData.s"),
            Path.Combine(repo.DataDir, "itemData.s"));
    }

    private static (string Kind, int Entries, string Catalog, string Atlas) BuildInteractions(
        OracleRepo repo, InteractionSprites sprites, string catalogDir, string atlasDir)
    {
        var atlas = new SpriteAtlasWriter();
        var catalog = new StringBuilder();
        catalog.Append("id\tsubid\tanimation\tframes\tdurations\toffset_x\toffset_y\tloop\tsource\n");
        var rows = 0;
        for (var id = 0; id <= 0xff; id++)
        {
            var animationCount = sprites.InteractionAnimationCount(id);
            if (animationCount == 0)
                continue;
            var subidCount = sprites.InteractionSubidCount(id);
            for (var subid = 0; subid < subidCount; subid++)
            {
                if (!sprites.InteractionHasGraphics(id, subid))
                    continue;
                for (var animation = 0; animation < animationCount; animation++)
                {
                    if (!sprites.TryComposeInteractionAnimation(id, subid, animation,
                            out var frames, out var durations, out var loopStart))
                    {
                        // Some interactions are deliberately invisible (script
                        // markers, cutscene hosts) and have no OAM blocks.
                        if (sprites.LastCompositionFailure == "oam-blocks")
                            continue;
                        throw new InvalidDataException(
                            $"interaction ${id:x2}:{subid:x2} animation {animation} could not be composed: {sprites.LastCompositionFailure}.");
                    }
                    var prefix = $"oracle_{repo.Game}_interaction_{id:x2}_{subid:x2}_a{animation:x2}";
                    catalog.Append($"0x{id:x2}\t0x{subid:x2}\t{animation}\t")
                        .Append(AddFrames(atlas, prefix, frames))
                        .Append('\t').Append(string.Join(',', durations))
                        .Append($"\t{frames[0].OffsetX - 8}\t{frames[0].OffsetY - 16}\t{loopStart}")
                        .Append("\tdata/interactionAnimations.s\n");
                    rows++;
                }
            }
        }
        return Write(repo, "interaction", rows, catalog, atlas, catalogDir, atlasDir,
            Path.Combine(repo.DataDir, "interactionAnimations.s"),
            Path.Combine(repo.DataDir, "interactionOamData.s"),
            Path.Combine(repo.DataDir, "interactionData.s"));
    }

    private static string AddFrames(SpriteAtlasWriter atlas, string prefix, ComposedSprite[] frames)
    {
        var ids = new string[frames.Length];
        for (var i = 0; i < frames.Length; i++)
        {
            ids[i] = $"{prefix}_{i:00}";
            atlas.Add(ids[i], frames[i].Image);
        }
        return string.Join(',', ids);
    }

    private static (string Kind, int Entries, string Catalog, string Atlas) Write(
        OracleRepo repo, string kind, int rows, StringBuilder catalog, SpriteAtlasWriter atlas,
        string catalogDir, string atlasDir, params string[] inputPaths)
    {
        var catalogPath = Path.Combine(catalogDir, $"oracle_{repo.Game}_{kind}_animations.tsv");
        File.WriteAllText(catalogPath, catalog.ToString(), new UTF8Encoding(false));
        var stem = $"oracle_{repo.Game}_{kind}_animations";
        var pngPath = Path.Combine(atlasDir, stem + ".png");
        var atlasPath = Path.Combine(atlasDir, stem + ".atlas");
        atlas.Write(pngPath, atlasPath);

        var manifest = new
        {
            tool = "OracleAssetBuilder",
            format = 1,
            entry = $"{kind}_animations",
            game = repo.Game,
            rows,
            inputs = inputPaths.Where(File.Exists).Select(path => new
            {
                path = Path.GetRelativePath(repo.Root, path).Replace('\\', '/'),
                sha256 = OracleRepo.Sha256(path),
            }).ToArray(),
            outputs = new[] { catalogPath, pngPath, atlasPath }
                .Where(File.Exists).Select(path => new
                {
                    path = Path.GetRelativePath(Environment.CurrentDirectory, path).Replace('\\', '/'),
                    sha256 = OracleRepo.Sha256(path),
                }).ToArray(),
        };
        File.WriteAllText(Path.ChangeExtension(catalogPath, ".manifest.json"),
            JsonSerializer.Serialize(manifest,
                new JsonSerializerOptions { WriteIndented = true }) + "\n", new UTF8Encoding(false));
        return (kind, rows, catalogPath, atlasPath);
    }
}
