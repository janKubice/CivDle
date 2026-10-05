using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Art.Scene;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Inspektor úzkých hrdel — pravidlo, jakou barvu která budova dostane.
///
/// <para>Je to rozhodnutí o hře, ne o kreslení: co se počítá jako úzké hrdlo
/// a co má přednost, když jich je víc naráz. Proto se to testuje bez okna.</para>
/// </summary>
public class StallOverlayTests
{
    [Fact]
    public void AWorkingBuildingIsGreen()
    {
        var (sim, content) = World();
        var building = Instance(content, "lumber_camp", BuildingStall.None);

        var color = StallOverlayPainter.ColorFor(sim, building, Def(content, "lumber_camp"));

        Assert.Equal(StallOverlayPainter.Legend[0].Color, color);
    }

    [Theory]
    [InlineData(BuildingStall.MissingInput, 1)]
    [InlineData(BuildingStall.NoWorkers, 2)]
    [InlineData(BuildingStall.NoTerrain, 3)]
    [InlineData(BuildingStall.OutputFull, 4)] // simulací hlášený plný sklad = tatáž barva jako odhad z overlaye
    [InlineData(BuildingStall.UnderConstruction, 5)]
    public void EveryReasonHasItsOwnColour(BuildingStall stall, int legendSlot)
    {
        // Kdyby dvě příčiny sdílely barvu, hráč by z mapy nepoznal, co řešit.
        var (sim, content) = World();
        var building = Instance(content, "lumber_camp", stall);

        var color = StallOverlayPainter.ColorFor(sim, building, Def(content, "lumber_camp"));

        Assert.Equal(StallOverlayPainter.Legend[legendSlot].Color, color);
    }

    [Fact]
    public void AllLegendColoursDiffer()
    {
        // Legenda o šesti položkách je k ničemu, když dvě vypadají stejně.
        var colors = StallOverlayPainter.Legend.Select(entry => entry.Color).ToList();

        Assert.Equal(colors.Count, colors.Distinct().Count());
    }

    [Fact]
    public void AFullStoreIsItsOwnWarning()
    {
        // Budova nestojí, ale vyrábí naprázdno. Ze samotné simulace se to
        // nepozná — plný sklad výrobu nezastaví, jen se přebytek ztrácí.
        var (sim, content) = World();
        for (int i = 0; i < sim.ResourceCount; i++)
        {
            sim.AddResource(i, sim.GetStorageCap(i));
        }

        var building = Instance(content, "lumber_camp", BuildingStall.None);
        var color = StallOverlayPainter.ColorFor(sim, building, Def(content, "lumber_camp"));

        Assert.Equal(StallOverlayPainter.Legend[4].Color, color);
    }

    [Fact]
    public void AStallBeatsAFullStore()
    {
        // Budova bez vstupu není "ucpaná skladem", i kdyby byl sklad plný —
        // řešení je jiné a barva to musí říct správně.
        var (sim, content) = World();
        for (int i = 0; i < sim.ResourceCount; i++)
        {
            sim.AddResource(i, sim.GetStorageCap(i));
        }

        var building = Instance(content, "sawmill", BuildingStall.MissingInput);
        var color = StallOverlayPainter.ColorFor(sim, building, Def(content, "sawmill"));

        Assert.Equal(StallOverlayPainter.Legend[1].Color, color);
    }

    [Fact]
    public void ABuildingWithoutOutputNeverLooksClogged()
    {
        // Dům ani park nic nevyrábějí, takže se ucpat nemůžou. Bez téhle
        // výjimky by při plných skladech zežloutlo celé město.
        var (sim, content) = World();
        for (int i = 0; i < sim.ResourceCount; i++)
        {
            sim.AddResource(i, sim.GetStorageCap(i));
        }

        var building = Instance(content, "house", BuildingStall.None);
        var color = StallOverlayPainter.ColorFor(sim, building, Def(content, "house"));

        Assert.Equal(StallOverlayPainter.Legend[0].Color, color);
    }

    [Fact]
    public void LegendSlotAgreesWithTheColour()
    {
        // Počty v legendě a barvy na mapě musí plynout z jednoho pravidla.
        var (sim, content) = World();
        var building = Instance(content, "lumber_camp", BuildingStall.NoWorkers);

        int slot = StallOverlayPainter.LegendSlot(sim, building, Def(content, "lumber_camp"));

        Assert.Equal(
            StallOverlayPainter.ColorFor(sim, building, Def(content, "lumber_camp")),
            StallOverlayPainter.Legend[slot].Color);
    }

    [Fact]
    public void AFactoryOutOfTheGridIsNotGreen()
    {
        // Nedostatek proudu budovu nezastaví, jen ji zpomalí — takže se
        // netváří jako zastavená a inspektor ji dřív barvil zeleně. Továrna
        // na třetinovém výkonu ale JE úzké hrdlo a hráč nemá jak zjistit, že
        // stojí mimo dosah elektrárny.
        var (sim, content) = World();
        var powered = Powered(content);

        // Budovu je potřeba opravdu postavit: síť se ptá na dlaždici, a dokud
        // tam nic nestojí, není tam ani poptávka po proudu.
        Assert.True(content.Buildings.TryIndexOf(powered.Id, out int index));
        sim.SkipTutorial();
        for (int i = 0; i < content.Techs.Count; i++)
        {
            sim.DebugGrantTech(i); // budovy na proud jsou za technologiemi
        }

        Assert.Equal(PlacementResult.Ok, sim.TryPlaceBuildingFree(index, 0, 0));

        var color = StallOverlayPainter.ColorFor(sim, sim.Buildings[0], powered);

        Assert.NotEqual(StallOverlayPainter.Legend[0].Color, color);
    }

    [Fact]
    public void ABuildingThatNeedsNoPowerIsNeverBlamedForIt()
    {
        // U parku by „chybí proud" byla nesmyslná výtka.
        var (sim, content) = World();
        var park = Def(content, "park");
        Assert.Equal(0, park.PowerDemand);

        var color = StallOverlayPainter.ColorFor(sim, Instance(content, "park", BuildingStall.None), park);

        Assert.Equal(StallOverlayPainter.Legend[0].Color, color);
    }

    [Fact]
    public void ARealStallStillBeatsMissingPower()
    {
        // Budova, která nemá z čeho vyrábět, není „bez proudu" — příčina
        // hlášená simulací má přednost před dopočtem.
        var (sim, content) = World();
        var powered = Powered(content);
        var building = Instance(content, powered.Id, BuildingStall.MissingInput);

        var color = StallOverlayPainter.ColorFor(sim, building, powered);

        Assert.Equal(StallOverlayPainter.Legend[1].Color, color);
    }

    /// <summary>Libovolná budova, která opravdu potřebuje proud a něco vyrábí.</summary>
    private static BuildingDef Powered(GameContent content)
    {
        foreach (var def in content.Buildings.All)
        {
            if (def.PowerDemand > 0 && def.Recipe is not null)
            {
                return def;
            }
        }

        throw new InvalidOperationException("v datech není budova na proud s receptem");
    }

    private static (Simulation Sim, GameContent Content) World()
    {
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        return (sim, content);
    }

    private static BuildingDef Def(GameContent content, string id)
    {
        Assert.True(content.Buildings.TryIndexOf(id, out int index), id);
        return content.Buildings[index];
    }

    private static BuildingInstance Instance(GameContent content, string id, BuildingStall stall)
    {
        Assert.True(content.Buildings.TryIndexOf(id, out int index), id);
        return new BuildingInstance { DefIndex = index, X = 0, Y = 0, Stall = stall };
    }
}
