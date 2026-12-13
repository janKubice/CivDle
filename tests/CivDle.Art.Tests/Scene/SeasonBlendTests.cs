using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Prolnutí ročních období v obraze: sníh taje a listí hnědne postupně, ne
/// v jednom snímku. Kalendář hry se přitom nemění — jen to, co render vidí.
/// </summary>
public sealed class SeasonBlendTests
{
    private static readonly GameContent Content =
        new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));

    [Fact]
    public void TheWeightRisesSmoothlyInStepsOverTheFirstPartOfASeason()
    {
        Assert.Equal(0f, SeasonBlend.WeightAt(0.0));
        Assert.Equal(1f, SeasonBlend.WeightAt(SeasonBlend.TransitionShare));
        Assert.Equal(1f, SeasonBlend.WeightAt(0.9));

        float previous = 0f;
        for (int i = 0; i <= 200; i++)
        {
            float weight = SeasonBlend.WeightAt(i / 200.0);
            Assert.True(weight >= previous, "váha nesmí couvat");
            float steps = weight * SeasonBlend.Steps;
            Assert.Equal(MathF.Round(steps), steps, 3); // po krocích — kvůli cache terénu a střech
            previous = weight;
        }

        // Uprostřed přechodu je vidět obojí, ne jen jedno.
        float middle = SeasonBlend.WeightAt(SeasonBlend.TransitionShare / 2);
        Assert.InRange(middle, 0.3f, 0.7f);
    }

    [Fact]
    public void TheFirstSeasonOfANewGameHasNothingToBlendFrom()
    {
        var sim = NewSimulation();
        var blend = SeasonBlend.Of(sim);

        Assert.Same(sim.CurrentSeason, blend.To);
        Assert.Same(blend.To, blend.From);
        Assert.Equal(SeasonGround.From(sim.CurrentSeason), blend.Ground);
    }

    [Fact]
    public void ANewSeasonStartsLookingLikeThePreviousOne()
    {
        var sim = NewSimulation();
        var seasons = Content.Seasons.Seasons;
        for (int i = 0; i < seasons.Count; i++)
        {
            sim.DebugAdvanceSeason();
            int current = sim.CurrentSeasonIndex;
            int previous = (current - 1 + seasons.Count) % seasons.Count;
            var blend = SeasonBlend.Of(sim);

            Assert.Same(seasons[current], blend.To);
            Assert.Same(seasons[previous], blend.From);
            Assert.Equal(SeasonBlend.WeightAt(sim.SeasonProgress01), blend.Weight);
            Assert.Equal(
                SeasonGround.Blend(SeasonGround.From(seasons[previous]), SeasonGround.From(seasons[current]), blend.Weight),
                blend.Ground);
        }
    }

    [Fact]
    public void SnowMeltsGraduallyIntoSpring()
    {
        var winter = Season("winter");
        var spring = Season("spring");
        Assert.True(winter.SnowCover > 0.0, "zima v datech má sníh");

        float previousRoof = float.MaxValue;
        float previousGround = float.MaxValue;
        for (int step = 0; step <= SeasonBlend.Steps; step++)
        {
            var blend = new SeasonBlend(winter, spring, step / (float)SeasonBlend.Steps);
            Assert.True(blend.SnowCover <= previousRoof, "sníh na střechách jen ubývá");
            Assert.True(blend.Ground.Snow <= previousGround, "sníh na zemi jen ubývá");
            previousRoof = blend.SnowCover;
            previousGround = blend.Ground.Snow;
        }

        Assert.Equal((float)winter.SnowCover, new SeasonBlend(winter, spring, 0f).SnowCover, 4);
        Assert.Equal((float)spring.SnowCover, new SeasonBlend(winter, spring, 1f).SnowCover, 4);
        Assert.InRange(new SeasonBlend(winter, spring, 0.5f).Ground.Snow,
            (float)Math.Min(winter.GroundSnow, spring.GroundSnow), (float)Math.Max(winter.GroundSnow, spring.GroundSnow));
    }

    [Fact]
    public void AutumnColourGrowsFromSummerWithoutPassingThroughWhite()
    {
        var summer = SeasonGround.From(Season("summer"));
        var autumn = SeasonGround.From(Season("autumn"));
        Assert.False(summer.Changes, "léto zem nebarví");

        var half = SeasonGround.Blend(summer, autumn, 0.5f);
        Assert.Equal(autumn.Tint, half.Tint); // barva podzimu, jen slabší
        Assert.Equal(autumn.Strength * 0.5f, half.Strength, 4);
        Assert.Equal(summer, SeasonGround.Blend(summer, autumn, 0f));
        Assert.Equal(autumn, SeasonGround.Blend(summer, autumn, 1f));
    }

    [Fact]
    public void FallingPetalsTurnIntoSnowflakesInsteadOfSwitching()
    {
        var autumn = Season("autumn");
        var winter = Season("winter");
        Assert.True(autumn.HasMotes && winter.HasMotes, "obě období v datech mají částice");

        var start = new SeasonBlend(autumn, winter, 0f);
        var end = new SeasonBlend(autumn, winter, 1f);
        var middle = new SeasonBlend(autumn, winter, 0.5f);
        Assert.Equal(autumn.MoteColor!.Value.ToRgba(), start.MoteColor);
        Assert.Equal(winter.MoteColor!.Value.ToRgba(), end.MoteColor);
        Assert.Equal(Rgba.Lerp(autumn.MoteColor!.Value.ToRgba(), winter.MoteColor!.Value.ToRgba(), 0.5f), middle.MoteColor);
        Assert.InRange(middle.MoteDensity,
            (float)Math.Min(autumn.MoteDensity, winter.MoteDensity), (float)Math.Max(autumn.MoteDensity, winter.MoteDensity));
    }

    private static SeasonDef Season(string id) => Content.Seasons.Seasons.First(s => s.Id == id);

    private static Simulation NewSimulation() =>
        new Simulation(Content, new UniformTerrain(Content.Biomes.IndexOf("grassland")));
}
