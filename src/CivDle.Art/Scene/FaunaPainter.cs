using CivDle.Core.Content;
using CivDle.Logic.Life;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Kresba zvěře (převod kreslení MonoGame <c>FaunaSystem.Draw</c>): zvíře je
/// sprite, ne čtvereček — s osmačtyřiceti druhy by z mapy byly barevné tečky,
/// na kterých medvěd od lišky poznat nejde.
///
/// <para>Čtyřnožec stojí nohama na zemi, pták v letu visí středem
/// (<see cref="FaunaSprites.AnchorFor"/>); kdo jde doleva, dívá se doleva;
/// v kroku se drobně houpe a světlušky pulzují. Druh bez kresby (nemá nastat,
/// hlídá to test pokrytí) dostane náhradní čtvereček — zvíře, které se
/// nezobrazí, je horší chyba.</para>
/// </summary>
public sealed class FaunaPainter
{
    private const int FallbackSize = 3;

    private readonly GameContent _content;
    private readonly string?[] _spriteIds;
    private readonly int[] _widths;
    private readonly int[] _heights;
    private readonly FaunaAnchor[] _anchors;

    public FaunaPainter(GameContent content, SpriteCatalog sprites)
    {
        _content = content;
        int count = content.Fauna.Count;
        _spriteIds = new string?[count];
        _widths = new int[count];
        _heights = new int[count];
        _anchors = new FaunaAnchor[count];
        for (int i = 0; i < count; i++)
        {
            string id = FaunaSprites.IdFor(content.Fauna[i].Id);
            _anchors[i] = FaunaSprites.AnchorFor(content.Fauna[i].Id);
            if (sprites.Get(id) is { } image)
            {
                _spriteIds[i] = id;
                _widths[i] = image.Width;
                _heights[i] = image.Height;
            }
        }
    }

    /// <summary>Všichni tvorové u kamery.</summary>
    public void Paint(Fauna fauna, IQuadSink sink)
    {
        for (int i = 0; i < fauna.Count; i++)
        {
            ref readonly var critter = ref fauna[i];
            var def = _content.Fauna[critter.DefIndex];

            // Světlušky pulzují; ostatní tvorové jsou plní.
            float alpha = def.Glow ? 0.45f + 0.55f * MathF.Abs(MathF.Sin(critter.Phase * 3f)) : 1f;
            if (_spriteIds[critter.DefIndex] is not { } id)
            {
                sink.Fill(
                    new RectI((int)(critter.X - FallbackSize * 0.5f), (int)(critter.Y - FallbackSize * 0.5f), FallbackSize, FallbackSize),
                    def.Color.ToRgba() * alpha);
                continue;
            }

            int width = _widths[critter.DefIndex];
            int height = _heights[critter.DefIndex];
            float originY = _anchors[critter.DefIndex] == FaunaAnchor.Ground ? height : height * 0.5f;

            // Drobné houpání v kroku — bez něj zvíře klouže jako nálepka.
            float bob = def.Glow ? 0f : MathF.Abs(MathF.Sin(critter.Phase * 5f)) * 0.8f;
            sink.Sprite(id, critter.X - width * 0.5f, critter.Y - bob - originY, width, height, Rgba.White * alpha, flipX: critter.VelocityX < 0f);
        }
    }
}
