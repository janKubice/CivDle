#nullable enable
using System;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using UnityEngine;

namespace CivDle.World.Buildings
{
    /// <summary>
    /// Kresba hotové budovy — převod MonoGame <c>BuildingRenderer.DrawBuilding</c>:
    /// tělo (nebo barevný obdélník bez spritu), sněhová čepice, přístavky,
    /// truhlík nebo šmouha podle prosperity, kontaktní stín a odraz na vodě.
    ///
    /// <para>Jediný zdroj vzhledu pro oba příjemce (<see cref="IBuildingCanvas"/>):
    /// pohled ve scéně a upečený řádek budov. Pohyblivé věci (staveniště,
    /// balon, velké dílo) kreslí jen pohled.</para>
    ///
    /// <para><b>Co se kreslí, je napřed spočtené</b> (<see cref="BuildingAppearance"/>):
    /// z toho se kreslí a z toho se počítá otisk řádku — řádek se přepeče
    /// právě tehdy, když se změní něco, co je vidět.</para>
    /// </summary>
    internal static class BuildingPainter
    {
        private const int Inset = 2;
        private const int ExtraMinPixels = 2 * BuildingGeometry.TileSize;

        /// <summary>Jak vysoký je odraz oproti budově — na hladině se zkracuje.</summary>
        private const float ReflectionSquash = 0.62f;

        private static readonly Rgba SnowColor = new Rgba(232, 240, 250);

        /// <summary>Nádech odrazu: průsvitný a do modra (pod hladinu je vidět hůř).</summary>
        private static readonly Color32 ReflectionTint = WorldDraw.Faded(new Rgba(120, 170, 210), 0.45f);

        /// <summary>Co se na hotové budově ukáže (bez polohy na obrazovce).</summary>
        public static BuildingAppearance Appearance(
            in BuildingInstance building, BuildingDef def, BuildingDrawContext context, double prosperity, int ornamentSeed)
        {
            // Čím se tenhle dům liší od sousedního stejného druhu — z polohy,
            // takže se to mezi snímky ani po zbourání souseda nemění.
            var look = BuildingVariation.For(building.X, building.Y, building.DefIndex);
            var tint = context.StyleTint(building.DistrictIndex,
                BuildingVariation.Combine(ProsperityLook.Tint(prosperity), look.PaletteIndex));
            var ornament = OrnamentKind.None;
            if (context.ShowsProsperity)
            {
                ornament = ProsperityLook.HasOrnament(prosperity) ? OrnamentKind.Box
                    : ProsperityLook.HasGrime(prosperity) ? OrnamentKind.Grime
                    : OrnamentKind.None;
            }

            return new BuildingAppearance(look, tint, ornament, ornamentSeed);
        }

        /// <summary>Hotová budova: tělo, sníh, přístavky, prosperita.</summary>
        public static void Building(
            IBuildingCanvas canvas, int defIndex, BuildingDef def, RectI bounds, BuildingDrawContext context, in BuildingAppearance appearance)
        {
            var look = appearance.Look;
            var tint = appearance.Tint;

            // Posun o pixel rozbije dokonalé řady; stín zůstává podle půdorysu.
            // Vysoká budova přerůstá půdorys nahoru.
            var body = new RectI(bounds.X + look.OffsetX, bounds.Y + look.OffsetY, bounds.Width, bounds.Height);
            body = BuildingGeometry.VisualRect(body, def.VisualHeight);

            var sprite = context.Body(defIndex);
            if (sprite != null)
            {
                canvas.Draw(BuildingPart.Body, sprite, body, WorldDraw.ToUnity(tint), look.Mirrored);

                // Na pole sníh nepadá — atlas jim čepici ani nedělá.
                var cap = context.SnowCap(defIndex);
                if (context.Snow > 0.001f && cap != null)
                {
                    int capHeight = Math.Max(1, (int)MathF.Round(body.Height * RuntimeSpriteAtlas.SnowCapFraction));
                    canvas.Draw(BuildingPart.SnowCap, cap, new RectI(body.X, body.Y, body.Width, capHeight),
                        WorldDraw.Faded(SnowColor, context.Snow), look.Mirrored);
                }
            }
            else
            {
                var pixel = context.Atlas.Pixel;
                canvas.Draw(BuildingPart.Frame, pixel, body, WorldDraw.Faded(Rgba.Black, 0.6f));
                canvas.Draw(BuildingPart.Body, pixel,
                    new RectI(body.X + Inset, body.Y + Inset, body.Width - 2 * Inset, body.Height - 2 * Inset),
                    WorldDraw.ToUnity(ProsperityLook.Modulate(def.MapColor.ToRgba(), tint)));
            }

            Extra(canvas, look.Extra, body, context);
            Ornament(canvas, appearance, bounds, context);
        }

        /// <summary>Měkká skvrna u paty jedním společným směrem světla (<see cref="SceneLight"/>).</summary>
        public static void Grounding(IBuildingCanvas canvas, RectI bounds, int footprintTiles, BuildingDrawContext context)
        {
            canvas.Draw(BuildingPart.Shadow, context.Atlas.SoftShadow, SceneLight.ShadowRect(bounds, footprintTiles),
                WorldDraw.Faded(SceneLight.ShadowColor, SceneLight.ShadowAlpha));
            if (context.SecondShadow is { } second)
            {
                canvas.Draw(BuildingPart.SecondShadow, context.Atlas.SoftShadow, SceneLight.ShadowRect(bounds, footprintTiles, mirrored: true),
                    WorldDraw.Faded(second, SceneLight.ShadowAlpha * 0.6f));
            }
        }

        /// <summary>
        /// Odraz budovy na hladině: převrácený, nižší, průsvitný a do modra,
        /// s vlnkou pod dva pixely (víc a odraz se od budovy utrhne).
        /// </summary>
        public static void Reflection(IBuildingCanvas canvas, int tileX, int defIndex, RectI bounds, BuildingDrawContext context)
        {
            var sprite = context.Body(defIndex);
            if (sprite == null)
            {
                return;
            }

            int sway = (int)MathF.Round(MathF.Sin(context.Time * 1.7f + tileX * 0.6f) * 1.4f);
            int height = Math.Max(1, (int)(bounds.Height * ReflectionSquash));
            canvas.Draw(BuildingPart.Reflection, sprite, new RectI(bounds.X + sway, bounds.Bottom, bounds.Width, height),
                ReflectionTint, flipY: true);
        }

        /// <summary>
        /// Kolik pixelů světa nejvýš kresba přesáhne půdorys vlevo a vpravo
        /// (posun o pixel) — pečení podle toho hledá budovy u kraje sloupce.
        /// </summary>
        public const int HorizontalOverhang = 2;

        /// <summary>Komín nad střechou, markýza nebo prádlo — jeden dům se tím liší od sousedního.</summary>
        private static void Extra(IBuildingCanvas canvas, BuildingExtra extra, RectI bounds, BuildingDrawContext context)
        {
            var pixel = context.Atlas.Pixel;
            if (extra == BuildingExtra.Chimney)
            {
                // Komín stojí NAD střechou, takže nepřekáží ani malému domku.
                int stack = Math.Max(2, bounds.Width / 8);
                canvas.Draw(BuildingPart.Extra0, pixel, new RectI(bounds.X + bounds.Width / 4, bounds.Y - stack * 2, stack, stack * 2),
                    WorldDraw.ToUnity(new Rgba(92, 78, 68)));
                return;
            }

            // Ostatní přístavky leží na kresbě — na dlaždici o 16 px by ji jen přebily.
            if (bounds.Width < ExtraMinPixels || bounds.Height < ExtraMinPixels)
            {
                return;
            }

            switch (extra)
            {
                case BuildingExtra.Awning:
                    int awning = Math.Max(1, bounds.Height / 12);
                    canvas.Draw(BuildingPart.Extra0, pixel, new RectI(bounds.X + bounds.Width / 4, bounds.Bottom - awning * 2, bounds.Width / 2, awning),
                        WorldDraw.ToUnity(new Rgba(196, 82, 74)));
                    break;

                case BuildingExtra.Laundry:
                    int cloth = Math.Max(1, bounds.Width / 12);
                    int lineY = bounds.Y + bounds.Height * 2 / 3;
                    canvas.Draw(BuildingPart.Extra0, pixel, new RectI(bounds.X + cloth, lineY, bounds.Width - cloth * 2, 1),
                        WorldDraw.Faded(new Rgba(210, 205, 190), 0.7f));
                    canvas.Draw(BuildingPart.Extra1, pixel, new RectI(bounds.X + bounds.Width / 4, lineY, cloth, cloth * 2),
                        WorldDraw.ToUnity(new Rgba(226, 226, 236)));
                    canvas.Draw(BuildingPart.Extra2, pixel, new RectI(bounds.X + bounds.Width * 2 / 3, lineY, cloth, cloth * 2),
                        WorldDraw.ToUnity(new Rgba(150, 190, 220)));
                    break;
            }
        }

        /// <summary>
        /// Truhlík u paty: dřevěné korýtko a nad ním střídavě lístek a kvítek.
        /// Dřív to byl plný obdélník v barvě květů — na snímcích působil jako
        /// barevná čárka pod domem (chyba kresby), ne jako květiny.
        /// </summary>
        private static void FlowerBox(IBuildingCanvas canvas, in BuildingAppearance appearance, RectI bounds, BuildingDrawContext context)
        {
            int width = Math.Max(3, bounds.Width / 3) | 1; // liché — kvítek na obou koncích
            int left = bounds.X + bounds.Width / 2 - width / 2;
            int bottom = bounds.Bottom;
            canvas.Draw(BuildingPart.Ornament, context.Atlas.Pixel, new RectI(left, bottom - 1, width, 1),
                WorldDraw.ToUnity(new Rgba(96, 62, 36)));
            var flower = WorldDraw.ToUnity(ProsperityLook.OrnamentColor(appearance.OrnamentSeed));
            var leaf = WorldDraw.ToUnity(new Rgba(74, 132, 58));
            for (int i = 0; i < width; i++)
            {
                canvas.Draw(BuildingPart.Ornament, context.Atlas.Pixel, new RectI(left + i, bottom - 2, 1, 1), i % 2 == 0 ? flower : leaf);
            }
        }

        /// <summary>Kvetoucí dům dostane truhlík u paty, zašlý šmouhu od kouře.</summary>
        private static void Ornament(IBuildingCanvas canvas, in BuildingAppearance appearance, RectI bounds, BuildingDrawContext context)
        {
            switch (appearance.Ornament)
            {
                case OrnamentKind.Box:
                    FlowerBox(canvas, appearance, bounds, context);
                    break;

                case OrnamentKind.Grime:
                    canvas.Draw(BuildingPart.Ornament, context.Atlas.Pixel,
                        new RectI(bounds.X + bounds.Width / 4, bounds.Y + 2, 1, Math.Max(2, bounds.Height / 2)),
                        WorldDraw.Faded(new Rgba(40, 38, 34), 0.35f));
                    break;
            }
        }
    }

    /// <summary>Ozdoba podle prosperity.</summary>
    internal enum OrnamentKind : byte
    {
        /// <summary>Nic — průměrná čtvrť.</summary>
        None,

        /// <summary>Truhlík u paty — kvetoucí dům.</summary>
        Box,

        /// <summary>Šmouha od kouře — zašlý dům.</summary>
        Grime,
    }

    /// <summary>
    /// Co se na hotové budově ukáže, nezávisle na poloze na obrazovce:
    /// podoba (posun, zrcadlení, přístavek), výsledný nádech a ozdoba.
    /// </summary>
    internal readonly struct BuildingAppearance
    {
        public BuildingAppearance(BuildingVariation.Look look, Rgba tint, OrnamentKind ornament, int ornamentSeed)
        {
            Look = look;
            Tint = tint;
            Ornament = ornament;
            OrnamentSeed = ornamentSeed;
        }

        public BuildingVariation.Look Look { get; }

        /// <summary>Nádech těla: prosperita × odstín palety × styl čtvrti.</summary>
        public Rgba Tint { get; }

        public OrnamentKind Ornament { get; }

        /// <summary>Čím se ozdoby jednoho domu liší od sousedního (index budovy jako v MonoGame).</summary>
        public int OrnamentSeed { get; }

        /// <summary>
        /// Otisk toho, co je vidět (podoba je daná polohou a typem, ty jdou do
        /// otisku zvlášť). Barva ozdoby závisí jen na <c>seed % 4</c>.
        /// </summary>
        public ulong Hash() =>
            ((ulong)Tint.R << 0) | ((ulong)Tint.G << 8) | ((ulong)Tint.B << 16) | ((ulong)Tint.A << 24)
            | ((ulong)Ornament << 32) | ((ulong)(OrnamentSeed & 3) << 40);
    }
}
