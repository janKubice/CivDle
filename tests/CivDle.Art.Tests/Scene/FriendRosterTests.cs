using CivDle.Art.Scene;
using CivDle.Logic.Life;
using CivDle.Logic.Primitives;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Kamarádi ze Steamu u karavan (docs/unity/04-roadmapa.md, F6 bod 2): kdo
/// veze kterou jízdu, obličej nad vozem a jméno v nápisu doprovodu. Bez
/// Steamu jezdí karavany beze jmen.
/// </summary>
public sealed class FriendRosterTests
{
    private static readonly Friend[] Three =
    {
        new("Petr", "friend.0"), new("Jana", null), new("Ota", "friend.2"),
    };

    [Fact]
    public void WithoutFriendsNobodyDrives()
    {
        Assert.Null(FriendRoster.Empty.Pick(42));
        Assert.Equal(0, FriendRoster.Empty.Count);
    }

    [Fact]
    public void OneJourneyBelongsToOneFriend()
    {
        // Jméno nad vozem nesmí blikat: stejné město = stejný kamarád.
        var roster = new FriendRoster(Three);
        for (long key = -50; key < 50; key++)
        {
            Assert.Equal(roster.Pick(key), roster.Pick(key));
        }
    }

    [Fact]
    public void DifferentCitiesSendDifferentFriends()
    {
        var roster = new FriendRoster(Three);
        var drivers = new HashSet<string>();
        for (long key = 0; key < 64; key++)
        {
            drivers.Add(roster.Pick(key)!.Value.Name);
        }

        Assert.Equal(3, drivers.Count);
    }

    [Fact]
    public void AStandingCaravanHasNoDriver()
    {
        var caravans = new Caravans(seed: 1) { Friends = new FriendRoster(Three) };

        Assert.False(caravans.IsActive);
        Assert.Null(caravans.Driver);
    }

    [Fact]
    public void TheFriendsFaceSitsAboveTheWagonOnAShadow()
    {
        var sink = new RecordingSink();

        TownEventsPainter.PaintAvatar("friend.0", 100f, 50f, sink);

        Assert.Equal(2, sink.Sprites.Count);
        var shadow = sink.Sprites[0];
        var face = sink.Sprites[1];
        Assert.Equal("fx.shadow", shadow.Id);
        Assert.Equal("friend.0", face.Id);
        Assert.Equal(TownEventsPainter.AvatarSize, face.Width);
        Assert.Equal(100f, face.X + face.Width * 0.5f);
        Assert.True(face.Y + face.Height < 50f, "obličej je nad střechou vozu");
        Assert.True(shadow.Width > face.Width && shadow.Tint.A < 255, "stín je větší a poloprůhledný");
    }

    [Fact]
    public void AFriendsAvatarIsASpriteOfTheLibrary()
    {
        var sprites = new SpriteCatalog(Array.Empty<Core.Content.FaunaDef>());
        int revision = sprites.Revision;
        var image = new SpriteImage(2, 2, new[] { Rgba.White, Rgba.Black, Rgba.Black, Rgba.White }, Array.Empty<RectI>(), isFlat: true);

        string id = sprites.SetFriendAvatar(3, image);

        Assert.Equal("friend.3", id);
        Assert.Same(image, sprites.Get(id));
        Assert.True(sprites.Revision > revision, "atlas se dozví, že má co skládat");
    }
}
