#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using UnityEngine;
using UnityEngine.Rendering;

namespace CivDle.World.Buildings
{
    /// <summary>
    /// Jedna budova ve scéně (hráčova i cizího města) — převod MonoGame
    /// <c>BuildingRenderer</c>: <c>DrawBuilding</c>, <c>DrawConstructionSite</c>,
    /// odraz, stín, sníh, přístavky, prosperita, balon a velké dílo.
    ///
    /// <para><b>Stavba objektu:</b> kořen stojí v jihozápadním rohu půdorysu.
    /// Odraz a stíny jsou jeho přímé děti ve vrstvě <c>Shadows</c> — pod všemi
    /// budovami, jako vlastní průchod v MonoGame (stín nepadá na sousední
    /// střechy). Všechno ostatní je pod <see cref="SortingGroup"/> ve vrstvě
    /// <c>Objects</c>: Unity tak řadí celou budovu podle <b>jižní hrany</b>
    /// (Custom Axis 0,1,0) a věž zakryje to, co stojí za ní — přesně jako
    /// řazení od severu k jihu v MonoGame.</para>
    ///
    /// <para>Díly vznikají líně (<see cref="PixelPart"/>) a vzácné skupiny
    /// (staveniště, velké dílo, balon) až s první potřebou, takže obyčejný dům
    /// má dva renderery: stín a tělo.</para>
    ///
    /// <para><b>Rozdíl proti MonoGame:</b> stín staveniště leží ve vrstvě stínů
    /// jako stín hotové budovy (v MonoGame se kreslil uvnitř průchodu budov
    /// a mohl padnout na souseda) a sníh patří k budově (v MonoGame byl
    /// samostatný průchod nad všemi budovami, takže prosvítal i přes věž před
    /// ní).</para>
    /// </summary>
    internal sealed class BuildingView
    {
        /// <summary>Vrstva tělesa budov (ProjectSetup.SortingLayers).</summary>
        public const string ObjectsLayer = SortingLayers.Objects;

        /// <summary>Vrstva odrazů a stínů pod budovami.</summary>
        public const string ShadowsLayer = SortingLayers.Shadows;

        private const int Inset = 2;
        private const int ExtraMinPixels = 2 * BuildingGeometry.TileSize;

        /// <summary>Jak vysoký je odraz oproti budově — na hladině se zkracuje.</summary>
        private const float ReflectionSquash = 0.62f;

        private static readonly Rgba Steel = new Rgba(228, 176, 70);
        private static readonly Rgba Scaffold = new Rgba(220, 190, 120);
        private static readonly Rgba Dust = new Rgba(206, 194, 172);
        private static readonly Rgba SnowColor = new Rgba(232, 240, 250);

        /// <summary>Nádech odrazu: průsvitný a do modra (pod hladinu je vidět hůř).</summary>
        private static readonly Color32 ReflectionTint = WorldDraw.Faded(new Rgba(120, 170, 210), 0.45f);

        private readonly GameObject _root;
        private readonly Transform _group;
        private readonly List<PixelPart> _parts = new List<PixelPart>();

        private readonly PixelPart _reflection;
        private readonly PixelPart _shadow;
        private readonly PixelPart _secondShadow;
        private readonly PixelPart _frame;
        private readonly PixelPart _body;
        private readonly PixelPart[] _extras;
        private readonly PixelPart _snowCap;
        private readonly PixelPart _ornament;

        private PixelPart? _foundation;
        private PixelPart[]? _scaffold;
        private PixelPart[]? _crane;
        private PixelPart[]? _dust;
        private PixelPart[]? _progress;
        private PixelPart[]? _terraces;
        private PixelPart[]? _lamps;
        private PixelPart? _starWell;
        private PixelPart[]? _balloon;

        private Vector2 _origin = new Vector2(float.NaN, float.NaN);

        public BuildingView(Transform parent)
        {
            _root = new GameObject("Building");
            _root.transform.SetParent(parent, worldPositionStays: false);
            var group = new GameObject("Body");
            group.transform.SetParent(_root.transform, worldPositionStays: false);
            var sorting = group.AddComponent<SortingGroup>();
            sorting.sortingLayerName = ObjectsLayer;
            _group = group.transform;

            _reflection = Part(_root.transform, "Reflection", 0, ShadowsLayer);
            _shadow = Part(_root.transform, "Shadow", 1, ShadowsLayer);
            _secondShadow = Part(_root.transform, "Shadow2", 2, ShadowsLayer);
            _frame = Part(_group, "Frame", 1);
            _body = Part(_group, "Sprite", 2);
            _extras = Parts("Extra", 3, Order.Extras);
            _snowCap = Part(_group, "Snow", Order.Snow);
            _ornament = Part(_group, "Ornament", Order.Ornament);
        }

        /// <summary>Snímek synchronizace, ve kterém byla budova naposled vidět.</summary>
        public int LastFrame { get; set; }

        /// <summary>Revize terénu, pro kterou platí <see cref="Reflects"/>; −1 = neznámá.</summary>
        public long ReflectionRevision { get; set; } = -1;

        /// <summary>Dotýká se budova spodní hranou vody (spočteno pro <see cref="ReflectionRevision"/>)?</summary>
        public bool Reflects { get; set; }

        /// <summary>Kořen pohledu (testy, diagnostika).</summary>
        public GameObject GameObject => _root;

        /// <summary>Hlavní díl — sprite budovy nebo barevný obdélník (testy).</summary>
        public SpriteRenderer? BodyRenderer => _body.Renderer;

        public void Activate()
        {
            if (!_root.activeSelf)
            {
                _root.SetActive(true);
            }
        }

        /// <summary>Vrátí pohled do poolu; při dalším použití se všechno nastaví znovu.</summary>
        public void Deactivate()
        {
            _root.SetActive(false);
            ReflectionRevision = -1;
        }

        public void Destroy() => UnityObjects.Release(_root);

        /// <summary>Promítne stav budovy do scény.</summary>
        public void Present(in BuildingInstance building, int defIndex, BuildingDef def, BuildingDrawContext context, in BuildingState state)
        {
            var bounds = BuildingGeometry.Footprint(building, def);
            var origin = new Vector2(building.X, -(building.Y + def.FootprintHeight));
            if (origin != _origin)
            {
                _root.transform.localPosition = new Vector3(origin.x, origin.y, 0f);
                _origin = origin;
            }

            for (int i = 0; i < _parts.Count; i++)
            {
                _parts[i].Begin();
            }

            if (!context.Detailed)
            {
                // Zjednodušený režim z dálky: sprite, stín ani odznaky nejsou
                // k rozeznání. Tvar města zůstane čitelný z barev.
                _body.Show(context.Atlas.Pixel, bounds, WorldDraw.ToUnity(def.MapColor.ToRgba()), origin);
            }
            else
            {
                if (state.Reflects && state.Complete)
                {
                    ShowReflection(building, defIndex, bounds, context, origin);
                }

                if (context.ShadowsEnabled)
                {
                    ShowGrounding(bounds, def.FootprintWidth * def.FootprintHeight, context, origin);
                }

                if (state.Complete)
                {
                    ShowBuilding(building, defIndex, def, bounds, context, state, origin);
                }
                else
                {
                    ShowConstruction(defIndex, def, bounds, state.Progress, context, origin);
                }
            }

            for (int i = 0; i < _parts.Count; i++)
            {
                _parts[i].End();
            }
        }

        private void ShowBuilding(
            in BuildingInstance building, int defIndex, BuildingDef def, RectI bounds, BuildingDrawContext context,
            in BuildingState state, Vector2 origin)
        {
            // Čím se tenhle dům liší od sousedního stejného druhu — z polohy,
            // takže se to mezi snímky ani po zbourání souseda nemění.
            var look = BuildingVariation.For(building.X, building.Y, building.DefIndex);
            var tint = context.StyleTint(building.DistrictIndex,
                BuildingVariation.Combine(ProsperityLook.Tint(state.Prosperity), look.PaletteIndex));

            // Posun o pixel rozbije dokonalé řady; stín zůstává podle půdorysu.
            // Vysoká budova přerůstá půdorys nahoru.
            var body = new RectI(bounds.X + look.OffsetX, bounds.Y + look.OffsetY, bounds.Width, bounds.Height);
            body = BuildingGeometry.VisualRect(body, def.VisualHeight);

            var sprite = context.Body(defIndex);
            if (sprite != null)
            {
                _body.Show(sprite, body, WorldDraw.ToUnity(tint), origin, look.Mirrored);

                // Na pole sníh nepadá — atlas jim čepici ani nedělá.
                var cap = context.SnowCap(defIndex);
                if (context.Snow > 0.001f && cap != null)
                {
                    int capHeight = Math.Max(1, (int)MathF.Round(body.Height * RuntimeSpriteAtlas.SnowCapFraction));
                    _snowCap.Show(cap, new RectI(body.X, body.Y, body.Width, capHeight),
                        WorldDraw.Faded(SnowColor, context.Snow), origin, look.Mirrored);
                }
            }
            else
            {
                _frame.Show(context.Atlas.Pixel, body, WorldDraw.Faded(Rgba.Black, 0.6f), origin);
                _body.Show(context.Atlas.Pixel,
                    new RectI(body.X + Inset, body.Y + Inset, body.Width - 2 * Inset, body.Height - 2 * Inset),
                    WorldDraw.ToUnity(ProsperityLook.Modulate(def.MapColor.ToRgba(), tint)), origin);
            }

            ShowExtra(look.Extra, body, context, origin);

            if (building.DefIndex == context.GrandWorkBuildingIndex && context.GrandWorkStage > 0)
            {
                ShowGrandWorkGrowth(bounds, context.GrandWorkStage, context, origin);
            }

            if (context.ShowsProsperity)
            {
                ShowProsperityDetail(state.OrnamentSeed, state.Prosperity, bounds, context, origin);
            }

            // Balon nad kotvištěm opravdu létá: houpe se a stoupá — ten pohyb
            // je důvod, proč si hráč všimne, že budova něco dělá.
            if (def.Scouts && def.FootprintWidth == 1)
            {
                ShowBalloon(building, bounds, context, origin);
            }
        }

        /// <summary>
        /// Odraz budovy na hladině: převrácený, nižší, průsvitný a do modra,
        /// s vlnkou pod dva pixely (víc a odraz se od budovy utrhne).
        /// </summary>
        private void ShowReflection(in BuildingInstance building, int defIndex, RectI bounds, BuildingDrawContext context, Vector2 origin)
        {
            var sprite = context.Body(defIndex);
            if (sprite == null)
            {
                return;
            }

            int sway = (int)MathF.Round(MathF.Sin(context.Time * 1.7f + building.X * 0.6f) * 1.4f);
            int height = Math.Max(1, (int)(bounds.Height * ReflectionSquash));
            _reflection.Show(sprite, new RectI(bounds.X + sway, bounds.Bottom, bounds.Width, height),
                ReflectionTint, origin, flipY: true);
        }

        /// <summary>Měkká skvrna u paty jedním společným směrem světla (<see cref="SceneLight"/>).</summary>
        private void ShowGrounding(RectI bounds, int footprintTiles, BuildingDrawContext context, Vector2 origin)
        {
            _shadow.Show(context.Atlas.SoftShadow, SceneLight.ShadowRect(bounds, footprintTiles),
                WorldDraw.Faded(SceneLight.ShadowColor, SceneLight.ShadowAlpha), origin);
            if (context.SecondShadow is { } second)
            {
                _secondShadow.Show(context.Atlas.SoftShadow, SceneLight.ShadowRect(bounds, footprintTiles, mirrored: true),
                    WorldDraw.Faded(second, SceneLight.ShadowAlpha * 0.6f), origin);
            }
        }

        /// <summary>Komín nad střechou, markýza nebo prádlo — jeden dům se tím liší od sousedního.</summary>
        private void ShowExtra(BuildingExtra extra, RectI bounds, BuildingDrawContext context, Vector2 origin)
        {
            var pixel = context.Atlas.Pixel;
            if (extra == BuildingExtra.Chimney)
            {
                // Komín stojí NAD střechou, takže nepřekáží ani malému domku.
                int stack = Math.Max(2, bounds.Width / 8);
                _extras[0].Show(pixel, new RectI(bounds.X + bounds.Width / 4, bounds.Y - stack * 2, stack, stack * 2),
                    WorldDraw.ToUnity(new Rgba(92, 78, 68)), origin);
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
                    _extras[0].Show(pixel, new RectI(bounds.X + bounds.Width / 4, bounds.Bottom - awning * 2, bounds.Width / 2, awning),
                        WorldDraw.ToUnity(new Rgba(196, 82, 74)), origin);
                    break;

                case BuildingExtra.Laundry:
                    int cloth = Math.Max(1, bounds.Width / 12);
                    int lineY = bounds.Y + bounds.Height * 2 / 3;
                    _extras[0].Show(pixel, new RectI(bounds.X + cloth, lineY, bounds.Width - cloth * 2, 1),
                        WorldDraw.Faded(new Rgba(210, 205, 190), 0.7f), origin);
                    _extras[1].Show(pixel, new RectI(bounds.X + bounds.Width / 4, lineY, cloth, cloth * 2),
                        WorldDraw.ToUnity(new Rgba(226, 226, 236)), origin);
                    _extras[2].Show(pixel, new RectI(bounds.X + bounds.Width * 2 / 3, lineY, cloth, cloth * 2),
                        WorldDraw.ToUnity(new Rgba(150, 190, 220)), origin);
                    break;
            }
        }

        /// <summary>Kvetoucí dům dostane truhlík u paty, zašlý šmouhu od kouře.</summary>
        private void ShowProsperityDetail(int seed, double prosperity, RectI bounds, BuildingDrawContext context, Vector2 origin)
        {
            if (ProsperityLook.HasOrnament(prosperity))
            {
                int boxWidth = Math.Max(2, bounds.Width / 3);
                int boxHeight = Math.Max(1, bounds.Height / 16);
                _ornament.Show(context.Atlas.Pixel,
                    new RectI(bounds.X + bounds.Width / 2 - boxWidth / 2, bounds.Bottom - boxHeight, boxWidth, boxHeight),
                    WorldDraw.ToUnity(ProsperityLook.OrnamentColor(seed)), origin);
                return;
            }

            if (ProsperityLook.HasGrime(prosperity))
            {
                _ornament.Show(context.Atlas.Pixel,
                    new RectI(bounds.X + bounds.Width / 4, bounds.Y + 2, 1, Math.Max(2, bounds.Height / 2)),
                    WorldDraw.Faded(new Rgba(40, 38, 34), 0.35f), origin);
            }
        }

        private void ShowBalloon(in BuildingInstance building, RectI bounds, BuildingDrawContext context, Vector2 origin)
        {
            _balloon ??= Parts("Balloon", 3, Order.Balloon);
            float bob = MathF.Sin(context.Time * 1.3f + building.X * 0.7f + building.Y * 0.4f);
            int lift = (int)(bob * 4f);
            int centerX = bounds.X + bounds.Width / 2;
            var balloon = new RectI(centerX - 5, bounds.Y - 14 + lift, 10, 12);
            var pixel = context.Atlas.Pixel;
            _balloon[0].Show(pixel, new RectI(centerX, bounds.Y - 2 + lift, 1, 12), WorldDraw.ToUnity(new Rgba(180, 170, 150)), origin);
            _balloon[1].Show(pixel, balloon, WorldDraw.ToUnity(new Rgba(200, 106, 106)), origin);
            _balloon[2].Show(pixel, new RectI(balloon.X + 2, balloon.Y + 2, 6, 5), WorldDraw.ToUnity(new Rgba(224, 140, 132)), origin);
        }

        /// <summary>
        /// Jáma velkého díla roste se stupni (endgame.md, B5): terasy, od 3.
        /// stupně lešení, od 6. jeřáb, od 10. světla po okraji, od 25. Hvězdná
        /// studna. Jen obraz — na obsazenost dlaždic nesahá.
        /// </summary>
        private void ShowGrandWorkGrowth(RectI bounds, int stage, BuildingDrawContext context, Vector2 origin)
        {
            var pixel = context.Atlas.Pixel;
            var earth = new Rgba(122, 96, 66);
            int terraces = Math.Min(4, 1 + stage / 3);
            int step = Math.Max(2, bounds.Width / 8);
            _terraces ??= Parts("Terrace", 16, Order.Terraces);
            for (int t = 1; t <= terraces; t++)
            {
                var ring = new RectI(bounds.X - t * step, bounds.Y - t * step, bounds.Width + 2 * t * step, bounds.Height + 2 * t * step);
                var shade = WorldDraw.Faded(earth, 0.55f - 0.1f * t);
                int part = (t - 1) * 4;
                _terraces[part].Show(pixel, new RectI(ring.X, ring.Y, ring.Width, 2), shade, origin);
                _terraces[part + 1].Show(pixel, new RectI(ring.X, ring.Bottom - 2, ring.Width, 2), shade, origin);
                _terraces[part + 2].Show(pixel, new RectI(ring.X, ring.Y, 2, ring.Height), shade, origin);
                _terraces[part + 3].Show(pixel, new RectI(ring.Right - 2, ring.Y, 2, ring.Height), shade, origin);
            }

            if (stage >= 3)
            {
                ShowScaffolding(bounds, pixel, origin);
            }

            if (stage >= 6)
            {
                // Jeřáb jako u staveniště: velké dílo se staví pořád.
                _crane ??= Parts("Crane", 4, Order.Crane);
                int craneX = bounds.Right - bounds.Width / 3;
                float phase = context.Time * 0.5f + bounds.X * 0.02f;
                int reach = (int)(MathF.Sin(phase) * bounds.Width * 0.6f);
                var steel = WorldDraw.ToUnity(Steel);
                _crane[0].Show(pixel, new RectI(craneX, bounds.Y - bounds.Height / 2, 2, bounds.Height + bounds.Height / 2), steel, origin);
                _crane[1].Show(pixel, new RectI(Math.Min(craneX, craneX + reach), bounds.Y - bounds.Height / 2 + 2, Math.Abs(reach) + 2, 2), steel, origin);
            }

            if (stage >= 10)
            {
                // Světla po okraji — v noci z dálky vidět, kde se kope.
                _lamps ??= Parts("Lamp", 8, Order.Lamps);
                var lamp = WorldDraw.ToUnity(new Rgba(255, 214, 140));
                int outer = terraces * step;
                int centerX = bounds.X + bounds.Width / 2;
                int centerY = bounds.Y + bounds.Height / 2;
                for (int i = 0; i < _lamps.Length; i++)
                {
                    float angle = i * MathUtil.Tau / 8f;
                    int x = centerX + (int)(MathF.Cos(angle) * (bounds.Width / 2 + outer));
                    int y = centerY + (int)(MathF.Sin(angle) * (bounds.Height / 2 + outer));
                    _lamps[i].Show(pixel, new RectI(x - 1, y - 1, 3, 3), lamp, origin);
                }
            }

            if (stage >= 25 && context.StarWell is { } well)
            {
                // Hvězdná studna: dno jámy začne svítit.
                _starWell ??= Part(_group, "StarWell", Order.StarWell);
                float pulse = 0.75f + 0.25f * MathF.Sin(context.Time * 1.3f);
                var core = new RectI(bounds.X + bounds.Width / 4, bounds.Y + bounds.Height / 4, bounds.Width / 2, bounds.Height / 2);
                _starWell.Show(well, core, WorldDraw.Faded(Rgba.White, pulse), origin);
            }
        }

        /// <summary>Staveniště: základy, budova rostoucí ze země (nebo fáze divu), lešení, jeřáb, prach, postup.</summary>
        private void ShowConstruction(int defIndex, BuildingDef def, RectI bounds, double progress, BuildingDrawContext context, Vector2 origin)
        {
            var pixel = context.Atlas.Pixel;
            _foundation ??= Part(_group, "Foundation", Order.Foundation);
            _foundation.Show(pixel, bounds, WorldDraw.Faded(new Rgba(60, 55, 45), 0.45f), origin);

            // Budova s fázemi má na každou fázi vlastní sprite — div se staví jako
            // div, ne jako dům, který se vysouvá ze země.
            if (def.HasStages && def.StageSpriteAt(progress) is { } stageId && context.Atlas.Get(stageId) is { } staged)
            {
                _body.Show(staged, bounds, WorldDraw.ToUnity(Rgba.White), origin);
                ShowProgressBar(bounds, progress, pixel, origin);
                return;
            }

            int risen = Math.Max(1, (int)(bounds.Height * progress));
            var partial = new RectI(bounds.X, bounds.Y + bounds.Height - risen, bounds.Width, risen);
            var sprite = context.Body(defIndex);
            if (sprite != null)
            {
                int rows = Math.Max(1, (int)(sprite.rect.height * progress));
                var cropped = context.Atlas.CropBottom(context.SpriteId(defIndex), rows) ?? sprite;
                _body.Show(cropped, partial, WorldDraw.Faded(Rgba.White, 0.85f), origin);
            }
            else
            {
                _body.Show(pixel, partial, WorldDraw.Faded(def.MapColor.ToRgba(), 0.85f), origin);
            }

            ShowScaffolding(bounds, pixel, origin);
            ShowCrane(def, bounds, progress, context.Time, pixel, origin);
            ShowDust(bounds, progress, context.Time, pixel, origin);
            ShowProgressBar(bounds, progress, pixel, origin);
        }

        /// <summary>Lešení: vodorovná patra a svislé stojky — mřížka je to, podle čeho ho oko pozná.</summary>
        private void ShowScaffolding(RectI bounds, Sprite pixel, Vector2 origin)
        {
            _scaffold ??= Parts("Scaffold", 5, Order.Scaffold);
            var board = WorldDraw.Faded(Scaffold, 0.8f);
            var post = WorldDraw.Faded(Scaffold, 0.8f * 0.75f);
            _scaffold[0].Show(pixel, new RectI(bounds.X, bounds.Y + bounds.Height / 3, bounds.Width, 1), board, origin);
            _scaffold[1].Show(pixel, new RectI(bounds.X, bounds.Y + 2 * bounds.Height / 3, bounds.Width, 1), board, origin);
            _scaffold[2].Show(pixel, new RectI(bounds.X, bounds.Y, 1, bounds.Height), post, origin);
            _scaffold[3].Show(pixel, new RectI(bounds.Right - 1, bounds.Y, 1, bounds.Height), post, origin);
            if (bounds.Width >= 24)
            {
                _scaffold[4].Show(pixel, new RectI(bounds.X + bounds.Width / 2, bounds.Y, 1, bounds.Height), post, origin);
            }
        }

        /// <summary>
        /// Jeřáb nad velkou stavbou (od 2×2, jen v rozběhnuté stavbě): rameno
        /// se „otáčí" sinusem jako délka výložníku, hák zaostává.
        /// </summary>
        private void ShowCrane(BuildingDef def, RectI bounds, double progress, float time, Sprite pixel, Vector2 origin)
        {
            if (def.FootprintWidth < 2 || def.FootprintHeight < 2 || progress < 0.15 || progress > 0.9)
            {
                return;
            }

            _crane ??= Parts("Crane", 4, Order.Crane);
            var steel = WorldDraw.ToUnity(Steel);
            int mastX = bounds.X + 2;
            int mastTop = bounds.Y - bounds.Height / 2;
            _crane[0].Show(pixel, new RectI(mastX, mastTop, 2, bounds.Bottom - mastTop), steel, origin);

            float phase = time * 0.6f + bounds.X * 0.03f;
            int reach = (int)(MathF.Sin(phase) * (bounds.Width * 0.9f));
            int jibY = mastTop + 2;
            int from = Math.Min(mastX, mastX + reach);
            _crane[1].Show(pixel, new RectI(from, jibY, Math.Abs(reach) + 2, 2), steel, origin);

            int hookX = mastX + reach;
            int hookDrop = (int)(bounds.Height * (0.35f + 0.25f * MathF.Sin(phase * 1.7f)));
            _crane[2].Show(pixel, new RectI(hookX, jibY, 1, hookDrop), WorldDraw.Faded(Steel, 0.7f), origin);
            _crane[3].Show(pixel, new RectI(hookX - 1, jibY + hookDrop, 3, 3), WorldDraw.ToUnity(new Rgba(150, 118, 74)), origin);
        }

        /// <summary>Prach od paty stavby: obláčky po dráze, jeden stoupá, jiný se rozplývá.</summary>
        private void ShowDust(RectI bounds, double progress, float time, Sprite pixel, Vector2 origin)
        {
            if (progress >= 0.97)
            {
                return; // hotovo, uklizeno
            }

            _dust ??= Parts("Dust", 3, Order.Dust);
            float phase = bounds.X * 0.21f + bounds.Y * 0.13f;
            for (int p = 0; p < _dust.Length; p++)
            {
                float rise = (time * 0.55f + p / 3f + phase * 0.05f) % 1f;
                float alpha = 0.30f * (1f - rise) * MathF.Min(1f, rise * 5f);
                if (alpha <= 0.01f)
                {
                    continue;
                }

                int size = 2 + (int)(rise * 3f);
                int px = bounds.X + (int)(bounds.Width * (0.2f + 0.6f * ((phase + p) % 1f)));
                int py = bounds.Bottom - 2 - (int)(rise * bounds.Height * 0.6f);
                _dust[p].Show(pixel, new RectI(px, py, size, size), WorldDraw.Faded(Dust, alpha), origin);
            }
        }

        private void ShowProgressBar(RectI bounds, double progress, Sprite pixel, Vector2 origin)
        {
            const int barHeight = 3;
            _progress ??= Parts("Progress", 2, Order.Progress);
            int barY = bounds.Y - barHeight - 2;
            _progress[0].Show(pixel, new RectI(bounds.X, barY, bounds.Width, barHeight), WorldDraw.Faded(Rgba.Black, 0.55f), origin);
            _progress[1].Show(pixel, new RectI(bounds.X, barY, Math.Max(1, (int)(bounds.Width * progress)), barHeight),
                WorldDraw.ToUnity(new Rgba(240, 200, 90)), origin);
        }

        private PixelPart Part(Transform parent, string name, int order, string? sortingLayer = null)
        {
            var part = new PixelPart(parent, name, order, sortingLayer);
            _parts.Add(part);
            return part;
        }

        private PixelPart[] Parts(string name, int count, int firstOrder)
        {
            var parts = new PixelPart[count];
            for (int i = 0; i < count; i++)
            {
                parts[i] = Part(_group, name + i, firstOrder + i);
            }

            return parts;
        }

        /// <summary>
        /// Pořadí dílů uvnitř budovy — stejné jako pořadí kreslení v MonoGame
        /// (tělo → přístavky → velké dílo → prosperita → balon; staveniště:
        /// základy → tělo → lešení → jeřáb → prach → postup).
        /// </summary>
        private static class Order
        {
            public const int Foundation = 0;
            public const int Extras = 3;
            public const int Snow = 6;
            public const int Terraces = 7;
            public const int Scaffold = 23;
            public const int Crane = 28;
            public const int Lamps = 32;
            public const int StarWell = 40;
            public const int Ornament = 41;
            public const int Dust = 42;
            public const int Progress = 45;
            public const int Balloon = 47;
        }
    }

    /// <summary>Co se o budově mění snímek od snímku (dodává synchronizace).</summary>
    internal readonly struct BuildingState
    {
        public BuildingState(bool complete, double progress, double prosperity, int ornamentSeed, bool reflects)
        {
            Complete = complete;
            Progress = progress;
            Prosperity = prosperity;
            OrnamentSeed = ornamentSeed;
            Reflects = reflects;
        }

        public bool Complete { get; }

        /// <summary>Postup stavby 0–1 (jen staveniště).</summary>
        public double Progress { get; }

        /// <summary>Prosperita místa 0–1 (nádech, truhlíky, šmouhy).</summary>
        public double Prosperity { get; }

        /// <summary>Čím se ozdoby jednoho domu liší od sousedního (index budovy jako v MonoGame).</summary>
        public int OrnamentSeed { get; }

        /// <summary>Stojí budova spodní hranou u vody?</summary>
        public bool Reflects { get; }
    }
}
