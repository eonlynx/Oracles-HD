using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Oracles.Tools.AssetBuilder;

/// <summary>
/// Block A catalogs that do not depend on runtime code: source pins, the full
/// text.yaml catalog and the native script opcode/macro catalog. These are
/// emitted as source-cited TSV/JSON plus SHA-256 manifests.
/// </summary>
public static class BlockACatalogs
{
    private static readonly Regex ScriptOpcodeRegex = new(
        @"\.dw\s+(?<handler>scriptCmd_[A-Za-z0-9_]+)\s*;\s*0x(?<opcode>[0-9a-fA-F]{2})",
        RegexOptions.Compiled);
    private static readonly Regex MacroRegex = new(
        @"^\.MACRO\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)", RegexOptions.Compiled);

    public static void Build(OracleRepo repo, string mapsOutDir)
    {
        var pins = WriteSourcePins(repo, mapsOutDir);
        var enemies = EnemyCatalog.Build(repo, mapsOutDir);
        var placements = WritePlacementCatalog(repo, mapsOutDir);
        var systems = WriteSystemTables(repo, mapsOutDir);
        var roomEffects = WriteRoomEffects(repo, mapsOutDir);
        new EnemyStatsTable(repo).WritePartTable(repo, mapsOutDir);
        var combat = CombatCatalogs.Build(repo, mapsOutDir);
        var animations = BulkAnimationAtlas.Build(repo, mapsOutDir);
        var treasures = TreasureAtlas.Build(repo, new InteractionSprites(repo),
            Path.Combine(mapsOutDir, "Audit"), EntityAtlas.ResolveMapObjectsDir(mapsOutDir));
        var texts = WriteTextCatalog(repo, mapsOutDir);
        var (opcodes, macros) = WriteScriptCatalog(repo, mapsOutDir);
        Console.WriteLine($"  source pins {pins}");
        Console.WriteLine($"  enemy rows  {enemies}");
        Console.WriteLine($"  placements  {placements} rows");
        Console.WriteLine($"  system data {systems} tables");
        Console.WriteLine($"  combat data {combat.Behaviors} behaviors, {combat.Drops} drop rows, " +
                          $"{combat.Collisions} collision cells, {combat.SpawnTiles} spawn rules");
        Console.WriteLine($"  room events {roomEffects} rows");
        Console.WriteLine($"  animations  enemy {animations.Enemies}, part {animations.Parts}, " +
                          $"item {animations.Items}, interaction {animations.Interactions}");
        Console.WriteLine($"  treasures   {treasures} OAM sets");
        Console.WriteLine($"  text ids    {texts}");
        Console.WriteLine($"  script ops  {opcodes} opcodes, {macros} macros");
        WriteCoverage(repo, mapsOutDir, enemies, placements,
            systems, roomEffects, animations, treasures, texts, opcodes, macros);
    }

    private static int WriteTextCatalog(OracleRepo repo, string mapsOutDir)
    {
        var path = Path.Combine(repo.Root, "text", repo.Game, "text.yaml");
        if (!File.Exists(path))
            throw new FileNotFoundException($"text.yaml not found: {path}");

        var expected = repo.Game == "ages" ? 2824 : 1885;
        var entries = ParseTextYaml(path);
        if (entries.Count != expected)
            throw new InvalidDataException(
                $"{path}: expected {expected} unique text ids, parsed {entries.Count}.");

        var directory = Path.Combine(mapsOutDir, "Text");
        Directory.CreateDirectory(directory);
        var outPath = Path.Combine(directory, $"oracle_{repo.Game}_text.tsv");
        var builder = new StringBuilder();
        builder.Append("group\tname\tindex\ttext_base64\ttext_preview\tsource_line\n");
        foreach (var entry in entries.OrderBy(value => value.Group)
                     .ThenBy(value => value.Name, StringComparer.Ordinal))
        {
            var preview = entry.Text.Replace("\\", "\\\\")
                .Replace("\t", "\\t").Replace("\r", "").Replace("\n", "\\n");
            builder.Append($"{entry.Group}\t{entry.Name}\t{entry.Index}\t")
                .Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(entry.Text)))
                .Append('\t').Append(preview).Append('\t').Append(entry.Line).Append('\n');
        }
        File.WriteAllText(outPath, builder.ToString(), new UTF8Encoding(false));

        WriteManifest(Path.ChangeExtension(outPath, ".manifest.json"), repo.Game,
            "text", entries.Count, new[] { path }, new[] { outPath }, repo);
        return entries.Count;
    }

    private sealed record TextEntry(int Group, string Name, int Index, string Text, int Line);

    private static List<TextEntry> ParseTextYaml(string path)
    {
        var entries = new List<TextEntry>();
        var names = new List<string>();
        var indices = new List<int>();
        var textLines = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var group = -1;
        var entryLine = 0;
        var inNames = false;
        var inIndices = false;
        var collecting = false;
        var textIndent = -1;

        void Flush(int endLine)
        {
            if (names.Count == 0)
                return;
            var text = string.Join("\n", textLines).TrimEnd('\n');
            for (var i = 0; i < names.Count; i++)
            {
                if (!seen.Add(names[i]))
                    throw new InvalidDataException($"{path}:{endLine}: duplicate text id {names[i]}.");
                var index = indices.Count == names.Count ? indices[i]
                    : indices.Count == 1 ? indices[0] : 0;
                entries.Add(new TextEntry(group, names[i], index, text, entryLine));
            }
            names.Clear();
            indices.Clear();
            textLines.Clear();
            inNames = false;
            inIndices = false;
            collecting = false;
            textIndent = -1;
        }

        var lines = File.ReadAllLines(path);
        for (var lineNumber = 0; lineNumber < lines.Length; lineNumber++)
        {
            var raw = lines[lineNumber];
            var trimmed = raw.TrimEnd();

            if (collecting)
            {
                if (trimmed.Length == 0)
                {
                    textLines.Add("");
                    continue;
                }
                var indent = raw.Length - raw.TrimStart().Length;
                if (textIndent < 0)
                    textIndent = indent;
                if (indent >= textIndent)
                {
                    textLines.Add(raw.Substring(textIndent));
                    continue;
                }
                collecting = false;
            }

            var line = trimmed.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;

            var groupMatch = Regex.Match(line, @"^-\s*group:\s*0x(?<group>[0-9a-fA-F]+)$");
            if (groupMatch.Success)
            {
                Flush(lineNumber);
                group = ParseHex(groupMatch.Groups["group"].Value);
                continue;
            }

            if (line.StartsWith("- name:", StringComparison.Ordinal))
            {
                Flush(lineNumber);
                entryLine = lineNumber + 1;
                var value = line["- name:".Length..].Trim();
                if (value.Length > 0)
                    names.Add(value);
                else
                    inNames = true;
                continue;
            }

            if (inNames && line.StartsWith("- ", StringComparison.Ordinal))
            {
                names.Add(line[2..].Trim());
                continue;
            }

            if (line.StartsWith("index:", StringComparison.Ordinal))
            {
                var value = line["index:".Length..].Trim();
                if (value.Length > 0)
                    indices.Add(ParseHex(value));
                else
                    inIndices = true;
                inNames = false;
                continue;
            }

            if (inIndices && line.StartsWith("- ", StringComparison.Ordinal))
            {
                var value = line[2..].Trim();
                indices.Add(ParseHex(value));
                continue;
            }

            if (line.StartsWith("text:", StringComparison.Ordinal))
            {
                var value = line["text:".Length..].Trim();
                inNames = false;
                inIndices = false;
                if (value.StartsWith('|'))
                {
                    collecting = true;
                    textLines.Clear();
                    textIndent = -1;
                }
                else if (value.Length > 0)
                {
                    textLines.Clear();
                    textLines.Add(Unquote(value));
                    collecting = false;
                }
            }
        }

        Flush(lines.Length);
        return entries;
    }

    private static string Unquote(string value)
    {
        if (value.Length >= 2 &&
            ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
            return value[1..^1];
        return value;
    }

    private static (int Opcodes, int Macros) WriteScriptCatalog(OracleRepo repo, string mapsOutDir)
    {
        var scripting = Path.Combine(repo.Root, "code", "scripting.s");
        if (!File.Exists(scripting))
            throw new FileNotFoundException($"scripting.s not found: {scripting}");

        var opcodes = new List<(int Opcode, string Handler, int Line)>();
        var lines = File.ReadAllLines(scripting);
        for (var i = 0; i < lines.Length; i++)
        {
            var match = ScriptOpcodeRegex.Match(lines[i].Trim());
            if (!match.Success)
                continue;
            opcodes.Add((ParseHex(match.Groups["opcode"].Value),
                match.Groups["handler"].Value, i + 1));
        }
        if (opcodes.Count != 125)
            throw new InvalidDataException(
                $"{scripting}: expected 125 script opcodes, found {opcodes.Count}.");
        if (opcodes.Select(value => value.Opcode).Distinct().Count() != opcodes.Count)
            throw new InvalidDataException($"{scripting}: duplicate script opcode.");
        if (opcodes.Min(value => value.Opcode) != 0x80 || opcodes.Max(value => value.Opcode) != 0xfc)
            throw new InvalidDataException($"{scripting}: expected opcode range 0x80..0xfc.");

        var directory = Path.Combine(mapsOutDir, "Scripts");
        Directory.CreateDirectory(directory);
        var opcodePath = Path.Combine(directory, $"oracle_{repo.Game}_script_commands.tsv");
        var builder = new StringBuilder();
        builder.Append("opcode\thandler\tsource_line\n");
        foreach (var entry in opcodes.OrderBy(value => value.Opcode))
            builder.Append($"0x{entry.Opcode:x2}\t{entry.Handler}\tcode/scripting.s:{entry.Line}\n");
        File.WriteAllText(opcodePath, builder.ToString(), new UTF8Encoding(false));

        var macroFiles = new[]
        {
            Path.Combine(repo.Root, "include", "script_commands.s"),
            Path.Combine(repo.Root, "include", "simplescript_commands.s"),
            Path.Combine(repo.Root, "include", "movementscript_commands.s"),
        };
        var macros = new List<(string Name, string Source)>();
        foreach (var file in macroFiles)
        {
            if (!File.Exists(file))
                continue;
            var relative = Path.GetRelativePath(repo.Root, file).Replace('\\', '/');
            var fileLines = File.ReadAllLines(file);
            for (var i = 0; i < fileLines.Length; i++)
            {
                var match = MacroRegex.Match(fileLines[i].Trim());
                if (match.Success)
                    macros.Add((match.Groups["name"].Value, $"{relative}:{i + 1}"));
            }
        }

        var macroPath = Path.Combine(directory, $"oracle_{repo.Game}_script_macros.tsv");
        builder.Clear();
        builder.Append("macro\tsource\n");
        foreach (var macro in macros.OrderBy(value => value.Name, StringComparer.Ordinal))
            builder.Append($"{macro.Name}\t{macro.Source}\n");
        File.WriteAllText(macroPath, builder.ToString(), new UTF8Encoding(false));

        WriteManifest(Path.ChangeExtension(opcodePath, ".manifest.json"), repo.Game,
            "script_commands", opcodes.Count, new[] { scripting }, new[] { opcodePath }, repo);
        WriteManifest(Path.ChangeExtension(macroPath, ".manifest.json"), repo.Game,
            "script_macros", macros.Count, macroFiles.Where(File.Exists).ToArray(),
            new[] { macroPath }, repo);
        return (opcodes.Count, macros.Count);
    }

    private static void WriteCoverage(OracleRepo repo, string mapsOutDir,
        int enemies, int placements, int systems,
        int roomEffects, (int Enemies, int Parts, int Items, int Interactions) animations,
        int treasures, int texts, int opcodes, int macros)
    {
        var path = Path.Combine(mapsOutDir, "Audit", $"oracle_{repo.Game}_blocka_coverage.json");
        var coverage = new
        {
            tool = "OracleAssetBuilder",
            format = 1,
            entry = "blocka_coverage",
            game = repo.Game,
            enemy_catalog_rows = enemies,
            object_stream_rows = placements,
            system_tables = systems,
            room_effect_rows = roomEffects,
            animations = new
            {
                enemy = animations.Enemies,
                part = animations.Parts,
                item = animations.Items,
                interaction = animations.Interactions,
            },
            treasure_animations = treasures,
            text_ids = texts,
            script_opcodes = opcodes,
            script_macros = macros,
        };
        File.WriteAllText(path, JsonSerializer.Serialize(coverage,
            new JsonSerializerOptions { WriteIndented = true }) + "\n", new UTF8Encoding(false));
        WriteManifest(Path.ChangeExtension(path, ".manifest.json"), repo.Game,
            "blocka_coverage", 1, Array.Empty<string>(), new[] { path }, repo);
    }

    private static int WriteRoomEffects(OracleRepo repo, string mapsOutDir)
    {
        var rows = new List<(int Group, int Room, int Handler, string Map)>();
        foreach (var map in Directory.EnumerateFiles(mapsOutDir,
                     $"oracle_{repo.Game}_*.map", SearchOption.TopDirectoryOnly)
                     .OrderBy(path => path, StringComparer.Ordinal))
        {
            var lines = File.ReadAllLines(map);
            var start = Array.FindIndex(lines, line => line == "#oracle-room-effects v1");
            if (start < 0 || start + 1 >= lines.Length)
                continue;
            var count = int.Parse(lines[start + 1], CultureInfo.InvariantCulture);
            if (start + 2 + count > lines.Length)
                throw new InvalidDataException($"{map}: truncated room-effects section.");
            for (var i = 0; i < count; i++)
            {
                var cells = lines[start + 2 + i].Split(';');
                if (cells.Length < 3)
                    throw new InvalidDataException($"{map}: malformed room effect '{lines[start + 2 + i]}'.");
                rows.Add((int.Parse(cells[0], CultureInfo.InvariantCulture),
                    int.Parse(cells[1], CultureInfo.InvariantCulture),
                    int.Parse(cells[2], CultureInfo.InvariantCulture),
                    Path.GetFileName(map)));
            }
        }

        // Dungeon $0e now resolves its aliased layout (room05ec -> room05d0),
        // adding four native room-effect rows.
        var expected = repo.Game == "ages" ? 999 : 0;
        if (expected > 0 && rows.Count != expected)
            throw new InvalidDataException(
                $"room effects: expected {expected}, found {rows.Count} across generated maps.");

        var path = Path.Combine(mapsOutDir, "Audit", $"oracle_{repo.Game}_room_effects.tsv");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var builder = new StringBuilder();
        builder.Append("group\troom\thandler\tsource_map\n");
        foreach (var row in rows.OrderBy(value => value.Group).ThenBy(value => value.Room)
                     .ThenBy(value => value.Handler))
            builder.Append($"{row.Group}\t0x{row.Room:x2}\t{row.Handler}\t{row.Map}\n");
        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
        WriteManifest(Path.ChangeExtension(path, ".manifest.json"), repo.Game,
            "room_effects", rows.Count, Array.Empty<string>(), new[] { path }, repo);
        return rows.Count;
    }

    private static int WritePlacementCatalog(OracleRepo repo, string mapsOutDir)
    {
        var streams = new RoomObjectStreams(repo);
        var output = Path.Combine(mapsOutDir, "Entities",
            $"oracle_{repo.Game}_object_streams.tsv");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        var builder = new StringBuilder();
        builder.Append("group\troom\tkind\tid\tsubid\tx\ty\tvar03\trandom\t")
            .Append("spawn_flags\tcondition_mask\troom_flag_mask\troom_flag_value\tsource\n");
        var rows = 0;
        for (var group = 0; group <= 7; group++)
            for (var room = 0; room < 256; room++)
            {
                var data = streams.GetRoom(group, room);
                foreach (var interaction in data.Interactions)
                {
                    builder.Append($"{group}\t0x{room:x2}\tinteraction\t")
                        .Append($"0x{interaction.Id:x2}\t0x{interaction.SubId:x2}\t")
                        .Append($"{interaction.X}\t{interaction.Y}\t{interaction.Var03}\t0\t0\t")
                        .Append($"{interaction.ConditionMask}\t{interaction.RoomFlagMask}\t")
                        .Append($"{interaction.RoomFlagValue}\t{interaction.Source}\n");
                    rows++;
                }
                foreach (var enemy in data.Enemies)
                {
                    builder.Append($"{group}\t0x{room:x2}\tenemy\t0x{enemy.Id:x2}\t0x{enemy.SubId:x2}\t")
                        .Append($"{enemy.X}\t{enemy.Y}\t{enemy.Var03}\t{(enemy.Random ? 1 : 0)}\t")
                        .Append($"{enemy.Flags}\t{enemy.ConditionMask}\t{enemy.RoomFlagMask}\t")
                        .Append($"{enemy.RoomFlagValue}\t{enemy.Source}\n");
                    rows++;
                }
                foreach (var part in data.Parts)
                {
                    builder.Append($"{group}\t0x{room:x2}\tpart\t0x{part.Id:x2}\t0x{part.SubId:x2}\t")
                        .Append($"{part.X}\t{part.Y}\t{part.Var03}\t0\t0\t")
                        .Append($"{part.ConditionMask}\t{part.RoomFlagMask}\t")
                        .Append($"{part.RoomFlagValue}\t{part.Source}\n");
                    rows++;
                }
                foreach (var item in data.Items)
                {
                    builder.Append($"{group}\t0x{room:x2}\titem\t0x{item.Item:x2}\t0x00\t")
                        .Append($"{item.X}\t{item.Y}\t0\t0\t{item.Flags}\t")
                        .Append($"{item.ConditionMask}\t{item.RoomFlagMask}\t")
                        .Append($"{item.RoomFlagValue}\t{item.Source}\n");
                    rows++;
                }
            }

        // Groups 6/7 alias 4/5 and the upstream raw stream also counts list
        // terminators/headers. This catalog contains unique spawnable rows.
        if (rows < 2000)
            throw new InvalidDataException(
                $"{output}: expected the unique native placements, got {rows} rows.");
        File.WriteAllText(output, builder.ToString(), new UTF8Encoding(false));
        WriteManifest(Path.ChangeExtension(output, ".manifest.json"), repo.Game,
            "object_streams", rows,
            new[]
            {
                Path.Combine(repo.Root, "objects", repo.Game, "mainData.s"),
                Path.Combine(repo.Root, "objects", repo.Game, "enemyData.s"),
            }, new[] { output }, repo);
        return rows;
    }

    private static int WriteSystemTables(OracleRepo repo, string mapsOutDir)
    {
        var outputs = new List<(string Path, int Rows)>();
        var dungeonDirectory = Path.Combine(mapsOutDir, "Dungeons");
        new OracleDungeons(repo).WriteTables(repo, mapsOutDir);
        var dungeonTable = OracleDungeons.DungeonTablePath(mapsOutDir, repo.Game);
        outputs.Add((dungeonTable, Math.Max(0, File.ReadLines(dungeonTable).Count() - 1)));

        var itemTable = ItemCatalog.Build(repo, mapsOutDir);
        outputs.Add((itemTable.Path, itemTable.Rows));
        var seedTable = SeedCatalog.Build(repo, mapsOutDir);
        outputs.Add((seedTable.Path, seedTable.Rows));

        var output = Path.Combine(mapsOutDir, "Audit", $"oracle_{repo.Game}_system_tables.tsv");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        var builder = new StringBuilder();
        builder.Append("path\trows\tbytes\tsha256\n");
        foreach (var (path, rows) in outputs.OrderBy(value => value.Path, StringComparer.Ordinal))
            builder.Append($"{Path.GetRelativePath(Environment.CurrentDirectory, path).Replace('\\', '/')}\t")
                .Append($"{rows}\t{new FileInfo(path).Length}\t{OracleRepo.Sha256(path)}\n");

        // Also inventory the authoritative disassembly sources for systems that
        // get their typed extractor in later blocks (rings, harp, save, shops).
        var patterns = new[]
        {
            "ring", "seed", "harp", "dungeon", "inventory", "save", "treasure",
            "item", "part", "shop", "gasha", "maple", "companion", "animal",
        };
        var sourceFiles = new[] { repo.DataDir, Path.Combine(repo.Root, "objects", repo.Game),
                Path.Combine(repo.Root, "constants", "common") }
            .Where(Directory.Exists)
            .SelectMany(dir => Directory.EnumerateFiles(dir, "*.s", SearchOption.TopDirectoryOnly))
            .Where(path => patterns.Any(pattern =>
                Path.GetFileName(path).Contains(pattern, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(path => path, StringComparer.Ordinal);
        var sourceCount = 0;
        foreach (var path in sourceFiles)
        {
            builder.Append($"{Path.GetRelativePath(repo.Root, path).Replace('\\', '/')}\t")
                .Append($"{Math.Max(0, File.ReadLines(path).Count())}\t")
                .Append($"{new FileInfo(path).Length}\t{OracleRepo.Sha256(path)}\n");
            sourceCount++;
        }

        File.WriteAllText(output, builder.ToString(), new UTF8Encoding(false));
        WriteManifest(Path.ChangeExtension(output, ".manifest.json"), repo.Game,
            "system_tables", outputs.Count + sourceCount,
            outputs.Select(value => value.Path).ToArray(), new[] { output }, repo);
        return outputs.Count + sourceCount;
    }

    private static string WriteSourcePins(OracleRepo repo, string mapsOutDir)
    {
        var roots = new Dictionary<string, string>
        {
            ["oracles-hd"] = Environment.CurrentDirectory,
            ["oracles-disasm"] = repo.Root,
            ["ooa-godot"] = Path.GetFullPath(Path.Combine(repo.Root, "..", "..", "..", "ooa-godot")),
            ["links-awakening-dx-hd"] = Path.GetFullPath(Path.Combine(repo.Root, "..", "..", "..", "Links-Awakening-DX-HD")),
            ["oracles-decomp"] = Path.GetFullPath(Path.Combine(repo.Root, "..", "..", "..", "oracles-decomp")),
            ["top"] = Path.GetFullPath(Path.Combine(repo.Root, "..", "..", "..", "top")),
        };
        var sources = new List<object>();
        foreach (var (name, root) in roots.OrderBy(value => value.Key))
        {
            sources.Add(new
            {
                name,
                commit = GitCommit(root),
                exists = Directory.Exists(root),
            });
        }

        var inputs = new[]
        {
            Path.Combine(repo.DataDir, "enemyData.s"),
            Path.Combine(repo.DataDir, "partData.s"),
            Path.Combine(repo.Root, "text", repo.Game, "text.yaml"),
            Path.Combine(repo.Root, "code", "scripting.s"),
            Path.Combine(repo.Root, "include", "script_commands.s"),
        }.Where(File.Exists).Select(path => new
        {
            path = Path.GetRelativePath(repo.Root, path).Replace('\\', '/'),
            sha256 = OracleRepo.Sha256(path),
        }).ToArray();

        var output = Path.Combine(mapsOutDir, $"oracle_{repo.Game}_source_pins.json");
        Directory.CreateDirectory(mapsOutDir);
        var document = new
        {
            tool = "OracleAssetBuilder",
            format = 1,
            game = repo.Game,
            sources,
            inputs,
        };
        File.WriteAllText(output, JsonSerializer.Serialize(document,
            new JsonSerializerOptions { WriteIndented = true }) + "\n", new UTF8Encoding(false));
        return output;
    }

    private static string GitCommit(string root)
    {
        if (!Directory.Exists(Path.Combine(root, ".git")) &&
            !File.Exists(Path.Combine(root, ".git")))
            return "not-a-git-checkout";
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "git",
                    Arguments = "-C \"" + root + "\" rev-parse HEAD",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                },
            };
            process.Start();
            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(5000);
            return process.ExitCode == 0 && output.Length > 0 ? output : "unknown";
        }
        catch
        {
            return "git-unavailable";
        }
    }

    private static void WriteManifest(string path, string game, string entry, int rows,
        IReadOnlyList<string> inputPaths, IReadOnlyList<string> outputPaths, OracleRepo repo)
    {
        var manifest = new
        {
            tool = "OracleAssetBuilder",
            format = 1,
            game,
            entry,
            rows,
            inputs = inputPaths.Where(File.Exists).Select(input => new
            {
                path = Path.GetRelativePath(repo.Root, input).Replace('\\', '/'),
                sha256 = OracleRepo.Sha256(input),
            }).ToArray(),
            outputs = outputPaths.Where(File.Exists).Select(output => new
            {
                path = Path.GetRelativePath(repo.Root, output).Replace('\\', '/'),
                sha256 = OracleRepo.Sha256(output),
            }).ToArray(),
        };
        File.WriteAllText(path, JsonSerializer.Serialize(manifest,
            new JsonSerializerOptions { WriteIndented = true }) + "\n", new UTF8Encoding(false));
    }

    private static int ParseHex(string value)
    {
        value = value.Trim();
        if (value.StartsWith('$'))
            value = value[1..];
        else if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            value = value[2..];
        return int.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }
}

