using Xunit;
using ArtScene = CivDle.Art.Scene;
using LogicScene = CivDle.Logic.Scene;
using Mono = CivDle.Rendering;

namespace CivDle.Ui.Tests;

/// <summary>
/// Nebe a vzduch pro Unity (<c>CivDle.Logic.Scene</c>, <c>CivDle.Art.Scene</c>)
/// počítá stejně jako MonoGame: tvar mraků, hustota a dosah mlhy, nástup
/// papíru, styl částic světa, překlápění poletujících drobností.
/// </summary>
public sealed class SkyParityTests
{
    [Fact]
    public void CloudNoiseIsTheSame()
    {
        for (int y = 0; y < 256; y += 5)
        {
            for (int x = 0; x < 256; x += 3)
            {
                Assert.Equal(
                    Mono.CloudNoise.DensityAt(x, y, 256, 0.56f, 0.30f, 7),
                    LogicScene.CloudNoise.DensityAt(x, y, 256, 0.56f, 0.30f, 7));
            }
        }
    }

    [Fact]
    public void ValleyMistRulesAreTheSame()
    {
        for (double t = 0; t < 1.0; t += 0.013)
        {
            Assert.Equal(Mono.ValleyMistRenderer.Density(t), LogicScene.ValleyMist.Density(t));
        }

        for (float zoom = 0.5f; zoom < 3f; zoom += 0.07f)
        {
            Assert.Equal(Mono.ValleyMistRenderer.ZoomFade(zoom), LogicScene.ValleyMist.ZoomFade(zoom));
        }

        for (float elevation = 0.3f; elevation < 0.7f; elevation += 0.01f)
        {
            Assert.Equal(Mono.ValleyMistRenderer.StrengthAt(elevation), LogicScene.ValleyMist.StrengthAt(elevation));
        }

        Assert.Equal(Mono.ValleyMistRenderer.MaxCells, LogicScene.ValleyMist.MaxCells);
        Assert.Equal(LogicScene.ValleyMist.MaxOpacity, Mono.ValleyMistRenderer.MaxPatchOpacity);
    }

    [Fact]
    public void ParchmentComesInAtTheSameZoom()
    {
        Assert.Equal(Mono.ParchmentOverlay.FadeInZoom, LogicScene.Parchment.FadeInZoom);
        for (float zoom = 0.05f; zoom < 1f; zoom += 0.03f)
        {
            Assert.Equal(Mono.ParchmentOverlay.StrengthAt(zoom), LogicScene.Parchment.StrengthAt(zoom));
        }
    }

    [Fact]
    public void WorldParticlesLookAndFallTheSame()
    {
        foreach (string kind in Core.Content.AtmosphereProfile.ParticleKinds)
        {
            var mono = Mono.AtmosphereLayer.Style(kind);
            var art = ArtScene.AmbientMotes.AtmosphereStyle(kind);
            Assert.Equal(mono.Color.PackedValue, art.Color.PackedValue);
            Assert.Equal(mono.Fall, art.Fall);
            Assert.Equal(mono.Wind, art.Wind);
        }
    }

    [Fact]
    public void WaterShimmersTheSame()
    {
        for (int y = -20; y < 20; y += 3)
        {
            for (int x = -30; x < 30; x += 7)
            {
                foreach (float time in new[] { 0f, 1.3f, 77.7f })
                {
                    Assert.Equal(Mono.WaterRenderer.Shimmer(x, y, time), ArtScene.WaterShimmerPainter.Shimmer(x, y, time));
                }
            }
        }

        Assert.Equal(Mono.WaterRenderer.MinZoom, ArtScene.WaterShimmerPainter.MinZoom);
    }

    [Fact]
    public void TheSameBuildingsSmoke()
    {
        var content = new Core.Content.ContentLoader().LoadFrom(System.IO.Path.Combine(System.AppContext.BaseDirectory, "data"));
        for (int i = 0; i < content.Buildings.Count; i++)
        {
            for (int x = 0; x < 6; x++)
            {
                var mono = Mono.AmbientLifeRenderer.StackKind(content.Buildings[i], x, 3);
                var art = ArtScene.AmbientLifePainter.StackKind(content.Buildings[i], x, 3);
                Assert.Equal((int)mono, (int)art);
            }
        }

        Assert.Equal(Mono.AmbientLifeRenderer.SmokeZoom, ArtScene.AmbientLifePainter.SmokeZoom);
    }

    [Fact]
    public void TheStreetKeepsTheSameDailyRhythm()
    {
        for (double t = 0; t < 1.0; t += 0.007)
        {
            Assert.Equal((int)Mono.Effects.DayRhythm.ErrandAt(t), (int)CivDle.Logic.Life.DayRhythm.ErrandAt(t));
            Assert.Equal(Mono.Effects.DayRhythm.CrowdAt(t), CivDle.Logic.Life.DayRhythm.CrowdAt(t));
        }

        for (float wear = 0f; wear <= 1f; wear += 0.03f)
        {
            Assert.Equal(Mono.WornPathRenderer.Alpha(wear), ArtScene.WornPathPainter.Alpha(wear));
        }
    }

    [Fact]
    public void WorldMechanicsBreatheAndBandTheSame()
    {
        for (int i = -20; i < 20; i += 3)
        {
            foreach (float t in new[] { 0f, 2.5f, 61.3f })
            {
                Assert.Equal(Mono.FloraRenderer.BreathAt(i, i * 2, t), ArtScene.FloraPainter.BreathAt(i, i * 2, t));
                for (int layer = 0; layer < 2; layer++)
                {
                    var mono = Mono.CloudSeaRenderer.BandColor(i * 3.7f + t, i * 1.3f - t, layer);
                    var art = ArtScene.CloudSeaPainter.BandColor(i * 3.7f + t, i * 1.3f - t, layer);
                    Assert.InRange(Math.Abs(mono.R - art.R), 0, 1);
                    Assert.InRange(Math.Abs(mono.G - art.G), 0, 1);
                    Assert.InRange(Math.Abs(mono.B - art.B), 0, 1);
                }
            }
        }
    }

    [Fact]
    public void TiltShiftBlursAlongTheSameCurve()
    {
        for (float y = 0f; y <= 1f; y += 0.01f)
        {
            Assert.Equal(Mono.TiltShiftOptions.Gentle.BlurAt(y), LogicScene.TiltShiftOptions.Gentle.BlurAt(y));
            Assert.Equal(Mono.TiltShiftOptions.Default.BlurAt(y), LogicScene.TiltShiftOptions.Default.BlurAt(y));
        }
    }

    [Fact]
    public void MotesWrapTheSame()
    {
        foreach (float value in new[] { -1234.5f, -10f, 0f, 37f, 400f, 401f, 9999f })
        {
            float mono = value;
            float art = value;
            Mono.Effects.AmbientMotes.Wrap(ref mono, 25f, 400f);
            ArtScene.AmbientMotes.Wrap(ref art, 25f, 400f);
            Assert.Equal(mono, art);
        }

        Assert.Equal(Mono.Effects.AmbientMotes.Capacity, ArtScene.AmbientMotes.Capacity);
    }
}
