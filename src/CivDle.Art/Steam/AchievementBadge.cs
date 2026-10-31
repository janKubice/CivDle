using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Steam;

/// <summary>Stupeň odznaku — barva prstence.</summary>
public enum BadgeTier
{
    /// <summary>Běžný milník.</summary>
    Bronze,

    /// <summary>Dlouhá cesta nebo pozdní hra.</summary>
    Silver,

    /// <summary>Spoiler, nebo obří práh.</summary>
    Gold,
}

/// <summary>
/// Ikona achievementu (256×256, jak ji chce Steam): kruhový odznak v barvě
/// druhu achievementu, uprostřed <b>sprite ze hry</b> (budova, surovina, ikona
/// z HUD, planeta) a prstenec stupně.
///
/// <para><b>Proč sprity hry a ne piktogramy:</b> achievement „Postav pilu"
/// má na Steamu vypadat jako pila, kterou hráč staví — a sto stejných domečků
/// s jiným prstencem by se na stránce hry nedalo rozeznat. Sprity se zvětšují
/// celým násobkem bez vyhlazení, takže zůstane ostrý pixel art.</para>
///
/// <para>Zamčená verze je táž ikona odbarvená a ztmavená — Steam ji ukazuje
/// vedle odemčené, musí být poznat, že jde o tentýž achievement.</para>
/// </summary>
public sealed class AchievementBadge
{
    /// <summary>Strana ikony v pixelech (doporučení Steamworks).</summary>
    public const int Size = 256;

    /// <summary>Symbol hvězdy galaxie (kreslí se tvarem, ne spritem).</summary>
    public const string StarSymbol = "*star";

    /// <summary>Symbol mistrovské hvězdy.</summary>
    public const string MasterStarSymbol = "*master_star";

    private const float Radius = 122f;
    private const float RingWidth = 11f;
    private const int SymbolBox = 150;

    private readonly GameContent _content;
    private readonly SpriteCatalog _sprites;

    public AchievementBadge(GameContent content, SpriteCatalog sprites)
    {
        _content = content;
        _sprites = sprites;
    }

    /// <summary>Nakreslí ikonu (řádky shora, RGBA, průhledné okolí kruhu).</summary>
    public Rgba[] Paint(AchievementDef achievement, bool locked)
    {
        var pixels = new Rgba[Size * Size];
        var baseColor = ColorOf(achievement.Condition.Kind);
        var ring = TierColor(TierOf(achievement));
        float center = (Size - 1) * 0.5f;

        // Kruh s jemným svislým přechodem — plochá barva vypadá mrtvě.
        var top = Mix(baseColor, Rgba.White, 0.22f);
        var bottom = Mix(baseColor, Rgba.Black, 0.32f);
        for (int y = 0; y < Size; y++)
        {
            var row = Mix(top, bottom, y / (float)(Size - 1));
            for (int x = 0; x < Size; x++)
            {
                float d = MathF.Sqrt((x - center) * (x - center) + (y - center) * (y - center));
                float cover = Math.Clamp(Radius - d + 0.5f, 0f, 1f);
                if (cover <= 0f)
                {
                    continue;
                }

                var color = row;
                if (d > Radius - RingWidth)
                {
                    // Prstenec: světlejší horní hrana, tmavší vnější lem.
                    float t = (d - (Radius - RingWidth)) / RingWidth;
                    color = Mix(Mix(ring, Rgba.White, 0.25f * (1f - y / (float)Size)), Mix(ring, Rgba.Black, 0.35f), t * t);
                }
                else if (d > Radius - RingWidth - 6f)
                {
                    color = Mix(row, Rgba.Black, 0.25f); // stín pod prstencem
                }

                pixels[y * Size + x] = new Rgba(color.R, color.G, color.B, (byte)(255 * cover));
            }
        }

        PaintSymbol(pixels, SymbolOf(achievement));
        if (locked)
        {
            Desaturate(pixels);
        }

        return pixels;
    }

    /// <summary>
    /// Co je uprostřed: ID spritu knihovny, nebo <see cref="StarSymbol"/>
    /// / <see cref="MasterStarSymbol"/>.
    /// </summary>
    public string SymbolOf(AchievementDef achievement)
    {
        if (achievement.Icon is { } icon)
        {
            return icon; // data mají přednost (rozliší achievementy téže metriky)
        }

        var condition = achievement.Condition;
        long target = condition.Target;
        switch (condition.Kind)
        {
            case MetricKind.Harvested:
                return _content.Resources[condition.Param].Id == "stone" ? "node.rock" : "node.tree";
            case MetricKind.ResourceStock:
                return "icon." + _content.Resources[condition.Param].Id;
            case MetricKind.BuildingOfType:
            case MetricKind.ProjectsCompleted when condition.Param >= 0:
                return "building." + _content.Buildings[condition.Param].Id;
            case MetricKind.ResearchedTech:
                var unlocked = _content.Techs[condition.Param].UnlockedBuildingIndices;
                return unlocked.Count > 0 ? "building." + _content.Buildings[unlocked[0]].Id : "ui.tech";
            case MetricKind.TotalBuildings:
                return target <= 10 ? "building.house" : target <= 100 ? "ui.build" : "ui.settlements";
            case MetricKind.Population:
                return target < 1000 ? "agent.person" : target < 1_000_000 ? "ui.settlements" : "ui.home";
            case MetricKind.SettlementsOfRank:
                return "ui.settlements";
            case MetricKind.AscensionLevel:
                return target >= 4 ? "orbit.planet" : "ui.ascend";
            case MetricKind.DayNumber:
                return "ui.chronicle";
            case MetricKind.PlantedNodes:
                return target >= 250 ? "deco.conifer" : "ui.plant";
            case MetricKind.TerraformedTiles:
                return "ui.terraform";
            case MetricKind.MergedBuildings:
                return "icon.merge";
            case MetricKind.WondersCompleted:
            case MetricKind.ChallengesWon:
                return "ui.trophy";
            case MetricKind.Megastructures:
                return "building.orbital_ring";
            case MetricKind.Prayers:
                return "ui.faith";
            case MetricKind.CitiesJoined:
                return "agent.caravan";
            case MetricKind.Explored:
                return target >= 10_000 ? "agent.airship" : "agent.balloon";
            case MetricKind.GrandWorkStage:
                return "ui.grandwork";
            case MetricKind.Satellites:
                return "orbit.comm_array";
            case MetricKind.ContractsCompleted:
                return "ui.contracts";
            case MetricKind.DefenceWaves:
                return "ui.frontier";
            case MetricKind.Colonies:
                return target >= 6 ? "orbit.planet" : "agent.shuttle";
            case MetricKind.GalaxyStars:
                return StarSymbol;
            case MetricKind.MasterStars:
                return MasterStarSymbol;
            case MetricKind.TradeRoutes:
                return "agent.airship";
            default:
                return "ui.trophy";
        }
    }

    /// <summary>Stupeň: spoiler nebo obří práh zlatý, dlouhá cesta stříbrná, jinak bronz.</summary>
    public static BadgeTier TierOf(AchievementDef achievement)
    {
        long target = achievement.Condition.Target;
        if (achievement.Hidden || target >= 10_000)
        {
            return BadgeTier.Gold;
        }

        bool late = achievement.Condition.Kind is MetricKind.Megastructures or MetricKind.GrandWorkStage
            or MetricKind.Satellites or MetricKind.ContractsCompleted or MetricKind.DefenceWaves
            or MetricKind.ProjectsCompleted or MetricKind.SettlementsOfRank or MetricKind.ChallengesWon;
        return late || target >= 250 ? BadgeTier.Silver : BadgeTier.Bronze;
    }

    private void PaintSymbol(Rgba[] pixels, string symbol)
    {
        if (symbol == StarSymbol || symbol == MasterStarSymbol)
        {
            PaintStar(pixels, symbol == MasterStarSymbol);
            return;
        }

        if (_sprites.Get(symbol) is not { } image)
        {
            throw new InvalidOperationException($"Ikona achievementu chce sprite '{symbol}', který knihovna nemá.");
        }

        int scale = Math.Max(1, SymbolBox / Math.Max(image.Width, image.Height));
        int width = image.Width * scale;
        int height = image.Height * scale;
        int left = (Size - width) / 2;
        int top = (Size - height) / 2 + 4;

        // Stín pod spritem (posunutý dolů a doprava) — sprite se oddělí od kruhu.
        int shadow = Math.Max(3, scale);
        Blit(pixels, image, left + shadow, top + shadow, scale, tint: new Rgba(0, 0, 0, 110), silhouette: true);
        Blit(pixels, image, left, top, scale, tint: Rgba.White, silhouette: false);
    }

    private static void Blit(Rgba[] pixels, SpriteImage image, int left, int top, int scale, Rgba tint, bool silhouette)
    {
        for (int y = 0; y < image.Height * scale; y++)
        {
            int py = top + y;
            if (py < 0 || py >= Size)
            {
                continue;
            }

            for (int x = 0; x < image.Width * scale; x++)
            {
                int px = left + x;
                if (px < 0 || px >= Size)
                {
                    continue;
                }

                var src = image.At(x / scale, y / scale);
                if (src.A == 0)
                {
                    continue;
                }

                var color = silhouette ? new Rgba(tint.R, tint.G, tint.B, (byte)(tint.A * src.A / 255)) : src;
                int at = py * Size + px;
                pixels[at] = Over(pixels[at], color);
            }
        }
    }

    /// <summary>Pěticípá hvězda (zlatá, mistrovská bílá se zlatým lemem a malou hvězdičkou).</summary>
    private static void PaintStar(Rgba[] pixels, bool master)
    {
        var fill = master ? new Rgba(255, 250, 235) : new Rgba(255, 214, 92);
        var edge = new Rgba(196, 140, 40);
        Star(pixels, 128f, 132f, 70f, 29f, new Rgba(0, 0, 0, 90), dx: 5, dy: 6);
        Star(pixels, 128f, 132f, 70f, 29f, edge, 0, 0);
        Star(pixels, 128f, 132f, 60f, 24f, fill, 0, 0);
        if (master)
        {
            Star(pixels, 186f, 78f, 22f, 9f, edge, 0, 0);
            Star(pixels, 186f, 78f, 17f, 7f, new Rgba(255, 214, 92), 0, 0);
        }
    }

    private static void Star(Rgba[] pixels, float cx, float cy, float outer, float inner, Rgba color, int dx, int dy)
    {
        var points = new (float X, float Y)[10];
        for (int i = 0; i < 10; i++)
        {
            float r = i % 2 == 0 ? outer : inner;
            float angle = -MathF.PI / 2f + i * MathF.PI / 5f;
            points[i] = (cx + dx + MathF.Cos(angle) * r, cy + dy + MathF.Sin(angle) * r);
        }

        for (int y = (int)(cy + dy - outer); y <= (int)(cy + dy + outer); y++)
        {
            for (int x = (int)(cx + dx - outer); x <= (int)(cx + dx + outer); x++)
            {
                if (x >= 0 && x < Size && y >= 0 && y < Size && Inside(points, x + 0.5f, y + 0.5f))
                {
                    pixels[y * Size + x] = Over(pixels[y * Size + x], color);
                }
            }
        }
    }

    private static bool Inside((float X, float Y)[] polygon, float x, float y)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
        {
            if ((polygon[i].Y > y) != (polygon[j].Y > y)
                && x < (polygon[j].X - polygon[i].X) * (y - polygon[i].Y) / (polygon[j].Y - polygon[i].Y) + polygon[i].X)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    private static void Desaturate(Rgba[] pixels)
    {
        for (int i = 0; i < pixels.Length; i++)
        {
            var p = pixels[i];
            int grey = (p.R * 30 + p.G * 59 + p.B * 11) / 100;
            int dark = grey * 55 / 100 + 30;
            pixels[i] = new Rgba(dark, dark, dark + 4, p.A);
        }
    }

    private static Rgba ColorOf(MetricKind kind) => kind switch
    {
        MetricKind.Harvested => new Rgba(140, 90, 40),
        MetricKind.ResourceStock => new Rgba(170, 120, 55),
        MetricKind.BuildingOfType or MetricKind.TotalBuildings or MetricKind.ProjectsCompleted => new Rgba(200, 140, 70),
        MetricKind.Population or MetricKind.SettlementsOfRank => new Rgba(90, 150, 90),
        MetricKind.ResearchedTech => new Rgba(80, 150, 190),
        MetricKind.AscensionLevel => new Rgba(150, 100, 200),
        MetricKind.CitiesJoined => new Rgba(190, 110, 90),
        MetricKind.Explored => new Rgba(100, 160, 170),
        MetricKind.DayNumber => new Rgba(120, 130, 150),
        MetricKind.PlantedNodes => new Rgba(80, 160, 80),
        MetricKind.MergedBuildings => new Rgba(170, 150, 90),
        MetricKind.TerraformedTiles => new Rgba(150, 120, 80),
        MetricKind.WondersCompleted or MetricKind.Megastructures => new Rgba(210, 175, 90),
        MetricKind.Prayers => new Rgba(170, 150, 200),
        MetricKind.GrandWorkStage => new Rgba(170, 110, 70),
        MetricKind.Satellites => new Rgba(70, 95, 160),
        MetricKind.ContractsCompleted => new Rgba(185, 145, 65),
        MetricKind.DefenceWaves => new Rgba(165, 75, 70),
        MetricKind.Colonies or MetricKind.GalaxyStars or MetricKind.MasterStars or MetricKind.TradeRoutes => new Rgba(58, 62, 128),
        MetricKind.ChallengesWon => new Rgba(190, 150, 60),
        _ => new Rgba(120, 120, 130),
    };

    private static Rgba TierColor(BadgeTier tier) => tier switch
    {
        BadgeTier.Gold => new Rgba(235, 200, 110),
        BadgeTier.Silver => new Rgba(205, 210, 220),
        _ => new Rgba(190, 140, 95),
    };

    private static Rgba Mix(Rgba a, Rgba b, float t) => new(
        (int)(a.R + (b.R - a.R) * t),
        (int)(a.G + (b.G - a.G) * t),
        (int)(a.B + (b.B - a.B) * t),
        (int)(a.A + (b.A - a.A) * t));

    private static Rgba Over(Rgba under, Rgba over)
    {
        float a = over.A / 255f;
        float outA = a + under.A / 255f * (1f - a);
        if (outA <= 0f)
        {
            return Rgba.Transparent;
        }

        return new Rgba(
            (int)((over.R * a + under.R * (under.A / 255f) * (1f - a)) / outA),
            (int)((over.G * a + under.G * (under.A / 255f) * (1f - a)) / outA),
            (int)((over.B * a + under.B * (under.A / 255f) * (1f - a)) / outA),
            (int)(outA * 255f));
    }
}
