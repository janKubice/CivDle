using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.Logic.Ui;

namespace CivDle.Art.Scene;

/// <summary>
/// Duchové nástrojů mapy — převod kreslení náhledů z MonoGame
/// <c>GameplayScreen.Draw</c> a <c>BuildingRenderer.DrawGhost</c>.
///
/// <para>Co přesně se ukazuje, ví <see cref="MapTools"/>; tady se to jen
/// nakreslí: budova pod kurzorem (nebo celý plán hromadné stavby — červené
/// kusy se nepostaví), přesouvaná budova, sázení, zásah do krajiny,
/// slučovatelné bloky a vybraný blok, tažená silnice (červeně, co v cestě
/// překáží), šablona po kusech a tažená plocha. Zóny kreslí překryv zón.</para>
///
/// <para>Barvy jsou předvynásobené jako v MonoGame (<c>barva * krytí</c>).</para>
/// </summary>
public sealed class ToolGhostPainter
{
    private const int TileSize = BuildingGeometry.TileSize;

    /// <summary>Rámeček ducha, který jde postavit.</summary>
    public static readonly Rgba FrameOk = new(120, 240, 140);

    /// <summary>Rámeček ducha, který nejde postavit.</summary>
    public static readonly Rgba FrameBad = new(240, 110, 100);

    private static readonly Rgba White = new(255, 255, 255);
    private static readonly Rgba Red = new(255, 0, 0);

    private readonly GameContent _content;
    private readonly SpriteCatalog _sprites;

    // Klíč spritu posledního ducha. Duch má po celý snímek (i v plánu hromadné
    // stavby) jednu budovu; skládat řetězec za každou by alokovalo každý snímek.
    private BuildingDef? _idDef;
    private string _id = string.Empty;

    public ToolGhostPainter(GameContent content, SpriteCatalog sprites)
    {
        _content = content;
        _sprites = sprites;
    }

    private string SpriteIdOf(BuildingDef def)
    {
        if (!ReferenceEquals(def, _idDef))
        {
            _idDef = def;
            _id = $"building.{def.Id}";
        }

        return _id;
    }

    /// <summary>Má co kreslit? (Vrstva se jinak skryje.)</summary>
    public static bool HasAny(MapTools tools) =>
        (tools.GhostVisible && tools.SelectedBuilding >= 0) || tools.MoveGhostActive || tools.PlantGhostActive
        || tools.TerraformGhostActive || tools.MergeMode || tools.MergeGhostActive || tools.RoadGhostActive
        || tools.TemplateGhostActive || tools.AreaPreviewActive;

    /// <summary>Nakreslí duchy; <paramref name="view"/> je výřez v pixelech světa (slučovatelné bloky jen v něm).</summary>
    public void Paint(Simulation simulation, MapTools tools, RectI view, IQuadSink sink)
    {
        if (tools.GhostVisible && tools.SelectedBuilding >= 0)
        {
            var def = _content.Buildings[tools.SelectedBuilding];

            // Hromadná stavba: duch je celý plán — hráč vidí dopředu, kde dojdou suroviny.
            var plan = tools.BulkPlan;
            if (plan.Count > 0)
            {
                for (int i = 0; i < plan.Count; i++)
                {
                    PaintBuilding(def, plan[i].X, plan[i].Y, plan[i].WillBuild, sink);
                }
            }
            else
            {
                PaintBuilding(def, tools.GhostX, tools.GhostY, tools.GhostResult == PlacementResult.Ok, sink);
            }
        }
        else if (tools.MoveGhostActive && tools.MovingBuildingIndex < simulation.Buildings.Length)
        {
            var def = _content.Buildings[simulation.Buildings[tools.MovingBuildingIndex].DefIndex];
            PaintBuilding(def, tools.MoveGhostX, tools.MoveGhostY, tools.MoveGhostResult == PlacementResult.Ok, sink);
        }

        if (tools.PlantGhostActive)
        {
            var tint = (tools.PlantGhostResult == PlacementResult.Ok ? UiPalette.Good : UiPalette.Bad) * 0.7f;
            sink.Sprite("node.tree", tools.PlantGhostX * TileSize, tools.PlantGhostY * TileSize, TileSize, TileSize, tint);
        }

        if (tools.TerraformGhostActive)
        {
            Tiles(sink, tools.TerraformGhostX, tools.TerraformGhostY, 1,
                (tools.TerraformGhostResult == PlacementResult.Ok ? UiPalette.Accent : UiPalette.Bad) * 0.55f);
        }

        // Ve slučování se rozsvítí všechny bloky, které jdou sloučit — hráč jinak hádá.
        if (tools.MergeMode)
        {
            PaintMergeCandidates(simulation, view, sink);
        }

        if (tools.MergeGhostActive)
        {
            Tiles(sink, tools.MergeGhostX, tools.MergeGhostY, 2,
                (tools.MergeGhostResult == PlacementResult.Ok ? UiPalette.Good : UiPalette.Bad) * 0.45f);
        }

        if (tools.RoadGhostActive)
        {
            // Celá tažená trasa; červeně to, co v cestě překáží.
            foreach (var tile in tools.RoadGhostPath)
            {
                var color = !tile.Ok ? UiPalette.Bad : tools.RoadGhostErasing ? UiPalette.TextBright : UiPalette.Good;
                Tiles(sink, tile.X, tile.Y, 1, color * 0.45f);
            }

            var cursor = tools.RoadGhostResult != PlacementResult.Ok
                ? UiPalette.Bad
                : tools.RoadGhostErasing ? UiPalette.TextBright : UiPalette.Text;
            Tiles(sink, tools.RoadGhostX, tools.RoadGhostY, 1, cursor * 0.55f);
        }

        // Šablona po kusech: zeleně, co se postaví, červeně, co překáží.
        if (tools.TemplateGhostActive && tools.ActiveTemplate is { } template)
        {
            foreach (var part in template.Buildings)
            {
                int x = tools.TemplateGhostX + part.Dx;
                int y = tools.TemplateGhostY + part.Dy;
                bool fits = _content.Buildings.TryIndexOf(part.BuildingId, out int defIndex)
                    && simulation.CanPlace(defIndex, x, y) == PlacementResult.Ok;
                int size = fits ? _content.Buildings[defIndex].FootprintWidth : 1;
                Tiles(sink, x, y, size, (fits ? UiPalette.Good : UiPalette.Bad) * 0.55f);
            }

            foreach (var (dx, dy) in template.Roads)
            {
                Tiles(sink, tools.TemplateGhostX + dx, tools.TemplateGhostY + dy, 1, UiPalette.Text * 0.45f);
            }
        }

        if (tools.AreaPreviewActive)
        {
            var area = tools.AreaPreview;
            var tint = (tools.TemplateCaptureMode ? UiPalette.TextBright
                : tools.PlantMode ? UiPalette.Good
                : UiPalette.Accent) * 0.4f;
            sink.Fill(new RectI(area.X * TileSize, area.Y * TileSize, area.Width * TileSize, area.Height * TileSize), tint);
        }
    }

    /// <summary>
    /// Duch budovy: sprite natažený na půdorys (průhledně bílý, nebo červený,
    /// když nejde postavit) a rámeček v barvě verdiktu.
    /// </summary>
    public void PaintBuilding(BuildingDef def, int tileX, int tileY, bool canPlace, IQuadSink sink)
    {
        int x = tileX * TileSize;
        int y = tileY * TileSize;
        int width = def.FootprintWidth * TileSize;
        int height = def.FootprintHeight * TileSize;
        var tint = canPlace ? White * 0.65f : Red * 0.55f;
        string id = SpriteIdOf(def);
        if (_sprites.Get(id) is not null)
        {
            sink.Sprite(id, x, y, width, height, tint);
        }
        else
        {
            sink.Fill(new RectI(x, y, width, height), tint);
        }

        var frame = canPlace ? FrameOk : FrameBad;
        sink.Fill(new RectI(x, y, width, 2), frame);
        sink.Fill(new RectI(x, y + height - 2, width, 2), frame);
        sink.Fill(new RectI(x, y, 2, height), frame);
        sink.Fill(new RectI(x + width - 2, y, 2, height), frame);
    }

    /// <summary>Bloky 2×2, které jdou sloučit — každý jednou (z levého horního rohu).</summary>
    private static void PaintMergeCandidates(Simulation simulation, RectI view, IQuadSink sink)
    {
        var buildings = simulation.Buildings;
        for (int i = 0; i < buildings.Length; i++)
        {
            int x = buildings[i].X * TileSize;
            int y = buildings[i].Y * TileSize;
            if (x + TileSize < view.Left || x > view.Right || y + TileSize < view.Top || y > view.Bottom)
            {
                continue;
            }

            if (!simulation.TryFindMergeGroup(buildings[i].X, buildings[i].Y, out var group)
                || group.X != buildings[i].X || group.Y != buildings[i].Y)
            {
                continue;
            }

            bool affordable = simulation.CanMerge(group) == PlacementResult.Ok;
            sink.Fill(new RectI(x, y, TileSize * 2, TileSize * 2), (affordable ? UiPalette.Good : UiPalette.TextBright) * 0.28f);
        }
    }

    private static void Tiles(IQuadSink sink, int tileX, int tileY, int tiles, Rgba color) =>
        sink.Fill(new RectI(tileX * TileSize, tileY * TileSize, TileSize * tiles, TileSize * tiles), color);
}

/// <summary>
/// Průvodce prvními minutami ve světě — převod MonoGame <c>GuideRenderer</c>:
/// táborák na místě startu (se září), dva rozbíhající se kroužky a poskakující
/// šipka nad tím, na co má hráč kliknout, u stavby i obrys doporučeného
/// půdorysu. „Klikni na strom" v panelu nutí hledat <em>který</em> strom;
/// šipka nad ním tu otázku nepustí ke slovu.
///
/// <para>S volbou „omezit pohyb" kroužky nepulzují a šipka stojí, ale ukazuje dál.
/// Co a kam ukázat, rozhoduje <see cref="OnboardingGuide"/>.</para>
/// </summary>
public sealed class GuidePainter
{
    private const int TileSize = BuildingGeometry.TileSize;

    private readonly GameContent _content;
    private readonly SpriteCatalog _sprites;

    public GuidePainter(GameContent content, SpriteCatalog sprites)
    {
        _content = content;
        _sprites = sprites;
    }

    /// <summary>Má průvodce co ukázat?</summary>
    public static bool HasAny(OnboardingGuide guide, bool showPointer) =>
        guide.ShowCampfire || (showPointer && guide.Target.Kind != GuidePointer.None);

    /// <param name="time">Čas animace (s).</param>
    /// <param name="showPointer">Kreslit ukazatel? (Po průvodci už jen táborák.)</param>
    /// <param name="calm">Omezený pohyb.</param>
    public void Paint(OnboardingGuide guide, bool showPointer, bool calm, float time, IQuadSink sink)
    {
        if (guide.ShowCampfire && _sprites.Get("fx.campfire") is { } fire)
        {
            var (x, y) = guide.StartTile;
            float centerX = (x + 0.5f) * TileSize;
            float centerY = (y + 0.5f) * TileSize;

            // Záře pod ohněm: v noci je to jediné světlo v krajině.
            float flicker = calm ? 1f : 0.85f + 0.15f * MathF.Sin(time * 11f) * MathF.Sin(time * 4.3f);
            float radius = TileSize * 1.6f * flicker;
            sink.Sprite(SoftShadowImage.Id, centerX - radius, centerY - radius, radius * 2f, radius * 2f, new Rgba(255, 170, 70) * 0.18f);

            float scale = TileSize * 1.1f / fire.Width;
            float width = fire.Width * scale;
            float height = fire.Height * scale;
            sink.Sprite("fx.campfire", centerX - width * 0.5f, centerY - height * 0.62f, width, height, new Rgba(255, 255, 255));
        }

        var target = guide.Target;
        if (!showPointer || target.Kind == GuidePointer.None)
        {
            return;
        }

        float footprintWidth = 1f, footprintHeight = 1f;
        if (target.Kind == GuidePointer.Build && target.DefIndex >= 0)
        {
            var def = _content.Buildings[target.DefIndex];
            footprintWidth = def.FootprintWidth;
            footprintHeight = def.FootprintHeight;
            PaintFootprint(target.X * TileSize, target.Y * TileSize, footprintWidth * TileSize, footprintHeight * TileSize, calm, time, sink);
        }

        float cx = (target.X + footprintWidth * 0.5f) * TileSize;
        float cy = (target.Y + footprintHeight * 0.5f) * TileSize;
        PaintRings(cx, cy, MathF.Max(footprintWidth, footprintHeight) * TileSize, calm, time, sink);
        PaintArrow(cx, cy - footprintHeight * TileSize * 0.5f, calm, time, sink);
    }

    /// <summary>Dva kroužky rozbíhající se od sebe — pohyb chytí oko i v hustém lese.</summary>
    private void PaintRings(float cx, float cy, float size, bool calm, float time, IQuadSink sink)
    {
        if (_sprites.Get("fx.ring") is not { } ring)
        {
            return;
        }

        for (int i = 0; i < 2; i++)
        {
            float phase = calm ? 0.35f : (time * 0.9f + i * 0.5f) % 1f;
            float scale = size * (1.1f + phase * 0.9f) / ring.Width;
            float alpha = calm ? 0.9f : 1f - phase;
            float width = ring.Width * scale;
            float height = ring.Height * scale;
            sink.Sprite("fx.ring", cx - width * 0.5f, cy - height * 0.5f, width, height, new Rgba(255, 255, 255) * alpha);
        }
    }

    private void PaintArrow(float tipX, float tipY, bool calm, float time, IQuadSink sink)
    {
        if (_sprites.Get("fx.arrow") is not { } arrow)
        {
            return;
        }

        float bob = calm ? 0f : MathF.Abs(MathF.Sin(time * 3.2f)) * TileSize * 0.45f;
        float scale = TileSize * 1.1f / arrow.Width;
        float width = arrow.Width * scale;
        float height = arrow.Height * scale;
        float bottom = tipY - (TileSize * 0.25f + bob);
        sink.Sprite("fx.arrow", tipX - width * 0.5f, bottom - height, width, height, new Rgba(255, 255, 255));
    }

    /// <summary>Obrys doporučeného půdorysu — ať je vidět, kam přesně budova padne.</summary>
    private static void PaintFootprint(float x, float y, float width, float height, bool calm, float time, IQuadSink sink)
    {
        float pulse = calm ? 0.8f : 0.55f + 0.45f * (0.5f + 0.5f * MathF.Sin(time * 4f));
        var gold = new Rgba(255, 226, 130);
        sink.Fill(new RectI((int)x, (int)y, (int)width, (int)height), gold * (0.18f * pulse));
        var edge = gold * pulse;
        const int line = 2;
        sink.Fill(new RectI((int)x, (int)y, (int)width, line), edge);
        sink.Fill(new RectI((int)x, (int)(y + height) - line, (int)width, line), edge);
        sink.Fill(new RectI((int)x, (int)y, line, (int)height), edge);
        sink.Fill(new RectI((int)(x + width) - line, (int)y, line, (int)height), edge);
    }
}
