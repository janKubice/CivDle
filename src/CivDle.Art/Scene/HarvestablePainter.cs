using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Těžitelné uzly na terénu — strom na lese, kámen v horách (převod MonoGame
/// <c>HarvestableRenderer</c>, bod „na podlaze chci vidět ty věci").
///
/// <para>Biom určuje podobu (tajga jehličnany, džungle tropické stromy), sada
/// tvarů se střídá podle hashe a spolu se zrcadlením a odstínem se z lesa
/// stane porost, ne tapeta. Čím míň v uzlu zbývá, tím je menší; vytěžený
/// uzel zmizí, dokud nedoroste.</para>
///
/// <para>Dvě cesty: <see cref="Paint"/> kreslí stojící uzly po čtvercích
/// (síť, mění se zřídka) a přeskočí naklikané; <see cref="PaintChopped"/>
/// kreslí naklikané každý snímek (padají, dorůstají).</para>
/// </summary>
public sealed class HarvestablePainter
{
    private const int TileSize = 16;
    private const string ShadowId = "fx.shadow";
    private const string TreeId = "node.tree";

    private readonly GameContent _content;
    private readonly SpriteCatalog _sprites;

    /// <summary>Pro každý biom sada spritů těžitelného uzlu, nebo prázdné pole.</summary>
    private readonly string[][] _nodeSpritesByBiome;

    public HarvestablePainter(GameContent content, SpriteCatalog sprites)
    {
        _content = content;
        _sprites = sprites;
        _nodeSpritesByBiome = new string[content.Biomes.Count][];
        for (int i = 0; i < content.Biomes.Count; i++)
        {
            _nodeSpritesByBiome[i] = Array.Empty<string>();
            var yield = content.Biomes[i].ClickYield;
            if (yield is null)
            {
                continue;
            }

            _nodeSpritesByBiome[i] = SpritesFor(content.Biomes[i].Id, content.Resources[yield.ResourceIndex].Id);
        }
    }

    /// <summary>Kreslí se uzly při tomhle přiblížení?</summary>
    public static bool IsVisible(float zoom) => zoom >= DetailLevel.Harvestables;

    /// <summary>Stojící uzly ve čtverci dlaždic; naklikané (<paramref name="chops"/>) přeskočí.</summary>
    public void Paint(Simulation simulation, int minTileX, int minTileY, int tiles, HarvestChops? chops, IQuadSink sink)
    {
        for (int y = minTileY; y < minTileY + tiles; y++)
        {
            for (int x = minTileX; x < minTileX + tiles; x++)
            {
                if (chops?.StateAt(x, y) is not null)
                {
                    continue;
                }

                if (TryNode(simulation, x, y, out string? sprite, out float fullness))
                {
                    PaintNode(x, y, sprite!, fullness, state: null, rotation: 0f, sink);
                }
            }
        }
    }

    /// <summary>Naklikané uzly ve výřezu — padající strom, pařez, který dorůstá.</summary>
    public void PaintChopped(Simulation simulation, HarvestChops chops, int minTileX, int minTileY, int maxTileX, int maxTileY, IQuadSink sink)
    {
        foreach (var pair in chops)
        {
            var (x, y) = HarvestChops.Unpack(pair.Key);
            if (x < minTileX || x > maxTileX || y < minTileY || y > maxTileY)
            {
                continue;
            }

            if (TryNode(simulation, x, y, out string? sprite, out float fullness))
            {
                PaintNode(x, y, sprite!, fullness, pair.Value, rotation: 0f, sink);
            }
        }
    }

    /// <summary>
    /// Stojí na dlaždici uzel, který je vidět? Vrací sprite a plnost (0,45–1).
    /// Na zastavěné dlaždici, silnici ani v cizím městě nic neroste.
    /// </summary>
    public bool TryNode(Simulation simulation, int x, int y, out string? spriteKey, out float fullness)
    {
        fullness = 1f;
        var shapes = _nodeSpritesByBiome[simulation.BiomeAt(x, y)];
        spriteKey = shapes.Length > 0 ? shapes[(int)(Hash(x, y) % (ulong)shapes.Length)] : null;
        if (spriteKey is null && simulation.TryGetPlantedNode(x, y, out int plantedResource))
        {
            spriteKey = ResourceSprite(plantedResource); // zasazený háj se kreslí i těží jako přírodní
        }

        if (spriteKey is null
            || simulation.IsOccupied(x, y) || simulation.IsNpcOccupied(x, y)
            || simulation.HasRoadAt(x, y))
        {
            return false;
        }

        // Vytěžená dlaždice je prázdná, dokud nedoroste — a čím míň zbývá, tím je menší.
        int charges = simulation.NodeChargesLeft(x, y);
        if (charges == 0)
        {
            return false;
        }

        int capacity = simulation.NodeMaxCharges(x, y);
        fullness = capacity > 0 ? Math.Clamp(charges / (float)capacity, 0.45f, 1f) : 1f;
        return true;
    }

    /// <summary>
    /// Jeden uzel: stín u paty, pak strom (kotva dole uprostřed) — nebo pařez
    /// s dorůstajícím stromem, nebo strom v pádu.
    /// </summary>
    /// <param name="rotation">Náklon ve větru (F4; zatím 0).</param>
    public void PaintNode(int tileX, int tileY, string spriteKey, float fullness, HarvestChops.ChopState? state, float rotation, IQuadSink sink)
    {
        var texture = _sprites.Get(spriteKey);
        if (texture is null)
        {
            return;
        }

        // Jemný jitter velikosti/pozice per dlaždice, ať to není mřížka.
        ulong h = Hash(tileX, tileY);
        float sizeJitter = (0.82f + (h & 0xFF) / 255f * 0.36f) * fullness;
        int drawSize = (int)(TileSize * sizeJitter) + 2;
        int offsetX = (int)((h >> 8) % 5) - 2;
        float baseX = tileX * TileSize + TileSize * 0.5f + offsetX;
        float baseY = tileY * TileSize + TileSize - 1;
        bool isTree = spriteKey == TreeId;

        // Měkký kontaktní stín u paty, ať objekt sedí na terénu.
        if (_sprites.Get(ShadowId) is not null)
        {
            float shadowWidth = drawSize * 0.85f;
            float shadowHeight = drawSize * 0.32f;
            sink.Sprite(ShadowId, baseX - shadowWidth * 0.5f, baseY - 1f - shadowHeight * 0.5f, shadowWidth, shadowHeight, Rgba.White * 0.7f);
        }

        if (state is { RegrowTimer: > 0f })
        {
            // Zbytek po sběru (pařez, suť), který postupně dorůstá.
            float grow = 1f - state.RegrowTimer / HarvestChops.RegrowSeconds;
            string remnantId = isTree ? "node.stump" : "node.rubble";
            var remnant = _sprites.Get(remnantId);
            if (remnant is null)
            {
                remnantId = spriteKey;
                remnant = texture;
            }

            float remnantScale = (float)drawSize / remnant.Width * 0.8f;
            AnchoredBottom(remnantId, remnant, baseX, baseY, remnantScale, Rgba.White, flipX: false, rotation: 0f, sink);
            if (grow > 0.4f)
            {
                float scale = (float)drawSize / texture.Width * MathF.Max(0.3f, grow);
                AnchoredBottom(spriteKey, texture, baseX, baseY, scale, Rgba.White * (grow - 0.4f), flipX: false, rotation: 0f, sink);
            }

            return;
        }

        float shrink = state is null ? 1f : 1f - state.Clicks / (float)HarvestChops.ClicksToFell * 0.45f;
        if (!isTree)
        {
            rotation = 0f; // kámen se nekolébá — ve větru by vypadal jako guma
        }

        if (state is { FallTimer: > 0f })
        {
            float t = 1f - state.FallTimer / HarvestChops.FallSeconds;
            shrink = 1f - 0.45f;
            rotation = isTree ? -t * 1.4f : 0f; // strom se kácí, kámen se jen drolí
        }

        float finalScale = (float)drawSize / texture.Width * shrink;

        // Zrcadlení a odstín: uzel stojí na každé dlaždici biomu, tak ať se neopakuje.
        bool flip = (h & 0x10000) != 0;
        AnchoredBottom(spriteKey, texture, baseX, baseY, finalScale, NodeTint(h), flip, rotation, sink);
    }

    /// <summary>
    /// Drobná odchylka jasu a teploty jednoho uzlu (0,86–1,08, trocha do žluta)
    /// — dva sousední stromy nemají být doslova týž pixel.
    /// </summary>
    public static Rgba NodeTint(ulong hash)
    {
        float shade = 0.86f + ((hash >> 17) & 0xFF) / 255f * 0.22f;
        float warm = 0.96f + ((hash >> 25) & 0xFF) / 255f * 0.08f;
        return new Rgba(
            Math.Clamp(shade * warm, 0f, 1f),
            Math.Clamp(shade, 0f, 1f),
            Math.Clamp(shade * (1.96f - warm), 0f, 1f),
            1f);
    }

    /// <summary>Hash dlaždice uzlu (tvar, velikost, zrcadlení, odstín).</summary>
    public static ulong Hash(int x, int y)
    {
        ulong h = (uint)x * 0x9E3779B97F4A7C15UL ^ (uint)y * 0xBF58476D1CE4E5B9UL;
        h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
        return h ^ (h >> 31);
    }

    /// <summary>Sprite s kotvou dole uprostřed, stejnoměrně škálovaný (MonoGame origin = (šířka/2, výška)).</summary>
    private static void AnchoredBottom(
        string id, SpriteImage image, float baseX, float baseY, float scale, Rgba tint, bool flipX, float rotation, IQuadSink sink)
    {
        float width = image.Width * scale;
        float height = image.Height * scale;
        if (rotation == 0f)
        {
            sink.Sprite(id, baseX - width * 0.5f, baseY - height, width, height, tint, flipX);
            return;
        }

        sink.SpriteRotated(id, baseX, baseY, width, height, width * 0.5f, height, rotation, tint, flipX);
    }

    /// <summary>Sprite pro zasazený uzel podle suroviny (dřevo → strom, kámen → skála).</summary>
    private string ResourceSprite(int resourceIndex) => _content.Resources[resourceIndex].Id switch
    {
        "wood" => TreeId,
        "stone" => "node.rock",
        _ => TreeId,
    };

    /// <summary>
    /// Které tvary rostou v daném biomu: suroviny rozhodují o druhu uzlu
    /// (dřevo/kámen), biom o jeho podobě.
    /// </summary>
    private static string[] SpritesFor(string biomeId, string resourceId)
    {
        if (resourceId == "stone")
        {
            return new[] { "node.rock" };
        }

        if (resourceId != "wood")
        {
            return new[] { TreeId };
        }

        return biomeId switch
        {
            "taiga" => new[] { "deco.conifer", TreeId, "deco.conifer" },
            "highlands" => new[] { "deco.conifer", TreeId },
            "jungle" => new[] { "deco.jungle_tree", TreeId, "deco.jungle_tree" },
            "mangrove" => new[] { "deco.mangrove", "deco.jungle_tree" },
            "swamp" => new[] { "deco.mangrove", TreeId },
            _ => new[] { TreeId, "deco.broadleaf", TreeId },
        };
    }
}
