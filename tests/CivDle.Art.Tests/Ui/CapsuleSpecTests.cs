using CivDle.Logic.Capture;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Rozměry podkladů do obchodu (převod MonoGame <c>CapsuleSpecTests</c>):
/// Steamworks soubor se špatnou velikostí <b>nepřijme</b> a pozná se to až při
/// nahrávání — proto se rozměry hlídají testem. Navíc ztmavení okrajů.
/// </summary>
public sealed class CapsuleSpecTests
{
    /// <summary>Co Steamworks u CivDle vyžaduje (stránka Graphical Assets + knihovna).</summary>
    public static TheoryData<string, int, int> Required => new()
    {
        { "bg-header-920x430", 920, 430 },
        { "bg-small-462x174", 462, 174 },
        { "bg-main-1232x706", 1232, 706 },
        { "bg-vertical-748x896", 748, 896 },
        { "bg-library-capsule-600x900", 600, 900 },
        { "bg-library-hero-3840x1240", 3840, 1240 },
        { "bg-page-1438x810", 1438, 810 },
    };

    [Theory]
    [MemberData(nameof(Required))]
    public void EveryRequiredBackdropHasTheExactSize(string fileName, int width, int height)
    {
        var spec = Assert.Single(CapsuleSpec.All, s => s.FileName == fileName);

        Assert.Equal(width, spec.Width);
        Assert.Equal(height, spec.Height);
    }

    [Fact]
    public void FileNamesCarryTheirSizeAndAreUnique()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var spec in CapsuleSpec.All)
        {
            Assert.EndsWith($"{spec.Width}x{spec.Height}", spec.FileName, StringComparison.Ordinal);
            Assert.True(names.Add(spec.FileName), $"dvakrát stejné jméno podkladu: {spec.FileName}");
        }
    }

    [Fact]
    public void TheEdgesDarkenSoftlyAndTheMiddleStaysClear()
    {
        var spec = new CapsuleSpec("test", 920, 430);

        Assert.Equal(0.42f, spec.EdgeShade(0), 3);
        Assert.Equal(0.55f, spec.EdgeShade(429), 3);
        Assert.Equal(0f, spec.EdgeShade(215));
        Assert.True(spec.EdgeShade(10) < spec.EdgeShade(0), "ztmavení k okraji sílí plynule");
    }
}
