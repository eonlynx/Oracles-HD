using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Xna.Framework;
using ProjectZ.InGame.Things;

namespace ProjectZ.InGame.Map
{
    /// <summary>
    /// Runtime catalogs for imported part and item animations. Like the enemy
    /// catalog, frames are baked atlas entries; no .ani file is involved.
    /// </summary>
    internal static class OraclePropAnimationCatalog
    {
        public sealed record AnimationSet(
            string[] FrameIds, int[] Durations, Vector2 Offset, int LoopStart);

        private static Dictionary<int, Dictionary<int, AnimationSet>>? _partAnimations;
        private static Dictionary<int, AnimationSet>? _items;
        private static bool _loaded;

        public static bool TryGetPart(int id, out AnimationSet set) =>
            TryGetPartAnimation(id, 0, out set);

        public static bool TryGetPartAnimation(int id, int animation, out AnimationSet set)
        {
            EnsureLoaded();
            if (_partAnimations != null && _partAnimations.TryGetValue(id, out var animations) &&
                animations.TryGetValue(animation, out set!))
                return true;
            set = null!;
            return false;
        }

        public static bool TryGetItem(int id, out AnimationSet set)
        {
            EnsureLoaded();
            if (_items != null && _items.TryGetValue(id, out set!))
                return true;
            set = null!;
            return false;
        }

        private static void EnsureLoaded()
        {
            if (_loaded)
                return;
            _loaded = true;
            _partAnimations = LoadParts(Path.Combine(Values.PathMapsFolder, "Audit",
                "oracle_ages_part_animations.tsv"));
            _items = LoadTreasures(Path.Combine(Values.PathMapsFolder, "Audit",
                "oracle_ages_treasure_animations.tsv"));
        }

        private static Dictionary<int, Dictionary<int, AnimationSet>> LoadParts(string path)
        {
            var result = new Dictionary<int, Dictionary<int, AnimationSet>>();
            if (!File.Exists(path))
                return result;
            var lines = File.ReadAllLines(path);
            for (var i = 1; i < lines.Length; i++)
            {
                var cells = lines[i].Split('\t');
                if (cells.Length < 8)
                    continue;
                var id = ParseHex(cells[0]);
                var animation = int.Parse(cells[1], CultureInfo.InvariantCulture);
                var frames = cells[2].Split(',', StringSplitOptions.RemoveEmptyEntries);
                var durations = Array.ConvertAll(
                    cells[3].Split(',', StringSplitOptions.RemoveEmptyEntries),
                    value => int.Parse(value, CultureInfo.InvariantCulture));
                var offset = new Vector2(
                    int.Parse(cells[4], CultureInfo.InvariantCulture),
                    int.Parse(cells[5], CultureInfo.InvariantCulture));
                var loop = int.Parse(cells[6], CultureInfo.InvariantCulture);
                if (!result.TryGetValue(id, out var animations))
                    result[id] = animations = new Dictionary<int, AnimationSet>();
                animations[animation] = new AnimationSet(frames, durations, offset, loop);
            }
            return result;
        }

        private static Dictionary<int, AnimationSet> LoadTreasures(string path)
        {
            var result = new Dictionary<int, AnimationSet>();
            if (!File.Exists(path))
                return result;
            var lines = File.ReadAllLines(path);
            for (var i = 1; i < lines.Length; i++)
            {
                var cells = lines[i].Split('\t');
                if (cells.Length < 7)
                    continue;
                var id = ParseHex(cells[0]);
                var frames = cells[2].Split(',', StringSplitOptions.RemoveEmptyEntries);
                var durations = Array.ConvertAll(
                    cells[3].Split(',', StringSplitOptions.RemoveEmptyEntries),
                    value => int.Parse(value, CultureInfo.InvariantCulture));
                var offset = new Vector2(
                    int.Parse(cells[4], CultureInfo.InvariantCulture),
                    int.Parse(cells[5], CultureInfo.InvariantCulture));
                var loop = int.Parse(cells[6], CultureInfo.InvariantCulture);
                result[id] = new AnimationSet(frames, durations, offset, loop);
            }
            return result;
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
