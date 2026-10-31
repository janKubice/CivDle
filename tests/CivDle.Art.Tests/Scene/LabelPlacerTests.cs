using CivDle.Logic.Scene;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Popisky bez překryvu (F8, vzhled z výšky): co se překrývá s dřív
/// položeným, se nekreslí; kladení nealokuje.
/// </summary>
public sealed class LabelPlacerTests
{
    [Fact]
    public void TheFirstLabelWinsAnOverlap()
    {
        var placer = new LabelPlacer(gap: 0f);

        Assert.True(placer.TryPlace(0f, 0f, 100f, 20f));
        Assert.False(placer.TryPlace(50f, 10f, 100f, 20f), "přes metropoli se vesnice nepíše");
        Assert.True(placer.TryPlace(0f, 30f, 100f, 20f), "pod ní je místo");
        Assert.Equal(2, placer.Count);
    }

    [Fact]
    public void LabelsKeepAGap()
    {
        var placer = new LabelPlacer(gap: 4f);

        Assert.True(placer.TryPlace(0f, 0f, 100f, 20f));
        Assert.False(placer.TryPlace(102f, 0f, 50f, 20f), "dva pixely od sebe se jména slévají");
        Assert.True(placer.TryPlace(105f, 0f, 50f, 20f));
    }

    [Fact]
    public void ANewFrameStartsEmpty()
    {
        var placer = new LabelPlacer();
        placer.TryPlace(0f, 0f, 100f, 20f);

        placer.Clear();

        Assert.Equal(0, placer.Count);
        Assert.True(placer.TryPlace(0f, 0f, 100f, 20f));
    }

    [Fact]
    public void PlacingAFrameOfLabelsAllocatesNothing()
    {
        var placer = new LabelPlacer();
        for (int i = 0; i < 64; i++)
        {
            placer.TryPlace(i * 13f, i * 7f, 80f, 20f); // zahřátí: seznam naroste
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int frame = 0; frame < 10; frame++)
        {
            placer.Clear();
            for (int i = 0; i < 64; i++)
            {
                placer.TryPlace(i * 13f, i * 7f, 80f, 20f);
            }
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void ALongerNameIsEstimatedWider()
    {
        Assert.True(LabelPlacer.EstimateWidth("Zkouškovice · Městečko", 16f) > LabelPlacer.EstimateWidth("Ves", 16f));
        Assert.Equal(16f * LabelPlacer.LineHeightEm, LabelPlacer.EstimateHeight(16f));
    }
}
