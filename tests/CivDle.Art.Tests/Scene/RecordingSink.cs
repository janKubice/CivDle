using CivDle.Art.Scene;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Tests;

/// <summary>Příjemce malířů scény, který si jen zapisuje, co dostal.</summary>
internal sealed class RecordingSink : IQuadSink
{
    public List<(RectI Rect, Rgba Color)> Fills { get; } = new();

    public List<(string Id, float X, float Y, float Width, float Height, Rgba Tint, bool FlipX)> Sprites { get; } = new();

    public void Fill(RectI rect, Rgba color) => Fills.Add((rect, color));

    public void Sprite(string id, float x, float y, float width, float height, Rgba tint, bool flipX = false) =>
        Sprites.Add((id, x, y, width, height, tint, flipX));

    public List<(string Id, float X, float Y, float Width, float Height, float OriginX, float OriginY, float Rotation, Rgba Tint)> Rotated { get; } = new();

    public void SpriteRotated(
        string id, float positionX, float positionY, float width, float height,
        float originX, float originY, float rotation, Rgba tint, bool flipX = false) =>
        Rotated.Add((id, positionX, positionY, width, height, originX, originY, rotation, tint));
}
