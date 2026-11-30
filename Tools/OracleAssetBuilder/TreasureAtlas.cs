using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Oracles.Tools.AssetBuilder;

/// <summary>
/// Resolves treasureObjectData/treasureDisplayData graphics: each treasure
/// selects an interaction $60 subid whose OAM frames are composed here. The
/// resulting catalog is keyed by treasure id, matching oracleItem placements.
/// </summary>
public static class TreasureAtlas
{
    private static readonly Regex TreasureCommentRegex = new(
        @"^/\*\s*\$(?<id>[0-9a-fA-F]{2})\s*\*/", RegexOptions.Compiled);
    private static readonly Regex SubidRegex = new(
        @"^m_TreasureSubid\s+\$(?<b0>[0-9a-fA-F]{2})\s*,\s*\$(?<b1>[0-9a-fA-F]{2})\s*," +
        @"\s*\$(?<b2>[0-9a-fA-F]{2})\s*,\s*\$(?<b3>[0-9a-fA-F]{2})", RegexOptions.Compiled);
    private static readonly Regex PointerRegex = new(
        @"^m_TreasurePointer\s+(?<label>[A-Za-z_][A-Za-z0-9_]*)", RegexOptions.Compiled);
    private static readonly Regex LabelRegex = new(
        @"^(?<label>[A-Za-z_][A-Za-z0-9_]*):", RegexOptions.Compiled);

    public static int Build(OracleRepo repo, InteractionSprites sprites,
        string catalogDir, string atlasDir)
    {
        var path = Path.Combine(repo.DataDir, "treasureObjectData.s");
        if (!File.Exists(path))
            throw new FileNotFoundException($"treasureObjectData.s not found: {path}");

        var direct = new Dictionary<int, int>();
        var pointers = new Dictionary<int, string>();
        var pointerGraphics = new Dictionary<string, int>(StringComparer.Ordinal);
        var currentTreasure = -1;
        var currentBlock = "";
        var inTop = false;

        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith(';'))
                continue;

            var label = LabelRegex.Match(line);
            if (label.Success)
            {
                currentBlock = label.Groups["label"].Value;
                inTop = currentBlock == "treasureObjectData";
                continue;
            }

            var comment = TreasureCommentRegex.Match(line);
            if (comment.Success)
            {
                currentTreasure = ParseHex(comment.Groups["id"].Value);
                line = line[comment.Length..].Trim();
            }

            var pointer = PointerRegex.Match(line);
            if (pointer.Success && inTop && currentTreasure >= 0)
            {
                pointers[currentTreasure] = pointer.Groups["label"].Value;
                continue;
            }

            var subid = SubidRegex.Match(line);
            if (!subid.Success)
                continue;
            var graphics = ParseHex(subid.Groups["b3"].Value);
            if (inTop && currentTreasure >= 0)
                direct[currentTreasure] = graphics;
            else if (!inTop && currentBlock.StartsWith("treasureObjectData", StringComparison.Ordinal) &&
                     !pointerGraphics.ContainsKey(currentBlock))
                pointerGraphics[currentBlock] = graphics;
        }

        var atlas = new SpriteAtlasWriter();
        var catalog = new StringBuilder();
        catalog.Append("treasure_id\tgraphics_subid\tframes\tdurations\toffset_x\toffset_y\tloop\tsource\n");
        var rows = 0;
        var firstFailure = "";
        for (var treasure = 0; treasure <= 0x62; treasure++)
        {
            var graphicsSubid = direct.TryGetValue(treasure, out var value)
                ? value
                : pointers.TryGetValue(treasure, out var pointer) &&
                  pointerGraphics.TryGetValue(pointer, out var pointerValue)
                    ? pointerValue
                    : -1;
            if (graphicsSubid < 0 || graphicsSubid == 0xff)
                continue;
            if (!sprites.TryComposeInteractionAnimation(0x60, graphicsSubid, 0,
                    out var frames, out var durations, out var loopStart))
            {
                if (firstFailure.Length == 0)
                    firstFailure = $"treasure ${treasure:x2} graphics ${graphicsSubid:x2}: " +
                                   sprites.LastCompositionFailure;
                continue;
            }

            var prefix = $"oracle_{repo.Game}_treasure_{treasure:x2}";
            var frameIds = new string[frames.Length];
            for (var i = 0; i < frames.Length; i++)
            {
                frameIds[i] = $"{prefix}_{i:00}";
                atlas.Add(frameIds[i], frames[i].Image);
            }
            catalog.Append($"0x{treasure:x2}\t0x{graphicsSubid:x2}\t")
                .Append(string.Join(',', frameIds)).Append('\t')
                .Append(string.Join(',', durations)).Append('\t')
                .Append($"{frames[0].OffsetX}\t{frames[0].OffsetY}\t{loopStart}\t")
                .Append("data/interactionAnimations.s:$60\n");
            rows++;
        }

        if (rows == 0)
            throw new InvalidDataException(
                $"{path}: no treasure OAM frames could be composed from interaction $60 ({firstFailure}).");

        var catalogPath = Path.Combine(catalogDir, $"oracle_{repo.Game}_treasure_animations.tsv");
        File.WriteAllText(catalogPath, catalog.ToString(), new UTF8Encoding(false));
        var stem = $"oracle_{repo.Game}_treasure_animations";
        var pngPath = Path.Combine(atlasDir, stem + ".png");
        var atlasPath = Path.Combine(atlasDir, stem + ".atlas");
        atlas.Write(pngPath, atlasPath);

        var manifest = new
        {
            tool = "OracleAssetBuilder",
            format = 1,
            entry = "treasure_animations",
            game = repo.Game,
            rows,
            inputs = new[]
            {
                new { path = $"data/{repo.Game}/treasureObjectData.s",
                    sha256 = OracleRepo.Sha256(path) },
                new { path = $"data/{repo.Game}/interactionAnimations.s",
                    sha256 = OracleRepo.Sha256(Path.Combine(repo.DataDir, "interactionAnimations.s")) },
            },
            outputs = new[] { catalogPath, pngPath, atlasPath }.Select(output => new
            {
                path = Path.GetRelativePath(Environment.CurrentDirectory, output).Replace('\\', '/'),
                sha256 = OracleRepo.Sha256(output),
            }).ToArray(),
        };
        File.WriteAllText(Path.ChangeExtension(catalogPath, ".manifest.json"),
            JsonSerializer.Serialize(manifest,
                new JsonSerializerOptions { WriteIndented = true }) + "\n", new UTF8Encoding(false));
        return rows;
    }

    private static int ParseHex(string value) =>
        int.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
}
