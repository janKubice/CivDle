using CivDle.Core.Content;
using CivDle.Core.Content.Mods;
using CivDle.Core.Diagnostics;
using CivDle.Core.Tests.Support;
using Xunit;
using Xunit.Abstractions;

namespace CivDle.Core.Tests.Diagnostics;

/// <summary>
/// Sonda determinismu (docs/unity/04-roadmapa.md, F0 bod 5): stejný běh dá
/// na stejném runtimu vždy stejný otisk, a otisk z CoreCLR se dá porovnat
/// s tím, co spočítá Unity (Mono).
/// </summary>
public sealed class DeterminismProbeTests
{
    private static readonly Lazy<GameContent> Dune = new(() =>
        new GalaxyContent(TestData.RealDataDirectory, Array.Empty<ModPackage>(), TestData.LoadRealContent())
            .For(DeterminismProbe.WorldId));

    private readonly ITestOutputHelper _output;

    public DeterminismProbeTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void TheSameRunGivesTheSameFingerprint()
    {
        var first = DeterminismProbe.Run(Dune.Value, ticks: 1200);
        var second = DeterminismProbe.Run(Dune.Value, ticks: 1200);

        Assert.Equal(first, second);
    }

    [Fact]
    public void TheFingerprintNoticesThatTheCityChanged()
    {
        var early = DeterminismProbe.Run(Dune.Value, ticks: 600);
        var later = DeterminismProbe.Run(Dune.Value, ticks: 1200);

        Assert.NotEqual(early, later);
        Assert.True(later.BuildingCount > 0, "na Duně po přistání musí něco stát");
    }

    /// <summary>
    /// Plný běh sondy a porovnání s otiskem z Unity, pokud je k dispozici.
    ///
    /// <para>Rozdíl test <b>neshodí</b> — rozhodnutí Q13 zní „přijmout, jen
    /// změřit". Výsledek jde do výstupu testu; Unity smoke (<c>--smoke-boot</c>)
    /// zapisuje svůj otisk do souboru, jehož cestu nese proměnná
    /// <c>CIVDLE_UNITY_FINGERPRINT</c>.</para>
    /// </summary>
    [Fact]
    public void FullProbeReportsItsFingerprint()
    {
        var fingerprint = DeterminismProbe.Run(Dune.Value);
        _output.WriteLine($"CoreCLR: {fingerprint}");

        string? unityFile = Environment.GetEnvironmentVariable("CIVDLE_UNITY_FINGERPRINT");
        if (unityFile is not null && File.Exists(unityFile))
        {
            string unity = File.ReadAllText(unityFile).Trim();
            _output.WriteLine($"Unity:   {unity}");
            _output.WriteLine(unity == fingerprint.ToString() ? "SHODA" : "ROZDÍL");
        }

        Assert.Equal(DeterminismProbe.Ticks, fingerprint.Tick);
    }
}
