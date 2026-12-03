using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.World;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Nebe a vzduch (docs/unity/04-roadmapa.md, F4 bod 2): mraky a jejich
/// stíny, mlha v údolích, paprsky, polární záře, poletující drobnosti, papír
/// z výšky — pravidla i malíři bez enginu.
/// </summary>
public sealed class SkyTests
{
    [Fact]
    public void CloudNoiseTilesAcrossTheEdgesAndHasClearAndOvercastSky()
    {
        for (int i = 0; i < 256; i += 7)
        {
            Assert.Equal(CloudNoise.DensityAt(0, i, 256, 0.42f, 0.34f, 1), CloudNoise.DensityAt(256, i, 256, 0.42f, 0.34f, 1), precision: 5);
            Assert.Equal(CloudNoise.DensityAt(i, 0, 256, 0.42f, 0.34f, 1), CloudNoise.DensityAt(i, 256, 256, 0.42f, 0.34f, 1), precision: 5);
        }

        var densities = CloudNoise.Densities(256, 0.42f, 0.34f, 1);
        Assert.True(densities.Min() < 0.05f, "někde je jasno");
        Assert.True(densities.Max() > 0.95f, "někde je zataženo");
    }

    [Fact]
    public void CloudsDriftWithTheWindAndStayInTheWorld()
    {
        var layer = CloudLayers.Shadows;
        var still = CloudLayers.Window(layer, 100f, 50f, 1920f, 1080f, time: 0f);
        Assert.Equal(1920f / layer.WorldSpan, still.U1 - still.U0, precision: 4);
        Assert.Equal(1080f / layer.WorldSpan, still.V1 - still.V0, precision: 4);
        Assert.InRange(still.U0, 0f, 1f);

        // Posun kamery o celé opakování textury = tentýž výřez (mraky leží ve světě).
        var moved = CloudLayers.Window(layer, 100f + layer.WorldSpan, 50f, 1920f, 1080f, time: 0f);
        Assert.Equal(still.U0, moved.U0, precision: 3);

        // Čas posouvá ve směru větru.
        var later = CloudLayers.Window(layer, 100f, 50f, 1920f, 1080f, time: 10f);
        float expected = AmbientWind.DirectionX * 10f * layer.DriftSpeed / layer.WorldSpan;
        Assert.Equal(Fraction(still.U0 + expected), later.U0, precision: 3);

        // Mraky nad městem jsou blíž: posun kamery je posune víc než stíny.
        var over = CloudLayers.OverCity;
        var a = CloudLayers.Window(over, 0f, 0f, 100f, 100f, 0f);
        var b = CloudLayers.Window(over, 320f, 0f, 100f, 100f, 0f);
        Assert.Equal(320f * over.Parallax / over.WorldSpan, b.U0 - a.U0, precision: 4);
    }

    [Fact]
    public void CoverageComesFromTheWeatherAndNeverQuiteVanishes()
    {
        var content = LoadContent();
        Assert.Equal(0.35f, CloudLayers.Coverage(content, -1), precision: 4);
        for (int i = 0; i < content.Weather.Count; i++)
        {
            float coverage = CloudLayers.Coverage(content, i);
            Assert.InRange(coverage, 0.35f, 1f);
        }

        Assert.Equal(0f, CloudLayers.Opacity(CloudLayers.OverCity, 0f));
        Assert.Equal(CloudLayers.OverCity.MaxOpacity, CloudLayers.Opacity(CloudLayers.OverCity, 1f), precision: 4);
    }

    [Fact]
    public void CloudsFadeAtNightAndDarkenInStorms()
    {
        // V noci nesvítí slunce, které by vrhalo stíny, a bílé chuchvalce přes
        // rozsvícené město dělaly šedý závoj.
        foreach (var layer in new[] { CloudLayers.Shadows, CloudLayers.OverCity })
        {
            float day = CloudLayers.Opacity(layer, 0.6f, night: 0f);
            float deep = CloudLayers.Opacity(layer, 0.6f, night: 1f);
            Assert.Equal(CloudLayers.Opacity(layer, 0.6f), day, precision: 5);
            Assert.True(deep < day * 0.3f, $"v noci zbyde {deep} z {day}");
        }

        // Za jasna bílé, v bouři tmavé.
        var clear = CloudLayers.ColorAt(CloudLayers.OverCity, CloudLayers.ClearCoverage);
        var storm = CloudLayers.ColorAt(CloudLayers.OverCity, 1f);
        Assert.Equal(CloudLayers.OverCity.Color, clear);
        Assert.True(storm.R + storm.G + storm.B < (clear.R + clear.G + clear.B) / 2, "bouřkový mrak je tmavý");
    }

    [Fact]
    public void MistLiesInLowlandsAtDawnAndOnlyCloseUp()
    {
        var painter = new ValleyMistPainter();
        var lowland = new FlatTerrain(0.40f);
        var view = new RectI(0, 0, 960, 540);

        var noon = new RecordingSink();
        painter.Paint(lowland, view, 2f, timeOfDay01: 0.5, time: 0f, noon);
        Assert.Empty(noon.Sprites);

        var dawn = new RecordingSink();
        painter.Paint(lowland, view, 2f, timeOfDay01: 0.22, time: 0f, dawn);
        Assert.NotEmpty(dawn.Sprites);
        Assert.All(dawn.Sprites, blob => Assert.Equal(FxImages.MistId, blob.Id));
        Assert.All(dawn.Sprites, blob => Assert.True(blob.Tint.A <= (int)(255 * ValleyMist.MaxOpacity) + 1, "skvrna nepřekročí krytí"));

        var highland = new RecordingSink();
        painter.Paint(new FlatTerrain(0.6f), view, 2f, 0.22, 0f, highland);
        Assert.Empty(highland.Sprites);

        var far = new RecordingSink();
        painter.Paint(lowland, view, ValleyMist.GoneZoom, 0.22, 0f, far);
        Assert.Empty(far.Sprites);
    }

    [Fact]
    public void GodRaysShineOnlyAtGoldenHourAndCrossTheWholeScreen()
    {
        var view = new RectI(1000, 2000, 960, 540);
        var day = new RecordingSink();
        GodRayPainter.Paint(view, 2f, dusk: 0f, Rgba.White, 1f, day);
        Assert.Empty(day.Rotated);

        var dusk = new RecordingSink();
        GodRayPainter.Paint(view, 2f, dusk: 1f, new Rgba(255, 200, 150), 1f, dusk);
        Assert.Equal(GodRayPainter.RayCount, dusk.Rotated.Count);
        float diagonal = MathF.Sqrt(view.Width * view.Width + view.Height * view.Height);
        Assert.All(dusk.Rotated, ray =>
        {
            Assert.Equal(FxImages.BeamId, ray.Id);
            Assert.True(ray.Width > diagonal, "paprsek je delší než úhlopříčka výřezu");
            Assert.Equal(GodRayPainter.Tilt, ray.Rotation);

            // Aditivní vrstva násobí barvu krytím: jas patří do barvy, krytí plné.
            Assert.Equal(255, ray.Tint.A);
        });
    }

    [Fact]
    public void AuroraGlowsOnlyAtNight()
    {
        var view = new RectI(0, 0, 960, 540);
        var day = new RecordingSink();
        AuroraPainter.Paint(view, 2f, night: 0f, time: 0f, day);
        Assert.Empty(day.Sprites);

        var night = new RecordingSink();
        AuroraPainter.Paint(view, 2f, night: 1f, time: 0f, night);
        int strips = (int)Math.Ceiling(view.Width * 2f / AuroraPainter.StripPixels);
        Assert.Equal(strips * AuroraPainter.Bands.Length, night.Sprites.Count);
        Assert.All(night.Sprites, strip => Assert.True(strip.Y < view.Y + view.Height / 2f, "záře je v horní části"));
        Assert.All(night.Sprites, strip => Assert.Equal(255, strip.Tint.A)); // jinak se jas umocní na druhou a záře zmizí
        Assert.Contains(night.Sprites, strip => strip.Tint.G >= 20); // opravdu svítí, ne setina jasu
    }

    [Fact]
    public void MotesStayInsideTheViewAndKeepTheirScreenSize()
    {
        var motes = new AmbientMotes(seed: 42);
        motes.Update(0.1f, 0f, 0f, 400f, 300f, density: 0.5f, fall: 1f, AmbientWind.DirectionX, AmbientWind.DirectionY);
        Assert.Equal(AmbientMotes.Capacity / 2, motes.ActiveCount);
        for (int i = 0; i < 200; i++)
        {
            motes.Update(0.25f, 100f, 50f, 500f, 350f, 0.5f, 1f, AmbientWind.DirectionX, AmbientWind.DirectionY);
        }

        var sink = new RecordingSink();
        motes.Paint(zoom: 4f, Rgba.White, sink);
        Assert.Equal(motes.ActiveCount, sink.Sprites.Count);
        Assert.All(sink.Sprites, mote =>
        {
            Assert.InRange(mote.X, 100f, 500f);
            Assert.InRange(mote.Y, 50f, 350f);
            Assert.True(mote.Width <= 3f / 4f + 0.001f, "na obrazovce nejvýš tři pixely");
        });

        // Po oddálení se rozsypou po celém novém výřezu, neshluknou se ve starém.
        motes.Update(0.1f, 0f, 0f, 4000f, 3000f, 0.5f, 1f, 0f, 0f);
        var far = new RecordingSink();
        motes.Paint(zoom: 0.4f, Rgba.White, far);
        Assert.Contains(far.Sprites, mote => mote.X > 1000f || mote.Y > 1000f);

        motes.Update(0.1f, 0f, 0f, 400f, 300f, density: 0f, 1f, 0f, 0f);
        Assert.Equal(0, motes.ActiveCount);
    }

    [Fact]
    public void ParchmentComesInWhenZoomingFarOut()
    {
        Assert.Equal(0f, Parchment.StrengthAt(1f));
        Assert.Equal(0f, Parchment.StrengthAt(Parchment.FadeInZoom));
        Assert.Equal(1f, Parchment.StrengthAt(Parchment.FullZoom * 0.5f));
        Assert.InRange(Parchment.StrengthAt((Parchment.FadeInZoom + Parchment.FullZoom) / 2f), 0.1f, 0.9f);
        Assert.Equal(Rgba.White, Parchment.Tint(0f));
        Assert.True(Parchment.Tint(1f).B < Parchment.Tint(1f).R, "papír je teplý");
        var grain = Parchment.Grain();
        Assert.Equal(Parchment.TextureSize * Parchment.TextureSize, grain.Length);
        Assert.All(grain, pixel => Assert.Equal(255, pixel.A));
    }

    [Fact]
    public void EffectImagesFadeToNothingAtTheEdges()
    {
        var mist = FxImages.MistBlob();
        Assert.Equal(0, mist.Pixels[0].A);
        Assert.True(mist.Pixels[(FxImages.MistSize / 2) * FxImages.MistSize + FxImages.MistSize / 2].A > 200);
        Assert.All(mist.Pixels, pixel => Assert.Equal(pixel.A, pixel.R)); // předvynásobená bílá

        var beam = FxImages.Beam();
        Assert.Equal(0, beam.Pixels[0].A);
        Assert.Equal(0, beam.Pixels[^1].A);
        Assert.True(beam.Pixels[FxImages.BeamHeight / 2].A > 240);
    }

    [Fact]
    public void WaterSparklesOnlyOnWaterCloseUpAndWhereTheWaveCrests()
    {
        var content = LoadContent();
        int ocean = Enumerable.Range(0, content.Biomes.Count).First(i => content.Biomes[i].IsWater);
        var sea = new Core.Sim.Simulation(content, new UniformTerrain(ocean));
        var land = new Core.Sim.Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        var view = new RectI(0, 0, 640, 360);

        var sink = new RecordingSink();
        int painted = WaterShimmerPainter.Paint(sea, view, 2f, time: 3f, sink);
        int expected = 0;
        for (int y = 0; y <= (int)Math.Ceiling(360 / 16f); y++)
        {
            for (int x = 0; x <= (int)Math.Ceiling(640 / 16f); x++)
            {
                expected += WaterShimmerPainter.Shimmer(x, y, 3f) >= WaterShimmerPainter.SparkleThreshold ? 1 : 0;
            }
        }

        Assert.True(expected > 0, "na hladině je aspoň pár šupinek");
        Assert.Equal(expected, painted);
        Assert.Equal(painted, sink.Fills.Count);
        Assert.Equal(0, WaterShimmerPainter.Paint(land, view, 2f, 3f, new RecordingSink()));
        Assert.Equal(0, WaterShimmerPainter.Paint(sea, view, 0.3f, 3f, new RecordingSink()));
    }

    [Fact]
    public void WeatherFadesInAndTheOldWeatherFadesOutFirst()
    {
        var content = LoadContent();
        int rain = content.Weather.IndexOf("rain");
        int snow = content.Weather.IndexOf("snowfall");
        var weather = new WeatherParticles(content, seed: 7);

        weather.Update(0.1f, rain, 1920f, 1080f);
        Assert.Equal(rain, weather.Shown);
        Assert.Equal(WeatherParticles.Motion(content.Weather[rain]).Count, weather.ActiveCount);
        Assert.Equal(0f, weather.Strength);

        // Nástup trvá FadeSeconds, ne jeden snímek.
        weather.Update(1f, rain, 1920f, 1080f);
        Assert.InRange(weather.Strength, 0.2f, 0.4f);
        for (int i = 0; i < 10; i++)
        {
            weather.Update(0.5f, rain, 1920f, 1080f);
        }

        Assert.Equal(1f, weather.Strength);

        // Přechod na sníh: déšť napřed odezní, sníh nastoupí až potom.
        weather.Update(1f, snow, 1920f, 1080f);
        Assert.Equal(rain, weather.Shown);
        Assert.InRange(weather.Strength, 0.6f, 0.8f);
        for (int i = 0; i < 10; i++)
        {
            weather.Update(0.5f, snow, 1920f, 1080f);
        }

        Assert.Equal(snow, weather.Shown);

        // Kreslí se závoj přes celý výřez a každá částice — a nic mimo obrazovku.
        for (int i = 0; i < 200; i++)
        {
            weather.Update(0.05f, snow, 1920f, 1080f);
        }

        var view = new RectI(500, 300, 960, 540);
        var sink = new RecordingSink();
        weather.Paint(view, 2f, sink);
        Assert.Contains(sink.Fills, fill => fill.Rect == view);
        Assert.Equal(weather.ActiveCount, sink.Sprites.Count);
        Assert.All(sink.Sprites, flake =>
        {
            Assert.InRange(flake.X, view.X - 30f, view.Right + 30f);
            Assert.InRange(flake.Y, view.Y - 600f, view.Bottom + 1f);
        });
    }

    [Fact]
    public void ClearSkyHasNoWeather()
    {
        var content = LoadContent();
        var weather = new WeatherParticles(content, seed: 1);
        weather.Update(1f, content.Weather.IndexOf("clear"), 1280f, 720f);
        weather.Update(5f, content.Weather.IndexOf("clear"), 1280f, 720f);
        var sink = new RecordingSink();
        weather.Paint(new RectI(0, 0, 640, 360), 2f, sink);
        Assert.Equal(0, weather.ActiveCount);
        Assert.Empty(sink.Sprites);
        Assert.Empty(sink.Fills);
    }

    private static float Fraction(float value) => value - MathF.Floor(value);

    private static GameContent LoadContent() =>
        new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));

    private sealed class FlatTerrain : ITerrain
    {
        private readonly float _elevation;

        public FlatTerrain(float elevation) => _elevation = elevation;

        public byte BiomeAt(int x, int y) => 0;

        public float ElevationAt(int x, int y) => _elevation;
    }
}
