using CivDle.Core.Content;
using CivDle.Core.Content.Mods;
using CivDle.Core.Diagnostics;
using CivDle.Core.Save;
using CivDle.Core.Tests.Support;
using Xunit;
using Xunit.Abstractions;

namespace CivDle.Core.Tests.Diagnostics;

/// <summary>
/// Save uložený v Unity (Mono) se načte v .NET 8 — druhý směr spiku savů
/// (docs/unity/04-roadmapa.md, F0 bod 6). Unity smoke (<c>--smoke-boot</c>)
/// uloží zkušební hru jako <c>spike-unity.civdle</c> vedle své zprávy; cestu
/// k ní nese proměnná <c>CIVDLE_UNITY_SAVE</c>. Bez ní test nemá co ověřit
/// a projde naprázdno (běžný <c>dotnet test</c> Unity nepotřebuje).
/// </summary>
public sealed class UnitySaveCompatibilityTests
{
    private readonly ITestOutputHelper _output;

    public UnitySaveCompatibilityTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void ASaveWrittenByUnityLoadsOnCoreClr()
    {
        string? path = Environment.GetEnvironmentVariable("CIVDLE_UNITY_SAVE");
        if (path is null || !File.Exists(path))
        {
            _output.WriteLine("CIVDLE_UNITY_SAVE není nastavená — není co ověřit.");
            return;
        }

        var home = TestData.LoadRealContent();
        var galaxy = new GalaxyContent(TestData.RealDataDirectory, Array.Empty<ModPackage>(), home);
        var loaded = new SaveStore(path).TryLoad(galaxy, out string? error);

        Assert.True(loaded is not null, $"save z Unity nejde načíst: {error}");
        _output.WriteLine($"Unity save na CoreCLR: {SimulationFingerprint.Of(loaded!.Simulation)}");
    }
}
