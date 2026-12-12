using CivDle.Core.Save;
using Xunit;

namespace CivDle.Core.Tests.Save;

/// <summary>
/// Tři sloty uložených her: slot 1 je původní save (stávající hry se najdou),
/// nejnovější slot se pozná podle času zápisu a popisek slotu se čte bez
/// načtení celého města.
/// </summary>
public sealed class SaveSlotsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"civdle-slots-{Guid.NewGuid():N}");

    public SaveSlotsTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void TheFirstSlotIsTheOriginalSaveSoExistingGamesAreFound()
    {
        string main = Path.Combine(_dir, "save.civdle");
        File.WriteAllText(main, "x");
        var slots = new SaveSlots(main);

        Assert.Equal(main, slots[0].FilePath);
        Assert.True(slots.AnySave);
        Assert.Equal(1, slots.UsedCount);
        Assert.Equal(0, slots.MostRecent());
        Assert.NotEqual(slots[0].FilePath, slots[1].FilePath);
        Assert.NotEqual(slots[1].FilePath, slots[2].FilePath);
    }

    [Fact]
    public void TheMostRecentSlotIsTheLastWrittenOne()
    {
        var slots = new SaveSlots(Path.Combine(_dir, "save.civdle"));
        Assert.Equal(-1, slots.MostRecent());

        File.WriteAllText(slots[0].FilePath, "a");
        File.SetLastWriteTimeUtc(slots[0].FilePath, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        File.WriteAllText(slots[2].FilePath, "c");
        File.SetLastWriteTimeUtc(slots[2].FilePath, new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc));

        Assert.Equal(2, slots.MostRecent());
    }

    [Fact]
    public void TheSlotInfoRoundTripsAndAnEmptySlotHasNone()
    {
        var slots = new SaveSlots(Path.Combine(_dir, "save.civdle"));
        slots.Select(1);
        File.WriteAllText(slots.Active.FilePath, "b");
        var info = new SaveSlotInfo("Lipová", 1234, 3600, "home", new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc));
        slots.WriteInfo(info);

        Assert.Equal(info, slots.Info(1));
        Assert.Null(slots.Info(2));
    }

    [Fact]
    public void AnOldSaveWithoutInfoStillShowsWhenItWasSaved()
    {
        var slots = new SaveSlots(Path.Combine(_dir, "save.civdle"));
        File.WriteAllText(slots[0].FilePath, "a");

        var info = slots.Info(0);

        Assert.NotNull(info);
        Assert.Equal(string.Empty, info!.CityName);
        Assert.True(info.SavedAtUtc > DateTime.UtcNow.AddMinutes(-5));
    }

    [Fact]
    public void SelectingOutOfRangeIsClamped()
    {
        var slots = new SaveSlots(Path.Combine(_dir, "save.civdle"));
        slots.Select(7);
        Assert.Equal(SaveSlots.Count - 1, slots.ActiveIndex);
        slots.Select(-1);
        Assert.Equal(0, slots.ActiveIndex);
    }
}
