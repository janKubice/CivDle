using CivDle.Logic.Audio;

namespace CivDle.Art.Tests.Audio;

/// <summary>Zvuky bez zvukové karty: zapíše, co by zaznělo a v jakém pořadí.</summary>
public sealed class RecordingSounds : IGameSounds
{
    public List<string> Played { get; } = new();

    public int Count(string sound) => Played.Count(played => played == sound);

    public void PlayChop() => Played.Add("chop");

    public void PlayPlace() => Played.Add("place");

    public void PlayChime() => Played.Add("chime");

    public void PlayBell(int degree) => Played.Add($"bell{degree}");
}
