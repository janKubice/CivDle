using CivDle.Core.Content;
using CivDle.Logic.Life;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Kresba létající kulisy (převod kreslení MonoGame <c>AirTrafficSystem.Draw</c>):
/// stín na zemi a stroj o výšku výš, balon se pohupuje. Stín je to, co dělá
/// výšku — bez něj letadlo vypadá jako podivně rychlá kára, která projíždí
/// domy.
/// </summary>
public sealed class AirTrafficPainter
{
    /// <summary>Stín letounu: černá silueta, 70/255 krytí, zmenšená na 0,8.</summary>
    public static readonly Rgba Shadow = new(0, 0, 0, 70);

    private const float ShadowScale = 0.8f;

    private readonly GameContent _content;
    private readonly int[] _widths;
    private readonly int[] _heights;

    public AirTrafficPainter(GameContent content, SpriteCatalog sprites)
    {
        _content = content;
        _widths = new int[content.Aircraft.Count];
        _heights = new int[content.Aircraft.Count];
        for (int i = 0; i < content.Aircraft.Count; i++)
        {
            if (sprites.Get(content.Aircraft[i].SpriteId) is { } image)
            {
                _widths[i] = image.Width;
                _heights[i] = image.Height;
            }
        }
    }

    /// <summary>Stíny a stroje.</summary>
    public void Paint(AirTraffic traffic, IQuadSink sink)
    {
        for (int i = 0; i < traffic.Count; i++)
        {
            ref readonly var craft = ref traffic[i];
            int width = _widths[craft.DefIndex];
            int height = _heights[craft.DefIndex];
            if (width == 0)
            {
                continue;
            }

            var def = _content.Aircraft[craft.DefIndex];
            float shadowWidth = width * ShadowScale;
            float shadowHeight = height * ShadowScale;
            sink.Sprite(def.SpriteId, craft.X - shadowWidth * 0.5f, craft.Y - shadowHeight * 0.5f, shadowWidth, shadowHeight, Shadow, craft.FaceLeft);

            float bob = MathF.Sin(craft.Phase * 0.9f) * 2.5f;
            sink.Sprite(def.SpriteId, craft.X - width * 0.5f, craft.Y - def.Altitude + bob - height * 0.5f, width, height, Rgba.White, craft.FaceLeft);
        }
    }
}
