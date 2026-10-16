using CivDle;
using Xunit;

namespace CivDle.Ui.Tests;

/// <summary>
/// Přesměrování profilu (<see cref="CivDleGame.ProfileOverrideVariable"/>):
/// nástrojové běhy — srovnávací záběry <c>--look</c> — nesmí zapsat nic do
/// profilu hráče, archivní město z něj ale číst smějí.
/// </summary>
public sealed class ProfileDirectoryTests
{
    [Fact]
    public void TheVariableRedirectsTheProfileButNotThePlayersOwn()
    {
        string? previous = Environment.GetEnvironmentVariable(CivDleGame.ProfileOverrideVariable);
        string custom = Path.Combine(Path.GetTempPath(), "civdle-profile-test");
        try
        {
            Environment.SetEnvironmentVariable(CivDleGame.ProfileOverrideVariable, custom);
            Assert.Equal(custom, CivDleGame.GetProfileDirectory());
            Assert.NotEqual(custom, CivDleGame.PlayerProfileDirectory());

            Environment.SetEnvironmentVariable(CivDleGame.ProfileOverrideVariable, null);
            Assert.Equal(CivDleGame.PlayerProfileDirectory(), CivDleGame.GetProfileDirectory());
        }
        finally
        {
            Environment.SetEnvironmentVariable(CivDleGame.ProfileOverrideVariable, previous);
        }
    }
}
