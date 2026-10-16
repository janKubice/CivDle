using CivDle.Logic.Primitives;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Nástroje malířů F4b (docs/unity/pixel-art.md): paleta ramp, štětec
/// a automatické stínování ploch.
/// </summary>
public sealed class PixelBrushTests
{
    [Fact]
    public void EveryRampShadeSurvivesThePaletteSnap()
    {
        // Kdyby dva stupně rampy padly po srovnání na tutéž barvu, stínování
        // by se ztratilo — přesně kvůli tomu paleta spritů vznikla.
        foreach (var ramp in Materials.All)
        {
            for (int i = 0; i < ramp.Count; i++)
            {
                Assert.Equal(ramp[i], SpritePalette.Snap(ramp[i]));
            }

            Assert.True(Luma(ramp.Outline) < Luma(ramp.Shadow), $"{ramp.Name}: obrys není tmavší než stín");
            Assert.True(Luma(ramp.Shadow) < Luma(ramp.Base), $"{ramp.Name}: stín není tmavší než základ");
            Assert.True(Luma(ramp.Base) < Luma(ramp.Light), $"{ramp.Name}: světlo není světlejší než základ");
        }
    }

    [Fact]
    public void AColourFromDataFindsItsRampAndStep()
    {
        var ramp = Materials.Nearest(Materials.Brick[3], out int index);
        Assert.Same(Materials.Brick, ramp);
        Assert.Equal(3, index);

        // Šedá patří k neutrálnímu kameni, ne k nejbližší barevné rampě.
        Assert.Same(Materials.Stone, Materials.Nearest(new Rgba(200, 200, 204)));
    }

    [Fact]
    public void AWallIsLitFromTheLeftAndShadedOnTheRightAndAtTheFoot()
    {
        var c = new PixelCanvas(16, 16);
        c.Wall(2, 2, 10, 10, Materials.Plaster);
        Assert.Equal(Materials.Plaster.Light, c.At(2, 5));
        Assert.Equal(Materials.Plaster.Shadow, c.At(11, 5));
        Assert.Equal(Materials.Plaster.Shadow, c.At(6, 11));
    }

    [Fact]
    public void AGableRoofHasALitLeftAndAShadedRightSlope()
    {
        var c = new PixelCanvas(32, 32);
        c.GableRoof(4, 27, 16, 6, Materials.RoofTile, tiles: false);
        var left = c.At(10, 14);
        var right = c.At(21, 14);
        Assert.True(Luma(left) > Luma(right), "levý svah svítí víc než pravý");
        Assert.Equal(Materials.RoofTile.Shadow, c.At(16, 16)); // okap
    }

    [Fact]
    public void AFramedWindowRegistersOnlyItsGlass()
    {
        // V noci svítí sklo, ne rám — poloha okna musí sedět na sklo.
        var c = new PixelCanvas(16, 16);
        c.FramedWindow(4, 4, 6, 6, Materials.Wood);
        var window = Assert.Single(c.Windows);
        Assert.Equal(new RectI(5, 5, 4, 4), window);
        Assert.Equal(Materials.Wood.Outline, c.At(4, 4)); // rám
        Assert.Equal(Materials.Wood.Light, c.At(6, 10));  // parapet
    }

    [Fact]
    public void TheRimIsDarkerOnTheFarSideThanOnTheLitSide()
    {
        var c = new PixelCanvas(12, 12);
        c.PaintRect(2, 2, 8, 8, Materials.Plaster.Base);
        c.ShadeRim();
        var lit = c.At(2, 5);    // levý okraj
        var far = c.At(9, 5);    // pravý okraj
        var inside = c.At(5, 5);
        Assert.Equal(Materials.Plaster.Base, inside);
        Assert.True(Luma(lit) < Luma(inside), "i strana ke světlu má jemný obrys");
        Assert.True(Luma(far) < Luma(lit), "odvrácená strana je tmavší");
    }

    [Fact]
    public void AutoShadingGivesFlatShapesLightFromTheTopLeft()
    {
        var plain = new PixelCanvas(16, 16);
        plain.FillRect(2, 2, 10, 10, Materials.Brick.Base);
        Assert.Equal(Materials.Brick.Base, plain.At(2, 2)); // bez stínování zůstává plocha plochou

        var c = new PixelCanvas(16, 16) { AutoShade = true };
        c.FillRect(2, 2, 10, 10, Materials.Brick.Base);
        Assert.True(Luma(c.At(2, 6)) > Luma(c.At(6, 6)), "levá hrana světlejší");
        Assert.True(Luma(c.At(11, 6)) < Luma(c.At(6, 6)), "pravá hrana tmavší");

        var ball = new PixelCanvas(16, 16) { AutoShade = true };
        ball.FillCircle(8f, 8f, 6f, Materials.Concrete.Base);
        Assert.True(Luma(ball.At(5, 5)) > Luma(ball.At(11, 11)), "koule svítí vlevo nahoře");

        var roof = new PixelCanvas(32, 32) { AutoShade = true };
        roof.FillTriangle(4f, 20f, 28f, 20f, 16f, 6f, Materials.RoofTile.Base);
        Assert.True(Luma(roof.At(11, 16)) > Luma(roof.At(20, 16)), "levý svah světlejší");

        // Průhledné závoje a malé plochy se nestínují.
        var veil = new PixelCanvas(16, 16) { AutoShade = true };
        veil.FillRect(2, 2, 10, 10, new Rgba(0, 0, 0, 80));
        Assert.Equal(veil.At(2, 2), veil.At(6, 6));
    }

    private static float Luma(Rgba c) => 0.299f * c.R + 0.587f * c.G + 0.114f * c.B;
}
