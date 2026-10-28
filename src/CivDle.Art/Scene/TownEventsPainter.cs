using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Life;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Kresba událostí ve městě (převod kreslení MonoGame <c>BubbleSystem</c>,
/// <c>GoldenSpawnSystem</c>, <c>CaravanSystem</c> a <c>MarketRenderer</c>):
/// bubliny s ikonou suroviny, třpytivý zlatý úlovek, karavana (doprovázená
/// zezlátne) a stánky trhu, které rostou ze země.
///
/// <para>Velikosti spritů a ID ikon po surovinách se zjistí jednou — skládat
/// <c>"icon." + id</c> za snímek by byla alokace.</para>
/// </summary>
public sealed class TownEventsPainter
{
    private const int TileSize = BuildingGeometry.TileSize;
    private const int StallCount = 5;

    private static readonly (int Dx, int Dy)[] StallLayout = { (-1, 0), (1, 0), (0, -1), (-1, 1), (1, 1) };

    private static readonly Rgba[] Awnings =
    {
        new(206, 108, 92), new(210, 176, 96), new(132, 160, 190), new(176, 130, 178), new(146, 176, 124),
    };

    private static readonly Rgba EscortGold = new(255, 220, 140);

    private readonly GameContent _content;
    private readonly SpriteCatalog _sprites;
    private readonly string?[] _iconIds;
    private readonly string _caravanId;

    public TownEventsPainter(GameContent content, SpriteCatalog sprites)
    {
        _content = content;
        _sprites = sprites;
        _iconIds = new string?[content.Resources.Count];
        for (int i = 0; i < _iconIds.Length; i++)
        {
            string id = $"icon.{content.Resources[i].Id}";
            _iconIds[i] = sprites.Get(id) is null ? null : id;
        }

        _caravanId = sprites.Get("agent.caravan") is null ? "agent.cart" : "agent.caravan";
    }

    /// <summary>Bubliny a zlatý úlovek — jen zblízka (jako tvorové).</summary>
    public void PaintCollectibles(Bubbles bubbles, GoldenSpawn golden, float zoom, IQuadSink sink)
    {
        if (zoom < DetailLevel.Creatures)
        {
            return;
        }

        for (int i = 0; i < bubbles.Count; i++)
        {
            ref readonly var bubble = ref bubbles[i];
            float wobble = MathF.Sin(bubble.Age * 3f) * 3f;
            float fade = bubble.Age > Bubbles.LifeSeconds - 2f ? (Bubbles.LifeSeconds - bubble.Age) / 2f : 1f;
            Centered("fx.bubble", bubble.X, bubble.Y + wobble, TileSize * 1.3f, Rgba.White * fade, sink);
            if (_iconIds[bubble.ResourceIndex] is { } icon)
            {
                Centered(icon, bubble.X, bubble.Y + wobble, TileSize * 0.8f, Rgba.White * fade, sink);
            }
        }

        if (golden.IsActive)
        {
            float life = (float)golden.Current.LifeSeconds;
            float pulse = 1f + 0.15f * MathF.Sin(golden.Age * 6f);
            float fade = golden.Age > life - 1.5f ? (life - golden.Age) / 1.5f : 1f;
            Centered(golden.Current.Sprite, golden.X, golden.Y, TileSize * 1.3f * pulse, Rgba.White * fade, sink);
        }
    }

    /// <summary>Karavana na cestě a stánky trhu.</summary>
    public void PaintTrade(Caravans caravans, Market market, IQuadSink sink)
    {
        if (market.IsOpen && market.StallScale > 0.01f)
        {
            float scale = market.StallScale;
            for (int i = 0; i < StallCount; i++)
            {
                var (dx, dy) = StallLayout[i];

                // Stánek roste od země nahoru — šířka zůstává, horní hrana klesá.
                int height = Math.Max(1, (int)(TileSize * scale));
                int x = (market.TileX + dx) * TileSize;
                int y = (market.TileY + dy) * TileSize + (TileSize - height);
                sink.Sprite("building.market", x, y, TileSize, height, Rgba.White);

                // Pruh plachty — odliší trh od řady krámků i z dálky.
                int awning = Math.Max(1, (int)(TileSize * 0.28f * scale));
                sink.Sprite("fx.shadow", x, y, TileSize, awning, Awnings[i % Awnings.Length] * 0.9f);
            }
        }

        if (caravans.IsActive && _sprites.Get(_caravanId) is { } image)
        {
            // Doprovázená karavana zezlátne — hráč vidí, že klikání něco dělá.
            var tint = Rgba.Lerp(Rgba.White, EscortGold, caravans.EscortClicks / (float)Caravans.MaxEscortClicks);
            sink.Sprite(_caravanId, caravans.X - image.Width * 0.5f, caravans.Y - image.Height, image.Width, image.Height, tint, caravans.FacingLeft);
            if (caravans.Driver is { Avatar: { } avatar })
            {
                PaintAvatar(avatar, caravans.X, caravans.Y - image.Height, sink);
            }
        }
    }

    /// <summary>Velikost obličeje kamaráda nad vozem (světové pixely).</summary>
    public const int AvatarSize = 20;

    /// <summary>
    /// Obličej kamaráda nad vozem (MonoGame <c>CaravanSystem.Draw</c>): obrázek
    /// profilu se stínem pod ním. Jméno kreslí nápis doprovodu — tady je jen
    /// obrázek, protože ten patří ke karavaně.
    /// </summary>
    /// <param name="centerX">Střed vozu.</param>
    /// <param name="roofY">Horní hrana vozu.</param>
    public static void PaintAvatar(string avatarId, float centerX, float roofY, IQuadSink sink)
    {
        float x = centerX - AvatarSize * 0.5f;
        float y = roofY - AvatarSize - 4f;
        sink.Sprite("fx.shadow", x - 3f, y - 3f, AvatarSize + 6f, AvatarSize + 6f, Rgba.Black * 0.35f);
        sink.Sprite(avatarId, x, y, AvatarSize, AvatarSize, Rgba.White);
    }

    private void Centered(string id, float x, float y, float size, Rgba tint, IQuadSink sink)
    {
        if (_sprites.Get(id) is not { } image)
        {
            return;
        }

        float height = size * image.Height / image.Width;
        sink.Sprite(id, x - size * 0.5f, y - height * 0.5f, size, height, tint);
    }
}

/// <summary>
/// Slavnost (převod kreslení MonoGame <c>FestivalRenderer</c>): girlandy
/// světýlek nad silnicemi (každá čtvrtá dlaždice, barva z hashe) a lampiony
/// stoupající z dolního okraje. Aditivně — jsou to světla.
/// </summary>
public static class FestivalPainter
{
    /// <summary>Barvy lampionů a světýlek.</summary>
    public static readonly Rgba[] LanternColors =
    {
        new(255, 176, 96), new(255, 122, 108), new(255, 220, 132), new(190, 150, 255),
    };

    /// <summary>Nad kolik dlaždic ve výřezu se girlandy nekreslí (byly by pod pixel).</summary>
    public const long MaxGarlandTiles = 40_000;

    private const int TileSize = BuildingGeometry.TileSize;

    /// <summary>Girlandy a lampiony.</summary>
    /// <param name="view">Výřez v pixelech světa.</param>
    public static void Paint(Festival festival, Simulation simulation, RectI view, IQuadSink sink)
    {
        if (!festival.IsVisible)
        {
            return;
        }

        int minX = FloorDiv(view.Left, TileSize);
        int minY = FloorDiv(view.Top, TileSize);
        int maxX = -FloorDiv(-view.Right, TileSize);
        int maxY = -FloorDiv(-view.Bottom, TileSize);
        if ((long)(maxX - minX) * (maxY - minY) <= MaxGarlandTiles)
        {
            int lightSize = Math.Max(2, TileSize / 6);
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    if (!simulation.IsRoad(x, y))
                    {
                        continue;
                    }

                    // Ne na každou dlaždici: hustá řada světel splyne v čáru.
                    uint hash = Hash(x, y);
                    if ((hash & 3) != 0)
                    {
                        continue;
                    }

                    var color = LanternColors[(int)((hash >> 8) % (uint)LanternColors.Length)];
                    int offset = (int)((hash >> 16) % (uint)Math.Max(1, TileSize - lightSize));
                    sink.Fill(new RectI(x * TileSize + offset, y * TileSize + TileSize / 3, lightSize, lightSize), color * (0.85f * festival.Fade));
                }
            }
        }

        int size = Math.Max(3, TileSize / 4);
        for (int i = 0; i < Festival.MaxLanterns; i++)
        {
            ref readonly var lantern = ref festival[i];
            if (!lantern.Alive)
            {
                continue;
            }

            // Dohasíná ke konci života — odplouvající světlo, ne vypnutá žárovka.
            float life = 1f - lantern.Age / Festival.LanternLifeSeconds;
            sink.Fill(new RectI((int)lantern.X, (int)lantern.Y, size, size), LanternColors[lantern.Color] * (life * festival.Fade * 0.9f));
        }
    }

    private static uint Hash(int x, int y)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393) ^ (uint)(y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            return h ^ (h >> 16);
        }
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
}
