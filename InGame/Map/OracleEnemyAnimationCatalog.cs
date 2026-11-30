using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Xna.Framework;
using ProjectZ.InGame.Things;

namespace ProjectZ.InGame.Map
{
    /// <summary>
    /// Runtime view of the Block A enemy animation catalog. All native
    /// animation indices are kept (not only index 0) so species can select
    /// cardinal walk/attack poses. Frames are baked atlas entries.
    /// </summary>
    internal static class OracleEnemyAnimationCatalog
    {
        public sealed record AnimationSet(
            string[] FrameIds, int[] Durations, Vector2 Offset, int LoopStart);

        private static Dictionary<(int Id, int SubId), AnimationSet[]>? _sets;
        private static bool _loaded;

        public static bool TryGet(int id, int subid, out AnimationSet[] sets)
        {
            EnsureLoaded();
            if (_sets != null && _sets.TryGetValue((id, subid), out sets!) &&
                sets.Length > 0)
                return true;
            // Many native subids share the base animation table. The combat
            // catalog already falls back to subid 0; presentation must use the
            // same rule or a valid trap/enemy is silently deleted.
            if (subid != 0 && _sets != null &&
                _sets.TryGetValue((id, 0), out sets!) && sets.Length > 0)
                return true;
            sets = Array.Empty<AnimationSet>();
            return false;
        }

        private static void EnsureLoaded()
        {
            if (_loaded)
                return;
            _loaded = true;
            var path = Path.Combine(Values.PathMapsFolder, "Audit",
                "oracle_ages_enemy_animations.tsv");
            if (!File.Exists(path))
                return;

            var temp = new Dictionary<(int, int), List<AnimationSet>>();
            var lines = File.ReadAllLines(path);
            for (var i = 1; i < lines.Length; i++)
            {
                var cells = lines[i].Split('\t');
                if (cells.Length < 8)
                    continue;
                var id = ParseHex(cells[0]);
                var subid = ParseHex(cells[1]);
                var animation = int.Parse(cells[2], CultureInfo.InvariantCulture);
                var frameIds = cells[3].Split(',', StringSplitOptions.RemoveEmptyEntries);
                var durations = Array.ConvertAll(
                    cells[4].Split(',', StringSplitOptions.RemoveEmptyEntries),
                    value => int.Parse(value, CultureInfo.InvariantCulture));
                var offset = new Vector2(
                    int.Parse(cells[5], CultureInfo.InvariantCulture),
                    int.Parse(cells[6], CultureInfo.InvariantCulture));
                var loop = int.Parse(cells[7], CultureInfo.InvariantCulture);
                var key = (id, subid);
                if (!temp.TryGetValue(key, out var list))
                    temp[key] = list = new List<AnimationSet>();
                while (list.Count <= animation)
                    list.Add(null!);
                list[animation] = new AnimationSet(frameIds, durations, offset, loop);
            }

            _sets = new Dictionary<(int, int), AnimationSet[]>();
            foreach (var pair in temp)
                _sets[pair.Key] = pair.Value.ToArray();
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
