using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Core.WorldGen;

namespace CivDle.Logic.Capture;

/// <summary>
/// Velkoměsto pro trailer a snímky do obchodu: pozdní éra, asfaltové ulice
/// a zástavba, která houstne ke středu — arkologie a věžáky uprostřed,
/// činžáky a řadovky dál, průmysl na okraji, parky a služby rozeseté po
/// čtvrtích.
///
/// <para>Proč zvlášť od <see cref="CityFixture"/>: ta pěstuje město tak, jak
/// by ho hrál hráč v první éře a prvním měřítku — strop bydlení je tisíc lidí,
/// takže z „metropole" bylo městečko. Velkoměsto, ke kterému hráč dojde za
/// desítky hodin, se tu staví rovnou ladicími pákami (všechny technologie,
/// měřítko, položení bez ceny). Je to kulisa: ukazuje obsah hry, který
/// existuje, jen se k němu nástroj nedoklikává.</para>
///
/// <para>Deterministické: stejné semínko dá stejné město (výběr budov je
/// hash souřadnic bloku, ne náhoda).</para>
/// </summary>
public static class MetropolisFixture
{
    /// <summary>Kolik bloků na stranu (liché → město má střed).</summary>
    public const int BlocksPerSide = 25;

    /// <summary>Strana bloku zástavby (dlaždice); kolem něj vede ulice.</summary>
    public const int BlockSize = 4;

    /// <summary>Rozteč bloků = blok + ulice.</summary>
    public const int BlockPitch = BlockSize + 1;

    /// <summary>Kolik tiků se město po postavení usazuje (doprava, kouř, sídla, jména).</summary>
    private const int SettleTicks = 900;

    /// <summary>
    /// Postaví velkoměsto a vrátí simulaci a dlaždici jeho středu.
    /// </summary>
    public static (Simulation Simulation, int CenterX, int CenterY) Build(GameContent content, long seed)
    {
        var preset = content.WorldGen.Presets[content.WorldGen.DefaultPresetIndex];
        var sim = new Simulation(content, new ProceduralTerrain(content.Biomes, preset, seed), seed);
        sim.SkipTutorial();

        // Pozdní éra a velké měřítko: asfalt se značením, věžáky, arkologie.
        for (int i = 0; i < content.Techs.Count; i++)
        {
            sim.DebugGrantTech(i);
        }

        sim.DebugGrantAscensionLevels(4);
        var (originX, originY) = CityFixture.FindPrettySpot(sim, content, seed);

        var palette = new Palette(content);
        int half = BlocksPerSide / 2;
        for (int blockY = -half; blockY <= half; blockY++)
        {
            for (int blockX = -half; blockX <= half; blockX++)
            {
                int x = originX + blockX * BlockPitch;
                int y = originY + blockY * BlockPitch;
                float ring = Math.Max(Math.Abs(blockX), Math.Abs(blockY)) / (float)half;
                FillBlock(sim, palette, x, y, ring, Hash(blockX, blockY, seed));
            }
        }

        LayStreets(sim, originX, originY, half);
        sim.DebugCompleteConstruction();
        sim.DebugFillStorages();
        sim.DebugAddPopulation(1_000_000);
        for (int tick = 0; tick < SettleTicks; tick++)
        {
            sim.Tick();
        }

        sim.DebugCompleteConstruction(); // co mezitím začal guvernér, ať na snímku nevisí lešení
        return (sim, originX + BlockSize / 2, originY + BlockSize / 2);
    }

    /// <summary>
    /// Zastaví blok podle vzdálenosti od středu (0 = střed, 1 = okraj): čím blíž
    /// středu, tím vyšší a hustší domy; okraj je průmysl. Pár bloků v každém
    /// pásmu jsou parky a služby, ať čtvrti nejsou jednotvárné.
    /// </summary>
    private static void FillBlock(Simulation sim, Palette palette, int x, int y, float ring, uint hash)
    {
        int pick = (int)(hash % 100);
        int[] tier =
            ring < 0.12f ? palette.Downtown
            : ring < 0.4f ? palette.Towers
            : ring < 0.68f ? palette.Midtown
            : ring < 0.88f ? palette.Suburbs
            : palette.Industry;

        if (ring >= 0.12f && pick < 7 && palette.Parks.Length > 0)
        {
            tier = palette.Parks;
        }
        else if (ring >= 0.12f && ring < 0.88f && pick < 14 && palette.Services.Length > 0)
        {
            tier = palette.Services;
        }

        if (tier.Length == 0)
        {
            return;
        }

        // Blok se vyplní od rohu: každé místo zkusí budovu z pásma (podle
        // hashe), a když se nevejde, menší.
        var filled = new bool[BlockSize * BlockSize];
        int salt = 0;
        for (int ty = 0; ty < BlockSize; ty++)
        {
            for (int tx = 0; tx < BlockSize; tx++)
            {
                if (filled[ty * BlockSize + tx])
                {
                    continue;
                }

                for (int attempt = 0; attempt < tier.Length; attempt++)
                {
                    int defIndex = tier[(int)(((hash >> (salt++ % 24)) + (uint)attempt) % (uint)tier.Length)];
                    var def = sim.Content.Buildings[defIndex];
                    if (!Fits(filled, tx, ty, def.FootprintWidth, def.FootprintHeight))
                    {
                        continue;
                    }

                    if (sim.DebugPlaceBuilding(defIndex, x + tx, y + ty) == PlacementResult.Ok)
                    {
                        Mark(filled, tx, ty, def.FootprintWidth, def.FootprintHeight);
                        break;
                    }
                }
            }
        }
    }

    /// <summary>Ulice kolem všech bloků (mosty, kde to jde; voda se přeskočí).</summary>
    private static void LayStreets(Simulation sim, int originX, int originY, int half)
    {
        int from = -half * BlockPitch - 1;
        int to = half * BlockPitch + BlockSize;
        for (int line = -half; line <= half + 1; line++)
        {
            int street = line * BlockPitch - 1;
            for (int along = from; along <= to; along++)
            {
                sim.TryBuildRoad(originX + along, originY + street);
                sim.TryBuildRoad(originX + street, originY + along);
            }
        }
    }

    private static bool Fits(bool[] filled, int tx, int ty, int width, int height)
    {
        if (tx + width > BlockSize || ty + height > BlockSize)
        {
            return false;
        }

        for (int dy = 0; dy < height; dy++)
        {
            for (int dx = 0; dx < width; dx++)
            {
                if (filled[(ty + dy) * BlockSize + tx + dx])
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static void Mark(bool[] filled, int tx, int ty, int width, int height)
    {
        for (int dy = 0; dy < height; dy++)
        {
            for (int dx = 0; dx < width; dx++)
            {
                filled[(ty + dy) * BlockSize + tx + dx] = true;
            }
        }
    }

    private static uint Hash(int x, int y, long seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263) ^ (uint)seed;
            h = (h ^ (h >> 13)) * 1274126177;
            return h ^ (h >> 16);
        }
    }

    /// <summary>Budovy pro jednotlivá pásma města (jen ty, které obsah opravdu má).</summary>
    private sealed class Palette
    {
        public Palette(GameContent content)
        {
            Downtown = Pick(content, "arcology", "vertical_district", "high_rise", "apartment");
            Towers = Pick(content, "high_rise", "high_rise", "housing_block", "apartment");
            Midtown = Pick(content, "housing_block", "apartment", "tenement", "terrace_row");
            Suburbs = Pick(content, "townhouses", "terrace_row", "brick_house", "manor", "house");
            Industry = Pick(content, "factory", "electronics_fab", "computer_plant", "robotics_lab", "steel_mill", "warehouse", "solar_array");
            Parks = Pick(content, "city_park", "botanical_garden", "park", "fountain_square");
            Services = Pick(content, "market", "school", "university", "library", "temple", "research_lab");
        }

        public int[] Downtown { get; }

        public int[] Towers { get; }

        public int[] Midtown { get; }

        public int[] Suburbs { get; }

        public int[] Industry { get; }

        public int[] Parks { get; }

        public int[] Services { get; }

        private static int[] Pick(GameContent content, params string[] ids)
        {
            var found = new List<int>();
            foreach (string id in ids)
            {
                if (content.Buildings.TryIndexOf(id, out int index))
                {
                    found.Add(index);
                }
            }

            return found.ToArray();
        }
    }
}
