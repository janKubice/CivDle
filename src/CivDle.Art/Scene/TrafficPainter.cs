using CivDle.Core.Content;
using CivDle.Logic.Life;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Kresba provozu (převod kreslení MonoGame <c>TrafficSystem.Draw</c>):
/// vozidlo je sprite shora mířící doprava, otočený po směru jízdy, se
/// stínem, který se s ním <b>neotáčí</b> (slunce se s autem netočí), a v noci
/// s rozsvícenými světly.
///
/// <para>ID spritů po typech vozidel se zjistí jednou — skládat
/// <c>"vehicle." + id</c> při kreslení by byla alokace za každé vozidlo.</para>
/// </summary>
public sealed class TrafficPainter
{
    /// <summary>Stín pod vozidlem: o pixel vpravo dolů, slabý — pod autem není díra.</summary>
    public static readonly Rgba Shadow = new(0, 0, 0, 55);

    private static readonly Rgba Headlight = new(255, 240, 190);

    private readonly GameContent _content;
    private readonly string?[] _spriteIds;
    private readonly int[] _spriteWidths;
    private readonly int[] _spriteHeights;

    public TrafficPainter(GameContent content, SpriteCatalog sprites)
    {
        _content = content;
        int count = content.Vehicles.Count;
        _spriteIds = new string?[count];
        _spriteWidths = new int[count];
        _spriteHeights = new int[count];
        for (int i = 0; i < count; i++)
        {
            string id = $"vehicle.{content.Vehicles[i].Id}";
            if (sprites.Get(id) is { } image)
            {
                _spriteIds[i] = id;
                _spriteWidths[i] = image.Width;
                _spriteHeights[i] = image.Height;
            }
        }
    }

    /// <summary>Vozidla, stíny a v noci světla.</summary>
    /// <param name="nightFactor">Hloubka noci 0–1 (světla od čtvrtiny).</param>
    public void Paint(Traffic traffic, float nightFactor, IQuadSink sink)
    {
        for (int i = 0; i < traffic.Count; i++)
        {
            ref readonly var vehicle = ref traffic[i];
            var def = _content.Vehicles[vehicle.DefIndex];

            // Korba je delší po směru jízdy — i z obdélníčku je poznat, kam míří.
            bool horizontal = vehicle.DirectionX != 0;
            int width = horizontal ? def.Length : def.Width;
            int height = horizontal ? def.Width : def.Length;
            int left = (int)(vehicle.X - width * 0.5f);
            int top = (int)(vehicle.Y - height * 0.5f);

            if (_spriteIds[vehicle.DefIndex] is not { } id)
            {
                sink.Fill(new RectI(left, top, width, height), def.Color.ToRgba() * vehicle.Shade);
            }
            else
            {
                sink.Fill(new RectI(left + 1, top + 1, width, height), Shadow);
                int spriteWidth = _spriteWidths[vehicle.DefIndex];
                int spriteHeight = _spriteHeights[vehicle.DefIndex];
                sink.SpriteRotated(
                    id, vehicle.X, vehicle.Y, spriteWidth, spriteHeight,
                    spriteWidth * 0.5f, spriteHeight * 0.5f,
                    Traffic.Heading(vehicle.DirectionX, vehicle.DirectionY),
                    Rgba.White * vehicle.Shade);
            }

            // Světla až v noci; ve dne by z náklaďáku dělala vánoční stromek.
            if (def.Glow && nightFactor > 0.25f)
            {
                int headX = (int)(vehicle.X + vehicle.DirectionX * width * 0.5f);
                int headY = (int)(vehicle.Y + vehicle.DirectionY * height * 0.5f);
                sink.Fill(new RectI(headX - 1, headY - 1, 2, 2), Headlight * nightFactor);
            }
        }
    }
}
