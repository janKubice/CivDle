using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Kam malíři scény kreslí: obdélníky a sprity ve world pixelech (Y dolů).
///
/// <para>Obdoba volání <c>SpriteBatch.Draw</c> z MonoGame verze, ale bez
/// enginu — malíř silnic nebo porostu se tak dá přenést řádek po řádku
/// a otestovat bez grafiky. Unity strana z toho skládá sítě
/// (<c>QuadBatch</c>).</para>
///
/// <para><b>Barvy jsou jako v MonoGame</b>, tedy předvynásobené krytím
/// (<c>barva * 0,75</c>). Převod na přímou alfu dělá až příjemce — malíř
/// může zůstat doslovným přepisem.</para>
/// </summary>
public interface IQuadSink
{
    /// <summary>Plný obdélník v barvě.</summary>
    void Fill(RectI rect, Rgba color);

    /// <summary>
    /// Sprite knihovny natažený na obdélník (souřadnice smí být desetinné —
    /// MonoGame kreslil stromy z kotvy dole uprostřed se škálováním).
    /// Sprite, který knihovna nemá, se vynechá.
    /// </summary>
    void Sprite(string id, float x, float y, float width, float height, Rgba tint, bool flipX = false);

    /// <summary>
    /// Sprite otočený kolem bodu — jako MonoGame <c>Draw(textura, pozice,
    /// null, barva, rotace, počátek, měřítko, efekty)</c>: počátek
    /// (<paramref name="originX"/>, <paramref name="originY"/>, už v pixelech
    /// cíle) padne na <paramref name="positionX"/>, <paramref name="positionY"/>
    /// a kolem něj se obdélník otočí (kladný úhel = po směru hodin na
    /// obrazovce, Y dolů).
    /// </summary>
    void SpriteRotated(
        string id, float positionX, float positionY, float width, float height,
        float originX, float originY, float rotation, Rgba tint, bool flipX = false);
}
