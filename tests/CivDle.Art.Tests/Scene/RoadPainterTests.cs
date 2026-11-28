using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Primitives;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Malíř silnic (převod MonoGame <c>RoadRenderer</c>): co přesně nakreslí
/// na dlaždici. Geometrie je ta z MonoGame — polštářek od 5. pixelu,
/// šest pixelů široký, obrubník o pixel širší.
/// </summary>
public sealed class RoadPainterTests
{
    private const long Seed = 20260728;

    [Fact]
    public void ALoneDirtTileIsACurbAndAPadAndNothingElse()
    {
        var (sim, content) = NewWorld();
        var (x, y) = FreeLand(sim, 1);
        Assert.Equal(PlacementResult.Ok, sim.TryBuildRoad(x, y));
        var sink = new RecordingSink();

        new RoadPainter(content).Paint(sim, x, y, 1, detailed: true, sink);

        // Nultá éra = hliněná cesta: bez hřebene, bez kolejí (nemá ramena), bez značky.
        // Obrubník 8×8 a vozovka 6×6, obojí se zaoblenými (vynechanými) rohy.
        var dirt = content.Gameplay.Roads.SurfaceForEra(0)!.Color;
        var surface = new Rgba(dirt.R, dirt.G, dirt.B);
        Assert.Equal(RoundedSquare(x * 16 + 5, y * 16 + 5, 6), Covered(sink, color => color == surface));
        Assert.Equal(RoundedSquare(x * 16 + 4, y * 16 + 4, 8), Covered(sink, color => color != surface));
        Assert.True(sink.Fills.First(f => f.Color != surface).Color.R < surface.R, "obrubník je tmavší než vozovka");

        // Ošlapaná krajnice: jedna měkká skvrna pod cestou se středem v dlaždici.
        var shoulder = Assert.Single(sink.Sprites);
        Assert.Equal(x * 16 + 8f, shoulder.X + shoulder.Width / 2f, 3);
        Assert.Equal(y * 16 + 8f, shoulder.Y + shoulder.Height / 2f, 3);
    }

    [Fact]
    public void ATurnIsRoundedOutsideAndFilledInside()
    {
        var (sim, content) = NewWorld();
        var (x, y) = FreeLand(sim, 3);
        Assert.Equal(PlacementResult.Ok, sim.TryBuildRoad(x + 1, y + 1));
        Assert.Equal(PlacementResult.Ok, sim.TryBuildRoad(x + 2, y + 1)); // na východ
        Assert.Equal(PlacementResult.Ok, sim.TryBuildRoad(x + 1, y + 2)); // na jih
        var sink = new RecordingSink();

        new RoadPainter(content).Paint(sim, x + 1, y + 1, 1, detailed: false, sink);

        var road = Covered(sink, _ => true);
        int left = (x + 1) * 16 + 5;
        int top = (y + 1) * 16 + 5;
        Assert.DoesNotContain((left, top), road);          // vnější roh (sever-západ) je zaoblený
        Assert.Contains((left + 5, top + 5), road);        // vnitřní roh polštářku zůstal
        Assert.Contains((left + 6, top + 6), road);        // výplň vnitřního rohu zatáčky
        Assert.Contains((left + 7, top + 6), road);
        Assert.Contains((left + 6, top + 7), road);
    }

    /// <summary>Čtverec bez čtyř rohových pixelů.</summary>
    private static HashSet<(int, int)> RoundedSquare(int left, int top, int size)
    {
        var pixels = new HashSet<(int, int)>();
        for (int y = top; y < top + size; y++)
        {
            for (int x = left; x < left + size; x++)
            {
                bool corner = (x == left || x == left + size - 1) && (y == top || y == top + size - 1);
                if (!corner)
                {
                    pixels.Add((x, y));
                }
            }
        }

        return pixels;
    }

    /// <summary>Pixely pokryté obdélníky vybrané barvy.</summary>
    private static HashSet<(int, int)> Covered(RecordingSink sink, Func<Rgba, bool> color)
    {
        var pixels = new HashSet<(int, int)>();
        foreach (var (rect, fill) in sink.Fills)
        {
            if (!color(fill))
            {
                continue;
            }

            for (int y = rect.Y; y < rect.Y + rect.Height; y++)
            {
                for (int x = rect.X; x < rect.X + rect.Width; x++)
                {
                    pixels.Add((x, y));
                }
            }
        }

        return pixels;
    }

    [Fact]
    public void AStraightRoadReachesBothEdgesWithItsRuts()
    {
        var (sim, content) = NewWorld();
        var (x, y) = FreeLand(sim, 3);
        for (int dx = 0; dx < 3; dx++)
        {
            Assert.Equal(PlacementResult.Ok, sim.TryBuildRoad(x + dx, y));
        }

        var sink = new RecordingSink();
        new RoadPainter(content).Paint(sim, x + 1, y, 1, detailed: true, sink);

        // Prostřední dlaždice: ramena na obě strany až k okraji a dvě koleje přes celou šířku.
        Assert.Contains(sink.Fills, f => f.Rect == new RectI((x + 1) * 16, y * 16 + 6, 16, 1));
        Assert.Contains(sink.Fills, f => f.Rect == new RectI((x + 1) * 16, y * 16 + 9, 16, 1));
        Assert.Contains(sink.Fills, f => f.Rect == new RectI((x + 1) * 16 + 11, y * 16 + 5, 5, 6)); // východní rameno
        Assert.Contains(sink.Fills, f => f.Rect == new RectI((x + 1) * 16, y * 16 + 5, 5, 6));      // západní rameno
    }

    [Fact]
    public void FromAfarOnlyTheRoadShapeIsDrawn()
    {
        var (sim, content) = NewWorld();
        var (x, y) = FreeLand(sim, 1);
        sim.TryBuildRoad(x, y);
        var sink = new RecordingSink();

        new RoadPainter(content).Paint(sim, x, y, 1, detailed: false, sink);

        // Jen vozovka (bez obrubníku a krajnice), se zaoblenými rohy.
        Assert.Empty(sink.Sprites);
        Assert.Equal(RoundedSquare(x * 16 + 5, y * 16 + 5, 6), Covered(sink, _ => true));
        Assert.Single(sink.Fills.Select(f => f.Color).Distinct());
    }

    [Fact]
    public void TilesWithoutARoadDrawNothing()
    {
        var (sim, content) = NewWorld();
        var sink = new RecordingSink();

        new RoadPainter(content).Paint(sim, 5000, 5000, 32, detailed: true, sink);

        Assert.Empty(sink.Fills);
    }

    [Fact]
    public void TheNetworkViewFillsTheWholeTile()
    {
        var sink = new RecordingSink();
        RoadPainter.PaintNetworkTile(-3, 7, new Rgba(1, 2, 3), sink);

        Assert.Equal(new RectI(-48, 112, 16, 16), sink.Fills[0].Rect);
    }

    /// <summary>Souš bez zástavby: řada <paramref name="length"/> dlaždic a kolem nich nic.</summary>
    private static (int X, int Y) FreeLand(Simulation sim, int length)
    {
        for (int y = sim.CityCenterY + 40; y < sim.CityCenterY + 200; y++)
        {
            for (int x = sim.CityCenterX + 40; x < sim.CityCenterX + 200; x++)
            {
                bool ok = true;
                for (int dy = -1; dy <= 1 && ok; dy++)
                {
                    for (int dx = -1; dx <= length && ok; dx++)
                    {
                        ok = !sim.IsWaterAt(x + dx, y + dy) && !sim.IsOccupied(x + dx, y + dy)
                            && sim.CanBuildRoad(x + dx, y + dy) == PlacementResult.Ok;
                    }
                }

                if (ok)
                {
                    return (x, y);
                }
            }
        }

        throw new Xunit.Sdk.XunitException("ve světě se nenašla volná souš");
    }

    private static (Simulation Sim, GameContent Content) NewWorld()
    {
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        var preset = content.WorldGen.Presets[content.WorldGen.DefaultPresetIndex];
        var sim = new Simulation(content, new ProceduralTerrain(content.Biomes, preset, Seed), Seed);
        sim.SkipTutorial();
        return (sim, content);
    }
}
