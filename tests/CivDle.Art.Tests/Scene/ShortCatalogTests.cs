using System.Numerics;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Capture;
using CivDle.Logic.Capture.Shorts;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Shorty (svislá videa na sítě): katalog sedí s rozpisem v
/// <c>docs/steam/shorts-plan.csv</c> (čísla, jména souborů, délky), kamera jede
/// plynule a přiblížení po krocích dojíždí, a náhradní hráč z prázdného světa
/// opravdu postaví vesnici.
/// </summary>
public sealed class ShortCatalogTests
{
    private static readonly GameContent Content =
        new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));

    [Fact]
    public void EveryShortHasAUniqueNumberAndNameAndFitsTheShortsFormat()
    {
        var numbers = new HashSet<int>();
        foreach (var spec in ShortCatalog.All)
        {
            Assert.True(numbers.Add(spec.Number), $"číslo {spec.Number} dvakrát");
            Assert.StartsWith($"{spec.Number:D2}-", spec.Name);
            Assert.NotEmpty(spec.Segments);
            Assert.InRange(spec.Seconds, 8, 35);
            foreach (var segment in spec.Segments)
            {
                Assert.True(segment.Seconds > spec.Crossfade * 2, $"{spec.Name}: záběr kratší než dvě prolnutí");
                Assert.True(segment.ZoomFrom > 0 && segment.ZoomTo > 0);
            }
        }
    }

    [Fact]
    public void TheCatalogMatchesThePostingPlan()
    {
        string plan = FindRepoFile("docs/steam/shorts-plan.csv");
        var files = File.ReadAllLines(plan).Skip(1)
            .Select(line => line.Split(','))
            .Where(cells => cells.Length > 6 && int.TryParse(cells[0], out _))
            .ToDictionary(cells => int.Parse(cells[0]), cells => cells[5]);
        foreach (var spec in ShortCatalog.All)
        {
            Assert.True(files.TryGetValue(spec.Number, out var file), $"short {spec.Number} v rozpisu není");
            Assert.Equal(spec.Name + ".mp4", file);
        }
    }

    [Fact]
    public void TheSteppedZoomRestsBetweenWheelSteps()
    {
        // Každý krok dojede a pak stojí: konec kroku = přesně podíl kroků.
        Assert.Equal(0.25f, ShortCamera.Stepped(0.249f, 4), 2);
        Assert.Equal(0.25f, ShortCamera.Stepped(0.20f, 4), 3);
        Assert.Equal(0f, ShortCamera.Stepped(0f, 4), 3);
        Assert.Equal(1f, ShortCamera.Stepped(1f, 4), 3);
        float previous = -1f;
        for (int i = 0; i <= 100; i++)
        {
            float value = ShortCamera.Stepped(i / 100f, 5);
            Assert.True(value >= previous - 1e-5f, "přiblížení po krocích se nevrací");
            previous = value;
        }
    }

    [Fact]
    public void TheHandDriftIsSmallAndSmooth()
    {
        Vector2 previous = ShortCamera.Drift(0, 10f, 2f);
        for (int frame = 1; frame < 600; frame++)
        {
            var drift = ShortCamera.Drift(frame / 60.0, 10f, 2f);
            Assert.True(drift.Length() * 2f * 16f <= 15f, "drift nejvýš √2 × zadaných pixelů obrazovky");
            Assert.True(Vector2.Distance(drift, previous) * 2f * 16f < 0.5f, "drift bez cuknutí mezi snímky");
            previous = drift;
        }
    }

    [Fact]
    public void TheCursorGlidesFromStartToEndWithEasing()
    {
        var a = new Vector2(0f, 0f);
        var b = new Vector2(10f, 0f);
        Assert.Equal(a, ShortContext.Glide(a, b, 1.0, 2.0, 0.5));
        Assert.Equal(b, ShortContext.Glide(a, b, 1.0, 2.0, 2.5));
        float early = ShortContext.Glide(a, b, 1.0, 2.0, 1.1).X;
        float middle = ShortContext.Glide(a, b, 1.0, 2.0, 1.5).X;
        Assert.True(early < 1.0f, "náběh: na začátku pomalu");
        Assert.InRange(middle, 4.5f, 5.5f);
    }

    [Fact]
    public void TheStandInPlayerBuildsAVillageFromAnEmptyWorld()
    {
        var stage = ShortScenes.Fresh(seed: 777001, growthBoost: 8)(new ShortWorlds(new GalaxyContent(
            Path.Combine(AppContext.BaseDirectory, "data"), Array.Empty<Core.Content.Mods.ModPackage>(), Content)));
        Assert.Empty(stage.Simulation.Buildings.ToArray());

        var player = new OpeningPlayer(stage.Simulation, stage.FocusX, stage.FocusY);
        player.Play((int)(8 * 60 * Simulation.TicksPerSecond));

        Assert.True(stage.Simulation.Buildings.Length >= 6, $"po osmi minutách jen {stage.Simulation.Buildings.Length} budov");
    }

    [Fact]
    public void ACopiedWorldIsTheSameCityInANewInstance()
    {
        var sim = CityFixture.Grow(Content, seed: 20260728, minutes: 2);
        var copy = ShortScenes.Copy(sim);

        Assert.NotSame(sim, copy);
        Assert.Equal(sim.Buildings.Length, copy.Buildings.Length);
        Assert.Equal(sim.TickCount, copy.TickCount);
        for (int i = -40; i <= 40; i += 7)
        {
            Assert.Equal(sim.BiomeAt(sim.CityCenterX + i, sim.CityCenterY - i), copy.BiomeAt(sim.CityCenterX + i, sim.CityCenterY - i));
        }
    }

    private static string FindRepoFile(string relative)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, relative)))
        {
            directory = directory.Parent;
        }

        return directory == null ? throw new FileNotFoundException(relative) : Path.Combine(directory.FullName, relative);
    }
}
