using System.IO.Compression;
using CivDle.Core.Content;
using CivDle.Core.Content.Mods;
using CivDle.Core.Galaxy;
using CivDle.Logic.Primitives;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Náhled spritů do PNG — nástroj pro autora a kontrolní bod vzhledu C
/// (docs/unity/04-roadmapa.md, F4b), ne kontrola. Běží jen s proměnnou
/// <c>SPRITE_PREVIEW_DIR</c>; jinak se hned vrátí.
///
/// <list type="bullet">
/// <item><description><c>sprites-&lt;štítek&gt;.png</c> — ukázka kontrolního bodu
/// C (dvanáct spritů napříč kategoriemi) zvětšená, ve dne na trávě a v noci
/// s rozsvícenými okny. Štítek je <c>SPRITE_PREVIEW_TAG</c> (výchozí
/// <c>now</c>) — „před" a „po" se pak položí vedle sebe.</description></item>
/// <item><description><c>all-&lt;štítek&gt;.png</c> — galerie všech spritů
/// (kontrola, že nic nezůstalo ve starém stylu).</description></item>
/// <item><description><c>ids.txt</c> — všechna ID.</description></item>
/// </list>
/// </summary>
public sealed class SpritePreview
{
    /// <summary>Ukázka kontrolního bodu C: kategorie napříč hrou.</summary>
    public static readonly string[] Showcase =
    {
        "building.cottage", "building.brick_house", "building.high_rise", "building.farm",
        "building.workshop", "building.arcology", "node.tree", "node.rock",
        "agent.person", "fauna.deer", "icon.wood", "building.adobe_hut",
    };

    private static readonly string DataDirectory = Path.Combine(AppContext.BaseDirectory, "data");
    private static readonly Rgba Grass = new(86, 120, 72);
    private static readonly Rgba Night = new(18, 22, 34);

    [Fact]
    public void WritePreviewSheets()
    {
        string? directory = Environment.GetEnvironmentVariable("SPRITE_PREVIEW_DIR");
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        string tag = Environment.GetEnvironmentVariable("SPRITE_PREVIEW_TAG") is { Length: > 0 } t ? t : "now";
        Directory.CreateDirectory(directory);
        var catalog = BuildCatalog();
        File.WriteAllLines(Path.Combine(directory, "ids.txt"), catalog.Ids);

        var showcase = Showcase.Where(id => catalog.Get(id) is not null).ToList();
        WriteSheet(Path.Combine(directory, $"sprites-{tag}.png"), catalog, showcase, cell: 200, columns: showcase.Count, withNight: true);
        WriteSheet(Path.Combine(directory, $"all-{tag}.png"), catalog, catalog.Ids.ToList(), cell: 72, columns: 24, withNight: false);

        // Vlastní výběr (SPRITE_PREVIEW_IDS=id,id,…) — porovnání jedné várky.
        if (Environment.GetEnvironmentVariable("SPRITE_PREVIEW_IDS") is { Length: > 0 } list)
        {
            var chosen = list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(id => catalog.Get(id) is not null).ToList();
            WriteSheet(Path.Combine(directory, $"custom-{tag}.png"), catalog, chosen, cell: 160, columns: Math.Max(1, chosen.Count), withNight: true);
        }
    }

    private static SpriteCatalog BuildCatalog()
    {
        var home = new ContentLoader().LoadFrom(DataDirectory);
        var galaxy = new GalaxyContent(DataDirectory, Array.Empty<ModPackage>(), home);
        var catalog = new SpriteCatalog(home.Fauna, home.Buildings.All);
        foreach (var world in home.Galaxy.Colonies)
        {
            catalog.EnsureContent(galaxy.For(world.Id));
        }

        return catalog;
    }

    /// <summary>Sprity v mřížce, každý zvětšený celým násobkem; v noci okna svítí.</summary>
    private static void WriteSheet(string path, SpriteCatalog catalog, IReadOnlyList<string> ids, int cell, int columns, bool withNight)
    {
        int rows = (ids.Count + columns - 1) / columns;
        int bands = withNight ? 2 : 1;
        int width = columns * cell;
        int height = rows * cell * bands;
        var pixels = new Rgba[width * height];
        for (int band = 0; band < bands; band++)
        {
            bool night = band == 1;
            for (int i = 0; i < ids.Count; i++)
            {
                int ox = (i % columns) * cell;
                int oy = ((i / columns) * bands + band) * cell;
                Fill(pixels, width, ox, oy, cell, cell, night ? Night : Grass);
                var image = catalog.Get(ids[i])!;
                int scale = Math.Max(1, (cell - 8) / Math.Max(image.Width, image.Height));
                int left = ox + (cell - image.Width * scale) / 2;
                int top = oy + (cell - image.Height * scale) / 2;
                for (int y = 0; y < image.Height; y++)
                {
                    for (int x = 0; x < image.Width; x++)
                    {
                        var c = image.Pixels[y * image.Width + x];
                        if (c.A == 0)
                        {
                            continue;
                        }

                        if (night)
                        {
                            c = new Rgba(c.R * 35 / 100, c.G * 38 / 100, c.B * 55 / 100, c.A);
                            foreach (var window in image.Windows)
                            {
                                if (x >= window.X && x < window.Right && y >= window.Y && y < window.Bottom)
                                {
                                    c = new Rgba(255, 214, 140, (int)c.A);
                                }
                            }
                        }

                        for (int sy = 0; sy < scale; sy++)
                        {
                            for (int sx = 0; sx < scale; sx++)
                            {
                                int px = left + x * scale + sx;
                                int py = top + y * scale + sy;
                                if (px < ox || py < oy || px >= ox + cell || py >= oy + cell)
                                {
                                    continue; // větší než buňka (logo): oříznout, ne spadnout
                                }

                                int at = py * width + px;
                                pixels[at] = Over(pixels[at], c);
                            }
                        }
                    }
                }
            }
        }

        WritePng(path, width, height, pixels);
    }

    private static void Fill(Rgba[] pixels, int width, int x, int y, int w, int h, Rgba color)
    {
        for (int yy = y; yy < y + h; yy++)
        {
            for (int xx = x; xx < x + w; xx++)
            {
                pixels[yy * width + xx] = (xx - x) % 16 == 0 || (yy - y) % 16 == 0
                    ? new Rgba(color.R * 9 / 10, color.G * 9 / 10, color.B * 9 / 10)
                    : color;
            }
        }
    }

    private static Rgba Over(Rgba under, Rgba over)
    {
        float a = over.A / 255f;
        return new Rgba(
            (int)(over.R * a + under.R * (1 - a)),
            (int)(over.G * a + under.G * (1 - a)),
            (int)(over.B * a + under.B * (1 - a)));
    }

    private static void WritePng(string path, int width, int height, Rgba[] pixels)
    {
        using var file = File.Create(path);
        file.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var header = new byte[13];
        BigEndian(header, 0, width);
        BigEndian(header, 4, height);
        header[8] = 8;
        header[9] = 6;
        Chunk(file, "IHDR", header);
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Fastest, leaveOpen: true))
        {
            var row = new byte[1 + width * 4];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    var p = pixels[y * width + x];
                    row[1 + x * 4] = p.R;
                    row[2 + x * 4] = p.G;
                    row[3 + x * 4] = p.B;
                    row[4 + x * 4] = 255;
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
        BigEndian(length, 0, data.Length);
        stream.Write(length);
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes);
        stream.Write(data);
        var crc = new byte[4];
        BigEndian(crc, 0, (int)Crc(typeBytes, data));
        stream.Write(crc);
    }

    private static void BigEndian(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    private static uint Crc(byte[] type, byte[] data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in type.Concat(data))
        {
            crc ^= b;
            for (int i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }
}
