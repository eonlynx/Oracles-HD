using System.Text;

namespace Oracles.Tools.AssetBuilder;

/// <summary>
/// Packs composed interaction sprites into one RGBA atlas plus a DX-HD .atlas
/// sidecar. Entry ids are stable and sorted so the generated output is
/// deterministic. The runtime loads the pair through the existing
/// Data/Map Objects folder scan.
/// </summary>
public sealed class SpriteAtlasWriter
{
    private readonly SortedDictionary<string, RgbaImage> _entries = new(StringComparer.Ordinal);

    public int Count => _entries.Count;

    public void Add(string id, RgbaImage image)
    {
        if (!_entries.ContainsKey(id))
            _entries.Add(id, image);
    }

    public void Write(string pngPath, string atlasPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(pngPath)!);

        if (_entries.Count == 0)
        {
            Png.SaveRgba(pngPath, new RgbaImage(8, 8));
            File.WriteAllText(atlasPath, "1\n1\n", new UTF8Encoding(false));
            return;
        }

        // Shelf packing with per-row height. A single tall interaction frame
        // must not force every 16x16 frame into a huge cell (that produced a
        // 2048x131072 texture and crashed the GPU loader).
        var maxWidth = Math.Max(2048, NextPowerOfTwo(
            _entries.Values.Max(image => image.Width)));
        var positions = new Dictionary<string, (int X, int Y)>(StringComparer.Ordinal);
        var x = 0;
        var y = 0;
        var rowHeight = 0;
        foreach (var pair in _entries)
        {
            var image = pair.Value;
            if (x > 0 && x + image.Width > maxWidth)
            {
                x = 0;
                y += rowHeight;
                rowHeight = 0;
            }
            positions[pair.Key] = (x, y);
            x += image.Width;
            rowHeight = Math.Max(rowHeight, image.Height);
        }

        var width = NextPowerOfTwo(maxWidth);
        var height = NextPowerOfTwo(Math.Max(1, y + rowHeight));
        var atlas = new RgbaImage(width, height);
        foreach (var pair in _entries)
        {
            var position = positions[pair.Key];
            atlas.CopyFrom(pair.Value, position.X, position.Y);
        }

        Png.SaveRgba(pngPath, atlas);

        var builder = new StringBuilder();
        builder.Append("1\n1\n");
        foreach (var pair in _entries)
        {
            var position = positions[pair.Key];
            builder.Append(pair.Key).Append(':')
                .Append(position.X).Append(',')
                .Append(position.Y).Append(',')
                .Append(pair.Value.Width).Append(',')
                .Append(pair.Value.Height).Append(",0,0\n");
        }

        File.WriteAllText(atlasPath, builder.ToString(), new UTF8Encoding(false));
    }

    private static int NextPowerOfTwo(int value)
    {
        var result = 1;
        while (result < value)
            result <<= 1;
        return result;
    }
}
