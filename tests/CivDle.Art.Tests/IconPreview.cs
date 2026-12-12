using System.IO.Compression;
using CivDle.Core.Content;
using CivDle.Logic.Primitives;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Náhled ikon rozhraní pro autora: <c>ICON_PREVIEW_DIR=… dotnet test --filter IconPreview</c>
/// vykreslí všechny ikony <c>ui.*</c> a <c>icon.*</c> zvětšené do jednoho PNG na tmavém
/// podkladu panelu (jak je hráč vidí). Bez proměnné prostředí se nic nekreslí.
/// </summary>
public sealed class IconPreview
{
    [Fact]
    public void WriteIconSheet()
    {
        string? directory = Environment.GetEnvironmentVariable("ICON_PREVIEW_DIR");
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        var catalog = new SpriteCatalog(Array.Empty<FaunaDef>());
        var prefix = Environment.GetEnvironmentVariable("ICON_PREVIEW_PREFIX") ?? "ui.";
        var ids = catalog.Ids.Where(id => id.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        const int scale = 3, cell = 32 * scale + 8, columns = 12;
        int rows = (ids.Count + columns - 1) / columns;
        int width = columns * cell, height = rows * cell;
        var pixels = new Rgba[width * height];
        Array.Fill(pixels, new Rgba(24, 28, 38));

        for (int n = 0; n < ids.Count; n++)
        {
            var image = catalog.Get(ids[n])!;
            int ox = (n % columns) * cell + 4, oy = (n / columns) * cell + 4;
            for (int y = 0; y < image.Height * scale && y < cell - 4; y++)
            {
                for (int x = 0; x < image.Width * scale && x < cell - 4; x++)
                {
                    var src = image.Pixels[(y / scale) * image.Width + (x / scale)];
                    if (src.A == 0)
                    {
                        continue;
                    }

                    ref var dst = ref pixels[(oy + y) * width + ox + x];
                    float a = src.A / 255f;
                    dst = new Rgba((int)(src.R * a + dst.R * (1 - a)), (int)(src.G * a + dst.G * (1 - a)), (int)(src.B * a + dst.B * (1 - a)), 255);
                }
            }
        }

        Directory.CreateDirectory(directory);
        WritePng(Path.Combine(directory, $"icons-{prefix.TrimEnd('.')}.png"), width, height, pixels);
        File.WriteAllLines(Path.Combine(directory, $"icons-{prefix.TrimEnd('.')}.txt"), ids);
    }

    private static void WritePng(string path, int width, int height, Rgba[] pixels)
    {
        using var file = File.Create(path);
        file.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var header = new byte[13];
        WriteInt(header, 0, width);
        WriteInt(header, 4, height);
        header[8] = 8;
        header[9] = 6;
        Chunk(file, "IHDR", header);
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Fastest, leaveOpen: true))
        {
            var row = new byte[width * 4 + 1];
            for (int y = 0; y < height; y++)
            {
                row[0] = 0;
                for (int x = 0; x < width; x++)
                {
                    var p = pixels[y * width + x];
                    row[1 + x * 4] = p.R;
                    row[2 + x * 4] = p.G;
                    row[3 + x * 4] = p.B;
                    row[4 + x * 4] = p.A;
                }

                z.Write(row);
            }
        }

        Chunk(file, "IDAT", raw.ToArray());
        Chunk(file, "IEND", Array.Empty<byte>());
    }

    private static void Chunk(Stream stream, string type, byte[] data)
    {
        var length = new byte[4];
        WriteInt(length, 0, data.Length);
        stream.Write(length);
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes);
        stream.Write(data);
        uint crc = Crc(typeBytes, data);
        var crcBytes = new byte[4];
        WriteInt(crcBytes, 0, (int)crc);
        stream.Write(crcBytes);
    }

    private static uint Crc(byte[] type, byte[] data)
    {
        uint c = 0xFFFFFFFF;
        foreach (var b in type.Concat(data))
        {
            c ^= b;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }
        }

        return c ^ 0xFFFFFFFF;
    }

    private static void WriteInt(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }
}
