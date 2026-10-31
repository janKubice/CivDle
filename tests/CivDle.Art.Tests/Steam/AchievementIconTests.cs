using System.IO.Compression;
using CivDle.Art.Steam;
using CivDle.Core.Content;
using CivDle.Core.Platform;
using CivDle.Logic.Primitives;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Ikony achievementů pro Steam (256×256, <see cref="AchievementBadge"/>).
///
/// <para>Ikony leží v <c>docs/steam/generated/achievement-icons</c> pojmenované
/// tak, jak je chce hromadný import Steamworks (<c>API_ACHIEVED.png</c>,
/// <c>API_UNACHIEVED.png</c>). Po změně achievementů nebo spritů se obnoví
/// příkazem <c>STEAM_ICONS=1 dotnet test --filter AchievementIcon</c>; jinak
/// test jen hlídá, že ke každému achievementu ikony jsou a žádné nepřebývají.</para>
/// </summary>
public sealed class AchievementIconTests
{
    [Fact]
    public void EveryAchievementHasASymbolTheLibraryCanDraw()
    {
        var (content, badge) = Badge();
        foreach (var achievement in content.Achievements.All)
        {
            var pixels = badge.Paint(achievement, locked: false); // chybějící sprite = výjimka
            Assert.Equal(AchievementBadge.Size * AchievementBadge.Size, pixels.Length);
        }
    }

    [Fact]
    public void TheBadgeIsARoundIconOnTransparency()
    {
        var (content, badge) = Badge();
        var pixels = badge.Paint(content.Achievements[0], locked: false);
        int center = AchievementBadge.Size / 2;

        Assert.Equal(0, pixels[0].A); // roh je průhledný
        Assert.Equal(255, pixels[center * AchievementBadge.Size + center].A); // střed kryje kruh
        Assert.Equal(255, pixels[10 * AchievementBadge.Size + center].A); // horní okraj kruhu
    }

    [Fact]
    public void ALockedBadgeIsTheSameShapeWithoutColour()
    {
        var (content, badge) = Badge();
        var achievement = content.Achievements.All.First(a => a.Id == "sawyer");
        var open = badge.Paint(achievement, locked: false);
        var locked = badge.Paint(achievement, locked: true);

        for (int i = 0; i < open.Length; i++)
        {
            Assert.Equal(open[i].A, locked[i].A);
            Assert.True(Math.Abs(locked[i].R - locked[i].G) <= 4 && Math.Abs(locked[i].B - locked[i].G) <= 4, "zamčená je šedá");
        }
    }

    [Fact]
    public void ASmallBadgeForTheGameFitsEveryAchievement()
    {
        // Obrazovka ve hře kreslí 64 px rovnou (bez zmenšování 256 px): i velký
        // sprite megastruktury se musí vejít do kruhu, ne přetéct přes okraj.
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        var badge = new AchievementBadge(content, new SpriteCatalog(content.Fauna, content.Buildings.All), size: 64);
        foreach (var achievement in content.Achievements.All)
        {
            var pixels = badge.Paint(achievement, locked: false);
            Assert.Equal(64 * 64, pixels.Length);
            Assert.Equal(0, pixels[0].A); // roh zůstal průhledný — nic nepřeteklo
            Assert.Equal(0, pixels[63].A);
            Assert.Equal(255, pixels[32 * 64 + 32].A);
        }
    }

    [Fact]
    public void DifferentAchievementsLookDifferent()
    {
        // Sto stejných domečků s jiným prstencem by se na Steamu nedalo rozeznat.
        var (content, badge) = Badge();
        var symbols = content.Achievements.All.Select(badge.SymbolOf).ToList();

        Assert.True(symbols.Distinct().Count() >= 60, $"jen {symbols.Distinct().Count()} různých symbolů na {symbols.Count} achievementů");
    }

    [Fact]
    public void TheIconsForSteamworksAreInPlace()
    {
        var (content, badge) = Badge();
        string folder = Path.Combine(RepositoryRoot(), "docs", "steam", "generated", "achievement-icons");
        if (Environment.GetEnvironmentVariable("STEAM_ICONS") == "1")
        {
            Export(content, badge, folder);
        }

        var expected = new HashSet<string>(StringComparer.Ordinal);
        foreach (var achievement in content.Achievements.All)
        {
            string api = PlatformCatalog.AchievementApiName(achievement.Id);
            expected.Add(api + "_ACHIEVED.png");
            expected.Add(api + "_UNACHIEVED.png");
        }

        var present = Directory.Exists(folder)
            ? Directory.GetFiles(folder, "*.png").Select(Path.GetFileName).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string?>();
        const string hint = " — spusť STEAM_ICONS=1 dotnet test --filter AchievementIcon";
        Assert.True(expected.SetEquals(present!), $"ikony nesedí s achievementy{hint}");
    }

    private static void Export(GameContent content, AchievementBadge badge, string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (string stale in Directory.GetFiles(folder, "*.png"))
        {
            File.Delete(stale); // ikony vyřazených achievementů
        }

        const int columns = 10;
        const int cell = AchievementBadge.Size / 2;
        int rows = (content.Achievements.Count + columns - 1) / columns;
        var sheet = new Rgba[columns * cell * rows * cell];
        for (int i = 0; i < sheet.Length; i++)
        {
            sheet[i] = new Rgba(32, 34, 40);
        }

        for (int index = 0; index < content.Achievements.Count; index++)
        {
            var achievement = content.Achievements[index];
            string api = PlatformCatalog.AchievementApiName(achievement.Id);
            var open = badge.Paint(achievement, locked: false);
            WritePng(Path.Combine(folder, api + "_ACHIEVED.png"), AchievementBadge.Size, AchievementBadge.Size, open);
            WritePng(Path.Combine(folder, api + "_UNACHIEVED.png"), AchievementBadge.Size, AchievementBadge.Size, badge.Paint(achievement, locked: true));
            Downsample(open, sheet, columns * cell, index % columns * cell, index / columns * cell);
        }

        WritePng(Path.Combine(folder, "..", "achievement-icons-overview.png"), columns * cell, rows * cell, sheet);
    }

    /// <summary>Zmenší ikonu na polovinu (průměr 2×2) do archu přehledu.</summary>
    private static void Downsample(Rgba[] icon, Rgba[] sheet, int sheetWidth, int left, int top)
    {
        const int half = AchievementBadge.Size / 2;
        for (int y = 0; y < half; y++)
        {
            for (int x = 0; x < half; x++)
            {
                int r = 0, g = 0, b = 0, a = 0;
                for (int dy = 0; dy < 2; dy++)
                {
                    for (int dx = 0; dx < 2; dx++)
                    {
                        var p = icon[(y * 2 + dy) * AchievementBadge.Size + x * 2 + dx];
                        r += p.R * p.A;
                        g += p.G * p.A;
                        b += p.B * p.A;
                        a += p.A;
                    }
                }

                if (a == 0)
                {
                    continue;
                }

                var under = sheet[(top + y) * sheetWidth + left + x];
                float alpha = a / (4f * 255f);
                sheet[(top + y) * sheetWidth + left + x] = new Rgba(
                    (int)(r / (float)a * alpha + under.R * (1 - alpha)),
                    (int)(g / (float)a * alpha + under.G * (1 - alpha)),
                    (int)(b / (float)a * alpha + under.B * (1 - alpha)));
            }
        }
    }

    private static (GameContent Content, AchievementBadge Badge) Badge()
    {
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        var sprites = new SpriteCatalog(content.Fauna, content.Buildings.All);
        return (content, new AchievementBadge(content, sprites));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "CivDle.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Kořen repozitáře (CivDle.sln) nenalezen.");
    }

    /// <summary>PNG s alfa kanálem (RGBA, 8 bitů) bez knihoven.</summary>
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
        using (var z = new ZLibStream(raw, CompressionLevel.SmallestSize, leaveOpen: true))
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
            for (int k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
            }
        }

        return crc ^ 0xFFFFFFFF;
    }
}
